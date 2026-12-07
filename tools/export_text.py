"""Export stock Unity text fields and managed code literals with stable source IDs."""
import argparse
import base64
from collections import Counter
import hashlib
import json
from pathlib import Path
import re

import dnfile
from dncil.cil.body.reader import read_method_body_from_bytes
from dncil.clr.token import StringToken, Token
import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

from atlyss_unity_text import fixed_node, read_mono


DISPLAY_FIELDS = {
    "_altInputs", "_attributeDescriptor", "_attributeName", "_className",
    "_conditionDescription", "_conditionName", "_creepDisplayName", "_creepName",
    "_dialogInput", "_elementName", "_incompleteMessage", "_itemDescription", "_itemName",
    "_mapCaptionTitle", "_nameTag", "_professionName", "_questAcceptResponses",
    "_questCompleteResponses", "_questCompleteReturnMessage", "_questDescription",
    "_questName", "_raceDescription", "_raceName", "_selectionCaption", "_shopName",
    "_shopkeepRejections", "_shopkeepResponses", "_singleMessage", "_skillDescription",
    "_skillName", "_triggerMessageArray", "_tutorialPrompt", "_portalCaptionTitle",
    "_equipSlot_altTag",
}
DUAL_USE_FIELDS = {
    "_itemName", "_questName", "_skillName", "_creepName", "_raceName",
    "_className", "_nameTag", "_mapName", "_equipSlot_tag",
}
TECHNICAL_FIELDS = {
    "_dialogIndexTag", "_dialogKey", "_npcAnimationTag", "_itemSortTag",
    "_mapLockID", "_creepNameID", "_reigonName", "m_FontNames", "m_FamilyName",
    "m_StyleName", "m_MethodName", "m_TargetAssemblyTypeName", "m_ObjectArgumentAssemblyTypeName",
    "_arenaSlotTag", "_arenaWaveTag", "_itemTag", "_poolTag", "_patternTag",
    "_questTriggerTag", "_spawnPointTag", "_hubMainSpawnPointTag", "_hubRespawnPointTag",
    "_tutorialTag", "_triggerTag", "_inputReference", "_subScene", "textureName",
    "_parseGaiaKeywords", "_parseDualosKeywords", "_parseNothKeywords", "_parseLoodiaKeywords",
    "m_StringArgument", "m_HorizontalAxis", "m_VerticalAxis", "m_SubmitButton", "m_CancelButton",
    "m_ShaderKeywords", "m_ActionName", "m_Tag", "m_TagString",
}
TECHNICAL_SUFFIX = re.compile(r"(?:ID|Id|Path|Key|Password|Command|Nonce|Hash)(?:_\d+)?$")
UI_TEXT_FIELDS = {"m_Text", "m_text"}
UI_CLASSES = {
    "UnityEngine.UI.Text", "TMPro.TextMeshPro", "TMPro.TextMeshProUGUI",
    "UnityEngine.UI.InputField", "TMPro.TMP_InputField", "TextMesh",
}
MONO_ASSEMBLIES = {"Assembly-CSharp", "Unity.TextMeshPro", "UnityEngine.UI"}


def field_role(cls, fields):
    name = fields[-1]
    if name in DUAL_USE_FIELDS:
        return "preserve-exactly", "Visible name also used for lookup, save, dispatch or network state"
    if name == "m_Name" or name in TECHNICAL_FIELDS or TECHNICAL_SUFFIX.search(name) or "m_AnimationTriggers" in fields:
        return "preserve-exactly", "Asset identity, event metadata, internal identifier or path"
    if cls in UI_CLASSES and name in UI_TEXT_FIELDS:
        return "display-text", "Stock Unity UI/TMP text property"
    if cls in {"UnityEngine.UI.Dropdown", "TMPro.TMP_Dropdown"} and name == "m_Text" and "m_Options" in fields:
        return "display-text", "Dropdown option caption"
    if name in DISPLAY_FIELDS:
        return "display-text", "Game dialogue, display name, description or UI message field"
    return "needs-review", "Consumer or role varies by class and has not been resolved"


def json_line(output, value):
    def encode_binary(data):
        if isinstance(data, bytes):
            return {"base64": base64.b64encode(data).decode("ascii")}
        raise TypeError(type(data).__name__)
    output.write(json.dumps(value, ensure_ascii=True, default=encode_binary) + "\n")


def strings(value, field=()):
    if isinstance(value, str):
        yield field, value
    elif isinstance(value, dict):
        for key, child in value.items():
            yield from strings(child, (*field, key))
    elif isinstance(value, (list, tuple)):
        for index, child in enumerate(value):
            yield from strings(child, (*field, index))


def source_files(data):
    return [
        p for p in sorted(data.iterdir())
        if p.suffix == ".assets" or p.name == "globalgamemanagers"
        or re.fullmatch(r"level\d+", p.name)
    ]


def managed_literals(dll, output):
    pe = dnfile.dnPE(str(dll))
    tables = pe.net.mdtables
    def token_name(token):
        if not isinstance(token, Token) or isinstance(token, StringToken):
            return None
        table = tables.tables.get(token.table)
        if table is None or not 0 < token.rid <= len(table.rows):
            return None
        row = table.rows[token.rid - 1]
        name = str(getattr(row, "Name", ""))
        return name or None
    count = 0
    for owner in tables.TypeDef.rows:
        qualified = ".".join(str(v) for v in (owner.TypeNamespace, owner.TypeName) if str(v))
        for method_ref in owner.MethodList:
            method = method_ref.row
            if not method.Rva or method.ImplFlags.miNative or not method.ImplFlags.miIL:
                continue
            body = read_method_body_from_bytes(pe.get_data(method.Rva))
            instructions = body.instructions
            for index, instruction in enumerate(instructions):
                token = instruction.operand
                if not isinstance(token, StringToken):
                    continue
                value = pe.net.user_strings.get(token.rid).value
                nearby = [token_name(x.operand) for x in instructions[index + 1 : index + 7]]
                immediate = nearby[0] if nearby else None
                role = "needs-review"
                reason = "Code literal requires call-site classification"
                if immediate in {"op_Equality", "op_Inequality"}:
                    role, reason = "preserve-exactly", "Direct operand passed to equality comparison"
                elif immediate == "set_text":
                    role, reason = "display-text", "Literal passed directly to set_text"
                json_line(output, {
                    "file": dll.name, "type": qualified, "method": str(method.Name),
                    "methodToken": 0x06000000 | method_ref.row_index,
                    "ilOffset": instruction.offset - body.header_size,
                    "stringToken": token.value, "value": value,
                    "followingMemberNames": [name for name in nearby if name],
                    "role": role,
                    "reason": reason,
                })
                count += 1
    return count


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("data", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    paths = source_files(args.data)
    output = args.output
    output.mkdir(parents=True, exist_ok=False)
    raw = output / "text-assets"
    raw.mkdir()
    env = UnityPy.load(*(str(p) for p in paths))
    generator = TypeTreeGenerator("2022.3.62f2")
    generator.load_local_dll_folder(str(args.data / "Managed"))
    counts, classes, statuses, roundtrips = Counter(), Counter(), Counter(), Counter()
    type_cache = {}
    errors, blobs, atlas_refs, dialog_links, built_in_skips = [], [], [], [], Counter()
    with (output / "serialized-strings.jsonl").open("w") as rows, (output / "source-objects.jsonl").open("w") as objects:
        for obj in env.objects:
            kind = obj.type.name
            counts[kind] += 1
            source = {"file": obj.assets_file.name, "pathId": obj.path_id}
            cls = kind
            try:
                if kind == "TextAsset":
                    asset = obj.read()
                    payload = asset.m_Script.encode("utf-8", errors="surrogateescape")
                    file = raw / f"{source['file']}--{obj.path_id}.txt"
                    file.write_bytes(payload)
                    blobs.append({**source, "name": asset.m_Name, "export": str(file.relative_to(output)),
                                  "sha256": hashlib.sha256(payload).hexdigest(), "role": "preserve-exactly",
                                  "reason": "Controller mappings or built-in line breaking tables"})
                    continue
                if kind == "MonoBehaviour":
                    env.typetree_generator = None
                    base = obj.read(check_read=False)
                    script = base.m_Script.deref_parse_as_object()
                    cls = ".".join(filter(None, (script.m_Namespace, script.m_ClassName)))
                    classes[cls] += 1
                    if script.m_AssemblyName not in MONO_ASSEMBLIES:
                        built_in_skips[script.m_AssemblyName] += 1
                        continue
                    env.typetree_generator = generator
                    key = (script.m_AssemblyName, cls)
                    if obj.serialized_type and obj.serialized_type.node:
                        value = obj.read_typetree()
                    else:
                        if key not in type_cache:
                            type_cache[key] = fixed_node(obj)
                        value, roundtripped = read_mono(obj, *type_cache[key])
                        if roundtripped:
                            roundtrips[cls] += 1
                    if cls == "TMPro.TMP_FontAsset":
                        for pointer in value["m_AtlasTextures"]:
                            atlas_refs.append({**source, "name": value["m_Name"], "pointer": pointer})
                    if cls == "DialogTrigger":
                        dialog_links.append({**source, "gameObject": value["m_GameObject"],
                                             "dialogData": value["_scriptDialogData"],
                                             "localBranch": value["_useLocalDialogBranch"]})
                elif kind == "TextMesh":
                    value = obj.read_typetree()
                else:
                    continue
                metadata = {**source, "class": cls, "name": value.get("m_Name"),
                            "gameObject": value.get("m_GameObject")}
                if kind == "MonoBehaviour" and base.m_GameObject.path_id:
                    metadata["gameObjectName"] = base.m_GameObject.deref_parse_as_object().m_Name
                selected = 0
                for path, original in strings(value):
                    if not original:
                        continue
                    fields = [part for part in path if isinstance(part, str)]
                    role, reason = field_role(cls, fields)
                    json_line(rows, {**metadata, "field": path, "value": original,
                                     "role": role, "reason": reason})
                    statuses[role] += 1
                    selected += role != "preserve-exactly"
                if selected:
                    json_line(objects, {**metadata, "fields": value,
                                        "sourceObjectSha256": hashlib.sha256(obj.get_raw_data()).hexdigest()})
            except Exception as exc:
                errors.append({**source, "class": cls, "error": f"{type(exc).__name__}: {exc}"})
    dll = args.data / "Managed" / "Assembly-CSharp.dll"
    with (output / "managed-literals.jsonl").open("w") as literals:
        literal_count = managed_literals(dll, literals)
    hashed = [*paths, dll, *sorted(args.data.glob("*.resS"))]
    with (output / "inventory.json").open("w") as inventory:
        json.dump({
            "inputs": {str(p.relative_to(args.data)): hashlib.file_digest(p.open("rb"), "sha256").hexdigest() for p in hashed},
            "objectTypes": counts, "monoClasses": classes, "textCounts": statuses,
            "verifiedNoOpRoundTrips": roundtrips,
            "textAssets": blobs, "managedLiteralOccurrences": literal_count, "parseErrors": errors,
            "skippedEngineOrLibraryComponents": built_in_skips, "fontAtlasPointers": atlas_refs,
            "dialogTriggers": dialog_links,
        }, inventory, indent=2)
        inventory.write("\n")
    print(f"Serialized strings: {dict(statuses)}. Managed literals: {literal_count}. Parse errors: {len(errors)}.")


if __name__ == "__main__":
    main()

"""Map stock scene text to the exact UI routes in Localyssation 2.4.4."""
import argparse
from itertools import chain
import json
import re
from pathlib import Path

from atlyss_ru_text_patch import BUILD, ROOT, digest, encoded, read, require
from build_atlyss_language_pack import GAME_OBJECTS, REVISION, rows

PATHS = ROOT / ".asset-work/atlyss-display-paths-v2.json"
PATCHES = "Source/Patches/ReplaceText"
SETTINGS_KEYS = "Source/I18nKeys"
MANAGED = ROOT / "assets/build-21474249/text/managed-literals.jsonl"
SCALAR = r'"(?:[^"\\]|\\.)*"'
TABLE_ROW = re.compile(rf'\{{\s*({SCALAR}),\s*({SCALAR}|I18nKeys[.\w]+)\s*\}}')
LOCAL_TYPES = {"CharacterSelectManager", "DungeonPortalManager", "EnchanterManager",
               "EquipToolTip", "ItemMenuCell", "ItemToolTip", "PlayerInteract",
               "SkillToolTip", "StatsMenuCell"}


def managed_routes(code):
    """Accept exact stock literals at explicitly patched local display methods."""
    constants = {}
    for category in ("MainMenu", "Lore", "Enchanter", "TabMenu", "Equipment", "SkillMenu", "Quest"):
        text = code(f"{SETTINGS_KEYS}/{category}.cs")
        for member, key, value in re.findall(
                rf"readonly\s+\w+\s+(\w+)\s*=\s*Create\(\s*({SCALAR})\s*,\s*({SCALAR})\s*\)", text):
            constants[f"I18nKeys.{category}.{member}"] = (json.loads(value), json.loads(key))
    literals = {}
    for row in rows(MANAGED):
        literals.setdefault((row["type"], row["method"], row["value"]), []).append(row)

    attributes = r"(?P<attrs>(?:\s*\[HarmonyPatch\(typeof\(\w+\),\s*nameof\(\w+\.\w+\)\)\])+)"
    methods = re.compile(attributes + r"\s*\[HarmonyTranspiler\][^{]+\{\s*"
                         r"return RTUtil\.SimpleStringReplaceTranspiler\(instructions,\s*"
                         r"new [^{]*\{(?P<body>.*?)\n\s*\}\s*"
                         r"(?P<options>[^;]*);", re.S)
    wrapped = re.compile(attributes + r"\s*\[HarmonyTranspiler\][^{]+\{\s*"
                         r"return RTUtil\.Wrap\(instructions\)\s*\.ReplaceStrings\(\s*"
                         r"new string\[\]\s*\{(?P<body>.*?)\}\s*(?P<options>[^)]*)\)"
                         r"\s*\.Unwrap\(\);", re.S)
    for name in ("RTMainMenu", "RTDungeonPortalManager", "RTEnchanterManager",
                 "RTPlayerInteract", "RTTabMenu", "RTStatMenu", "RTItems", "RTSkillsMenu", "RTEquipments"):
        source = code(f"{PATCHES}/{name}.cs")
        for rule in chain(methods.finditer(source), wrapped.finditer(source)):
            body = rule["body"]
            pairs = [(json.loads(stock), json.loads(key) if key.startswith('"') else constants[key][1])
                     for stock, key in TABLE_ROW.findall(body)
                     if key.startswith('"') or key in constants]
            if not pairs:
                pairs = [constants[key] for key in re.findall(r"I18nKeys[.\w]+", body) if key in constants]
            for owner, method in re.findall(r"typeof\((\w+)\),\s*nameof\(\w+\.(\w+)\)", rule["attrs"]):
                if owner not in LOCAL_TYPES:
                    continue
                for stock, key in pairs:
                    matches = literals.get((owner, method, stock), [])
                    if len({row["methodToken"] for row in matches}) != 1:
                        continue
                    for row in matches if "allowRepeat: true" in rule["options"] else matches[:1]:
                        yield {"id": ["managed", row["file"], row["methodToken"], row["ilOffset"]],
                               "key": key, "stock": stock, "method": f"{owner}.{method}"}


def active_code(source):
    return "\n".join(line for line in source.splitlines() if not line.lstrip().startswith("//"))


def route_table(source, operation, receiver):
    beginning = re.compile(rf"RTUtil\.{operation}\(\s*{re.escape(receiver)}\s*,\s*new Dictionary<[^>]+>\s*\(\s*\)\s*\{{")
    # The customizer path table uses a collection initializer without parentheses.
    match = beginning.search(source) or re.compile(beginning.pattern.replace(r"\(\s*\)\s*", "")).search(source)
    require(match is not None, f"Missing pinned route for {receiver}")
    body = source[match.end():]
    end = re.search(r"^\s*\}\s*[,)]", body, re.M)
    require(end is not None, f"Unterminated route for {receiver}")
    return {json.loads(path): key for path, key in TABLE_ROW.findall(body[:end.start()])}


def extract(loader):
    recorded = read(PATHS)
    require(recorded["stockSourceObjectsSha256"] == digest(GAME_OBJECTS), "Stock source objects changed")
    require(R"12026.a3" in (loader / "Source/Localyssation.csproj").read_text(), "Wrong loader target game")
    sources = {}

    def code(relative):
        p = loader / relative
        sources[relative] = digest(p)
        return active_code(p.read_text(encoding="utf-8-sig"))

    symbols, options = {}, {}
    for category in ("", "Video", "Audio", "Input", "Network", "MainMenu"):
        path = (f"{SETTINGS_KEYS}/MainMenu.cs" if category == "MainMenu" else
                f"{SETTINGS_KEYS}/Settings/{category}.cs" if category else f"{SETTINGS_KEYS}/Settings.cs")
        source = code(path)
        prefix = "I18nKeys.MainMenu" if category == "MainMenu" else (
            f"I18nKeys.Settings.{category}" if category else "I18nKeys.Settings")
        for member, fn, key in re.findall(rf"readonly\s+\w+\s+(\w+)\s*=\s*(Create|CreateCell)\(\s*({SCALAR})\s*,", source):
            key = json.loads(key)
            if fn == "CreateCell":
                require(category == "Video", "Unexpected CreateCell helper")
                key = "SETTINGS_VIDEO_CELL_" + key
            symbols[f"{prefix}.{member}"] = key
        for member, values in re.findall(r'CreateOptions\(\s*(\w+),\s*new string\[\]\s*\{([^}]+)\}\)', source):
            key = symbols[f"{prefix}.{member}"]
            options[key] = [json.loads(value) for value in re.findall(SCALAR, values)]

    settings = code(f"{PATCHES}/RTSettings.cs")
    main = code(f"{PATCHES}/RTMainMenu.cs")
    remap = "RemapAllTextUnderObject"
    by_path = "RemapChildTextsByPath"
    routes = [
        (("Canvas_SettingsMenu",), route_table(settings, remap, "__instance.gameObject"), False),
        (("Canvas_SettingsMenu",), route_table(settings, by_path, "__instance.transform"), True),
        (("Canvas_MainMenu", "_dolly_selectBar"), route_table(main, remap, "obj_dolly_selectBar.gameObject"), False),
        (("_dolly_multiplayerMenu", "_menuBackdrop"), route_table(main, remap, "obj_menuBackdrop.gameObject"), False),
        (("Canvas_characterSelect",), route_table(main, remap, "obj_Canvas_characterSelect.gameObject"), False),
        (("Canvas_characterCreation",), route_table(main, remap, "obj_Canvas_characterCreation.gameObject"), False),
    ]
    for part in ("color", "head", "body", "trait"):
        scope = ("Canvas_characterCreation", "_dolly_customizer", f"_customizer_{part}")
        routes.append((scope, route_table(main, remap, f"customizer_{part}.gameObject"), False))
        if part == "color":
            routes.append((scope, route_table(main, by_path, "customizer_color"), True))

    stock = {(row["file"], row["pathId"]): row for row in rows(GAME_OBJECTS)}
    bindings = []
    for entry in recorded["bindings"]:
        file, number, path = entry["file"], entry["pathId"], entry["path"]
        obj = stock[(file, number)]
        if obj["class"] not in ("UnityEngine.UI.Text", "UnityEngine.UI.Dropdown"):
            continue
        for scope, table, exact in routes:
            if not any(tuple(path[i:i+len(scope)]) == scope for i in range(len(path))):
                continue
            if exact:
                key = next((value for part, value in table.items()
                            if path[-len(part.split("/")):] == part.split("/")), None)
            else:
                key = table.get(path[-1])
                if key is None and len(path) > 1:
                    key = table.get(path[-2])
            if key is None:
                continue
            actual = json.loads(key) if key.startswith('"') else symbols.get(key)
            if actual is None:
                continue
            fields = obj["fields"]
            if obj["class"] == "UnityEngine.UI.Text" and fields["m_Text"]:
                bindings.append({"id": ["asset", file, number, ["m_Text"]],
                                 "key": actual, "stock": fields["m_Text"], "path": path})
            if obj["class"] == "UnityEngine.UI.Dropdown" and actual in options:
                labels = [value["m_Text"] for value in fields["m_Options"]["m_Options"]]
                # The pinned settings hook only attaches a complete option list.
                if labels == options[actual]:
                    bindings.extend({"id": ["asset", file, number, ["m_Options", "m_Options", n, "m_Text"]],
                                     "key": f"{actual}_OPTION_{n + 1}", "stock": label, "path": path}
                                    for n, label in enumerate(labels) if label)
    bindings.extend(managed_routes(code))
    return {"build": BUILD, "loaderRevision": REVISION, "loaderFiles": sources,
            "displayPathsSha256": digest(PATHS), "bindings": bindings}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("loader", type=Path, help="Source tree at the pinned Localyssation release")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    data = extract(args.loader)
    with args.output.open("xb") as output:
        output.write(encoded(data))
    print(len(data["bindings"]), "exact loader UI bindings")

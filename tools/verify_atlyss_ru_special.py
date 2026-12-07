"""Check stock bindings and placeholders for the authored Russian special-case decisions."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
from string import Formatter
from unicodedata import is_normalized


def identity(values):
    return tuple(tuple(value) if isinstance(value, list) else value for value in values)


def check_composed(document, source):
    ids = set()
    variants = 0
    for case in document["cases"]:
        case_id = case["id"]
        if case_id in ids:
            raise ValueError(f"Duplicate special case: {case_id}")
        ids.add(case_id)
        for row in case["variants"]:
            target = row["targetTemplate"]
            if not is_normalized("NFC", target):
                raise ValueError(f"Target is not NFC: {case_id}")
            if [source[identity(key)] for key in row["sourceIds"]] != row["sourceValues"]:
                raise ValueError(f"Source value changed in {case_id}")
            parameters = [field for _, field, _, _ in Formatter().parse(target) if field is not None]
            if parameters != row["parameters"]:
                raise ValueError(f"Wrong dynamic fields in {case_id}: {parameters}")
            if case_id == "party-quest-share":
                stock_tags = re.findall(r"<[^>]+>", "".join(row["sourceValues"]))
                if re.findall(r"<[^>]+>", target) != stock_tags:
                    raise ValueError(f"Wrong party quest color markers in {case_id}")
            variants += 1
    return len(ids), variants


def check_textures(document, source):
    by_id = {identity(row["id"]): row for row in document["entries"]}
    known = {key: row for key, row in source.items() if key[0] == "texture-wording"}
    if len(by_id) != len(document["entries"]) or known.keys() != by_id.keys():
        raise ValueError("Texture wording decisions do not match the readable texture inventory")
    for key, row in by_id.items():
        stock = known[key]
        if row["sourceText"] != stock["sourceText"] or row["originalPngSha256"] != stock["originalPngSha256"]:
            raise ValueError(f"Texture source differs at {key}")
        if not row["targetText"] or not is_normalized("NFC", row["targetText"]):
            raise ValueError(f"Invalid texture wording at {key}")
        if row["targetText"] == stock["sourceText"] and row["targetText"] not in {"PvE", "PvP", "RP"}:
            raise ValueError(f"Unexpected retained English at {key}")
    return len(known)


def check_dialogue(document, source):
    cases = set()
    seen = set()
    for case in document["cases"]:
        if case["id"] in cases:
            raise ValueError(f"Duplicate dialogue case: {case['id']}")
        cases.add(case["id"])
        object_id = case["objectPathId"]
        expected = {key for key in source if key[:3] == ("asset", "resources.assets", object_id)}
        entries = {identity(row["id"]): row for row in case["entries"]}
        if len(entries) != len(case["entries"]) or entries.keys() != expected or seen.intersection(entries):
            raise ValueError(f"Wrong dialogue coverage for {case['id']}")
        seen.update(entries)
        for key, row in entries.items():
            original = source[key]["sourceText"]
            target = row["targetText"]
            if row["sourceText"] != original:
                raise ValueError(f"Wrong dialogue source text at {key}")
            if not is_normalized("NFC", target) or not target.strip():
                raise ValueError(f"Invalid dialogue wording at {key}")
            if re.findall(r"<[^>]+>", original) != re.findall(r"<[^>]+>", target):
                raise ValueError(f"Changed dialogue markup at {key}")
            if original[len(original.rstrip()):] != target[len(target.rstrip()):]:
                raise ValueError(f"Changed dialogue trailing whitespace at {key}")
    return len(cases), len(seen)


def check_dialogue_coverage(authored, local, draft, stock_rows):
    expected = {"ScriptableDialogData": {}, "DialogTrigger": {}}
    for row in stock_rows:
        if row["class"] in expected and row["role"] == "display-text":
            key = ("asset", row["file"], row["pathId"], tuple(row["field"]))
            expected[row["class"]][key] = row["value"]
    scripted = [row for case in authored["cases"] for row in case["entries"]]
    trigger = [row for case in local["cases"] for row in case["entries"]]
    draft_ids = set(expected["ScriptableDialogData"])
    for row in draft["fields"]:
        key = ("asset", row["file"], row["pathId"], tuple(row["field"]))
        if key in draft_ids:
            scripted.append({"id": key, "sourceText": row["source"], "targetText": row["target"]})

    results = {}
    for name, entries, originals in (
        ("ScriptableDialogData", scripted, expected["ScriptableDialogData"]),
        ("DialogTrigger", trigger, expected["DialogTrigger"]),
    ):
        by_id = {identity(row["id"]): row for row in entries}
        if len(by_id) != len(entries) or by_id.keys() != originals.keys():
            raise ValueError(f"Incomplete or duplicate dialogue coverage in {name}")
        for key, row in by_id.items():
            source, target = originals[key], row["targetText"]
            if row["sourceText"] != source or not target.strip() or not is_normalized("NFC", target):
                raise ValueError(f"Invalid source or translation at {key}")
            if source.count("\n") != target.count("\n") or (
                re.findall(r"<[^>]+>", target) != re.findall(r"<[^>]+>", source)
            ):
                raise ValueError(f"Changed dialogue markup or layout at {key}")
            if name == "DialogTrigger" and key[1:3] == ("level6", 1829):
                directions = r"\^+|(?:->)+|(?:<-)+"
                if re.findall(directions, source) != re.findall(directions, target):
                    raise ValueError("Directional markers changed on the sign")
            if target == source and any(ch.isalpha() for ch in source) and not row.get("retentionReason"):
                raise ValueError(f"Unexplained untranslated dialogue at {key}")
        results[name] = len(by_id)
    return results


def check_quest_labels(authored, draft, units):
    direct = {key: row["sourceText"] for key, row in units.items()
              if key[0:2] == ("display-overlay", "quest-title")
              or (key[0] == "asset" and key[-1] == ("_questCompleteReturnMessage",))}
    entries = list(authored["entries"])
    for row in draft["fields"]:
        fields = tuple(row["field"])
        if fields == ("_questName",):
            key = ("display-overlay", "quest-title", row["file"], row["pathId"], fields)
        elif fields == ("_questCompleteReturnMessage",):
            key = ("asset", row["file"], row["pathId"], fields)
        else:
            continue
        entries.append({"id": key, "sourceText": row["source"], "targetText": row["target"]})
    respective = {identity(row["id"]): row for row in entries}
    if len(respective) != len(entries) or respective.keys() != direct.keys():
        raise ValueError("Quest name or turn-in prompt coverage differs from stock")
    for key, row in respective.items():
        target = row["targetText"]
        if row["sourceText"] != direct[key] or not is_normalized("NFC", target) or not target.strip():
            raise ValueError(f"Invalid quest label at {key}")
        tags = r"<[^>]+>"
        if re.findall(tags, row["sourceText"]) != re.findall(tags, target):
            raise ValueError(f"Quest label markup changed at {key}")
    return sum(key[0] == "display-overlay" for key in respective), len(respective)


def check_trigger_wording(authored, units):
    display_fields = {"_singleMessage", "_triggerMessageArray", "_incompleteMessage", "_tutorialPrompt"}
    expected = {key: row["sourceText"] for key, row in units.items()
                if key[0] == "asset" and display_fields.intersection(key[-1])}
    entries = {identity(row["id"]): row for row in authored["entries"]}
    if len(entries) != len(authored["entries"]) or entries.keys() != expected.keys():
        raise ValueError("Trigger and tutorial wording coverage differs from stock")
    for key, row in entries.items():
        source, target = expected[key], row["targetText"]
        if row["sourceText"] != source or not target.strip() or not is_normalized("NFC", target):
            raise ValueError(f"Invalid trigger or tutorial wording at {key}")
        if source.count("\n") != target.count("\n"):
            raise ValueError(f"Changed tutorial line breaks at {key}")
        if re.findall(r"\d+", source) != re.findall(r"\d+", target):
            raise ValueError(f"Changed trigger checkpoint number at {key}")
        if re.findall(r"\[(?:[ABEG]|[A-Z] Trigger)\]", source):
            for control in re.findall(r"\[[ABEG]\]", source):
                if control not in target:
                    raise ValueError(f"Changed physical tutorial control at {key}")
    return len(entries)


def check_quest_descriptions(authored, draft, units):
    originals = {key: row["sourceText"] for key, row in units.items()
                 if key[0] == "asset" and key[-1] == ("_questDescription",)}
    combined = list(authored["entries"])
    for row in draft["fields"]:
        if row["field"] == ["_questDescription"]:
            combined.append({
                "id": ["asset", row["file"], row["pathId"], row["field"]],
                "sourceText": row["source"], "targetText": row["target"],
            })
    by_id = {identity(row["id"]): row for row in combined}
    if len(by_id) != len(combined) or by_id.keys() != originals.keys():
        raise ValueError("Quest description IDs do not match the complete stock set")
    for key, row in by_id.items():
        target, source = row["targetText"], originals[key]
        if source != row["sourceText"] or not target.strip() or not is_normalized("NFC", target):
            raise ValueError(f"Invalid quest description at {key}")
        if source.count("\n") != target.count("\n") or any(
            re.findall(pattern, source) != re.findall(pattern, target)
            for pattern in (r"<[^>]+>", r"\d+")
        ):
            raise ValueError(f"Changed quest layout, markup or numeral at {key}")
    return len(by_id)


def check_objective_aliases(authored, objectives, units, protected):
    expected = {}
    for quest in objectives["entries"]:
        base = ("asset", quest["file"], quest["pathId"])
        if protected[base + (("_questName",),)] != quest["questKey"]:
            raise ValueError(f"Quest lookup key changed at {base}")
        for field in ("itemRequirements", "creepRequirements"):
            for row in quest[field]:
                key = identity(row["displayId"])
                if units[key]["sourceText"] != row["stockName"]:
                    raise ValueError(f"Item or creep source alias changed at {key}")
                expected[key] = row["stockName"]
        for row in quest["triggerRequirements"]:
            path = ("_questObjective", "_questTriggerRequirements", row["index"], "_questTriggerTag")
            if protected[base + (path,)] != row["protectedKey"]:
                raise ValueError(f"Quest trigger key changed at {base}")
            if any(identity(part) not in units for part in row["displayParts"]):
                raise ValueError(f"Missing quest trigger display clause at {base}")
    actual = {identity(row["id"]): row for row in authored["entries"]}
    if len(actual) != len(authored["entries"]) or actual.keys() != expected.keys():
        raise ValueError("Quest objective aliases do not cover all referenced stock names")
    for key, row in actual.items():
        target, source = row["targetText"], expected[key]
        if row["sourceText"] != source or not target.strip() or not is_normalized("NFC", target):
            raise ValueError(f"Invalid quest objective alias at {key}")
        if re.findall(r"\d+", source) != re.findall(r"\d+", target):
            raise ValueError(f"Changed numeric name detail at {key}")
    return len(actual)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("locale_dir", type=Path)
    parser.add_argument("glossary_translations", type=Path)
    parser.add_argument("--stock-serialized", type=Path)
    parser.add_argument("--existing-draft", type=Path)
    args = parser.parse_args()
    inventory = json.loads(args.inventory.read_bytes())
    ru = json.loads(args.glossary_translations.read_bytes())["ru"]
    glossary_bytes = json.dumps(ru, ensure_ascii=False, separators=(",", ":")).encode()
    glossary_sha = sha256(glossary_bytes).hexdigest()
    joined = {identity(row["id"]): row["sourceText"] for row in inventory["units"]}
    joined.update({identity(row["id"]): row["value"] for row in inventory["protectedValues"]})
    composed = json.loads((args.locale_dir / "special-composed.json").read_bytes())
    textures = json.loads((args.locale_dir / "special-textures.json").read_bytes())
    dialogue = json.loads((args.locale_dir / "special-dialogue.json").read_bytes())
    for data in (composed, textures, dialogue):
        if data["sourceBuild"] != inventory["sourceBuild"] or data["locale"] != "ru":
            raise ValueError("Mismatched source build or locale")
        if data["localeGlossarySha256"] != glossary_sha:
            raise ValueError("Russian glossary content changed")
    cases, variants = check_composed(composed, joined)
    units = {identity(row["id"]): row for row in inventory["units"]}
    images = check_textures(textures, units)
    actors, lines = check_dialogue(dialogue, units)
    reviewed_templates = {
        identity(id)
        for case in composed["cases"]
        for variant in case["variants"]
        for id in variant["sourceIds"]
    }
    network_ids = {key for key, row in units.items() if row.get("delivery") == "recipient-display-overlay"}
    if not network_ids <= reviewed_templates:
        raise ValueError("Network notice templates are incomplete")
    print(f"Verified {cases} composed cases, {variants} templates, {images} texture wordings, "
          f"and {lines} dialogue occurrences across {actors} cases.")
    print(f"Authored templates cover all {len(network_ids)} managed network notice occurrences.")
    if bool(args.stock_serialized) != bool(args.existing_draft):
        parser.error("--stock-serialized and --existing-draft are used together")
    if args.stock_serialized:
        raw = args.stock_serialized.read_bytes()
        if sha256(raw).hexdigest() != inventory["sourceFingerprints"]["serialized"]:
            raise ValueError("Dialogue coverage requires the pinned serialized inventory")
        local = json.loads((args.locale_dir / "special-local-dialogue.json").read_bytes())
        draft = json.loads(args.existing_draft.read_bytes())
        if local["sourceBuild"] != inventory["sourceBuild"] or local["locale"] != "ru":
            raise ValueError("Mismatched scene-local dialogue build or locale")
        results = check_dialogue_coverage(dialogue, local, draft, map(json.loads, raw.splitlines()))
        print(f"Verified all source dialogue occurrences: {results}.")
        quest_labels = json.loads((args.locale_dir / "special-quest-labels.json").read_bytes())
        if quest_labels["sourceBuild"] != inventory["sourceBuild"] or quest_labels["locale"] != "ru":
            raise ValueError("Mismatched quest label build or locale")
        titles, prompts = check_quest_labels(quest_labels, draft, units)
        print(f"Verified {titles} quest titles and {prompts - titles} return prompts.")
        trigger = json.loads((args.locale_dir / "special-trigger-wording.json").read_bytes())
        if trigger["sourceBuild"] != inventory["sourceBuild"] or trigger["locale"] != "ru":
            raise ValueError("Mismatched trigger wording build or locale")
        triggers = check_trigger_wording(trigger, units)
        print(f"Verified {triggers} trigger and tutorial occurrences.")
        descriptions = json.loads((args.locale_dir / "special-quest-descriptions.json").read_bytes())
        aliases = json.loads((args.locale_dir / "special-objective-aliases.json").read_bytes())
        for doc in (descriptions, aliases):
            if doc["sourceBuild"] != inventory["sourceBuild"] or doc["locale"] != "ru":
                raise ValueError("Mismatched quest description or objective name build or locale")
        quest_objectives = json.loads((args.stock_serialized.parent.parent / "quest-objectives.json").read_bytes())
        protected = {identity(row["id"]): row["value"] for row in inventory["protectedValues"]}
        num_descriptions = check_quest_descriptions(descriptions, draft, units)
        num_aliases = check_objective_aliases(aliases, quest_objectives, units, protected)
        print(f"Verified {num_descriptions} quest descriptions and {num_aliases} referenced objective labels.")


if __name__ == "__main__":
    main()

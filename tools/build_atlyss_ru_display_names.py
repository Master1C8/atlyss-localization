"""Resolve Russian labels while keeping every ATLYSS display source identity exact."""

import argparse
from collections import defaultdict
from hashlib import sha256
import json
import re
from pathlib import Path
from unicodedata import is_normalized

from verify_atlyss_ru_special import identity


def authored_names(path, source_names):
    by_path = defaultdict(list)
    for key, row in source_names.items():
        by_path[key[3]].append((key, row["sourceText"]))
    result = {}
    for line_number, line in enumerate(path.read_text().splitlines(), 1):
        entry = line.split("|")
        if len(entry) not in (2, 3):
            raise ValueError(f"Invalid display name at {path}:{line_number}")
        path_id = int(entry[0])
        matches = by_path[path_id]
        if len(entry) == 3:
            matches = [(key, name) for key, name in matches if name == entry[1]]
        if len(matches) != 1:
            raise ValueError(f"Missing or ambiguous display name at {path}:{line_number}")
        key, source_text = matches[0]
        if key in result:
            raise ValueError(f"Duplicate display name for {key}")
        result[key] = {"id": key, "sourceText": source_text, "targetText": entry[-1], "origin": "authored"}
    return result


def compile_names(inventory, locale, source_objects, english_glossary, translations, external_files):
    units = {
        identity(row["id"]): row for row in inventory["units"]
        if row["id"][0] == "display-overlay" and row["id"][1] not in {"quest-title", "portal-caption"}
    }
    protected = {identity(row["id"]): row["value"] for row in inventory["protectedValues"]}
    names = authored_names(locale / "display-names.psv", units)
    objective_aliases = json.loads((locale / "special-objective-aliases.json").read_bytes())["entries"]
    for row in objective_aliases:
        key = identity(row["id"])
        if key in names or units[key]["sourceText"] != row["sourceText"]:
            raise ValueError(f"Invalid prior objective display alias at {key}")
        names[key] = {**row, "origin": "quest-objective"}

    glossary = defaultdict(list)
    glossary_bytes = json.dumps(translations, ensure_ascii=False, separators=(",", ":")).encode()
    glossary_hash = sha256(glossary_bytes).hexdigest()
    if glossary_hash != "b119315c2f30e80533c08938764489f286b7b5f815d90802f33dc5913d82f3d0":
        raise ValueError("Russian glossary differs from the approved glossary")
    for row in english_glossary:
        glossary[row["term"]].append(row["id"])

    scroll_objects = {
        (row["file"], row["pathId"]): row["fields"]["_scriptableSkill"]
        for row in source_objects if row["class"] == "ScriptableSkillScroll"
    }
    for key, row in units.items():
        if key in names or (key[2], key[3]) in scroll_objects:
            continue
        matches = glossary[row["sourceText"]]
        if len(matches) != 1:
            raise ValueError(f"Missing authored name or unambiguous glossary entry for {key}")
        glossary_id = matches[0]
        names[key] = {
            "id": key, "sourceText": row["sourceText"],
            "targetText": translations[glossary_id]["term"], "origin": "approved-glossary",
            "glossaryId": glossary_id,
        }

    for key, row in units.items():
        link = scroll_objects.get((key[2], key[3]))
        if link is None:
            continue
        if row["class"] != "ScriptableSkillScroll":
            raise ValueError(f"Unexpected skill pointer on scroll at {key}")
        owner_file = key[2]
        file_index = link["m_FileID"]
        skill_file = owner_file if file_index == 0 else external_files[owner_file][str(file_index)]
        skill_key = ("display-overlay", "skill-name", skill_file, link["m_PathID"], ("_skillName",))
        skill = names[skill_key]
        if f"Skill Scroll ({skill['sourceText']})" != row["sourceText"] or key in names:
            raise ValueError(f"Stock scroll caption disagrees with its bound skill at {key}")
        names[key] = {
            "id": key, "sourceText": row["sourceText"],
            "targetText": f"Свиток «{skill['targetText']}»",
            "requires": skill_key, "origin": "linked-skill",
        }

    if units.keys() != names.keys():
        raise ValueError("Display name coverage differs from source")
    for key, row in names.items():
        _, _, file, path_id, field = key
        if protected["asset", file, path_id, field] != row["sourceText"]:
            raise ValueError(f"Display name changed a protected stock value at {key}")
        target = row["targetText"]
        if not target.strip() or not is_normalized("NFC", target):
            raise ValueError(f"Invalid Russian name at {key}")
    return {"sourceBuild": inventory["sourceBuild"], "locale": "ru",
            "localeGlossarySha256": glossary_hash, "entries": [names[key] for key in units]}


def compile_skill_descriptions(inventory, locale, aliases):
    authored = {}
    for line_number, line in enumerate((locale / "skill-descriptions.psv").read_text().splitlines(), 1):
        loc, target = line.split("|", 1)
        path_id = int(loc)
        if path_id in authored:
            raise ValueError(f"Duplicate skill description at line {line_number}")
        authored[path_id] = target.replace("↵", "\n")
    source = {identity(row["id"]): row["sourceText"] for row in inventory["units"] if row["id"][0] == "asset"}
    by_id = {identity(row["id"]): row for row in aliases}
    skills = {}
    scrolls = []
    for key, name in by_id.items():
        if key[1] == "skill-name":
            _, _, file, path_id, _ = key
            text_id = ("asset", file, path_id, ("_skillDescription",))
            original = source[text_id]
            target = authored.pop(path_id) + original[len(original.rstrip()):]
            syntax = (r"<[^>]+>", r"\$[A-Z0-9_]+", r"\d+%?")
            if not target.strip() or not is_normalized("NFC", target) or (
                source[text_id].count("\n") != target.count("\n")
            ) or any(re.findall(token, original) != re.findall(token, target) for token in syntax):
                raise ValueError(f"Changed skill description tokens or layout at {text_id}")
            skills[text_id] = {"id": text_id, "sourceText": original, "targetText": target, "requires": key}
        elif name["origin"] == "linked-skill":
            file, path_id = key[2:4]
            text_id = ("asset", file, path_id, ("_itemDescription",))
            bound = by_id[identity(name["requires"])]
            original = source[text_id]
            if original != f"Teaches the user {bound['sourceText']}, applying it to the general skillbook.":
                raise ValueError(f"Stock scroll description differs from its linked skill at {text_id}")
            scrolls.append({
                "id": text_id, "sourceText": original,
                "targetText": f"Открывает умение «{bound['targetText']}» в общей книге умений.",
                "requires": bound["id"],
            })
    if authored or skills.keys() != {key for key in source if key[-1] == ("_skillDescription",)}:
        raise ValueError("Skill descriptions do not cover the exact stock inventory")
    return list(skills.values()), scrolls


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("source_objects", type=Path)
    parser.add_argument("glossary_dir", type=Path)
    parser.add_argument("locale_dir", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    source = json.loads(args.inventory.read_bytes())
    object_bytes = args.source_objects.read_bytes()
    objects = map(json.loads, object_bytes.splitlines())
    glossary = json.loads((args.glossary_dir / "glossary.json").read_bytes())
    translations = json.loads((args.glossary_dir / "glossary-translations.json").read_bytes())["ru"]
    export = args.source_objects.parent
    pin = json.loads((export / "inventory.json").read_bytes())
    linkage = json.loads((export.parent / "resources-external-references.json").read_bytes())
    quest_bindings = json.loads((export.parent / "quest-objectives.json").read_bytes())
    if sha256(object_bytes).hexdigest() != quest_bindings["sourceObjectsSha256"]:
        raise ValueError("Skill-scroll linkage requires the exact stock object export")
    owner_file = linkage["sourceFile"]
    if linkage["sourceSha256"] != pin["inputs"][owner_file]:
        raise ValueError("Skill-scroll linkage refers to different stock assets")
    external_files = {owner_file: linkage["externalReferences"]}
    result = compile_names(source, args.locale_dir, objects, glossary, translations, external_files)
    skill_text, scroll_text = compile_skill_descriptions(source, args.locale_dir, result["entries"])
    result["skillDescriptions"] = skill_text
    result["scrollDescriptions"] = scroll_text
    result["sourceFingerprints"] = {"inventory": sha256(args.inventory.read_bytes()).hexdigest(),
                                    "stockSourceObjects": sha256(object_bytes).hexdigest(),
                                    "resourcesExternalReferences": linkage["sourceSha256"]}
    with args.output.open("x") as f:
        json.dump(result, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(f"Verified {len(result['entries'])} protected-source display names, "
          f"{len(skill_text)} skill descriptions, and {len(scroll_text)} scroll descriptions.")


if __name__ == "__main__":
    main()

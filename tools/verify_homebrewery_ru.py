"""Verify Homebrewery 4.7.13 source and complete locale catalogs."""

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[1]
DOCUMENT = ROOT / "localization/ru/homebrewery-4.7.13.json"
PACKAGE_FIELDS = ("_itemName", "_itemDescription")
STRING = r'"(?:[^"\\\r\n]|\\.)*"'
FORMAT = re.compile(r"\{\d+(?:[, :][^{}]*)?\}")
RICH_TEXT = re.compile(r"</?[A-Za-z][^<>]*>")
LINE_BREAK = re.compile(r"\r\n|\r|\n")
INLINE_COMMAND = re.compile(r"`/hb(?: [^`]+)?`")
TAIL_STATES = re.compile(r"'(?:cape|up|down)'")
# These sites emit a boolean state label. Other occurrences of on/off in
# the same assembly may be command syntax or comparison operands.
STATE_LABEL_SITES = {
    100664178: {1, 2},          # CameraDXFps
    100664179: {1, 2},          # CameraDXCull
    100664180: {1, 2},          # CameraDXClip
    100664187: {1, 2, 11, 12},  # CameraDXKeys
    100664189: {1, 2},          # CameraFarClipPlane
    100664212: {3, 4, 9, 10},    # Freecam
    100664216: {1, 2},          # Fog
    100664218: {1, 2},          # JiggleSettings
}


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def read_fields(contents):
    text = contents.decode("utf-8-sig")
    return [
        json.loads(re.search(rf'^\s*"{field}"\s*:\s*({STRING})', text, re.MULTILINE)[1])
        for field in PACKAGE_FIELDS
    ]


def validate_pair(source, target, label):
    require(isinstance(target, str) and target.strip(), f"Empty translation: {label}")
    require(Counter(FORMAT.findall(source)) == Counter(FORMAT.findall(target)),
            f"Format arguments differ: {label}")
    require(RICH_TEXT.findall(source) == RICH_TEXT.findall(target), f"Markup differs: {label}")
    require(len(LINE_BREAK.findall(source)) == len(LINE_BREAK.findall(target)),
            f"Line breaks differ: {label}")


def validate_help(source, target):
    label = source.splitlines()[0]
    source_lines = source.splitlines(keepends=True)
    target_lines = target.splitlines(keepends=True)
    if source.startswith("/hb"):
        require(source_lines[0] == target_lines[0], f"Command syntax changed: {label}")
    if label == "/hb wiki [keyword, string]":
        # The second line starts with localized prose followed by the first
        # accepted aliases. The remaining alias groups occupy complete lines.
        aliases = source_lines[1].split(": ", 1)[1]
        require(target_lines[1].endswith(aliases)
                and source_lines[2:-1] == target_lines[2:-1], f"Wiki keywords changed: {label}")
    require(INLINE_COMMAND.findall(source) == INLINE_COMMAND.findall(target),
            f"Inline command changed: {label}")
    require(TAIL_STATES.findall(source) == TAIL_STATES.findall(target),
            f"Tail state names changed: {label}")


def package_items(archive):
    records = {}
    prefix = "HomebreweryFiles/"
    for path in archive.namelist():
        if prefix not in path or not path.endswith("/param.txthb"):
            continue
        relative = PurePosixPath(path.split(prefix, 1)[1])
        if any(part.startswith("Template") for part in relative.parts):
            continue
        require(len(relative.parts) == 3, f"Unexpected item path: {relative}")
        key = str(relative.parent)
        require(key not in records, f"Duplicate item source: {key}")
        records[key] = archive.read(path)
    return records


def validate_managed(document, managed):
    require(document["mvid"] == managed["mvid"], "Managed input is from a different build")
    methods = {entry["token"]: entry for entry in managed["methods"]}
    for binding in document["methods"]:
        source = methods[binding["token"]]
        require(binding["type"] == source["type"] and binding["name"] == source["name"],
                f"Method identity differs: {binding['token']}")
        require(binding["stock"] == [site["value"] for site in source["sites"]],
                f"Original literal inventory differs: {binding['token']}")
        for translated in binding["bindings"]:
            site = source["sites"][translated["index"]]
            if site["value"] in ("on", "off"):
                require(translated["index"] in STATE_LABEL_SITES.get(binding["token"], ())
                        and not any("System.String::Equals" in instruction for instruction in site["following"][:2]),
                        f"Command parsing operand was selected: {source['name']}/{site['at']}")
    return len(document["methods"])


def source_inventory(document):
    """Keep source identities and exact technical values independent of the target wording."""
    return {
        **{key: document[key] for key in ("version", "sha256", "mvid", "pack")},
        "items": [{key: row[key] for key in ("id", "sha256", "name", "description")}
                  for row in document["items"]],
        "strings": {category: [{key: row[key] for key in ("source", "locations")} for row in rows]
                    for category, rows in document["strings"].items()},
        "methods": [{**{key: row[key] for key in ("token", "type", "name", "stock")},
                     "bindings": [binding["index"] for binding in row["bindings"]]}
                    for row in document["methods"]],
    }


def validate_locale(stock, target, locale):
    require(target["locale"] == locale + "-vnrevival", f"Unexpected catalog locale: {locale}")
    require(source_inventory(target) == source_inventory(stock), f"Source inventory differs: {locale}")
    for row in target["items"]:
        validate_pair(row["name"], row["targetName"], row["id"] + "/name")
        validate_pair(row["description"], row["targetDescription"], row["id"] + "/description")
    for category, rows in target["strings"].items():
        for row in rows:
            source, translated = row["source"], row["target"]
            validate_pair(source, translated, source[:80])
            if category == "help":
                validate_help(source, translated)
    for method in target["methods"]:
        for binding in method["bindings"]:
            source = method["stock"][binding["index"]]
            validate_pair(source, binding["target"], f"{method['token']}/{binding['index']}")


def validate(document, package, managed_path=None):
    require(document["version"] == "4.7.13" and document["locale"] == "ru-vnrevival"
            and document["pack"] == "Catman-Homebrewery", "Unexpected profile binding")
    with ZipFile(package) as archive:
        dlls = [path for path in archive.namelist() if PurePosixPath(path).name == "Homebrewery.dll"]
        require(len(dlls) == 1 and hashlib.sha256(archive.read(dlls[0])).hexdigest() == document["sha256"],
                "Homebrewery.dll differs from the original")
        original_items = package_items(archive)

    items = document["items"]
    names = [row["name"] for row in items]
    require(len(items) == len(original_items) == len(set(names)) == 117, "Wrong item count or duplicate names")
    require({row["id"] for row in items} == original_items.keys(), "Built-in item IDs differ")
    for row in items:
        key = row["id"]
        original = original_items[key]
        require(row["sha256"] == hashlib.sha256(original).hexdigest(), f"Original item file differs: {key}")
        require(read_fields(original) == [row["name"], row["description"]], f"Original item fields differ: {key}")
        validate_pair(row["name"], row["nameRu"], key + "/name")
        validate_pair(row["description"], row["descriptionRu"], key + "/description")

    for category, entries in document["strings"].items():
        require(len({row["source"] for row in entries}) == len(entries), f"Duplicate source in {category}")
        for row in entries:
            source, target = row["source"], row["ru"]
            validate_pair(source, target, source[:80])
            if category == "help":
                validate_help(source, target)

    require(len({binding["token"] for binding in document["methods"]}) == len(document["methods"]),
            "Duplicate managed method")
    for binding in document["methods"]:
        stock = binding["stock"]
        indices = [entry["index"] for entry in binding["bindings"]]
        require(indices == sorted(set(indices)) and all(0 <= index < len(stock) for index in indices),
                f"Invalid literal indices: {binding['token']}")
        for entry in binding["bindings"]:
            require(entry["target"] != stock[entry["index"]], f"No-op managed translation: {binding['token']}")
    if managed_path:
        validate_managed(document, json.loads(managed_path.read_text()))

    return {"version": document["version"], "locale": document["locale"], "items": len(items),
            "item_fields": len(items) * 2, "strings": {k: len(v) for k, v in document["strings"].items()},
            "managed_methods": len(document["methods"]),
            "managed_sites": sum(len(m["bindings"]) for m in document["methods"]),
            "managed_original_checked": managed_path is not None}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original_package", type=Path)
    parser.add_argument("--managed-inventory", type=Path)
    parser.add_argument("--source-inventory", type=Path)
    parser.add_argument("--translation", type=Path)
    args = parser.parse_args()
    document = json.loads(DOCUMENT.read_text())
    result = validate(document, args.original_package, args.managed_inventory)
    if args.translation:
        locale = args.translation.stem.removeprefix("homebrewery-")
        validate_locale(document, json.loads(args.translation.read_text()), locale)
        result["validated_translation"] = locale
    if args.source_inventory:
        with args.source_inventory.open("x", encoding="utf-8") as output:
            json.dump(source_inventory(document), output, ensure_ascii=False, indent=2)
            output.write("\n")
    print(json.dumps(result, ensure_ascii=False))


if __name__ == "__main__":
    main()

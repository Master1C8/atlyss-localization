"""Measure which exact stock occurrences already have authored Russian wording."""

import argparse
from collections import Counter
from hashlib import sha256
import json
import re
from pathlib import Path

from verify_atlyss_ru_special import identity


def managed_tokens(value):
    patterns = (r"</?[A-Za-z][^<>]*>", r"\{\d+[^}]*\}", r"\d+(?:\.\d+)?%?",
                r"'[<>]'", r"(?<![<\w])/[a-z][a-z0-9]*\b")
    return [re.findall(pattern, value) for pattern in patterns]


def emit_existing_draft(document):
    for row in document["fields"]:
        binding = [row["file"], row["pathId"], row["field"]]
        header = ["display-overlay", "quest-title"] if row["mechanism"] == "display-overlay" else ["asset"]
        yield {"id": header + binding, "sourceText": row["source"], "targetText": row["target"]}
    for row in document["managedDialogue"]:
        yield {
            "id": ["managed", row["file"], row["methodToken"], row["ilOffset"]],
            "sourceText": row["source"], "targetText": row["target"],
        }


def read(path):
    return json.loads(path.read_bytes())


def validate_display_arguments(document):
    bindings = document["displayArguments"]
    used = set()
    for row in document["entries"]:
        if "targetArguments" in row:
            arguments = row["targetArguments"]
            slots = {int(index) for index in re.findall(r"\{(\d+)[^}]*\}", row["targetText"])}
            if slots != set(range(len(arguments))):
                raise ValueError(f"Unmatched display argument positions at {row['id']}")
            used.update(argument for argument in arguments if argument is not None)
        if "followingDisplayArgument" in row:
            used.add(row["followingDisplayArgument"])
    if used != bindings.keys() or any(not binding["binding"].strip() for binding in bindings.values()):
        raise ValueError("Managed display arguments do not match their binding declarations")


def collect(source, locale, previous, names, items, interface, source_sha256):
    units = {identity(row["id"]): row for row in source["units"]}
    protected = {identity(row["id"]): row["value"] for row in source["protectedValues"]}
    by_file = [
        ("initial-draft", emit_existing_draft(previous)),
        ("display-names", names["entries"]),
        ("skill-descriptions", names["skillDescriptions"]),
        ("scroll-descriptions", names["scrollDescriptions"]),
        ("items-and-effects", items["entries"]),
        ("interface", interface["entries"]),
    ]
    for file in ("special-quest-labels", "special-quest-descriptions", "special-trigger-wording",
                 "special-textures", "remaining-asset-text", "managed-ui-text"):
        document = read(locale / f"{file}.json")
        if document.get("sourceInventorySha256", source_sha256) != source_sha256:
            raise ValueError(f"Wrong stock inventory for {file}")
        if file == "managed-ui-text":
            validate_display_arguments(document)
        by_file.append((file, document["entries"]))
    for file in ("special-dialogue", "special-local-dialogue"):
        cases = read(locale / f"{file}.json")["cases"]
        by_file.append((file, (row for case in cases for row in case["entries"])))
    direct = {}
    for origin, rows in by_file:
        for row in rows:
            key = identity(row["id"])
            if key in direct or row["sourceText"] != units[key]["sourceText"] or not row["targetText"].strip():
                raise ValueError(f"Duplicate or incompatible direct wording at {key}")
            if origin == "managed-ui-text":
                stock, target = row["sourceText"], row["targetText"]
                if stock.count("\n") != target.count("\n") or managed_tokens(stock) != managed_tokens(target):
                    raise ValueError(f"Managed visible syntax changed at {key}")
                if (stock == target) != bool(row.get("retentionReason")):
                    raise ValueError(f"Managed retention is unexplained at {key}")
            direct[key] = {**row, "origin": origin}

    map_labels = {row["sourceText"]: row["targetText"] for key, row in direct.items()
                  if key[:2] == ("display-overlay", "map-name")}
    for key, row in direct.items():
        if key[:2] == ("display-overlay", "portal-caption"):
            if protected[("asset", *key[2:])] != row["sourceText"]:
                raise ValueError(f"Portal caption changed the original party-join key at {key}")
            expected = map_labels.get(row["sourceText"])
            if expected is not None and expected != row["targetText"]:
                raise ValueError(f"Portal caption and map label disagree at {key}")

    covered_by_templates = {}
    composed = read(locale / "special-composed.json")
    for case in composed["cases"]:
        for row in case["variants"]:
            if len(row["sourceIds"]) != len(row["sourceValues"]):
                raise ValueError(f"Incomplete source binding in {case['id']}")
            for id, value in zip(row["sourceIds"], row["sourceValues"]):
                key = identity(id)
                original = units[key]["sourceText"] if key in units else protected[key]
                if original != value:
                    raise ValueError(f"Unmatched composed wording at {key}")
                if key in direct and direct[key]["targetText"] != row["targetTemplate"]:
                    raise ValueError(f"Composed wording conflicts with direct wording at {key}")
                if key in units and key not in direct:
                    covered_by_templates.setdefault(key, set()).add(case["id"])

    remaining = [row for key, row in units.items() if key not in direct and key not in covered_by_templates]
    counts = {
        "sourceOccurrences": len(units), "directWording": len(direct),
        "composedWording": len(covered_by_templates), "needsWording": len(remaining),
        "remainingByKind": dict(Counter(row["id"][0] for row in remaining)),
    }
    return {"sourceBuild": source["sourceBuild"], "locale": "ru", "status": "provisional", "counts": counts,
            "direct": list(direct.values()), "composed": [
                {"id": key, "cases": sorted(cases)} for key, cases in covered_by_templates.items()
            ], "needsWording": remaining}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("locale", type=Path)
    parser.add_argument("previous", type=Path)
    parser.add_argument("names", type=Path)
    parser.add_argument("items", type=Path)
    parser.add_argument("interface", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    raw = args.source.read_bytes()
    report = collect(json.loads(raw), args.locale, read(args.previous), read(args.names),
                     read(args.items), read(args.interface), sha256(raw).hexdigest())
    with args.output.open("x") as f:
        json.dump(report, f, ensure_ascii=False, separators=(",", ":"))
        f.write("\n")
    print(json.dumps(report["counts"]))


if __name__ == "__main__":
    main()

"""Compare protected strings and source identities in two extraction directories."""
import argparse
import json
from pathlib import Path


def load_rows(path, key_fields):
    entries = {}
    with path.open() as source:
        for line in source:
            row = json.loads(line)
            key = tuple(tuple(row[k]) if isinstance(row[k], list) else row[k] for k in key_fields)
            if key in entries:
                raise ValueError(f"Duplicate source identity in {path}: {key}")
            entries[key] = row
    return entries


def verify(source, candidate, filename, key_fields):
    stock = load_rows(source / filename, key_fields)
    actual = load_rows(candidate / filename, key_fields)
    if set(stock) != set(actual):
        raise ValueError(f"Source identity coverage changed in {filename}")
    checked = 0
    for key, expected in stock.items():
        # Unresolved meanings remain frozen until the stock manifest is reviewed.
        if expected["role"] == "display-text":
            continue
        if expected["value"] != actual[key]["value"]:
            raise ValueError(f"Protected value changed in {filename} at {key}")
        checked += 1
    return checked


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    serialized = verify(args.source, args.candidate, "serialized-strings.jsonl",
                        ("file", "pathId", "field"))
    managed = verify(args.source, args.candidate, "managed-literals.jsonl",
                     ("file", "methodToken", "ilOffset"))
    stock_blobs = json.loads((args.source / "inventory.json").read_text())["textAssets"]
    for row in stock_blobs:
        name = row["export"]
        if (args.source / name).read_bytes() != (args.candidate / name).read_bytes():
            raise ValueError(f"Protected TextAsset bytes changed in {name}")
    print(f"Verified {serialized} serialized fields, {managed} code literals and {len(stock_blobs)} raw TextAssets.")


if __name__ == "__main__":
    main()

"""Bind a Russian editorial delta to two immutable ATLYSS review packets."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
from verify_atlyss_ru_special import identity


def read(path):
    return json.loads(path.read_bytes())


def rows(path):
    with path.open() as f:
        return [json.loads(row) for row in f]


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("previous", type=Path)
    parser.add_argument("current", type=Path)
    parser.add_argument("work", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    first, second, work = args.previous, args.current, args.work
    previous = read(first / "manifest.json")
    current = read(second / "manifest.json")
    for where, manifest in ((first, previous), (second, current)):
        for info in manifest["files"].values():
            if digest(where / info["path"]) != info["sha256"]:
                raise ValueError(f"Review packet changed: {where / info['path']}")
    old = {identity(k) for k in rows(first / "closure-ids.jsonl")}
    ordered = [identity(k) for k in rows(second / "closure-ids.jsonl")]
    new = set(ordered)

    intent = read(work / "edit-intent.json")
    corrected = {identity(r["id"]) for r in intent["editedDirectUnits"]}
    selected = {(r["case"], r["variant"]) for r in intent["editedComposedVariants"]}
    changed_templates = [r for r in rows(second / "composed-variants.jsonl")
                         if (r["case"], r["variant"]) in selected]
    if len(changed_templates) != len(selected):
        raise ValueError("A corrected template is missing from the review")
    corrected.update(identity(i) for r in changed_templates for i in r["current"]["sourceIds"]
                     if identity(i) in new)

    invalidated = set()
    invalidated_evidence = []
    for record in read(work / "dispositions.json"):
        if record["decision"] == "retain":
            invalidated.update(identity(i) for i in record["sourceIds"] + record["contextIds"])
            invalidated_evidence.append(record["reason"])
    if any(case == "party-quest-share" for case, _ in selected):
        # Contrast the unchanged success outcome with the rewritten failure outcomes.
        success = next(row["current"] for row in rows(second / "composed-variants.jsonl")
                       if row["case"] == "party-quest-share" and row["variant"] == 4)
        invalidated.update(identity(i) for i in success["sourceIds"] if identity(i) in new)
        invalidated_evidence.append("Unchanged successful quest share for the revised rejection branches")
    if not corrected <= new or not invalidated <= new:
        raise ValueError("Changed or invalidated units are absent from the current closure")
    invalidated &= old
    added, removed = new - old, old - new
    delta = corrected | added | invalidated
    primary = {identity(r["id"]): r for r in rows(second / "review-rows.jsonl")}
    destination = second / "independent-delta"
    destination.mkdir(exist_ok=False)
    result = {}
    files = {
        "delta-ids": (i for i in ordered if i in delta),
        "corrected-ids": (i for i in ordered if i in corrected),
        "newly-in-closure": (i for i in ordered if i in added),
        "invalidated-ids": (i for i in ordered if i in invalidated),
        "removed-ids": (identity(i) for i in rows(first / "closure-ids.jsonl") if identity(i) in removed),
        "delta-review-rows": (primary[i] for i in ordered if i in delta),
        "corrected-templates": iter(changed_templates)
    }
    for name, data in files.items():
        path = destination / f"{name}.jsonl"
        count = 0
        with path.open("x", encoding="utf-8", newline="\n") as f:
            for item in data:
                f.write(json.dumps(item, ensure_ascii=False, separators=(",", ":")) + "\n")
                count += 1
        result[name] = {"name": path.name, "rows": count, "sha256": digest(path)}
    previous_receipt = first / "independent-review.json"
    if not previous_receipt.is_file():
        previous_receipt = first / "independent-delta" / "independent-review.json"
    pins = (first / "manifest.json", previous_receipt, second / "manifest.json",
            work / "edit-intent.json", work / "dispositions.json", args.candidate)
    with (destination / "manifest.json").open("x") as f:
        json.dump({"build": 21474249, "locale": "ru",
                   "definition": "Corrected IDs, newly included closure IDs, and explicitly invalidated prior IDs",
                   "invalidatedEvidence": invalidated_evidence,
                   "caseControls": "For unchanged scenarios trace exact retained hashes and the prior review.",
                   "inputSha256": {str(p): digest(p) for p in pins}, "files": result,
                   "independentReview": "pending"}, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(json.dumps({name: info["rows"] for name, info in result.items()}))


if __name__ == "__main__":
    main()

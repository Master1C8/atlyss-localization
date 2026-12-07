"""Verify and compile Russian item descriptions, effects and equipment bonus wording."""

import argparse
from collections import defaultdict
from hashlib import sha256
import json
from pathlib import Path
import re
from unicodedata import is_normalized

from verify_atlyss_ru_special import identity


def read_table(path, columns):
    values = {}
    for i, line in enumerate(path.read_text().splitlines(), 1):
        parts = line.split("|")
        if len(parts) != columns:
            raise ValueError(f"Wrong field count in {path}:{i}")
        key = tuple(parts[:-1])
        if key in values:
            raise ValueError(f"Duplicate text record in {path}:{i}")
        values[key] = parts[-1].replace("↵", "\n")
    return values


def inherited_terms(catalogue, glossary, russian):
    terms = defaultdict(set)
    for row in catalogue["entries"]:
        if row["id"][1] in {"skill-name", "item-name"}:
            terms[row["sourceText"]].add(row["targetText"])
    for row in glossary:
        terms[row["term"]].add(russian[row["id"]]["term"])
    return terms


def required_term(terms, name):
    options = terms[name]
    if len(options) != 1:
        raise ValueError(f"Unresolved inherited term {name!r}: {options}")
    return next(iter(options))


def compile_item_text(source, catalogue, locale, terms):
    authored = read_table(locale / "item-and-effect-descriptions.psv", 2)
    labels = read_table(locale / "effect-labels.psv", 3)
    covered_scrolls = {identity(row["id"]) for row in catalogue["scrollDescriptions"]}
    emitted = []
    for row in source["units"]:
        key = identity(row["id"])
        if key[0] != "asset" or key in covered_scrolls:
            continue
        field = key[-1][-1]
        original = row["sourceText"]
        if field in {"_itemDescription", "_conditionDescription"}:
            target = authored.pop((str(key[2]),)) + original[len(original.rstrip()):]
        elif (field, original) in labels:
            target = labels.pop((field, original))
        elif field in {"_conditionName", "_conditionGroupTag", "_weaponTypeClassTag"}:
            target = required_term(terms, original)
        elif field == "_skillBonusDescriptor":
            match = re.fullmatch(
                r"Increases skill power on <color=yellow>([^<]+)</color> by <color=yellow>([\d.]+%)\.</color>",
                original
            )
            name, amount = match.groups()
            localized = required_term(terms, name)
            target = (f"Повышает силу умения <color=yellow>«{localized}»</color> "
                      f"на <color=yellow>{amount}.</color>")
        elif field == "_weaponTypeBonusDescriptor":
            match = re.fullmatch(
                r"Increases damage bonus with <color=yellow>([^<]+)</color> by <color=yellow>([\d.]+%)\.</color>",
                original
            )
            plural, amount = match.groups()
            name = plural if plural == "Katars" else plural.removesuffix("s")
            localized = required_term(terms, name)
            target = (f"Повышает бонус к урону оружия типа <color=yellow>«{localized}»</color> "
                      f"на <color=yellow>{amount}.</color>")
        else:
            continue
        if not target.strip() or not is_normalized("NFC", target):
            raise ValueError(f"Invalid translation at {key}")
        protected_syntax = (r"<[^>]+>", r"\$[A-Z0-9_]+", r"\d+(?:\.\d+)?%?")
        if target.count("\n") != original.count("\n") or any(
            re.findall(token, target) != re.findall(token, original) for token in protected_syntax
        ):
            raise ValueError(f"Changed protected syntax at {key}")
        emitted.append({"id": row["id"], "sourceText": original, "targetText": target})
    if authored or labels:
        raise ValueError(f"Unexpected authored records: {list(authored)}, {list(labels)}")
    return emitted


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("names", type=Path)
    parser.add_argument("glossary_dir", type=Path)
    parser.add_argument("locale_dir", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    stock = args.inventory.read_bytes()
    source = json.loads(stock)
    names = json.loads(args.names.read_bytes())
    if names["sourceBuild"] != source["sourceBuild"] or (
        names["sourceFingerprints"]["inventory"] != sha256(stock).hexdigest()
    ):
        raise ValueError("Name catalogue refers to different stock assets")
    glossary = json.loads((args.glossary_dir / "glossary.json").read_bytes())
    russian = json.loads((args.glossary_dir / "glossary-translations.json").read_bytes())["ru"]
    glossary_hash = sha256(json.dumps(russian, ensure_ascii=False, separators=(",", ":")).encode()).hexdigest()
    if names["localeGlossarySha256"] != glossary_hash:
        raise ValueError("Name catalogue refers to a different Russian glossary")
    entries = compile_item_text(source, names, args.locale_dir, inherited_terms(names, glossary, russian))
    result = {"sourceBuild": source["sourceBuild"], "locale": "ru", "sourceSha256": sha256(stock).hexdigest(),
              "namesSha256": sha256(args.names.read_bytes()).hexdigest(), "localeGlossarySha256": glossary_hash,
              "entries": entries}
    with args.output.open("x") as stream:
        json.dump(result, stream, ensure_ascii=False, indent=2)
        stream.write("\n")
    print(f"Verified {len(entries)} source-bound Russian item and effect entries.")


if __name__ == "__main__":
    main()

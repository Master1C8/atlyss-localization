"""Bind the authored Russian interface labels to every exact stock UI occurrence."""

import argparse
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path
import re
from unicodedata import is_normalized


UI_TEXT_FIELDS = {"m_Text", "m_text"}
PROTECTED_SYNTAX = (
    r"<[^>]+>",
    r"\d+(?:\.\d+)?%?",
    r"\[(?:[A-Z]|HOST|instanceID)\]",
    r"\{\d+[^}]*\}",
)


def compile_interface(inventory, document):
    stock = [
        row for row in inventory["units"]
        if row["id"][0] == "asset" and row["id"][-1][-1] in UI_TEXT_FIELDS
    ]
    source_counts = Counter(row["sourceText"] for row in stock)
    mapping = {row["sourceText"]: row for row in document["entries"]}
    if len(mapping) != len(document["entries"]) or mapping.keys() != source_counts.keys():
        raise ValueError("Interface translation keys differ from the complete stock UI")
    for source, row in mapping.items():
        target = row["targetText"]
        if source_counts[source] != row["count"]:
            raise ValueError(f"Interface source occurrence coverage changed for {source!r}")
        if not target.strip() or not is_normalized("NFC", target):
            raise ValueError(f"Invalid interface target for {source!r}")
        if (source == target) != bool(row.get("retentionReason")):
            raise ValueError(f"Missing or unexpected retention reason for {source!r}")
        if source.count("\n") != target.count("\n") or any(
            re.findall(token, source) != re.findall(token, target) for token in PROTECTED_SYNTAX
        ):
            raise ValueError(f"Protected interface syntax changed for {source!r}")
        if source[len(source.rstrip()):] != target[len(target.rstrip()):]:
            raise ValueError(f"Trailing interface whitespace changed for {source!r}")
    result = []
    for stock_row in stock:
        row = mapping[stock_row["sourceText"]]
        output = {"id": stock_row["id"], "sourceText": stock_row["sourceText"], "targetText": row["targetText"]}
        if row.get("retentionReason"):
            output["retentionReason"] = row["retentionReason"]
        result.append(output)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("locale_source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    raw = args.inventory.read_bytes()
    inventory = json.loads(raw)
    document = json.loads(args.locale_source.read_bytes())
    if document["locale"] != "ru" or document["sourceBuild"] != inventory["sourceBuild"]:
        raise ValueError("UI locale or source build is inconsistent")
    if document["sourceInventorySha256"] != sha256(raw).hexdigest():
        raise ValueError("UI wording refers to a different source inventory")
    result = compile_interface(inventory, document)
    report = {
        "sourceBuild": document["sourceBuild"], "locale": "ru",
        "sourceInventorySha256": document["sourceInventorySha256"], "entries": result,
    }
    with args.output.open("x") as f:
        json.dump(report, f, ensure_ascii=False, indent=2)
        f.write("\n")
    retained = sum("retentionReason" in row for row in result)
    print(f"Verified {len(result)} interface occurrences. {retained} have explicit unchanged-value decisions.")


if __name__ == "__main__":
    main()

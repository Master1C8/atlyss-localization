"""Collect runtime caption candidates for review from a completed ATLYSS capture."""

import argparse
import csv
import json
from pathlib import Path
import re
from zipfile import ZipFile

from capture import digest

TECHNICAL = re.compile(r"^[A-Z][A-Z0-9]+(?:_[A-Z0-9]+){2,}$")
LATIN = re.compile(r"[A-Za-z]{3,}")
RICH_TAG = re.compile(r"</?(?:b|i|size|color|mark|br|sprite)(?:=[^>]*)?>", re.IGNORECASE)


def load_package(package):
    with ZipFile(package) as archive:
        values = {}
        for name in archive.namelist():
            if "/strings." not in name or not name.endswith(".yml"):
                continue
            locale = Path(name).parent.name
            lines = archive.read(name).decode("utf-8").splitlines()
            values[locale] = {
                clean(json.loads(line.split(": ", 1)[1]))
                for line in lines if line.strip()
            }
    return values


def clean(text):
    return " ".join(RICH_TAG.sub("", text).strip().split())


def inspect(run, package, source):
    evidence = run / "evidence"
    receipts = sorted(evidence.glob("*.json"))
    if len(receipts) != 1:
        raise ValueError(f"Expected a single capture receipt in {evidence}")
    receipt = receipts[0]
    capture = json.loads(receipt.read_text())
    if capture["restoration"] != "verified" or capture["packageSha256"] != digest(package):
        raise ValueError("Capture restoration or package identity was not verified")

    native = evidence / (receipt.stem + "-native")
    translations = load_package(package)
    stock = {clean(row["sourceText"]) for row in json.loads(source.read_text())["units"]}
    report = {}
    for path in sorted(native.glob("*-labels.tsv")):
        locale, _, scene = path.stem.removesuffix("-labels").partition("-vnrevival-")
        expected = translations[locale]
        with path.open(newline="", encoding="utf-8-sig") as stream:
            labels = list(csv.reader(stream, delimiter="\t", quoting=csv.QUOTE_NONE))
        findings = []
        for name, parent, width, text in labels:
            text = clean(text)
            if TECHNICAL.fullmatch(text):
                reason = "possible technical key"
            elif text in stock and text not in expected and LATIN.search(text):
                reason = "English source match outside localized string values"
            else:
                continue
            findings.append({"reason": reason, "label": name, "parent": parent, "text": text})
        report.setdefault(locale, {})[scene] = {"labels": len(labels), "candidates": findings}

    return {
        "captureReceipt": {"path": str(receipt), "sha256": digest(receipt)},
        "packageSha256": capture["packageSha256"],
        "visualReview": "pending",
        "screens": report,
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ("run", "package", "source", "output"):
        parser.add_argument("--" + flag, type=Path, required=True)
    arguments = parser.parse_args()
    result = inspect(arguments.run.resolve(), arguments.package.resolve(), arguments.source.resolve())
    with arguments.output.open("x") as stream:
        stream.write(json.dumps(result, ensure_ascii=False, indent=2) + "\n")
    for locale, screens in result["screens"].items():
        count = sum(len(screen["candidates"]) for screen in screens.values())
        print(f"{locale}: {len(screens)} captured label sets, {count} candidates")

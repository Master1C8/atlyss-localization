#!/usr/bin/env python3
"""Add VN Revival release provenance to the verified Thunderstore 0.1.1 package."""

import argparse
import hashlib
import json
import subprocess
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
REPOSITORY = "https://github.com/Master1C8/atlyss-localization"
VERSION = "0.1.1"
INPUT_SHA256 = "b03d0d07b36e74d77cc20138a6e81a931a4ac47478af9511a66006dfa1c0c4d9"
RUNTIME_COMMIT = "5d19fa274eb9ea6c1d8b58d237c1f65b79b472bd"
PROVENANCE_NAME = "vnrevival-release.json"


def git(*arguments):
    return subprocess.check_output(["git", "-C", str(ROOT), *arguments], text=True).strip()


def replace_once(text, old, new):
    if text.count(old) != 1:
        raise ValueError(f"Expected exactly one occurrence of {old!r}")
    return text.replace(old, new, 1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("verified_package", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()

    commit = git("rev-parse", "HEAD")
    if git("status", "--porcelain", "--untracked-files=all"):
        parser.error("Build from a clean committed checkout.")
    if git("remote", "get-url", "origin").removesuffix(".git") != REPOSITORY:
        parser.error("The configured origin does not match the release repository.")
    subprocess.run(
        ["git", "-C", str(ROOT), "merge-base", "--is-ancestor", RUNTIME_COMMIT, commit],
        check=True,
    )
    with args.verified_package.open("rb") as archive:
        if hashlib.sha256(archive.read()).hexdigest() != INPUT_SHA256:
            parser.error("The input does not match the verified Thunderstore package.")
        archive.seek(0)
        with ZipFile(archive) as source:
            files = {entry.filename: source.read(entry) for entry in source.infolist()}
    manifest = json.loads(files["manifest.json"])
    if manifest["version_number"] != VERSION or PROVENANCE_NAME in files:
        parser.error("Unexpected package version or preexisting release provenance.")
    manifest["description"] = "Localization for ATLYSS with 30 languages, selectable in-game."
    files["manifest.json"] = (json.dumps(manifest, indent=2) + "\n").encode()

    readme = files["README.md"].decode()
    readme = replace_once(readme, "The open beta translates", "The mod translates")
    readme = replace_once(readme, " in English during the beta.", " in English.")
    readme = replace_once(
        readme,
        "On the Thunderstore listing, choose **Install with Mod Manager**. "
        "For a ZIP you already downloaded, use **Settings → Import local mod** in r2modman.",
        "In r2modman, choose **Settings → Import local mod** and select the downloaded ZIP.",
    )
    files["README.md"] = readme.encode()
    provenance = {
        "schemaVersion": 1,
        "gameSlug": "atlyss",
        "platform": "windows",
        "version": VERSION,
        "repositoryUrl": REPOSITORY,
        "sourceCommit": commit,
        "sourceTreeClean": True,
    }
    files[PROVENANCE_NAME] = (json.dumps(provenance, indent=2) + "\n").encode()
    if git("rev-parse", "HEAD") != commit or git("status", "--porcelain", "--untracked-files=all"):
        parser.error("The checkout changed while preparing the release.")

    with ZipFile(args.output, "x") as output:
        for name, content in sorted(files.items()):
            output.writestr(ZipInfo(name), content, compress_type=ZIP_DEFLATED, compresslevel=9)


if __name__ == "__main__":
    main()

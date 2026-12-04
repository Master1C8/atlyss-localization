"""Install a candidate package for a guarded screenshot run and restore the installed pack."""

import argparse
import json
from pathlib import Path, PurePosixPath
import shutil
import subprocess
import sys
import tempfile
from zipfile import ZipFile

from capture import PACKAGE_ROOT, ROOT, STOCK, digest, file_snapshot, game_processes, require


def capture(game, package, output, wine, helper, slots, inventory_pair=False, character_selection=False,
            creation_tabs=False, creation_tab=None, settings_audit=False, gameplay_audit=False, gameplay_matrix=False,
            gameplay_quit_only=False):
    require(not game_processes(), "ATLYSS is already running")
    require(not creation_tab or creation_tabs, "A creation tab filter requires creation tab mode")
    require(not gameplay_quit_only or gameplay_matrix, "A confirmation-only run requires gameplay matrix mode")
    installed = game / PACKAGE_ROOT
    require(installed.is_dir() and not installed.is_symlink(), "Expected an installed localization pack")
    asset_root = game / "ATLYSS_Data"
    assets = json.loads(STOCK.read_text())["inputs"]
    def check_assets():
        require(all(digest(asset_root / name) == expected for name, expected in assets.items()),
                "Stock game assets differ from the pinned Steam build")
    check_assets()
    before = file_snapshot(installed)
    output.mkdir(parents=True, exist_ok=True)
    require(not (output / "candidate-restoration.json").exists(), "Capture output already has a restoration receipt")
    with tempfile.TemporaryDirectory(prefix=".vnrevival-candidate-", dir=game) as scratch:
        base = Path(scratch)
        staging = base / "candidate"
        previous = base / "previous"
        staging.mkdir()
        expected_candidate = {}
        with ZipFile(package) as archive:
            for name in archive.namelist():
                path = PurePosixPath(name)
                require(path.is_relative_to(PACKAGE_ROOT) and ".." not in path.parts and not name.endswith("/"),
                        f"Invalid package member: {name}")
                relative = str(path.relative_to(PACKAGE_ROOT))
                require(relative not in expected_candidate, f"Duplicate package member: {name}")
                dest = staging / relative
                dest.parent.mkdir(parents=True, exist_ok=True)
                dest.write_bytes(archive.read(name))
                expected_candidate[relative] = digest(dest)
        require(not game_processes() and file_snapshot(installed) == before, "Game or installed pack changed")
        installed.rename(previous)
        try:
            staging.rename(installed)
            locales = sorted(json.loads(slots.read_text()))
            story_options = [] if inventory_pair else ["--story-screens", "batch", "--batch-repair", str(slots)]
            if character_selection:
                story_options = ["--story-screens", "selection"]
            if creation_tabs:
                story_options = ["--story-screens", "creation-tabs"]
                if creation_tab:
                    story_options.extend(("--creation-tab", creation_tab))
            if settings_audit:
                story_options = ["--story-screens", "settings-audit"]
            if gameplay_audit:
                story_options = ["--story-screens", "gameplay-audit"]
            if gameplay_matrix:
                story_options = ["--story-screens", "gameplay-matrix"]
                if gameplay_quit_only:
                    story_options.append("--gameplay-quit-only")
            result = subprocess.run([sys.executable, "-B", str(ROOT / "tools/visual-qa/capture.py"),
                "--game", str(game), "--wine", str(wine), "--package", str(package), "--helper", str(helper),
                "--output", str(output), *story_options,
                "--locales", *locales], check=False)
        finally:
            # Retain both trees on any unknown state. Only remove the verified
            # disposable candidate after the previous installation is restored.
            if game_processes() or (installed.exists() and file_snapshot(installed) != expected_candidate):
                recovery = game / f"{base.name}-restore"
                shutil.copytree(previous, recovery)
                raise RuntimeError(f"Cannot restore the previous pack safely. Retained backup: {recovery}")
            if installed.exists():
                installed.rename(staging)
            previous.rename(installed)
        require(file_snapshot(installed) == before, "Previous package did not restore")
        check_assets()
    (output / "candidate-restoration.json").write_text(json.dumps({
        "packageSha256": digest(package), "stockFilesVerified": len(assets), "restored": True,
        "captureExitCode": result.returncode,
    }, indent=2) + "\n")
    return result.returncode


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("game", "package", "output", "wine", "helper", "slots"):
        parser.add_argument("--" + name, type=Path, required=True)
    screens = parser.add_mutually_exclusive_group()
    screens.add_argument("--inventory-pair", action="store_true", help="Capture the item tooltip and inventory for each listed locale")
    screens.add_argument("--character-selection", action="store_true", help="Capture character selection for each listed locale")
    screens.add_argument("--creation-tabs", action="store_true", help="Validate character creation tabs for each listed locale")
    screens.add_argument("--settings-audit", action="store_true", help="Audit settings controls and language picker")
    screens.add_argument("--gameplay-audit", action="store_true", help="Audit gameplay surfaces")
    screens.add_argument("--gameplay-matrix", action="store_true", help="Verify core gameplay captions in all requested languages")
    parser.add_argument("--gameplay-quit-only", action="store_true", help="Verify only the save-and-quit window")
    parser.add_argument("--creation-tab", choices=("color", "head", "body", "trait", "randomize"))
    args = parser.parse_args()
    sys.exit(capture(**{name: value.resolve() if isinstance(value, Path) else value
                        for name, value in vars(args).items()}))

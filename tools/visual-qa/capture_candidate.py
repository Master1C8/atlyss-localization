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
            gameplay_quit_only=False, gameplay_recheck=False, gameplay_mirror=False,
            front_end_audit=False, gameplay_travel=False, gameplay_headings=False,
            front_end_lobby_types=False, front_end_occupied=False, front_end_finder=False, gameplay_town=False,
            settings_strafe_only=False, gameplay_death_only=False, gameplay_field_only=False, creation_hd=False,
            gameplay_service=None, gameplay_map_banner=False, gameplay_arena_banner=False, gameplay_difficulty_only=False,
            gameplay_items=False, settings_locale_check=False, settings_picker_detail=False,
            gameplay_mirror_detail=False, gameplay_journal=False, gameplay_skills=False,
            character_selection_detail=False, creation_capture_all=False, gameplay_panels=False,
            gameplay_panel=None, gameplay_network=False, network_focus=None, storage_only=False):
    require(not game_processes(), "ATLYSS is already running")
    require(not (gameplay_death_only or gameplay_field_only or gameplay_map_banner or gameplay_arena_banner
                 or gameplay_difficulty_only) or gameplay_travel,
            "Focused checks require gameplay travel mode")
    require(not creation_tab or creation_tabs, "A creation tab filter requires creation tab mode")
    require(not creation_hd or creation_tabs and (creation_tab or creation_capture_all),
            "Higher detail requires capture of a specific creation tab or all creation tabs")
    require(not character_selection_detail or character_selection or front_end_audit and front_end_occupied,
            "Higher selection detail requires a character picker capture")
    require(not creation_capture_all or creation_tabs, "Capturing all creation screenshots requires creation tab mode")
    require(not gameplay_quit_only or gameplay_matrix, "A confirmation-only run requires gameplay matrix mode")
    require(not gameplay_headings or gameplay_mirror, "Heading rechecks use the mirror regression batch")
    require(not gameplay_panel or gameplay_panels, "A panel filter requires gameplay panel mode")
    require(not network_focus or gameplay_network, "A network filter requires private lobby audit mode")
    require(not storage_only or gameplay_items, "A storage filter requires item audit mode")
    require(not gameplay_mirror_detail or gameplay_mirror, "Higher mirror detail requires gameplay mirror mode")
    require(not (front_end_lobby_types or front_end_occupied or front_end_finder) or front_end_audit,
            "Focused front-end checks require front-end audit mode")
    require(not front_end_lobby_types or not (front_end_occupied or front_end_finder),
            "Host privacy checks run separately from the finder and character selection")
    require(not (settings_strafe_only or settings_locale_check or settings_picker_detail) or settings_audit,
            "Focused checks require settings audit mode")
    require(not gameplay_service or gameplay_audit, "Focused services require gameplay audit mode")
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
            locales = list(json.loads(slots.read_text()))
            if not (gameplay_recheck or gameplay_mirror or front_end_audit):
                locales.sort()
            story_options = [] if inventory_pair else ["--story-screens", "batch", "--batch-repair", str(slots)]
            if character_selection:
                story_options = ["--story-screens", "selection"]
                if character_selection_detail:
                    story_options.append("--character-selection-detail")
            if creation_tabs:
                story_options = ["--story-screens", "creation-tabs"]
                if creation_tab:
                    story_options.extend(("--creation-tab", creation_tab))
                if creation_hd:
                    story_options.append("--creation-hd")
                if creation_capture_all:
                    story_options.append("--creation-capture-all")
            if settings_audit:
                story_options = ["--story-screens", "settings-audit"]
                if settings_strafe_only:
                    story_options.append("--settings-strafe-only")
                if settings_locale_check:
                    story_options.append("--settings-locale-check")
                if settings_picker_detail:
                    story_options.append("--settings-picker-detail")
            if gameplay_audit:
                story_options = ["--story-screens", "gameplay-audit"]
                if gameplay_service:
                    story_options.extend(("--gameplay-batch", "--gameplay-services-only", "--gameplay-service-tabs",
                                          "--gameplay-service", *gameplay_service))
            if gameplay_recheck:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-recheck"]
            if front_end_audit:
                story_options = ["--story-screens", "front-end-audit"]
                if front_end_lobby_types:
                    story_options.append("--front-end-lobby-types")
                if front_end_occupied:
                    story_options.append("--front-end-occupied")
                    if character_selection_detail:
                        story_options.append("--character-selection-detail")
                if front_end_finder:
                    story_options.append("--front-end-finder")
            if gameplay_mirror:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-mirror"]
                if gameplay_headings:
                    story_options.append("--gameplay-headings")
                if gameplay_mirror_detail:
                    story_options.append("--gameplay-mirror-detail")
            if gameplay_travel:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-travel"]
                if gameplay_death_only:
                    story_options.append("--gameplay-death-only")
                elif gameplay_field_only:
                    story_options.append("--gameplay-field-only")
                elif gameplay_map_banner:
                    story_options.append("--gameplay-map-banner")
                elif gameplay_arena_banner:
                    story_options.append("--gameplay-arena-banner")
                elif gameplay_difficulty_only:
                    story_options.append("--gameplay-difficulty-only")
            if gameplay_town:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-town"]
            if gameplay_items:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-items"]
                if storage_only:
                    story_options.append("--storage-only")
            if gameplay_journal:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-journal"]
            if gameplay_skills:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-skills"]
            if gameplay_panels:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-panels"]
                if gameplay_panel:
                    story_options.extend(("--gameplay-panel", gameplay_panel))
            if gameplay_network:
                story_options = ["--story-screens", "gameplay-audit", "--gameplay-batch", "--gameplay-network"]
                if network_focus:
                    story_options.extend(("--network-focus", network_focus))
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
    screens.add_argument("--gameplay-recheck", action="store_true", help="Recheck changed gameplay surfaces")
    screens.add_argument("--front-end-audit", action="store_true", help="Capture menus, settings and character screens")
    screens.add_argument("--gameplay-mirror", action="store_true", help="Recheck the mirror color controls")
    parser.add_argument("--gameplay-mirror-detail", action="store_true", help="Capture native 2x vanity mirror detail")
    screens.add_argument("--gameplay-travel", action="store_true", help="Exercise quest progress, gated travel and field UI")
    screens.add_argument("--gameplay-town", action="store_true", help="Verify stock merchant and enchanter item states")
    screens.add_argument("--gameplay-items", action="store_true", help="Verify gear tooltips, storage transfers and rejection")
    parser.add_argument("--storage-only", action="store_true", help="Verify only stock storage cases")
    screens.add_argument("--gameplay-journal", action="store_true", help="Verify the selected quest and detail scrolling")
    screens.add_argument("--gameplay-skills", action="store_true", help="Verify the skill tooltip's cast and cooldown captions")
    screens.add_argument("--gameplay-panels", action="store_true", help="Capture the five stock pause and player panels at native 2x")
    screens.add_argument("--gameplay-network", action="store_true", help="Audit an owned private Steam lobby at native 2x")
    parser.add_argument("--network-focus", choices=("arena", "chat", "console", "console-fresh", "party-controls", "party-tooltips", "session"),
                        help="Limit a private-lobby audit to the selected interface group")
    parser.add_argument("--gameplay-panel", choices=("pause", "character-stats", "inventory", "empty-journal", "players"))
    screens.add_argument("--gameplay-matrix", action="store_true", help="Verify core gameplay captions in all requested languages")
    parser.add_argument("--gameplay-service", nargs="+", help="Recheck selected stock services in gameplay audit mode")
    travel_scope = parser.add_mutually_exclusive_group()
    travel_scope.add_argument("--gameplay-death-only", action="store_true", help="Recheck only death prompts during gameplay travel")
    travel_scope.add_argument("--gameplay-field-only", action="store_true", help="Check Catacombs tutorials and target display")
    travel_scope.add_argument("--gameplay-map-banner", action="store_true", help="Check zone arrival titles and death overlay clearance")
    travel_scope.add_argument("--gameplay-arena-banner", action="store_true", help="Check the stock Sanctum Arena arrival title")
    travel_scope.add_argument("--gameplay-difficulty-only", action="store_true", help="Verify Catacombs difficulty title and controls")
    parser.add_argument("--gameplay-quit-only", action="store_true", help="Verify only the save-and-quit window")
    parser.add_argument("--gameplay-headings", action="store_true", help="Include text and emblem clearance checks")
    settings_scope = parser.add_mutually_exclusive_group()
    settings_scope.add_argument("--settings-strafe-only", action="store_true", help="Verify the strafe selector and gamepad captions")
    settings_scope.add_argument("--settings-locale-check", action="store_true", help="Verify resolution units and global name tags")
    settings_scope.add_argument("--settings-picker-detail", action="store_true", help="Capture native 2x language-picker detail")
    parser.add_argument("--front-end-lobby-types", action="store_true", help="Verify each privacy option in the lobby form")
    parser.add_argument("--front-end-occupied", action="store_true", help="Verify occupied slots, pagination and delete confirmation")
    parser.add_argument("--front-end-finder", action="store_true", help="Verify local lobby filters and password form")
    parser.add_argument("--creation-tab", choices=("color", "head", "body", "trait", "randomize"))
    parser.add_argument("--creation-hd", action="store_true", help="Render a selected creation tab using Unity's 2x screenshot mode")
    parser.add_argument("--creation-capture-all", action="store_true", help="Save every checked creation tab in all requested locales")
    parser.add_argument("--character-selection-detail", action="store_true", help="Capture native 2x character selection detail")
    args = parser.parse_args()
    sys.exit(capture(**{name: value.resolve() if isinstance(value, Path) else value
                        for name, value in vars(args).items()}))

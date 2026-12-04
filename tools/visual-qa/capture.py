"""Capture and record stock ATLYSS inventory frames through the temporary Unity plugin."""

import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import signal
import struct
import subprocess
import tempfile
import time
from uuid import uuid4
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
PACKAGE_ROOT = "BepInEx/plugins/VNRevival.ATLYSS.Languages"
CAPTURE_DLL = "VNRevival.Atlyss.CaptureSession.dll"
LOADER_CONFIG = "org.sallys-workshop.localyssation.cfg"
STOCK = ROOT / "assets/build-21474249/text/inventory.json"


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def require(ok, message):
    if not ok:
        raise RuntimeError(message)


def wait_for(predicate, seconds, description):
    until = time.monotonic() + seconds
    while time.monotonic() < until:
        result = predicate()
        if result:
            return result
        time.sleep(0.25)
    raise TimeoutError(description)


def file_snapshot(path):
    return {str(p.relative_to(path)): digest(p) for p in sorted(path.rglob("*")) if p.is_file()}


def game_processes(marker=None):
    result = subprocess.run(["ps", "-axo", "pid=,command="], check=True, capture_output=True, text=True)
    pids = []
    for line in result.stdout.splitlines():
        fields = line.strip().split(maxsplit=1)
        if len(fields) == 2 and re.match(r"^C:.*\\ATLYSS\.exe(?:\s|$)", fields[1], re.I):
            if marker is None or marker in fields[1]:
                pids.append(int(fields[0]))
    return pids


def request(inbox, command, timeout=24):
    pending = inbox / "request"
    response = inbox / "response"
    require(not pending.exists(), f"Unconsumed request before {command}")
    if response.exists():
        response.unlink()
    stage = inbox / "request.next"
    stage.write_text(command + "\n", encoding="utf-8")
    stage.replace(pending)

    def read_response():
        if pending.exists() or not response.exists():
            return None
        result = response.read_text(encoding="utf-8", errors="replace").strip()
        if result.startswith(command + ": "):
            return result

    result = wait_for(read_response, timeout, f"No result for {command}")
    print(result, flush=True)
    require(": ERROR " not in result, result)
    return result


def proved_status(inbox, marker, seconds):
    until = time.monotonic() + seconds
    while time.monotonic() < until:
        try:
            result = request(inbox, "status", timeout=min(55, until - time.monotonic()))
        except RuntimeError as error:
            if "Main menu is not initialized" not in str(error):
                raise
        else:
            if marker in result:
                return
        time.sleep(2)
    raise TimeoutError(marker)


def capture_frame(inbox, output, command, locale, filename):
    result = request(inbox, command)
    require(f"{locale}-vnrevival {filename} " in result, f"Capture returned a different locale: {result}")
    raw = inbox / filename

    def read_frame():
        if not raw.is_file():
            return None
        data = raw.read_bytes()
        if data.startswith(b"\x89PNG\r\n\x1a\n") and data.endswith(b"IEND\xaeB`\x82"):
            return data

    data = wait_for(read_frame, 12, f"PNG did not finish: {filename}")
    require(struct.unpack(">II", data[16:24]) == (1280, 720), f"Unexpected frame size: {filename}")
    target = output / "screenshots" / filename
    require(not target.exists(), f"Already captured: {target}")
    target.write_bytes(data)
    return {"file": filename, "width": 1280, "height": 720, "sha256": digest(target), "runtime": result}


STORY_SCENES = {
    "scene-menu": "03-main-menu",
    "scene-audio": "04-audio-settings",
    "scene-character": "05-character-creation",
    "scene-dialogue": "06-angela-dialogue",
    "scene-journal": "07-quest-journal",
}

CORRECTION_SKILL = "02-skill-recall"
BATCH_SKILL = "02-skills"


def capture_batch_stage(inbox, output, locales, catalog, frames, failures, stage, roles=None):
    stage_roles = {"menu": {3, 4}, "creation": {5}, "world": {1, 2, 6, 7}}[stage]
    for locale in locales:
        wanted = stage_roles if roles is None else stage_roles & roles[locale]
        if not wanted:
            continue
        request(inbox, "locale " + catalog[locale])
        time.sleep(1)
        try:
            if stage == "menu":
                capture_story(inbox, output, locale, frames, before_world=True, wanted=wanted)
            elif stage == "creation":
                frames.append(capture_frame(inbox, output, "scene-character", locale, f"{locale}-05-character-creation.png"))
            elif stage == "world":
                if 1 in wanted:
                    request(inbox, "item")
                    time.sleep(1)
                    request(inbox, "sort-state")
                    request(inbox, "item-detail")
                    time.sleep(1)
                    frames.append(capture_frame(inbox, output, "capture-tooltip", locale, f"{locale}-01-item-tooltip.png"))
                if 2 in wanted:
                    request(inbox, "scene-open-skills")
                    time.sleep(1)
                    frames.append(capture_frame(inbox, output, "scene-skills-list", locale, f"{locale}-{BATCH_SKILL}.png"))
                if wanted & {6, 7}:
                    capture_story(inbox, output, locale, frames, quick_reveal=True, wanted=wanted)
        except RuntimeError as error:
            if ": ERROR " not in str(error) and "Expected introduction line did not appear" not in str(error):
                raise
            failures.append({"locale": locale, "stage": stage, "error": str(error)})
            request(inbox, "scene-reset")


def capture_story(inbox, output, locale, frames, before_world=False, journal_only=False, quick_reveal=False,
                  wanted=None):
    def take(command):
        frames.append(capture_frame(inbox, output, command, locale, f"{locale}-{STORY_SCENES[command]}.png"))

    if before_world:
        if wanted is None or 3 in wanted:
            take("scene-menu")
        if wanted is None or 4 in wanted:
            request(inbox, "scene-open-audio")
            time.sleep(2)
            take("scene-audio")
            request(inbox, "scene-close-audio")
        return

    request(inbox, "scene-open-dialogue")
    if not journal_only and (wanted is None or 6 in wanted):
        def complete_line():
            result = request(inbox, "scene-dialog-progress")
            return None if result.endswith(": typing") else result

        for _ in range(4):
            if quick_reveal:
                request(inbox, "scene-reveal-dialogue")
            response = wait_for(complete_line, 24, "Angela's sentence did not finish")
            if response.endswith(": target"):
                break
            require(response.endswith(": complete"), response)
            request(inbox, "scene-next-dialogue")
        else:
            raise RuntimeError("Expected introduction line did not appear")
        take("scene-dialogue")
    if wanted is None or 7 in wanted:
        request(inbox, "scene-open-journal")
        time.sleep(2)
        request(inbox, "scene-select-quest")
        time.sleep(1)
        take("scene-journal")
    else:
        request(inbox, "scene-reset")


def audit_gameplay(inbox, output, locale, record, remaining=False, services_only=False, services=None):
    checks = record.setdefault("gameplayChecks", {})

    def take(scene, command):
        frame = capture_frame(inbox, output, command, locale, f"{locale}-{scene}.png")
        record["frames"].append(frame)
        checks[scene] = {"status": "captured", "runtime": frame["runtime"]}

    def surface(scene, command):
        take("qa-" + scene, command)

    if not remaining and not services_only:
        request(inbox, "gameplay-hud")
        time.sleep(1)
        surface("hud", "gameplay-hud-check")
    for index, tab in enumerate(("pause", "character-stats", "skills", "inventory", "empty-journal", "players")):
        if services_only or remaining and index < 3:
            continue
        request(inbox, f"gameplay-tab {index}")
        time.sleep(0.7)
        surface(tab, f"gameplay-tab-check {index} {tab}")
        if index == 0:
            request(inbox, "gameplay-quit-prompt")
            time.sleep(0.7)
            surface("pause-quit-confirmation", "gameplay-quit-check")
            checks["cancel-quit"] = {"status": "exercised", "runtime": request(inbox, "gameplay-quit-cancel")}
        if index == 3:
            for number, label in enumerate(("equipment", "consumables", "trade-items")):
                request(inbox, f"gameplay-inventory-filter {number}")
                time.sleep(0.7)
                name = "inventory-" + label
                surface(name, f"gameplay-tab-check 3 {name}")
            request(inbox, "gameplay-inventory-filter 0")
            checks["inventory-sort"] = {"status": "exercised", "runtime": request(inbox, "gameplay-inventory-sort")}
            request(inbox, "sort-state")
            request(inbox, "item-detail")
            time.sleep(0.7)
            take("01-item-tooltip", "capture-tooltip")

    if not services_only:
        prior = len(record["frames"])
        capture_story(inbox, output, locale, record["frames"])
        for frame in record["frames"][prior:]:
            checks[frame["file"]] = {"status": "captured", "runtime": frame["runtime"]}

    for mode, name in (("QUEST", "npc-quest-list"), ("STORAGE", "storage"), ("SHOP CONSUMABLE", "merchant"),
                       ("ENCHANT", "enchanter"), ("VANITY_MIRROR", "vanity-mirror"),
                       ("WORLDPORTAL", "waypoints"), ("DUNGEON_PORTAL", "dungeon-entry"),
                       ("SHOP GEAR", "merchant-equipment"), ("SHOP TRADE", "merchant-materials")):
        if services is not None and name not in services:
            continue
        result = request(inbox, "gameplay-service " + mode)
        if result.endswith("unavailable in current map"):
            checks[name] = {"status": "unavailable", "runtime": result}
            continue
        def service_ready():
            response = request(inbox, "gameplay-service-state")
            if response.endswith((": " + mode.split()[0], ": closed")):
                return response
            request(inbox, "gameplay-service-reveal")
            return False

        try:
            response = wait_for(service_ready, 22, f"Stock dialogue did not activate {mode}")
        except TimeoutError as error:
            checks[name] = {"status": "blocked", "runtime": str(error)}
            request(inbox, "scene-reset")
            continue
        if response.endswith(": closed"):
            checks[name] = {"status": "blocked", "runtime": "Original dialogue ended before the target service"}
            request(inbox, "scene-reset")
            continue
        time.sleep(0.8)
        if mode in ("SHOP GEAR", "SHOP TRADE"):
            button = "_gearTabButton" if mode == "SHOP GEAR" else "_tradeTabButton"
            result = request(inbox, "gameplay-shop-filter " + button)
            if result.endswith("unavailable for this vendor"):
                checks[name] = {"status": "unavailable", "runtime": result}
                request(inbox, "scene-reset")
                continue
            time.sleep(0.7)
        surface(name, "gameplay-service-check " + name)
        if mode == "SHOP CONSUMABLE":
            for field, category in (("_gearTabButton", "gear"), ("_consumableTabButton", "consumables"),
                                    ("_tradeTabButton", "trade-items"), ("_buybackButton", "buyback")):
                name = "merchant-" + category
                result = request(inbox, "gameplay-shop-filter " + field)
                if result.endswith("unavailable for this vendor"):
                    checks[name] = {"status": "unavailable", "runtime": result}
                else:
                    time.sleep(0.7)
                    surface(name, "gameplay-service-check " + name)
            request(inbox, "gameplay-shop-filter _consumableTabButton")
            result = request(inbox, "gameplay-shop-prompt")
            if result.endswith("unavailable for this category"):
                checks["shop-purchase-confirmation"] = {"status": "unavailable", "runtime": result}
            else:
                time.sleep(0.7)
                surface("shop-purchase-confirmation", "gameplay-shop-prompt-check")
        request(inbox, "scene-reset")
    if not services_only:
        request(inbox, "scene-open-skills")
        request(inbox, "scene-select-skill")
        time.sleep(0.7)
        take(CORRECTION_SKILL, "scene-skills")


def check_gameplay_locales(inbox, locales, catalog, checks, *, menu=False):
    if menu:
        request(inbox, "gameplay-multiplayer-open")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        results = checks.setdefault(locale, {})
        if menu:
            results["multiplayer"] = request(inbox, "gameplay-multiplayer-verify")
            continue
        for index, tab in enumerate(("pause", "stats")):
            request(inbox, f"gameplay-tab {index}")
            time.sleep(0.65)
            results[tab] = request(inbox, f"gameplay-{tab}-verify")
            if index == 0:
                request(inbox, "gameplay-quit-prompt")
                time.sleep(0.5)
                results["quit-confirmation"] = request(inbox, "gameplay-quit-verify")
                request(inbox, "gameplay-quit-cancel")
        request(inbox, "scene-open-skills")
        request(inbox, "scene-select-skill")
        results["skill"] = request(inbox, "gameplay-skill-verify")
    if menu:
        request(inbox, "gameplay-multiplayer-back")


def check_quit_confirmations(inbox, output, locales, catalog, record):
    request(inbox, "gameplay-tab 0")
    time.sleep(0.65)
    checks = record.setdefault("gameplayMatrix", {})
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        request(inbox, "gameplay-quit-prompt")
        time.sleep(0.5)
        checks[locale] = {"quit-confirmation": request(inbox, "gameplay-quit-verify")}
        if locale == "ru":
            record["frames"].append(capture_frame(inbox, output, "gameplay-quit-check", locale,
                f"{locale}-qa-pause-quit-confirmation.png"))
        request(inbox, "gameplay-quit-cancel")


def run(args):
    output = args.output.resolve()
    package = args.package.resolve()
    game = args.game.resolve()
    helper = args.helper.resolve()
    installed_helper = game / "BepInEx/plugins" / CAPTURE_DLL
    inbox = game / "BepInEx/config/vnrevival-capture"
    config = game / "BepInEx/config" / LOADER_CONFIG
    asset_root = game / "ATLYSS_Data"
    settings = asset_root / "Settings"
    profiles = asset_root / "profileCollections"
    marker = "-vnrevival-capture-" + uuid4().hex
    require(not game_processes(), "ATLYSS is already running")
    require(not installed_helper.exists() and not inbox.exists(), "A capture session already owns this installation")
    require(helper.is_file() and args.wine.is_file(), "Capture helper or CrossOver launcher is missing")
    stock_hashes = json.loads(STOCK.read_text())["inputs"]
    protected = {name: stock_hashes[name] for name in ("level1", "resources.assets", "Managed/Assembly-CSharp.dll")}
    require(all(digest(asset_root / name) == value for name, value in protected.items()), "Game build or protected files differ")
    with ZipFile(package) as archive:
        entries = [name for name in archive.namelist() if name.endswith("/localyssationLanguage.json")]
        catalog = {Path(name).parent.name: json.loads(archive.read(name))["code"] for name in entries}
        require(len(catalog) == 30 and all(code == locale + "-vnrevival" for locale, code in catalog.items()),
                "Expected the canonical 30-locale VN Revival package")
        locales = list(dict.fromkeys(args.locales or sorted(catalog)))
        require(all(locale in catalog and re.fullmatch(r"[a-z]{2,3}(?:-(?:[A-Z]{2}|[0-9]{3}))?", locale)
                    for locale in locales),
                "A requested locale is not in the package")
        if args.story_screens and args.story_screens not in ("batch", "selection", "creation-tabs", "settings-audit", "gameplay-matrix"):
            require(len(locales) == 1 and not (args.probe_font or args.probe_bundled_font or args.probe_system_font),
                    "Story capture requires a single packaged locale without a font probe")
        if args.story_screens in ("batch", "selection", "creation-tabs", "settings-audit", "gameplay-matrix"):
            require(not (args.probe_font or args.probe_bundled_font or args.probe_system_font),
                    "Batch story capture cannot run a font probe")
        roles = None
        if args.batch_repair:
            require(args.story_screens == "batch", "Repair slots require batch story capture")
            requested_roles = json.loads(args.batch_repair.read_text())
            roles = {locale: set(slots) for locale, slots in requested_roles.items()}
            require(set(roles) == set(locales) and all(slots and slots <= set(range(1, 8)) for slots in roles.values()),
                    "Repair slots must name only the requested locales and scenes 1–7")
        if args.probe_font:
            require(len(locales) == 1 and locales[0] in {"hi", "th"} and args.probe_font.is_file(),
                    "A font probe requires a single Thai or Hindi locale and a local font file")
        if args.probe_bundled_font:
            require(all(locale in {"hi", "th"} for locale in locales),
                    "A bundled font probe requires Thai or Hindi locales")
        system_fonts = dict(args.probe_system_font or [])
        if args.probe_system_font:
            require(set(system_fonts) == set(locales) <= {"hi", "th"}
                    and len(system_fonts) == len(args.probe_system_font),
                    "Specify one system font for each selected Thai or Hindi locale")
        for name in archive.namelist():
            require(name.startswith(PACKAGE_ROOT + "/") and ".." not in Path(name).parts, "Unexpected package path")
            require((game / name).read_bytes() == archive.read(name), f"Installed package differs: {name}")
    output.mkdir(parents=True, exist_ok=True)
    (output / "screenshots").mkdir(exist_ok=True)
    evidence = output / "evidence"
    evidence.mkdir(exist_ok=True)
    package_sha = digest(package)
    run_tag = marker.rsplit("-", 1)[-1]
    record = {"build": 21474249, "package": package.name, "packageSha256": package_sha,
              "requested": locales, "frames": [], "visualReview": "pending", "restoration": "pending"}
    creation_tabs = tuple(enumerate(("color", "head", "body", "trait", "randomize")))
    if args.creation_tab:
        require(args.story_screens == "creation-tabs", "A creation tab filter requires creation tab mode")
        creation_tabs = tuple(tab for tab in creation_tabs if tab[1] == args.creation_tab)
    if args.gameplay_service:
        require(args.story_screens == "gameplay-audit" and args.gameplay_services_only,
                "A service filter requires gameplay services mode")
    if args.story_screens == "batch":
        record["sceneFailures"] = []
    if (args.story_screens == "settings-audit" or args.gameplay_quit_only) and "ru" in locales:
        locales = ["ru", *(locale for locale in locales if locale != "ru")]
    if roles:
        record["requestedSlots"] = {locale: sorted(slots) for locale, slots in roles.items()}
    if args.probe_font:
        record["probeFontSha256"] = digest(args.probe_font)
    if args.probe_bundled_font:
        record["probeBundledFont"] = args.probe_bundled_font
    if system_fonts:
        record["probeSystemFonts"] = system_fonts
    receipt = evidence / (run_tag + ".json")
    for locale in locales:
        suffixes = {
            "selection": ("character-selection",),
            "settings-audit": tuple(f"settings-{tab}-{page}" for tab in ("video", "audio", "input", "network")
                                    for page in range(3)) + ("settings-language-picker",),
            "creation-tabs": tuple(f"creation-{tab}" for _, tab in creation_tabs),
            "all": STORY_SCENES.values(),
            "journal": (STORY_SCENES["scene-journal"],),
            "corrections": (CORRECTION_SKILL, STORY_SCENES["scene-audio"], STORY_SCENES["scene-journal"]),
            "world-corrections": (CORRECTION_SKILL, STORY_SCENES["scene-journal"]),
            "batch": ("01-item-tooltip", *STORY_SCENES.values(), BATCH_SKILL),
        }.get(args.story_screens, ("01-item-tooltip", "02-inventory"))
        for suffix in suffixes:
            if roles and int(suffix[:2]) not in roles[locale]:
                continue
            require(not (output / "screenshots" / f"{locale}-{suffix}.png").exists(),
                    f"Existing {locale} frame requires a separate run or explicit reuse")
    original_config = config.read_bytes()
    before_profiles = file_snapshot(profiles)
    initial_settings = file_snapshot(settings)
    errors = []
    with tempfile.TemporaryDirectory(prefix="atlyss-capture-") as tmp:
        work = Path(tmp)
        backup = work / "Settings"
        if settings.exists():
            shutil.copytree(settings, backup)
        shutil.copy2(helper, installed_helper)
        helper_sha = digest(installed_helper)
        log = evidence / (run_tag + "-launch.log")
        process = None
        try:
            with log.open("wb") as output_log:
                process = subprocess.Popen(
                    [str(args.wine), "--bottle", args.bottle, "--dll", "winhttp=n,b", "--cx-app", "ATLYSS.exe",
                     "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720", marker],
                    cwd=game, stdout=output_log, stderr=subprocess.STDOUT,
                )
                boot_timeout = 420 if args.story_screens in ("creation-tabs", "settings-audit", "gameplay-audit", "gameplay-matrix") else 140
                wait_for(lambda: (inbox / "ready").is_file(), boot_timeout, "Temporary game bridge did not start")
                require(len(game_processes(marker)) == 1, "The current game process did not identify itself")
                proved_status(inbox, "MainMenu player=none", 230 if args.story_screens in ("creation-tabs", "settings-audit") else 100)
                if args.story_screens == "batch":
                    capture_batch_stage(inbox, output, locales, catalog, record["frames"], record["sceneFailures"], "menu", roles)
                elif args.story_screens and args.story_screens != "creation-tabs":
                    request(inbox, "locale " + catalog[locales[0]])
                    time.sleep(2)
                    if args.story_screens == "gameplay-matrix" and not args.gameplay_quit_only:
                        check_gameplay_locales(inbox, locales, catalog, record.setdefault("gameplayMatrix", {}), menu=True)
                    elif args.story_screens == "gameplay-audit" and not (args.gameplay_remaining or args.gameplay_services_only):
                        record["frames"].append(capture_frame(inbox, output, "scene-menu", locales[0],
                            f"{locales[0]}-03-main-menu.png"))
                        request(inbox, "gameplay-multiplayer-open")
                        time.sleep(0.7)
                        record["frames"].append(capture_frame(inbox, output, "gameplay-multiplayer-check", locales[0],
                            f"{locales[0]}-qa-multiplayer-menu.png"))
                        request(inbox, "gameplay-multiplayer-back")
                    elif args.story_screens == "all":
                        capture_story(inbox, output, locales[0], record["frames"], before_world=True)
                    elif args.story_screens == "corrections":
                        request(inbox, "scene-open-audio")
                        time.sleep(2)
                        record["frames"].append(capture_frame(inbox, output, "scene-audio", locales[0],
                            f"{locales[0]}-{STORY_SCENES['scene-audio']}.png"))
                if args.story_screens == "settings-audit":
                    locale = locales[0]
                    request(inbox, "settings-audit-open")
                    for tab, name in enumerate(("video", "audio", "input", "network")):
                        for page in range(3):
                            request(inbox, f"settings-audit-open-{tab}-{page}")
                            time.sleep(0.7)
                            record["frames"].append(capture_frame(inbox, output,
                                f"settings-audit-layout-{tab}-{page}", locale, f"{locale}-settings-{name}-{page}.png"))
                    request(inbox, "settings-audit-picker-open")
                    time.sleep(0.8)
                    request(inbox, "settings-audit-picker-focus")
                    time.sleep(0.7)
                    record["frames"].append(capture_frame(inbox, output, "settings-audit-picker-frame",
                        locale, f"{locale}-settings-language-picker.png"))
                    record["pickerChecks"] = []
                    for index in range(31):
                        request(inbox, f"settings-audit-picker-position-{index}")
                        try:
                            check = request(inbox, f"settings-audit-picker-option-{index}")
                        except RuntimeError as error:
                            check = str(error).splitlines()[0]
                        record["pickerChecks"].append(check)
                    request(inbox, "settings-audit-picker-close")
                    for locale in locales[1:]:
                        request(inbox, "locale " + catalog[locale], timeout=100)
                        checks = record.setdefault("settingsChecks", {}).setdefault(locale, {})
                        for tab, name in enumerate(("video", "audio", "input", "network")):
                            request(inbox, f"settings-audit-open-{tab}-1")
                            time.sleep(0.6)
                            checks[name] = request(inbox, f"settings-audit-check-{tab}-1")
                elif args.story_screens == "selection":
                    request(inbox, "open-selection")
                    proved_status(inbox, "CharacterSelect player=none", 20)
                    for locale in locales:
                        request(inbox, "locale " + catalog[locale])
                        record["frames"].append(capture_frame(inbox, output, "scene-character-selection",
                            locale, f"{locale}-character-selection.png"))
                elif args.story_screens == "creation-tabs":
                    request(inbox, "open-selection", timeout=100)
                    proved_status(inbox, "CharacterSelect player=none", 75)
                    proved_status(inbox, "creationReady=True", 45)
                    request(inbox, "select-empty", timeout=100)
                    proved_status(inbox, "CharacterCreation player=none", 60)
                    request(inbox, "imp", timeout=50)
                    for locale in locales:
                        request(inbox, "locale " + catalog[locale], timeout=100)
                        action = "frame" if locale == "ru" else "check"
                        for index, name in creation_tabs:
                            address = index if index < 4 else name
                            request(inbox, f"tab-open-{address}")
                            time.sleep(0.6)
                            if action == "frame":
                                record["frames"].append(capture_frame(inbox, output, f"tab-frame-{address}",
                                    locale, f"{locale}-creation-{name}.png"))
                            else:
                                result = request(inbox, f"tab-check-{address}")
                                record.setdefault("tabChecks", {}).setdefault(locale, {})[name] = result
                            if name == "randomize":
                                request(inbox, "tab-cancel-randomize")
                elif args.story_screens in ("gameplay-audit", "gameplay-matrix"):
                    request(inbox, "open-selection")
                    proved_status(inbox, "CharacterSelect player=none", 75)
                    proved_status(inbox, "creationReady=True", 45)
                    if args.story_screens == "gameplay-audit" and not (args.gameplay_remaining or args.gameplay_services_only):
                        record["frames"].append(capture_frame(inbox, output, "scene-character-selection", locales[0],
                            f"{locales[0]}-character-selection.png"))
                    request(inbox, "select-empty")
                    proved_status(inbox, "CharacterCreation player=none", 60)
                    request(inbox, "imp")
                else:
                    request(inbox, "creation")
                    proved_status(inbox, "creationReady=True", 20)
                    request(inbox, "select-empty")
                    request(inbox, "imp")
                if args.story_screens == "batch":
                    capture_batch_stage(inbox, output, locales, catalog, record["frames"], record["sceneFailures"], "creation", roles)
                elif args.story_screens == "all":
                    time.sleep(2)
                    record["frames"].append(capture_frame(
                        inbox, output, "scene-character", locales[0], f"{locales[0]}-05-character-creation.png"))
                if args.story_screens not in ("selection", "creation-tabs", "settings-audit") and (roles is None or any(slots & {1, 2, 6, 7} for slots in roles.values())):
                    request(inbox, "start-test")
                    time.sleep(1)
                    request(inbox, "create-test")
                    proved_status(inbox, "creationReady=True", 30)
                    request(inbox, "enter-test")
                    proved_status(inbox, "In_Game player=ready test=True",
                                  220 if args.story_screens in ("gameplay-audit", "gameplay-matrix") else 100)
                    if args.story_screens == "batch":
                        capture_batch_stage(inbox, output, locales, catalog, record["frames"], record["sceneFailures"], "world", roles)
                    elif args.story_screens == "gameplay-audit":
                        audit_gameplay(inbox, output, locales[0], record, args.gameplay_remaining,
                                       args.gameplay_services_only, args.gameplay_service)
                    elif args.story_screens == "gameplay-matrix":
                        if args.gameplay_quit_only:
                            check_quit_confirmations(inbox, output, locales, catalog, record)
                        else:
                            check_gameplay_locales(inbox, locales, catalog, record["gameplayMatrix"])
                    elif args.story_screens:
                        capture_story(inbox, output, locales[0], record["frames"], journal_only=args.story_screens != "all")
                        if args.story_screens in ("corrections", "world-corrections"):
                            request(inbox, "scene-open-skills")
                            time.sleep(2)
                            try:
                                request(inbox, "scene-select-skill")
                                time.sleep(1)
                                frame = capture_frame(inbox, output, "scene-skills", locales[0],
                                                      f"{locales[0]}-{CORRECTION_SKILL}.png")
                            except RuntimeError as error:
                                if not any(marker in str(error) for marker in ("Expected localized Recall", "Expected Recall in")):
                                    raise
                                frame = capture_frame(inbox, output, "scene-skills-list", locales[0],
                                                      f"{locales[0]}-02-skills.png")
                            record["frames"].append(frame)
                    else:
                        request(inbox, "item")
                        time.sleep(2)
                    for locale in ([] if args.story_screens else locales):
                        request(inbox, "locale " + catalog[locale])
                        if args.probe_font:
                            font_path = "Z:" + str(args.probe_font.resolve()).replace("/", "\\")
                            request(inbox, "probe-font " + font_path)
                        if args.probe_bundled_font:
                            request(inbox, "probe-bundled-font " + args.probe_bundled_font)
                        if locale in system_fonts:
                            request(inbox, "probe-system-font " + system_fonts[locale])
                        time.sleep(1)
                        state = request(inbox, "sort-state")
                        require("storage active=True wordmark hidden=True icon centered=True" in state, state)
                        record["frames"].append(capture_frame(
                            inbox, output, "capture-inventory", locale, f"{locale}-02-inventory.png"))
                        request(inbox, "item-detail")
                        time.sleep(1)
                        record["frames"].append(capture_frame(
                            inbox, output, "capture-tooltip", locale, f"{locale}-01-item-tooltip.png"))
        except (Exception, KeyboardInterrupt) as error:
            errors.append(str(error))
        finally:
            if process is not None:
                try:
                    if game_processes(marker) and (inbox / "ready").is_file() and not (inbox / "request").exists():
                        request(inbox, "quit")
                except (RuntimeError, TimeoutError) as error:
                    errors.append(f"Graceful exit: {error}")
                if game_processes(marker):
                    try:
                        wait_for(lambda: not game_processes(marker), 8, "Capture process is still running")
                    except TimeoutError:
                        for pid in game_processes(marker):
                            os.kill(pid, signal.SIGTERM)
                try:
                    wait_for(lambda: not game_processes(marker), 10, "Capture process did not stop")
                except TimeoutError as error:
                    errors.append(str(error))
            try:
                require(not game_processes(), "A game process is still running")
                if installed_helper.exists():
                    require(digest(installed_helper) == helper_sha, "Installed capture helper changed during this run")
                    installed_helper.unlink()
                if inbox.exists():
                    shutil.move(inbox, evidence / (run_tag + "-native"))
                config.write_bytes(original_config)
                for path in file_snapshot(settings).keys() - initial_settings.keys():
                    require(path == "settings.json", f"Unexpected settings output: {path}")
                    shutil.move(settings / path, work / "generated-settings.json")
                for path, original_hash in initial_settings.items():
                    current = settings / path
                    if not current.is_file() or digest(current) != original_hash:
                        current.parent.mkdir(parents=True, exist_ok=True)
                        shutil.copy2(backup / path, current)
                require(file_snapshot(settings) == initial_settings and config.read_bytes() == original_config,
                        "Settings did not restore")
                require(file_snapshot(profiles) == before_profiles, "Character save files changed")
                require(all(digest(asset_root / name) == value for name, value in protected.items()),
                        "Protected game assets changed")
                record["restoration"] = "verified"
            except (OSError, RuntimeError) as error:
                errors.append(f"Restoration: {error}")
                if backup.exists():
                    shutil.copytree(backup, evidence / (run_tag + "-settings-backup"))
            record["errors"] = errors
            receipt.write_text(json.dumps(record, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    if errors:
        raise RuntimeError(f"{'; '.join(errors)}. Receipt: {receipt}")
    if record.get("sceneFailures"):
        raise RuntimeError(f"{len(record['sceneFailures'])} scene failures. Receipt: {receipt}")
    print(f"{len(record['frames'])} frames. Receipt: {receipt}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("game", "wine", "package", "helper", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--bottle", default="Steam")
    parser.add_argument("--locales", nargs="+")
    parser.add_argument("--story-screens", nargs="?", choices=("all", "journal", "corrections", "world-corrections", "batch", "selection", "creation-tabs", "settings-audit", "gameplay-audit", "gameplay-matrix"), const="all",
                        help="Capture the story set, the journal, or the revised skills, settings and journal frames")
    parser.add_argument("--batch-repair", type=Path, help="JSON object from locale code to requested scene slots")
    parser.add_argument("--creation-tab", choices=("color", "head", "body", "trait", "randomize"))
    parser.add_argument("--gameplay-remaining", action="store_true", help="Resume gameplay audit from inventory and NPC services")
    parser.add_argument("--gameplay-services-only", action="store_true", help="Replay original NPC dialogue branches")
    parser.add_argument("--gameplay-quit-only", action="store_true", help="Verify only the save-and-quit window in the gameplay matrix")
    parser.add_argument("--gameplay-service", nargs="+",
                        choices=("npc-quest-list", "storage", "merchant", "enchanter", "vanity-mirror",
                                 "waypoints", "dungeon-entry", "merchant-equipment", "merchant-materials"))
    fonts = parser.add_mutually_exclusive_group()
    fonts.add_argument("--probe-font", type=Path)
    fonts.add_argument("--probe-bundled-font")
    fonts.add_argument("--probe-system-font", nargs=2, action="append", metavar=("LOCALE", "FAMILY"))
    run(parser.parse_args())

"""Build the ATLYSS 0.1.1 compatibility repair from the verified site release."""

import argparse
import hashlib
import json
import re
import runpy
import subprocess
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

BASE_SHA256 = "1b08672a7ecaef8d7273c2d1bd8a4893b6f55fe46012215099f6625f30aa55ff"
ENGINE_SHA256 = "099885fa8e191e6d039b7513f6096e2beb27467ec2b54cad7a66a8b26b844f5d"
ROOT = Path(__file__).resolve().parents[1]
REPOSITORY = "https://github.com/Master1C8/atlyss-localization"
VERSION = "0.1.1"
PROVENANCE = "vnrevival-release.json"
GAME_ASSEMBLY_SHA256 = "f7bac6d658923c85908fd207ba83665659c727fe6e43aa8b1037521089e72d52"
REGION_KEYS = {"MAP_REGION_TAG_AMMAGONS_HUT", "MAP_REGION_TAG_CRESCENT_COVE", "MAP_REGION_TAG_CHAPEL_OF_THE_ELDERS"}
LANGUAGES = "BepInEx/plugins/VNRevival.ATLYSS.Languages/"
LOADER = "BepInEx/plugins/VNRevival.ATLYSS.Localyssation/"
ENGINE = LOADER + "Localyssation.dll"
LOCALES = "ar bg cs de el es es-419 fa fil fr he hi hu id it ja ko nl pl pt-BR ro ru sr sw th tr uk vi zh zh-TW".split()
HOMEBREWERY_CONTROL_KEYS = {
    "Show Off": "VNREVIVAL_HOMEBREWERY_SHOW_ITEM",
    "Homebrewery?": "VNREVIVAL_HOMEBREWERY_SKRIT_SHOP",
    "Hgamblingery?": "VNREVIVAL_HOMEBREWERY_SKRIT_SHOP_RARE",
}

# Route the existing reviewed translations through the repaired engine hooks.
ALIASES = {
    "QUEST_LOG_FULL": "VNREVIVAL_LITERAL_100665534_267",
    "QUEST_LOG_FULL_ACCEPT": "VNREVIVAL_LITERAL_100667485_35",
    "ALREADY_ON_THIS_QUEST": "VNREVIVAL_LITERAL_100667485_60",
    "LOBBY_FULL": "VNREVIVAL_LITERAL_100666677_475",
    "LOBBY_PASSWORD_LOBBY": "VNREVIVAL_LITERAL_100666677_585",
    "LOBBY_JOIN_FRIEND": "VNREVIVAL_LITERAL_100666677_620",
    "LOBBY_DIFFERENT_VERSION": "VNREVIVAL_LITERAL_100666677_664",
    "LOBBY_INVALID": "VNREVIVAL_LITERAL_100666677_693",
    "UNTITLED_LOBBY": "VNREVIVAL_LITERAL_100666638_24",
    "SKILL_TOOLTIP_DESCRIPTOR_CONDITION_CANCEL_ON_HIT": "VNREVIVAL_LITERAL_100666246_382",
    "CHAT_BEHAVIOUR_DISABLE_PARTY_CHANNEL_MESSAGE": "VNREVIVAL_LITERAL_100666468_9",
    "CHAT_BEHAVIOUR_ENABLE_PARTY_CHANNEL_MESSAGE": "VNREVIVAL_LITERAL_100666468_22",
    "CHAT_BEHAVIOUR_GLOBAL_CHANNEL_DISABLED": "VNREVIVAL_LITERAL_100666483_455",
    "CHAT_BEHAVIOUR_PARTY_CHANNEL_DISABLED": "VNREVIVAL_LITERAL_100666483_475",
    "CHAT_BEHAVIOUR_ROOM_CHANNEL_DISABLED": "VNREVIVAL_LITERAL_100666483_495",
}

# These patched methods are covered by the compatibility loader or the
# quest-error display hook. Applying a second literal transpiler would
# compete for the same instructions.
REPLACED_METHODS = {
    100665534, 100666246, 100666468, 100666483, 100666638, 100666677, 100667485,
}


def read_locale_labels(filename, keys):
    labels = json.loads((ROOT / "localization" / filename).read_text(encoding="utf-8"))
    if set(labels) != set(LOCALES) or any(
        set(rows) != keys or not all(isinstance(value, str) and value.strip() for value in rows.values())
        for rows in labels.values()
    ):
        raise ValueError(f"{filename}: expected the complete set of labels for all released locales.")
    return labels


def add_aliases(contents, locale, overrides):
    text = contents.decode("utf-8")
    translations = {}
    for line in text.splitlines():
        key, value = map(json.loads, line.split(": ", 1))
        if key in translations:
            raise ValueError(f"{locale}: duplicate translation key {key}")
        translations[key] = value
    additions = []
    if any(key in translations and translations[key] != value for key, value in overrides.items()):
        translations.update(overrides)
        lines = [f"{json.dumps(key)}: {json.dumps(value)}" for key, value in translations.items()]
        text = "\n".join(lines) + "\n"
    else:
        for key, value in overrides.items():
            if key not in translations:
                translations[key] = value
                additions.append(f"{json.dumps(key)}: {json.dumps(value)}\n")
    for key, original in ALIASES.items():
        value = translations[original]
        if key in translations:
            if translations[key] != value:
                raise ValueError(f"{locale}: incompatible value for {key}")
        else:
            additions.append(f"{json.dumps(key)}: {json.dumps(value)}\n")
    return (text.rstrip("\n") + "\n" + "".join(additions)).encode()


def release_provenance(version):
    def git(*arguments):
        return subprocess.check_output(["git", *arguments], cwd=ROOT, text=True).strip()

    if git("status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Build the site archive from a clean committed checkout.")
    if git("remote", "get-url", "origin").removesuffix(".git") != REPOSITORY:
        raise ValueError("The configured origin does not match the release repository.")
    return {
        "schemaVersion": 1,
        "gameSlug": "atlyss",
        "platform": "windows",
        "version": version,
        "repositoryUrl": REPOSITORY,
        "sourceCommit": git("rev-parse", "HEAD"),
        "sourceTreeClean": True,
    }


def homebrewery_control_overrides(catalog):
    return {
        HOMEBREWERY_CONTROL_KEYS[row["source"]]: row["target"] for row in catalog["strings"]["ui"]
        if row["source"] in HOMEBREWERY_CONTROL_KEYS
    }


def build(base, engine, adapter, output, site_release=False, update_worker=None, release_version=VERSION):
    if not re.fullmatch(r"(0|[1-9][0-9]{0,5})(\.(0|[1-9][0-9]{0,5})){2}", release_version):
        raise ValueError("Expected a three-component numeric release version.")
    newer = tuple(map(int, release_version.split('.'))) > (0, 1, 1)
    if bool(update_worker) != newer or release_version != VERSION and not newer:
        raise ValueError("Packages with auto-update require its worker and a version newer than 0.1.1.")
    provenance = release_provenance(release_version) if site_release else None
    if hashlib.sha256(base.read_bytes()).hexdigest() != BASE_SHA256:
        raise ValueError("Expected the verified VN Revival 0.1.1 site ZIP.")
    with ZipFile(base) as archive:
        files = {item.filename: archive.read(item) for item in archive.infolist()}
    if json.loads(files["manifest.json"])["version_number"] != VERSION:
        raise ValueError("Unexpected release version.")
    # The old provenance describes the original archive. Reattach exact
    # build provenance only when preparing a new publication.
    del files[PROVENANCE]
    engine_contents = engine.read_bytes()
    if hashlib.sha256(engine_contents).hexdigest() != ENGINE_SHA256:
        raise ValueError("Expected the compatibility build of the bundled Localyssation DLL.")
    files[ENGINE] = engine_contents
    files[LANGUAGES + "VNRevival.Atlyss.Ui.dll"] = adapter.read_bytes()
    homebrewery = ROOT / "localization/ru/homebrewery-4.7.13.json"
    files[LANGUAGES + "homebrewery-ru.json"] = homebrewery.read_bytes()
    catalogs = ROOT / "localization/homebrewery"
    localized_catalogs = [(locale, catalogs / f"homebrewery-{locale}.json") for locale in LOCALES if locale != "ru"]
    homebrewery_controls = {}
    if any(path.is_file() for _, path in localized_catalogs):
        stock = json.loads(files[LANGUAGES + "homebrewery-ru.json"])
        validate_locale = runpy.run_path(str(ROOT / "tools/verify_homebrewery_ru.py"))["validate_locale"]
        for locale, path in localized_catalogs:
            if path.is_file():
                content = path.read_bytes()
                catalog = json.loads(content)
                validate_locale(stock, catalog, locale)
                files[LANGUAGES + path.name] = content
                homebrewery_controls[locale] = homebrewery_control_overrides(catalog)
    bindings_file = LANGUAGES + "static-ui.json"
    bindings = json.loads(files[bindings_file])
    if not REPLACED_METHODS <= {entry["token"] for entry in bindings["managed"]}:
        raise ValueError("Missing original managed bindings.")
    bindings["managed"] = [entry for entry in bindings["managed"] if entry["token"] not in REPLACED_METHODS]
    files[bindings_file] = json.dumps(bindings, ensure_ascii=False, separators=(",", ":")).encode()
    transmog = {
        entry["key"]: "Сменить вид" for entry in bindings["bindings"]
        if entry["stock"] == "Transmogrify"
        and ("/" + entry["path"]).endswith("/_itemPromptWindow/_backdrop/_button_transmogrify/Text (Legacy)")
    }
    if not transmog:
        raise ValueError("Missing original item prompt bindings.")
    transmog["TAB_MENU_CELL_ITEMS_PROMPT_BUTTON_TRANSMOGRIFY"] = "Сменить вид"
    russian_overrides = {
        **transmog,
        "MAP_REGION_TAG_CRESCENT_GROVE": "Полулунная роща",
        "MAP_REGION_TAG_REDWOUD": "Редвуд",
        "MAP_REGION_TAG_SANCTUM_CATACOMBS": "Катакомбы Санктума",
        "VNREVIVAL_QUEST_COMPLETION_NOTICE": "{0} — выполнено!",
        "VNREVIVAL_QUEST_ABANDON_NOTICE": "Отказ от задания: {0}.",
    }
    region_labels = read_locale_labels("map-region-labels.json", REGION_KEYS)
    homebrewery_labels = read_locale_labels("homebrewery-menu-labels.json", set(HOMEBREWERY_CONTROL_KEYS.values()))
    for locale in LOCALES:
        prefix = f"{LANGUAGES}{locale}/"
        if json.loads(files[prefix + "localyssationLanguage.json"])["code"] != f"{locale}-vnrevival":
            raise ValueError(f"Unexpected locale descriptor for {locale}.")
        name = prefix + f"strings.{locale}-vnrevival.yml"
        overrides = {**region_labels[locale], **homebrewery_labels[locale], **homebrewery_controls.get(locale, {})}
        if locale == "ru":
            overrides = {**overrides, **russian_overrides}
        files[name] = add_aliases(files[name], locale, overrides)
    notice = ("\n\nThe bundled Localyssation 2.4.4 DLL includes VN Revival compatibility "
              "changes for Steam build 21474249. See `installer/localyssation-compat` "
              "in the VN Revival source repository.\n").encode()
    files["THIRD_PARTY_NOTICES.md"] += notice
    if update_worker is not None:
        worker = update_worker.read_bytes()
        if worker[:2] != b"MZ" or len(worker) > 70 * 1024 * 1024:
            raise ValueError("Expected a Windows update worker.")
        files[LANGUAGES + "VNRevival.Atlyss.Update.exe"] = worker
        inventory = {kind + "/" + name[len(prefix):]: hashlib.sha256(contents).hexdigest()
                     for kind, prefix in (("languages", LANGUAGES), ("loader", LOADER))
                     for name, contents in files.items() if name.startswith(prefix)}
        marker = {"schemaVersion": 1, "version": release_version,
                  "gameAssemblySha256": GAME_ASSEMBLY_SHA256, "files": inventory}
        files[LANGUAGES + "release-update.json"] = (json.dumps(marker, indent=2) + "\n").encode()
        manifest = json.loads(files["manifest.json"])
        manifest["version_number"] = release_version
        files["manifest.json"] = (json.dumps(manifest, indent=2) + "\n").encode()
        files["README.md"] += (
            b"\n## Automatic updates from VN Revival\n\n"
            b"After the first import, the mod checks VN Revival for newer compatible releases. "
            b"It verifies and installs updates after ATLYSS closes. "
            b"Set `[Updates] Automatic = false` in `BepInEx/config/fun.vnrevival.atlyss.static-text.cfg` "
            b"to turn automatic updates off.\n"
        )
    if provenance is not None:
        if provenance != release_provenance(release_version):
            raise ValueError("The checkout changed while preparing the release.")
        files[PROVENANCE] = (json.dumps(provenance, indent=2) + "\n").encode()
    with ZipFile(output, "x") as archive:
        for name, contents in sorted(files.items()):
            archive.writestr(ZipInfo(name), contents, ZIP_DEFLATED, 9)
    with ZipFile(output) as archive:
        if archive.testzip() is not None:
            raise ValueError("Generated archive failed integrity verification.")
    print(f"{len(LOCALES)} locales, SHA-256 {hashlib.sha256(output.read_bytes()).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("base", type=Path)
    parser.add_argument("engine", type=Path)
    parser.add_argument("adapter", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--site-release", action="store_true", help="Record clean Git provenance for VN Revival.")
    parser.add_argument("--update-worker", type=Path)
    parser.add_argument("--release-version", default=VERSION)
    args = parser.parse_args()
    build(args.base, args.engine, args.adapter, args.output, args.site_release, args.update_worker, args.release_version)

"""Build the ATLYSS Thunderstore package using the published Alhenix dependency."""

import argparse
import hashlib
import json
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

INPUT_SHA256 = "b03d0d07b36e74d77cc20138a6e81a931a4ac47478af9511a66006dfa1c0c4d9"
VERSION = "0.1.3"
LOCALES = "ar bg cs de el es es-419 fa fil fr he hi hu id it ja ko nl pl pt-BR ro ru sr sw th tr uk vi zh zh-TW".split()
LANGUAGES = "BepInEx/plugins/VNRevival.ATLYSS.Languages/"
OLD_ENGINE = "BepInEx/plugins/VNRevival.ATLYSS.Localyssation/"
ENGINE_DEPENDENCY = "Alhenix-localyssationESLA-2.0.5"
ENGINE_URL = "https://thunderstore.io/c/atlyss/p/Alhenix/localyssationESLA/"
ENGINE_KEYS = {
    "INTRO_DIALOG_LINE_1": ("VNREVIVAL_LITERAL_100664504_165",),
    "INTRO_DIALOG_LINE_2": ("VNREVIVAL_LITERAL_100664504_423",),
    "INTRO_DIALOG_LINE_3": ("VNREVIVAL_LITERAL_100664504_665",),
    "ERROR_VENDOR_DOESNT_BUY": ("VNREVIVAL_LITERAL_100665571_96", "VNREVIVAL_LITERAL_100665571_107"),
    "ERROR_NO_VALUE": ("VNREVIVAL_LITERAL_100665571_150",),
    "ERROR_VENDOR_DOESNT_WANT": ("VNREVIVAL_LITERAL_100665571_161",),
    "WHO_LIST_HOST": ("VNREVIVAL_LITERAL_100666001_437",),
    "CHARACTER_SELECT_FILE_NUMBER_FORMAT": ("VNREVIVAL_LITERAL_100666108_30",),
    "PLAYER_NAMETAG_PREFIX_HOST": ("VNREVIVAL_LITERAL_100666776_81",),
    "PLAYER_NAMETAG_SUFFIX_AFK": ("VNREVIVAL_LITERAL_100666776_174",),
    "FEEDBACK_PICKUP_ITEM_FORMAT": ("VNREVIVAL_LITERAL_100667248_157",),
}


def replace_once(text, original, updated):
    if text.count(original) != 1:
        raise ValueError(f"Unexpected base documentation: {original!r}")
    return text.replace(original, updated, 1)


def add_engine_keys(contents, locale):
    text = contents.decode("utf-8")
    translations = {}
    for line in text.splitlines():
        key, value = line.split(": ", 1)
        key = json.loads(key)
        if key in translations:
            raise ValueError(f"{locale}: duplicate translation key {key}")
        translations[key] = json.loads(value)

    additions = []
    for key, source_keys in ENGINE_KEYS.items():
        values = {translations[source] for source in source_keys}
        if len(values) != 1:
            raise ValueError(f"{locale}: source translations disagree for {key}")
        value = values.pop()
        if key in translations:
            if translations[key] != value:
                raise ValueError(f"{locale}: existing translation differs for {key}")
        else:
            additions.append(f"{json.dumps(key)}: {json.dumps(value)}\n")
    return (text.rstrip("\n") + "\n" + "".join(additions)).encode("utf-8")


def build(source_path, output_path, ui_adapter):
    if hashlib.sha256(source_path.read_bytes()).hexdigest() != INPUT_SHA256:
        raise ValueError("Input must be the verified Thunderstore 0.1.1 ZIP.")
    with ZipFile(source_path) as previous:
        files = {name: previous.read(name) for name in previous.namelist() if not name.startswith(OLD_ENGINE)}

    manifest = json.loads(files["manifest.json"])
    manifest["version_number"] = VERSION
    manifest["dependencies"] = [ENGINE_DEPENDENCY]
    files["manifest.json"] = (json.dumps(manifest, indent=2) + "\n").encode("utf-8")

    readme = files["README.md"].decode("utf-8")
    readme = replace_once(readme,
        "3. After a local ZIP import, install **BepInExPack 5.4.2305** and **EasySettings 1.2.1** from the manager's **Online** tab if they are missing. A local import installs the ZIP itself.",
        "3. For a local ZIP import, first install **localyssationESLA 2.0.5 by Alhenix** with its dependencies from **Online**. The Thunderstore installation resolves this dependency automatically.")
    readme = replace_once(readme,
        "and select your **Language**. The selection is saved to your profile.",
        "and select your **Language**. Click **Apply** to save the selection to this profile.")
    readme = replace_once(readme,
        "- Localyssation **2.4.4** from Desperaski is included. Use a single Localyssation installation per profile. Other translation packages that bundle their own copy can conflict.",
        f"- Localyssation is provided by [Grupo Alhénix's package 2.0.5]({ENGINE_URL}). Choose `español latinoamericano` for the VN Revival Latin American Spanish translation. Use a single Localyssation installation per profile.")
    readme = replace_once(readme,
        "Localyssation was created by TheMysticSword, maintained by Sally's Workshop and NumAniCloud, and forked by Desperaski. Third-party notices and the corresponding FriBidi source are included with the package. [Localyssation 2.4.4](https://github.com/Desperaski/Localyssation/releases/tag/v2.4.4)",
        f"Localyssation was created by TheMysticSword and maintained by Sally's Workshop and NumAniCloud. Thanks to Grupo Alhénix for the compatible Thunderstore fork. Third-party notices and the corresponding FriBidi source are included. [Localyssation by Grupo Alhénix]({ENGINE_URL})\n\n[VN Revival source code](https://github.com/Master1C8/atlyss-localization)")
    files["README.md"] = readme.encode("utf-8")

    notices = files["THIRD_PARTY_NOTICES.md"].decode("utf-8")
    for prefix in ("| Localyssation (", "| YamlDotNet ", "| GNU Unifont,", "GNU Unifont ©", "- [Localyssation 2.4.4]", "- [YamlDotNet 17.0.1]"):
        lines = notices.splitlines(keepends=True)
        matches = [line for line in lines if line.startswith(prefix)]
        if len(matches) != 1:
            raise ValueError(f"Missing or duplicate third-party notice: {prefix}")
        notices = notices.replace(matches[0], "", 1)
    notices = replace_once(notices, "\n\n\n## FriBidi", f"\n\nThe separate [Alhenix package]({ENGINE_URL}) supplies the Localyssation runtime and its dependencies.\n\n## FriBidi")
    files["THIRD_PARTY_NOTICES.md"] = notices.encode("utf-8")
    changelog = files["CHANGELOG.md"].decode("utf-8")
    files["CHANGELOG.md"] = (
        f"# {VERSION}\n\n"
        "- Keep character selection button captions clear of controller icons.\n\n"
        "# 0.1.2\n\n"
        "- Use the published Alhenix Localyssation package as a dependency.\n"
        "- Include all 30 VN Revival translations in one package.\n\n"
        + changelog
    ).encode("utf-8")

    files[f"{LANGUAGES}VNRevival.Atlyss.Ui.dll"] = ui_adapter.read_bytes()
    for locale in LOCALES:
        folder = f"{LANGUAGES}{locale}/"
        assert json.loads(files[folder + "localyssationLanguage.json"])["code"] == f"{locale}-vnrevival"
        filename = folder + f"strings.{locale}-vnrevival.yml"
        files[filename] = add_engine_keys(files[filename], locale)
    assert sum(name.endswith("/localyssationLanguage.json") for name in files) == len(LOCALES)
    assert all(not name.endswith(("Localyssation.dll", "YamlDotNet.dll", "unifont.fontbundle")) for name in files)
    with ZipFile(output_path, "x") as output:
        for name, content in sorted(files.items()):
            output.writestr(ZipInfo(name), content, ZIP_DEFLATED, 9)
    with ZipFile(output_path) as output:
        assert output.testzip() is None
        assert len(output.namelist()) == len(files)
        assert all(output.read(name) == content for name, content in files.items())
    print(f"{output_path}: {len(files)} files, {len(LOCALES)} locales, {hashlib.sha256(output_path.read_bytes()).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("previous_package", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--ui-adapter", required=True, type=Path)
    args = parser.parse_args()
    build(args.previous_package, args.output, args.ui_adapter)

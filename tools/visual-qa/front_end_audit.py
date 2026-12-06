"""Capture repeatable main menu, settings, and character screens for each locale."""

from functools import partial
import time


def frame(capture, inbox, output, record, locale, command, scene):
    image = capture(inbox, output, command, locale, f"{locale}-{scene}.png")
    record["frames"].append(image)
    record.setdefault("frontEndChecks", {}).setdefault(locale, {})[scene] = image["runtime"]


def network(inbox, output, locales, catalog, record, *, request, capture, check_types=False):
    request(inbox, "gameplay-multiplayer-open")
    host = request(inbox, "network-ui-host-open")
    record["networkHostEntry"] = host
    if host.endswith("unavailable in this session"):
        request(inbox, "gameplay-multiplayer-back")
    else:
        if host.endswith("disclaimer opened"):
            if not check_types:
                for locale in locales:
                    request(inbox, "locale " + catalog[locale], timeout=100)
                    time.sleep(0.6)
                    frame(capture, inbox, output, record, locale, "network-ui-disclaimer-frame",
                          "qa-multiplayer-disclaimer")
            request(inbox, "network-ui-disclaimer-continue")
        for locale in locales:
            request(inbox, "locale " + catalog[locale], timeout=100)
            if check_types:
                for index in range(3):
                    request(inbox, f"network-ui-host-type {index}")
                    time.sleep(0.65)
                    frame(capture, inbox, output, record, locale, "network-ui-host-type-frame",
                          f"qa-multiplayer-host-form-{index}")
            else:
                time.sleep(0.65)
                frame(capture, inbox, output, record, locale, "network-ui-host-frame", "qa-multiplayer-host-form")
        request(inbox, "network-ui-host-close")


def menus(inbox, output, locales, catalog, record, *, request, capture):
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        frame(capture, inbox, output, record, locale, "scene-menu", "03-main-menu")
        request(inbox, "gameplay-multiplayer-open")
        time.sleep(0.7)
        frame(capture, inbox, output, record, locale, "gameplay-multiplayer-check", "qa-multiplayer-menu")
        request(inbox, "gameplay-multiplayer-back")

    network(inbox, output, locales, catalog, record, request=request, capture=capture)
    settings(inbox, output, locales, catalog, record, request=request, capture=capture)


def lobby_finder(inbox, output, locales, catalog, record, *, request, capture):
    request(inbox, "network-ui-finder-open")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        for option in range(3):
            request(inbox, f"network-ui-finder-filter {option}")
            time.sleep(0.65)
            frame(capture, inbox, output, record, locale, "network-ui-finder-frame",
                  f"qa-multiplayer-lobby-filter-{option}")
        request(inbox, "network-ui-finder-password")
        time.sleep(0.65)
        frame(capture, inbox, output, record, locale, "network-ui-finder-password-frame",
              "qa-multiplayer-lobby-password")
        request(inbox, "network-ui-finder-password-close")
    request(inbox, "network-ui-finder-close")


def settings(inbox, output, locales, catalog, record, *, request, capture, locale_check=False):
    request(inbox, "settings-audit-open")
    for locale in locales:
        request(inbox, "settings-audit-language " + catalog[locale], timeout=100)
        for tab, name in enumerate(("video", "audio", "input", "network")):
            if locale_check and tab == 1:
                continue
            for page in range(1 if locale_check else 3):
                request(inbox, f"settings-audit-open-{tab}-{page}")
                time.sleep(0.6)
                frame(capture, inbox, output, record, locale,
                      f"settings-audit-layout-{tab}-{page}", f"settings-{name}-{page}")
            if tab == 2 and not locale_check:
                request(inbox, "settings-audit-bind-open")
                time.sleep(0.65)
                frame(capture, inbox, output, record, locale, "settings-audit-bind-frame", "settings-keybind-listening")
                request(inbox, "settings-audit-bind-cancel")
                strafe_options(inbox, output, record, locale, request=request, capture=capture)
        if locale_check:
            continue
        request(inbox, "settings-audit-picker-open")
        time.sleep(0.65)
        request(inbox, "settings-audit-picker-focus")
        time.sleep(0.6)
        frame(capture, inbox, output, record, locale, "settings-audit-picker-frame", "settings-language-picker")
        if "pickerChecks" not in record:
            checks = record["pickerChecks"] = []
            for option in range(len(catalog) + 1):
                request(inbox, f"settings-audit-picker-position-{option}")
                try:
                    result = request(inbox, f"settings-audit-picker-option-{option}")
                except RuntimeError as error:
                    result = str(error).splitlines()[0]
                checks.append(result)
        request(inbox, "settings-audit-picker-close")
    request(inbox, "scene-close-audio")


def picker_detail(inbox, output, locales, catalog, record, *, request, capture, size):
    capture = partial(capture, size=size)
    request(inbox, "settings-audit-open")
    for locale in locales:
        request(inbox, "settings-audit-language " + catalog[locale], timeout=100)
        request(inbox, "settings-audit-picker-open")
        time.sleep(0.65)
        request(inbox, "settings-audit-picker-focus")
        time.sleep(0.6)
        frame(capture, inbox, output, record, locale, "settings-audit-picker-frame",
              "settings-language-picker")
        request(inbox, "settings-audit-picker-close")
    request(inbox, "scene-close-audio")


def strafe_options(inbox, output, record, locale, *, request, capture):
    request(inbox, "settings-audit-strafe-open")
    time.sleep(0.65)
    frame(capture, inbox, output, record, locale, "settings-audit-strafe-frame", "settings-strafe-options")
    request(inbox, "settings-audit-strafe-close")


def strafe_settings(inbox, output, locales, catalog, record, *, request, capture):
    record["inputCaptions"] = {}
    request(inbox, "settings-audit-open")
    for locale in locales:
        request(inbox, "settings-audit-language " + catalog[locale], timeout=100)
        request(inbox, "settings-audit-open-2-1")
        time.sleep(0.65)
        record["inputCaptions"][locale] = request(inbox, "settings-audit-check-2-1")
        strafe_options(inbox, output, record, locale, request=request, capture=capture)
    request(inbox, "scene-close-audio")


def characters(inbox, output, locales, catalog, record, *, request, capture, status):
    request(inbox, "open-selection", timeout=100)
    status(inbox, "CharacterSelect player=none", 75)
    status(inbox, "creationReady=True", 45)
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        frame(capture, inbox, output, record, locale, "scene-character-selection", "character-selection")
    request(inbox, "select-empty", timeout=100)
    status(inbox, "CharacterCreation player=none", 60)
    request(inbox, "imp", timeout=50)
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        frame(capture, inbox, output, record, locale, "scene-character", "05-character-creation")
        for tab, name in enumerate(("color", "head", "body", "trait", "randomize")):
            address = tab if tab < 4 else name
            request(inbox, f"tab-open-{address}")
            time.sleep(0.6)
            frame(capture, inbox, output, record, locale, f"tab-frame-{address}", f"creation-{name}")
            if name == "randomize":
                request(inbox, "tab-cancel-randomize")


def occupied_character(inbox, output, locales, catalog, record, *, request, capture, status):
    request(inbox, "open-selection")
    status(inbox, "creationReady=True", 45)
    request(inbox, "select-empty")
    status(inbox, "CharacterCreation player=none", 45)
    request(inbox, "imp")
    request(inbox, "start-test")
    request(inbox, "create-test")
    status(inbox, "CharacterSelect player=none test=True", 60)
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        for action, command, name in (
            ("page", "page", "character-next-page"),
            ("test-slot", "occupied", "character-occupied-slot"),
            ("delete-open", "delete", "character-delete-confirmation"),
        ):
            request(inbox, f"selection-audit-{action}")
            time.sleep(0.65)
            frame(capture, inbox, output, record, locale, f"selection-audit-{command}-frame", f"qa-{name}")
        request(inbox, "selection-audit-delete-close")

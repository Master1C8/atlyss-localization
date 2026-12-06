"""Recheck changed ATLYSS surfaces on the disposable native-game profile."""

import time


def capture_menu_panels(inbox, take, request, selected=None):
    for tab, name in ((0, "pause"), (1, "character-stats"), (3, "inventory"),
                      (4, "empty-journal"), (5, "players")):
        if selected is not None and name != selected:
            continue
        request(inbox, f"gameplay-tab {tab}")
        time.sleep(0.65)
        take(name, f"gameplay-title-frame {tab} {name}")


def panel_matrix(inbox, output, locales, catalog, record, *, request, capture, selected=None):
    for locale in locales:
        request(inbox, "scene-reset")
        request(inbox, "locale " + catalog[locale], timeout=100)

        def take(scene, command):
            frame = capture(inbox, output, command, locale, f"{locale}-qa-{scene}.png")
            record["frames"].append(frame)
            if "heading overlaps emblem" in frame["runtime"]:
                raise RuntimeError(frame["runtime"])

        capture_menu_panels(inbox, take, request, selected)
    request(inbox, "scene-reset")


def open_service(inbox, service, *, request, wait_for):
    request(inbox, "gameplay-service " + service)

    def ready():
        result = request(inbox, "gameplay-service-state")
        if result.endswith(": " + service.split()[0]):
            return True
        request(inbox, "gameplay-service-reveal")
        return False

    wait_for(ready, 22, f"Stock dialogue did not open {service}")


def open_mirror(inbox, *, request, wait_for, take, check_colors=False):
    request(inbox, "travel-vanity-dialog")
    request(inbox, "gameplay-service-reveal")
    wait_for(lambda: request(inbox, "travel-vanity-state").endswith(": choices open"),
             15, "Mirror repeat-visit choices did not appear")
    take("vanity-choices", "travel-vanity-choices-frame")
    request(inbox, "travel-vanity-choice")
    request(inbox, "gameplay-service-reveal")
    wait_for(lambda: request(inbox, "travel-vanity-state").endswith(": mirror open"),
             15, "Mirror did not reveal its stock service line")
    proof = request(inbox, "travel-vanity-language")
    for tab in (0, 1, 2):
        request(inbox, f"extended-vanity-tab {tab}")
        time.sleep(0.65)
        if tab == 0 and check_colors:
            request(inbox, "extended-vanity-color-bounds")
        take(f"vanity-tab-{tab}", f"extended-vanity-check {tab}")
    return proof


def mirror_matrix(inbox, output, locales, catalog, record, *, request, wait_for, capture, headings=False):
    checks = record.setdefault("mirrorAudit", {})
    for locale in locales:
        request(inbox, "scene-reset")
        request(inbox, "locale " + catalog[locale], timeout=100)

        def take(scene, command):
            record["frames"].append(capture(inbox, output, command, locale, f"{locale}-qa-{scene}.png"))

        if headings:
            capture_menu_panels(inbox, take, request)
            request(inbox, "scene-open-skills")
            request(inbox, "scene-select-skill")
            time.sleep(0.65)
            record["frames"].append(capture(inbox, output, "scene-skills", locale, f"{locale}-02-skill-recall.png"))
            request(inbox, "scene-reset")
        checks[locale] = open_mirror(inbox, request=request, wait_for=wait_for, take=take, check_colors=True)
        request(inbox, "scene-reset")


def journal_matrix(inbox, output, locales, catalog, record, *, request, capture):
    for locale in locales:
        request(inbox, "scene-reset")
        request(inbox, "gameplay-reset-quest")
        request(inbox, "locale " + catalog[locale], timeout=100)
        request(inbox, "scene-open-dialogue")
        request(inbox, "scene-open-journal")
        time.sleep(1)
        request(inbox, "gameplay-journal-select-active")
        for position in ("top", "middle", "bottom"):
            status = request(inbox, f"gameplay-journal-scroll-position {position}")
            if position != "top" and status.endswith(": all details fit in the journal"):
                break
            time.sleep(0.5)
            record["frames"].append(capture(inbox, output, f"gameplay-journal-position-frame {position}",
                                            locale, f"{locale}-qa-quest-journal-{position}.png"))
    request(inbox, "scene-reset")


def skill_matrix(inbox, output, locales, catalog, record, *, request, capture):
    for locale in locales:
        request(inbox, "scene-reset")
        request(inbox, "locale " + catalog[locale], timeout=100)
        request(inbox, "scene-open-skills")
        request(inbox, "scene-select-skill")
        time.sleep(0.65)
        record["frames"].append(capture(inbox, output, "scene-skills-audit",
                                        locale, f"{locale}-qa-skill-recall.png"))
    request(inbox, "scene-reset")


def recheck(inbox, output, locales, catalog, record, *, request, wait_for, capture, story):
    checks = record.setdefault("gameplayRecheck", {})
    for locale in locales:
        results = checks.setdefault(locale, {})

        def take(name, command):
            frame = capture(inbox, output, command, locale, f"{locale}-qa-{name}.png")
            record["frames"].append(frame)
            results[name] = frame["runtime"]

        request(inbox, "scene-reset")
        request(inbox, "gameplay-reset-quest")
        request(inbox, "locale " + catalog[locale], timeout=100)
        for tab, name in ((0, "pause"), (1, "character-stats"), (3, "inventory"),
                          (4, "empty-journal"), (5, "players")):
            request(inbox, f"gameplay-tab {tab}")
            time.sleep(0.7)
            take(name, f"gameplay-tab-check {tab} {name}")
        request(inbox, "scene-open-skills")
        request(inbox, "scene-select-skill")
        time.sleep(0.7)
        frame = capture(inbox, output, "scene-skills", locale, f"{locale}-02-skill-recall.png")
        record["frames"].append(frame)
        results["skill-tooltip"] = frame["runtime"]

        story(inbox, output, locale, record["frames"], quick_reveal=True, wanted={6, 7})
        request(inbox, "scene-reset")

        open_service(inbox, "QUEST", request=request, wait_for=wait_for)
        take("npc-quest-list", "gameplay-quest-selector-frame")
        request(inbox, "scene-reset")
        open_service(inbox, "SHOP CONSUMABLE", request=request, wait_for=wait_for)
        request(inbox, "gameplay-shop-filter _consumableTabButton")
        time.sleep(0.6)
        request(inbox, "gameplay-shop-prompt-edge")
        time.sleep(0.7)
        take("shop-purchase-confirmation", "gameplay-shop-prompt-frame")
        request(inbox, "scene-reset")

        results["vanity-dialogue"] = open_mirror(inbox, request=request, wait_for=wait_for, take=take, check_colors=True)
        request(inbox, "scene-reset")


def town_services(inbox, output, locales, catalog, record, *, request, wait_for, capture):
    request(inbox, "extended-town-fixture-items")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        open_service(inbox, "SHOP CONSUMABLE", request=request, wait_for=wait_for)
        request(inbox, "extended-shop-sell-open")
        time.sleep(0.65)
        record["frames"].append(capture(inbox, output, "extended-shop-sell-frame", locale,
                                        f"{locale}-qa-shop-sell-confirmation.png"))
        request(inbox, "extended-shop-sell-close")
        request(inbox, "scene-reset")
        open_service(inbox, "ENCHANT", request=request, wait_for=wait_for)
        for stat, name in enumerate(("strength", "dexterity", "mind")):
            request(inbox, f"extended-enchanter-item {stat}")
            time.sleep(0.65)
            record["frames"].append(capture(inbox, output, f"extended-enchanter-item-frame {stat}", locale,
                                            f"{locale}-qa-enchanter-{name}.png"))
        request(inbox, "scene-reset")


def item_services(inbox, output, locales, catalog, record, *, request, wait_for, capture, storage_only=False):
    request(inbox, "item-audit-seed")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        if not storage_only:
            request(inbox, "item-audit-gear-open")
            wait_for(lambda: request(inbox, "item-audit-gear-settled").endswith(": ready"),
                     20, "The stock gear tooltip buffer did not reach its steady state")
            record["frames"].append(capture(inbox, output, "item-audit-gear-frame", locale,
                                            f"{locale}-qa-gear-tooltip.png"))
        request(inbox, "scene-reset")
        open_service(inbox, "STORAGE", request=request, wait_for=wait_for)
        request(inbox, "extended-storage-tab 7")
        for case, name in (("deposit", "storage-deposit"), ("withdraw", "storage-withdraw"),
                           ("reject", "storage-rejection")):
            request(inbox, f"item-audit-storage-{case}")
            record["frames"].append(capture(inbox, output, f"item-audit-storage-{case}-frame",
                                            locale, f"{locale}-qa-{name}.png"))
        request(inbox, "scene-reset")


def prepare_network_host(inbox, *, request):
    request(inbox, "gameplay-multiplayer-open")
    result = request(inbox, "network-ui-host-open")
    if result.endswith(": disclaimer opened"):
        request(inbox, "network-ui-disclaimer-continue")
    elif not result.endswith(": host form opened"):
        raise RuntimeError(result)
    request(inbox, "network-session-prepare")


def network_host_picker(inbox, output, locales, catalog, record, *, request, capture):
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        record["frames"].append(capture(inbox, output, "network-session-selection-frame", locale,
                                        f"{locale}-qa-network-host-selection.png"))
    request(inbox, "locale " + catalog[locales[0]], timeout=100)


def network_matrix(inbox, output, locales, catalog, record, *, request, wait_for, capture, selected=None):
    record["networkSession"] = request(inbox, "network-session-check")
    surfaces = (("players", "hosted-players", "scene-reset"),
                ("chat", "chat", "network-session-chat-close"),
                ("party-preview", "peer-invite", "network-session-party-preview-close"),
                ("host-console", "host-console", "network-session-host-console-close"),
                ("disconnect-preview", "disconnect", "network-session-disconnect-preview-close"))
    if selected in ("party-controls", "party-tooltips"):
        surfaces = (("party-controls", "party-controls", "network-session-party-controls-close"),)
    elif selected == "chat":
        surfaces = (("chat", "chat", "network-session-chat-close"),)
    elif selected in ("console", "console-fresh"):
        surfaces = (("host-console", "host-console", "network-session-host-console-close"),)
    for locale in (() if selected == "arena" else locales):
        request(inbox, "scene-reset")
        request(inbox, "locale " + catalog[locale], timeout=100)
        if selected == "console-fresh":
            request(inbox, "network-session-host-console-fresh-log")
        for surface, scene, close in surfaces:
            command = "network-session-" + surface
            request(inbox, command)
            wait_for(lambda: request(inbox, command + "-state").endswith(": visible"),
                     30, "The stock network surface did not become visible")
            record["frames"].append(capture(inbox, output, command + "-frame", locale,
                                            f"{locale}-qa-network-{scene}.png"))
            if surface == "chat":
                request(inbox, "network-session-chat-enable")
                record["frames"].append(capture(inbox, output, "network-session-chat-enabled-frame", locale,
                                                f"{locale}-qa-network-chat-enabled.png"))
            if selected == "party-tooltips":
                for action in ("leader", "teleport", "leave"):
                    command = "network-session-party-tooltip-" + action
                    request(inbox, command)
                    wait_for(lambda: request(inbox, "network-session-party-tooltip-state").endswith(": visible"),
                             10, "The stock party tooltip did not become visible")
                    record["frames"].append(capture(inbox, output, command + "-frame", locale,
                                                    f"{locale}-qa-party-tooltip-{action}.png"))
            request(inbox, close)
    if selected in ("chat", "console", "console-fresh", "party-controls", "party-tooltips", "session"):
        return
    request(inbox, "network-session-arena-enter")
    wait_for(lambda: request(inbox, "network-session-arena-location").endswith(": _zone00_sanctumArena"),
             90, "The disposable private host did not arrive at Sanctum Arena")
    wait_for(lambda: request(inbox, "network-session-arena-flag-state").endswith(": active"),
             65, "The stock arena PvP countdown did not finish")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        request(inbox, "network-session-arena-banner")
        wait_for(lambda: request(inbox, "network-session-arena-banner-state").endswith(": visible"),
                 8, "The stock arena location banner did not become visible")
        record["frames"].append(capture(inbox, output, "network-session-arena-banner-frame", locale,
                                        f"{locale}-qa-map-banner-sanctum-arena.png"))


def explore(inbox, output, locales, catalog, record, *, request, wait_for, capture, scope="full"):
    checks = record.setdefault("travelAudit", {})
    forest = "Assets/Scenes/00_zone_forest"
    outer = f"{forest}/_zone00_outerSanctum.unity"
    arcwood = f"{forest}/_zone00_arcwoodPass.unity"
    catacombs = "Assets/Scenes/map_dungeon00_sanctumCatacombs.unity"
    def take(locale, scene, command):
        frame = capture(inbox, output, command, locale, f"{locale}-qa-{scene}.png")
        record["frames"].append(frame)
        checks.setdefault(locale, {})[scene] = frame["runtime"]

    def banners(scene):
        for locale in locales:
            request(inbox, "locale " + catalog[locale], timeout=100)
            request(inbox, "travel-map-banner")
            wait_for(lambda: request(inbox, "travel-map-banner-state").endswith(": visible"),
                     8, "Stock map title did not appear")
            take(locale, f"map-banner-{scene}", "travel-map-banner-frame")

    if scope == "banner":
        banners("sanctum")
    elif scope == "arena":
        arena = f"{forest}/_zone00_sanctumArena.unity"
        request(inbox, "travel-fixture-unlock-arena-gate")
        request(inbox, "extended-portal-travel " + arena)
        wait_for(lambda: request(inbox, "travel-ready-location").endswith(": " + arena),
                 90, "Stock Sanctum Arena travel did not finish")
        banners("sanctum-arena")
        return

    for locale in (() if scope != "full" else locales):
        request(inbox, "locale " + catalog[locale], timeout=100)
        request(inbox, "scene-open-dialogue")
        request(inbox, "scene-open-journal")
        time.sleep(1)
        request(inbox, "scene-select-quest")
        time.sleep(0.7)
        journal = capture(inbox, output, "scene-journal", locale, f"{locale}-07-quest-journal.png")
        record["frames"].append(journal)
        scroll = request(inbox, "gameplay-journal-scroll-bottom")
        checks.setdefault(locale, {})["journal-scroll"] = scroll
        if scroll.endswith(": scrolled the stock quest details to the bottom"):
            time.sleep(0.5)
            take(locale, "quest-journal-bottom", "gameplay-journal-bottom-frame")
        request(inbox, "gameplay-quest-ready")
        request(inbox, "scene-reset")
        open_service(inbox, "QUEST", request=request, wait_for=wait_for)
        time.sleep(0.65)
        take(locale, "npc-quest-ready", "gameplay-quest-selector-ready-frame")
        request(inbox, "scene-reset")
        request(inbox, "gameplay-reset-quest")

    request(inbox, "travel-fixture-unlock-outer-gate")
    wait_for(lambda: f"{outer} | Outer Sanctum | open=True" in request(inbox, "extended-portal-list"),
             10, "Outer Sanctum gate stayed locked")
    if scope == "full":
        request(inbox, "travel-portal-approach")

    for locale in (() if scope != "full" else locales):
        request(inbox, "locale " + catalog[locale], timeout=100)
        wait_for(lambda: request(inbox, "travel-portal-caption-state").endswith(": visible"),
                 12, "The stock portal interaction prompt did not appear")
        take(locale, "portal-caption", "travel-portal-caption-check")

    for destination in (outer, arcwood):
        request(inbox, "extended-portal-travel " + destination)
        wait_for(lambda: request(inbox, "travel-ready-location").endswith(": " + destination),
                 90, f"Stock travel to {destination} did not finish")
        request(inbox, "extended-portal-list")
        if scope == "banner" and destination == outer:
            banners("outer-sanctum")
        if scope == "field" and destination == outer:
            for locale in locales:
                request(inbox, "locale " + catalog[locale], timeout=100)
                wait_for(lambda: request(inbox, "travel-combat-target-ready").endswith(": available"),
                         24, "The stock field spawners did not create a selectable creature")
                request(inbox, "travel-combat-target-approach")
                wait_for(lambda: request(inbox, "travel-combat-target-in-range").endswith(": in range"),
                         15, "The disposable player did not reach stock targeting distance")
                request(inbox, "travel-combat-target")
                take(locale, "combat-target", "travel-combat-target-frame")
                request(inbox, "travel-combat-target-close")

    for locale in (locales if scope in ("full", "difficulty") else locales[-1:]):
        request(inbox, "locale " + catalog[locale], timeout=100)
        request(inbox, "travel-dungeon-dialog")
        request(inbox, "gameplay-service-reveal")
        wait_for(lambda: request(inbox, "travel-dungeon-intro-state").endswith(": intro visible"),
                 20, "The localized Catacombs introduction did not appear")
        if scope == "full":
            take(locale, "catacombs-intro", "travel-dungeon-intro-frame")
        wait_for(lambda: request(inbox, "gameplay-service-state").endswith(": DUNGEON_PORTAL"),
                 20, "The Catacombs introduction did not advance to the stock difficulty picker")
        wait_for(lambda: request(inbox, "travel-dungeon-state").endswith(": open"),
                 15, "Catacombs difficulty screen did not open")
        if scope in ("full", "difficulty"):
            take(locale, "catacombs-difficulty", "travel-dungeon-check")
        if locale != locales[-1]:
            request(inbox, "scene-reset")

    if scope == "difficulty":
        return
    request(inbox, "travel-dungeon-enter-easy")
    wait_for(lambda: request(inbox, "travel-ready-location").endswith(": " + catacombs),
             90, "Stock Easy difficulty did not load the Catacombs")
    for locale in (() if scope != "full" else locales):
        request(inbox, "locale " + catalog[locale], timeout=100)
        take(locale, "hud", "gameplay-hud-check")
    if scope == "banner":
        banners("sanctum-catacombs")
        request(inbox, "travel-map-banner")
        wait_for(lambda: request(inbox, "travel-map-banner-state").endswith(": visible"),
                 8, "The Catacombs banner did not show before the death check")
        request(inbox, "travel-fixture-death")
        wait_for(lambda: request(inbox, "travel-death-state").endswith(": prompt open"),
                 15, "Stock death prompt did not open during the map title regression")
        record["mapTitleDeath"] = request(inbox, "travel-map-banner-death")
        request(inbox, "travel-fixture-respawn")
        wait_for(lambda: request(inbox, "travel-death-state").endswith(": ACTIVE"),
                 30, "Stock respawn did not finish")
        return
    if scope == "field":
        for locale in locales:
            request(inbox, "locale " + catalog[locale], timeout=100)
            request(inbox, "travel-shrine-tutorial")
            wait_for(lambda: request(inbox, "travel-shrine-tutorial-state").endswith(": visible"),
                     8, "Stock shrine tutorial did not appear")
            take(locale, "shrine-tutorial", "travel-shrine-tutorial-frame")
        return

    request(inbox, "travel-fixture-death")
    wait_for(lambda: request(inbox, "travel-death-state").endswith(": prompt open"),
             15, "Stock death prompt did not open")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        take(locale, "death-prompt", "travel-death-check")
    request(inbox, "travel-fixture-tear")
    for locale in locales:
        request(inbox, "locale " + catalog[locale], timeout=100)
        take(locale, "death-prompt-with-tear", "travel-death-tear-check")
    request(inbox, "travel-fixture-remove-tear")
    request(inbox, "travel-fixture-respawn")
    wait_for(lambda: request(inbox, "travel-death-state").endswith(": ACTIVE"),
             30, "Stock respawn did not finish")

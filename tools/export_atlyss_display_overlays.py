"""Inventory known display labels backed by protected ATLYSS fields."""

import argparse
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path


# A verified display consumer anchors each field. Other consumers still need review.
DISPLAY_ROUTES = {
    "_itemName": ("item-name", ("ItemToolTip.Apply_ItemStats", "EquipToolTip.Apply_EquipStats")),
    "_questName": ("quest-title", ("QuestMenuCell.Apply_QuestInfo", "QuestTrackElement.Update_QuestTrackElement")),
    "_skillName": ("skill-name", ("SkillToolTip.Apply_SkillStats",)),
    "_creepName": ("creep-name", ("TargetInfoDisplayManager.Handle_CreepInfoDisplay", "QuestTrackElement.Update_QuestTrackElement")),
    "_raceName": ("race-name", ("CharacterCreationManager.Handle_SelectedRaceInterface",)),
    "_className": ("class-name", ("StatsMenuCell.Handle_StatCounterDisplays",)),
    "_classTierName": ("class-tier-name", ("StatsMenuCell.Handle_StatCounterDisplays", "PlayerStats.OnSyncClassTierChange")),
    "_emptyClassName": ("unassigned-class-name", ("StatsMenuCell.Handle_StatCounterDisplays",)),
    "_nameTag": ("dialogue-speaker-name", ("DialogManager.Display_NextSentence",)),
    "_mapName": ("map-name", ("InGameUI.Init_MapTitleDisplay", "PartyUIDataEntry.Update")),
    "_portalCaptionTitle": ("portal-caption", ("PlayerInteract via InGameUI.PortalCaptionPrompt", "DungeonPortalManager dungeon header")),
    "_equipSlot_tag": ("equipment-slot-name", ("EquipUISlot.Init_EquipSlotTooltip",)),
    "_modifierTag": ("modifier-name", ("EquipToolTip.Apply_EquipStats", "EnchanterManager.Handle_EnchanterBehavior")),
    "_elementName": ("element-name", ("EquipToolTip.Init_WeaponTooltip",)),
    "_attributeName": ("attribute-name", ("AttributeListDataEntry.Handle_AttributeData",)),
    "_professionName": ("profession-name", ("ProfessionCellSlot.Update", "PlayerStats.UserCode_Cmd_GainProfessionExp__ResourceEntity__Int32")),
}

EXPECTED_COUNTS = {
    "_itemName": 472, "_questName": 66, "_skillName": 73, "_creepName": 59, "_raceName": 5,
    "_className": 3, "_classTierName": 6, "_emptyClassName": 2, "_nameTag": 19, "_mapName": 19,
    "_equipSlot_tag": 20, "_modifierTag": 7,
    "_elementName": 7, "_attributeName": 4, "_professionName": 3, "_portalCaptionTitle": 47,
}


def locator(row):
    return row["file"], row["pathId"], tuple(row["field"])


def display_overlays(rows, overrides):
    stock = {locator(row): row for row in rows}
    if len(stock) != len(rows):
        raise ValueError("Duplicate stock serialized field")
    effective = {locator(row): row for row in overrides}
    alternate_slots = {
        locator(row)[:2] for row in rows
        if row["class"] == "EquipUISlot" and row["field"] == ["_equipSlot_altTag"] and row["value"].strip()
    }
    result = []
    counts = Counter()
    for location, row in stock.items():
        field = row["field"][-1]
        if field not in DISPLAY_ROUTES:
            continue
        if field == "_equipSlot_tag" and location[:2] in alternate_slots:
            continue
        effective_row = effective.get(location, row)
        if effective_row["role"] != "preserve-exactly" or effective_row["value"] != row["value"]:
            raise ValueError(f"Display route has no exact protected stock value: {location}")
        route, consumers = DISPLAY_ROUTES[field]
        result.append({
            "id": ["display-overlay", route, row["file"], row["pathId"], row["field"]],
            "class": row["class"],
            "sourceText": row["value"],
            "protectedSource": {"file": row["file"], "pathId": row["pathId"], "field": row["field"]},
            "displayConsumers": consumers,
        })
        counts[field] += 1
    if counts != EXPECTED_COUNTS:
        raise ValueError(f"Display overlay field counts differ from the stock build: {counts}")
    return result, counts


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stock", type=Path)
    parser.add_argument("role_overlay", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    source = args.stock.read_bytes()
    overrides = args.role_overlay.read_bytes()
    evidence = json.loads(overrides)
    source_sha = sha256(source).hexdigest()
    if source_sha != evidence["sourceSha256"] or evidence["build"] != "21474249":
        raise ValueError("Serialized roles and stock export do not describe the same build")
    rows, counts = display_overlays(list(map(json.loads, source.splitlines())), evidence["applied"])
    with args.output.open("x") as stream:
        json.dump({
            "sourceBuild": 21474249,
            "sourceSha256": source_sha,
            "roleOverlaySha256": sha256(overrides).hexdigest(),
            "coverage": "Known display labels backed by protected storage; consumer audit is ongoing",
            "entries": rows,
        }, stream, ensure_ascii=False, indent=2)
        stream.write("\n")
    print(json.dumps({"rows": len(rows), "counts": counts}))


if __name__ == "__main__":
    main()

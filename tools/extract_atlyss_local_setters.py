"""Record exact ldstr offsets that feed supported local text display paths."""
import argparse
from pathlib import Path

import dnfile
from dncil.cil.body.reader import read_method_body_from_bytes

from atlyss_ru_text_patch import BUILD, ROOT, digest, encoded, read, require

LOCAL_SINKS = {
    ("UnityEngine.UI.Text", "set_text"), ("TMPro.TMP_Text", "set_text"),
    ("UnityEngine.TextMesh", "set_text"),
    ("ErrorPromptTextManager", "Init_ErrorPrompt"),
    ("ToolTipManager", "Apply_GenericToolTip"),
    ("WhoMenuCell", "Init_StringGenericToolTip"),
    ("InGameUI", "ContextPrompt"),
    ("HostConsole", "Init_NetworkStatusMessage"),
    ("HostConsole", "New_LogMessage"),
    ("ChatBehaviour", "New_ChatMessage"),
    ("ChatBehaviour", "Init_GameLogicMessage"),
    ("ChatBehaviour", "Client_RecieveTriggerMessage"),
    ("SteamLobby", "Reset_LobbyQueueParams"),
    ("PlayerCasting", "<Check_ConditionToCast>g__ErrorPrompt|58_0"),
    ("PlayerCasting", "<Client_SelectSkill>g__ErrorPrompt|60_0"),
}
LOCAL_CHAT_ISSUERS = {
    ("WorldPortalWaypoint", "OnTriggerEnter"),
    ("ShopkeepManager", "Init_SellItem"),
    ("Player", "OnPlayerAfkChange"),
    ("PlayerPvp", "OnVersusConditionChange"),
    ("PlayerStats", "Client_ResetSkillPoints"),
    ("ChatBehaviour", "OnClick_PartyChannel"),
    ("ChatBehaviour", "OnClick_ZoneChannel"),
    ("ChatBehaviour", "Send_ChatMessage"),
}
# Occurrences below are verified display reads. EquipUISlot also reads the same
# fields for branching and lookup, so only the documented occurrence is listed.
DISPLAY_READS = {
    ("TutorialTrigger", "OnTriggerEnter"): {"_tutorialPrompt": (0,)},
    ("InGameUI", "Handle_ProfessionCellDisplay"): {"_resourceNodeTag": (0,)},
    ("ProfessionCellSlot", "Update"): {"_professionName": (0,)},
    ("PlayerInteract", "InteractQueue_ResourceEntity"): {"_interactionTag": (0,)},
    ("EquipUISlot", "Init_EquipSlotTooltip"): {"_equipSlot_tag": (0,), "_equipSlot_altTag": (1,)},
}
# These stock literals feed a String.Format or String.Concat whose next
# consumer is a local text sink. Methods with a competing display patch
# are handled through the loader's own keys or a separate display route.
COMPOSITE_DISPLAY = {
    ("ProfessionCellSlot", "Update"): (175,),
    ("MapInstance", "Apply_InstanceData"): (37, 48),
    ("MapInstance", "<Handle_InstanceRuntime>g__Handle_IteratePopulationList|52_0"): (252,),
    ("<LoadPlayerDataAsync>d__26", "MoveNext"): (324, 335, 382, 393),
    ("StatusEntity", "On_ConditionAdd"): (450,),
    ("StatusEntity", "Refresh_Condition"): (432,),
    ("StatusEntity", "On_ConditionRemoveAt"): (184,),
    ("WorldPortalWaypoint", "OnTriggerEnter"): (136, 152),
    ("ChatBehaviourAssets", "Update"): (239,),
    ("ChatBehaviour", "New_ChatMessage"): (115,),
    ("FloatingValue", "Handle_ValueDisplay"): (965,),
    ("InGameUI", "Handle_DayNightIconDisplay"): (24,),
    ("InGameUI", "Handle_ProfessionCellDisplay"): (218,),
    ("InGameUI", "<Handle_PlayerStatus>g__Handle_Expbar|82_2"): (70,),
    ("<MapTitleDisplay>d__93", "MoveNext"): (207,),
    ("ItemStorageManager", "Handle_TabVisibility"): (216, 322, 428),
    ("ShopkeepManager", "Can_AffordPurchase"): (156,),
    ("OptionsMenuCell", "Handle_CellUpdate"): (210,),
    ("EquipUISlot", "Init_EquipSlotTooltip"): (445,),
    ("QuestSelectionManager", "<Handle_QuestSelector>g__Handle_Expbar|28_0"): (119,),
    ("SkillsMenuCell", "Apply_SkillGroupDisplay"): (254, 367),
    ("WhoMenuCell", "Handle_CellUpdate"): (616,),
    ("WhoMenuCell", "<Handle_CellUpdate>g__Handle_LocalLatencyDisplay|39_0"): (46,),
    ("WhoMenuCell", "<Handle_CellUpdate>g__Handle_RealmInfoDisplay|39_1"): (57, 95, 133, 171),
    ("ItemListDataEntry", "Init_VanityTooltip"): (29, 62),
    ("CharacterSelectManager", "Initalize_CharacterFiles"): (30,),
    ("WhoListDataEntry", "Handle_WhoDataEntry"): (119, 217, 455),
    ("ScriptableClassTome", "Use_Consumable"): (113,),
    ("ScriptableProfessionTool", "CanUseConsumable"): (168, 184, 371),
    ("AtlyssNetworkManager", "OnStopServer"): (19,),
    ("AtlyssNetworkManager", "<OnStartServer>g__Init_MultiplayerHostParams|23_0"): (20,),
    ("ProfileDataSender", "<Assign_PlayerData>g__Can_ConnectToHost|9_0"): (42, 139, 326),
    ("ConsoleCommandManager", "Init_ConsoleCommand"): (457, 710, 868, 1046),
    ("ConsoleCommandManager", "Init_BanClient"): (130,),
    ("ConsoleCommandManager", "Init_KickClient"): (52,),
    ("HC_InstanceListEntry", "Apply_MapInstanceData"): (102,),
    ("HC_PeerListEntry", "Apply_PeerDataEntry"): (69,),
    ("HostConsole", "Handle_ServerInfo"): (55, 169, 211),
    ("HostConsole", "New_InitalizeServerMessage"): (13, 29),
    ("SteamLobby", "OnLobbyCreated"): (14,),
    ("Player", "Handle_PartyInviteStatus"): (117,),
    ("Player", "<Handle_ClientParameters>g__Handle_NameTagDisplay|81_0"): (672, 737),
    ("EquipToolTip", "<Apply_EquipStats>g__Init_WeaponTooltip|87_2"): (846, 893, 949),
    ("SkillToolTip", "Apply_ConditionRankInfo"): (382,),
    ("PlayerInventory", "Init_UseConsumable"): (209,),
    ("PlayerInventory", "Init_PurchaseItem"): (597,),
    ("PlayerProfession", "Init_FetchProfessionResource"): (223,),
    ("PlayerEquipment", "Init_UnEquipItem"): (570,),
    ("<Init_Equip>d__17", "MoveNext"): (203, 394),
    ("PlayerQuesting", "Accept_Quest"): (418, 492),
    ("PlayerQuesting", "Abandon_Quest"): (32,),
    ("PlayerQuesting", "<Client_CompleteQuest>g__Iterate_QuestItemRequirement|32_3"): (274,),
    ("PlayerQuesting", "<Client_CompleteQuest>g__Finish_Quest|32_2"): (277,),
    ("PlayerStats", "Check_RequestClass"): (92,),
    ("PlayerStats", "Check_RequestTier"): (106, 146, 195),
    ("<Init_LocalLevelUpParams>d__51", "MoveNext"): (128,),
    ("ScriptableSkill", "<Init_SkillBehavior>g__Init_PlayerSkillBehavior|33_0"): (479,),
}
# Native display temporaries. The specified successor stores a completed
# label or notice that is subsequently consumed only by local display code.
STAGED_DISPLAY = {
    ("ResourceEntity", "OnTriggerStay"): {66: (0, None, "stloc.2")},
    ("InGameUI", "Update_FpsCounter"): {82: (4, "Format", "stloc.1"), 104: (6, "Format", "stloc.2")},
    ("ConditionListDataEntry", "Handle_ConditionData"): {227: (3, "Format", "stloc.2"), 244: (3, "Format", "stloc.3")},
    ("HC_PeerListEntry", "Apply_PeerDataEntry"): {0: (0, None, "stloc.0")},
    ("ConsoleCommandManager", "Init_ConsoleCommand"):
        {27: (1, "Concat", "stloc.1"), 38: (0, None, "stloc.2"), 57: (0, None, "stloc.3")},
    ("Player", "<Handle_ClientParameters>g__Handle_NameTagDisplay|81_0"):
        {81: (0, None, "stloc.2"), 174: (0, None, "stloc.3")},
    ("SettingsManager", "<Start>g__Init_ResolutionCache|140_5"): {261: (2, "Concat", "stloc.s")},
    ("PlayerInventory", "Add_Item"): {157: (7, "Format", "stloc.1")},
}


def extract(assembly):
    expected = read(ROOT / "assets/build-21474249/text/inventory.json")["inputs"]["Managed/Assembly-CSharp.dll"]
    require(digest(assembly) == expected, "Unexpected managed assembly")
    pe = dnfile.dnPE(str(assembly))
    result = []
    owners = {}
    for owner in pe.net.mdtables.TypeDef.rows:
        for reference in owner.MethodList:
            owners[reference.row_index] = owner
    display_reads = []
    composites = []
    stages = []

    def called(instruction):
        if instruction.opcode.name not in ("call", "callvirt"):
            return None
        token = instruction.operand
        if token.table == 10:
            target = pe.net.mdtables.MemberRef.rows[token.rid - 1]
            owner = target.Class.row
        elif token.table == 6:
            target = pe.net.mdtables.MethodDef.rows[token.rid - 1]
            owner = owners[token.rid]
        else:
            return None
        qualified = ".".join(part for part in (
            str(getattr(owner, "TypeNamespace", "")), str(getattr(owner, "TypeName", ""))) if part)
        return qualified, str(target.Name)

    for index, method in enumerate(pe.net.mdtables.MethodDef.rows, 1):
        if not method.Rva:
            continue
        body = read_method_body_from_bytes(pe.get_data(method.Rva))
        type_name = str(owners[index].TypeName)
        method_name = str(method.Name)
        fields = DISPLAY_READS.get((type_name, method_name))
        if type_name == "TabMenu" and "g__Handle_CellButtons|" in method_name:
            fields = {"_menuCell_tag": (0, 1)}
        if fields:
            names = []
            for instruction in body.instructions:
                if instruction.opcode.name == "ldfld":
                    member = pe.net.mdtables.tables[instruction.operand.table].rows[instruction.operand.rid - 1]
                    names.append(str(member.Name))
            bindings = []
            for name, selected in fields.items():
                positions = [i for i, field in enumerate(names) if field == name]
                require(positions and max(selected) < len(positions), f"Missing local display read: {method_name}/{name}")
                bindings.extend({"ordinal": positions[position], "field": name} for position in selected)
            display_reads.append({"token": 0x06000000 | index, "stockFields": names, "bindings": bindings})
        if (type_name, method_name) == ("InputControlManager", "Convert_KeyCodeName"):
            instructions = body.instructions
            load, ret = instructions[-2:]
            require((load.opcode.name, ret.opcode.name) == ("ldloc.0", "ret"),
                    "Unexpected key label return")
            for literal, store, branch in zip(instructions, instructions[1:], instructions[2:]):
                if (literal.opcode.name == "ldstr" and store.opcode.name == "stloc.0"
                        and branch.opcode.name in ("br", "br.s") and branch.operand == load.offset):
                    result.append([0x06000000 | index, literal.offset - body.header_size, "key-label-return"])
        if (type_name, method_name) == ("<Connect_ToLobby>d__25", "MoveNext"):
            sites = [(literal, successor.opcode.name) for literal, successor in
                     zip(body.instructions, body.instructions[1:]) if literal.opcode.name == "ldstr"]
            require([op for _, op in sites] == ["stelem.ref"] * 12 + ["call"] * 2,
                    "Unexpected lobby status literals")
            for ordinal, (literal, _) in enumerate(sites):
                kind = "lobby-status-slot" if ordinal < 12 else "lobby-status-suffix"
                result.append([0x06000000 | index, literal.offset - body.header_size, kind])
        for instruction, next_call in zip(body.instructions, body.instructions[1:]):
            if instruction.opcode.name != "ldstr":
                continue
            sink = called(next_call)
            if sink and sink[0] == "ChatBehaviour" and (type_name, method_name) not in LOCAL_CHAT_ISSUERS:
                continue
            if sink in LOCAL_SINKS:
                result.append([0x06000000 | index, instruction.offset - body.header_size,
                               "::".join(sink)])
        offsets = COMPOSITE_DISPLAY.get((type_name, method_name), ())
        staged = STAGED_DISPLAY.get((type_name, method_name), {})
        for position, instruction in enumerate(body.instructions):
            offset = instruction.offset - body.header_size
            if offset in staged:
                distance, formatter, following = staged[offset]
                end = position + distance
                require(instruction.opcode.name == "ldstr"
                        and (formatter is None or called(body.instructions[end]) == ("System.String", formatter))
                        and body.instructions[end + 1].opcode.name == following, f"Unexpected display stage: {method_name}/{offset}")
                stages.append({"token": 0x06000000 | index, "offset": offset, "distance": distance,
                               "formatter": f"System.String::{formatter}" if formatter else "",
                               "followingOp": following, "consumer": ""})
            if offset not in offsets:
                continue
            require(instruction.opcode.name == "ldstr", f"Expected display literal in {method_name}/{offset}")
            for end in range(position + 1, min(position + 32, len(body.instructions) - 1)):
                op = body.instructions[end]
                if op.opcode.name.startswith(("br", "ret")):
                    break
                formatter = called(op)
                sink = called(body.instructions[end + 1])
                is_nametag = type_name == "Player" and "g__Handle_NameTagDisplay" in method_name
                if formatter in {("System.String", "Format"), ("System.String", "Concat")} and (
                        sink in LOCAL_SINKS or is_nametag and sink == ("System.String", "op_Inequality")):
                    composites.append({"token": 0x06000000 | index, "offset": offset, "distance": end - position,
                                       "formatter": "::".join(formatter), "consumer": "::".join(sink)})
                    break
                if (type_name == "EquipToolTip" and "g__Init_WeaponTooltip" in method_name
                        and formatter == ("System.String", "Format") and sink == ("System.String", "Concat")
                        and end + 2 < len(body.instructions) and called(body.instructions[end + 2]) in LOCAL_SINKS):
                    composites.append({"token": 0x06000000 | index, "offset": offset, "distance": end - position,
                                       "formatter": "::".join(formatter), "intermediate": "::".join(sink),
                                       "consumer": "::".join(called(body.instructions[end + 2]))})
                    break
    require(len(display_reads) == len(DISPLAY_READS) + 1, "Incomplete display-field method coverage")
    require(len(composites) == sum(map(len, COMPOSITE_DISPLAY.values())), "Incomplete composite display bindings")
    require(len(stages) == sum(map(len, STAGED_DISPLAY.values())), "Incomplete display stage bindings")
    return {"build": BUILD, "assemblySha256": expected, "setters": result, "fieldReads": display_reads,
            "composites": composites + stages}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assembly", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = extract(args.assembly)
    with args.output.open("xb") as stream:
        stream.write(encoded(result))
    print(len(result["setters"]), "typed local text setters")

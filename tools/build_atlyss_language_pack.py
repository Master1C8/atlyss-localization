"""Build one Localyssation language pack for all accepted ATLYSS locales."""
import argparse
from collections import defaultdict
from hashlib import sha256
import json
import re
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

from atlyss_ru_text_patch import BUILD, ROOT, digest, encoded, payloads, read, require

UPSTREAM = "https://github.com/Desperaski/Localyssation"
REVISION = "351595caf33e3f4e03edb7dedb098725c801a7f0"
PLUGIN = "BepInEx/plugins/VNRevival.ATLYSS.Languages"
CATALOG = ROOT.parent / "SiteForMods/lib/language-data/site-locales.ts"
GAME_OBJECTS = ROOT / "assets/build-21474249/text/source-objects.jsonl"
DISPLAY_PATHS = ROOT / ".asset-work/atlyss-display-paths-v2.json"
UI_BINDINGS = ROOT / ".asset-work/atlyss-loader-ui-bindings-v4.json"
MANAGED_LITERALS = ROOT / "assets/build-21474249/text/managed-literals.jsonl"
MANAGED_SETTERS = ROOT / ".asset-work/atlyss-managed-local-setters-v11.json"

# KeyUtil and GameLoadPatches in the pinned Localyssation source.
NAME_KEYS = {
    "item-name": ("ITEM", "NAME"), "skill-name": ("SKILL", "NAME"),
    "quest-title": ("QUEST", "NAME"), "creep-name": ("CREEP", "NAME"),
    "element-name": ("COMBAT_ELEMENT", "NAME"), "modifier-name": ("STAT_MODIFIER", "TAG"),
    "class-tier-name": ("PLAYER_CLASS_TIER", "NAME"), "race-name": ("RACE", "NAME"),
    "attribute-name": ("STAT_ATTRIBUTE", "NAME"), "class-name": ("PLAYER_CLASS", "NAME"),
    "map-name": ("MAP_NAME", ""), "portal-caption": ("MAP_NAME", ""),
}
ASSET_KEYS = {
    "_itemDescription": ("ITEM", "_itemName", "DESCRIPTION"),
    "_questDescription": ("QUEST", "_questName", "DESCRIPTION"),
    "_questCompleteReturnMessage": ("QUEST", "_questName", "COMPLETE_RETURN_MESSAGE"),
    "_skillDescription": ("SKILL", "_skillName", "DESCRIPTION"),
    "_conditionDescription": ("CONDITION", "_conditionName", "DESCRIPTION"),
    "_conditionName": ("CONDITION", "_conditionName", "NAME"),
    "_raceDescription": ("RACE", "_raceName", "DESCRIPTION"),
    "_miscName": ("RACE", "_raceName", "MISC"),
    "_attributeDescriptor": ("STAT_ATTRIBUTE", "_attributeName", "DESCRIPTOR"),
    "_conditionGroupTag": ("CONDITION_GROUP", "_conditionGroupTag", "NAME"),
    "_weaponTypeClassTag": ("WEAPON_TYPE", "_weaponTypeClassTag", ""),
    "_shopName": ("SHOP_KEEP", "_shopName", "SHOP_NAME"),
    "_mapCaptionTitle": ("MAP_NAME", "_mapCaptionTitle", ""),
}
QUICK_KEYS = {
    "_shopkeepResponses": "SHOPKEEP_RESPONSE", "_shopkeepRejections": "SHOPKEEP_REJECTION",
    "_questAcceptResponses": "QUEST_ACCEPT_RESPONSE", "_questCompleteResponses": "QUEST_COMPLETE_RESPONSE",
}
# The pinned loader passes the same arguments in the same order for these
# formats. Shared health/stamina keys are excluded because the loader also
# uses them in a different, uncolored surface.
TEMPLATE_ROUTES = {
    "lobby-result-count/1": "STEAM_LOBBY_LOBBY_FOUNDED_COUNT_FORMAT_1",
    "lobby-result-count/2": "STEAM_LOBBY_LOBBY_FOUNDED_COUNT_FORMAT_PLURAL",
    "skill-tooltip-input-and-cost-macros/3": "FORMAT_SKILL_TOOLTIP_DESCRIPTOR_COOLDOWN",
    "skill-tooltip-input-and-cost-macros/4": "FORMAT_SKILL_TOOLTIP_DESCRIPTOR_MANACOST",
    "skill-tooltip-input-and-cost-macros/7": "FORMAT_SKILL_TOOLTIP_DESCRIPTOR_CAST_TIME",
    "skill-tooltip-input-and-cost-macros/8": "SKILL_TOOLTIP_DESCRIPTOR_CAST_TIME_INSTANT",
    "skill-tooltip-input-and-cost-macros/15": "SKILL_TOOLTIP_REQUIREMENT_SHIELD",
    "skill-tooltip-input-and-cost-macros/22": "SKILL_TOOLTIP_DESCRIPTOR_CONDITION_CHANCE",
    "condition-tooltip-repeat-and-duration/2": "SCRIPTABLE_STATUS_CONDITION_RATE_FORMAT",
    "condition-tooltip-repeat-and-duration/3": "SCRIPTABLE_STATUS_CONDITION_DURATION_FORMAT",
    "gear-modifier-display/3": "ENCHANTER_GUI_STATUS_CURRENT_ENCHANTMENT",
    "gear-modifier-display/4": "ENCHANTER_GUI_GET_NEW_ENCHANTMENT_FORMAT",
}
RECEIVER_TEMPLATES = {
    "generated-network-notices/3": ("You fragged ", "."),
    "generated-network-notices/23": ("You gave ", " party leadership."),
    "generated-network-notices/24": ("You are now the party leader.", ""),
    "generated-network-notices/25": ("", " is attempting to revive you."),
}
SYSTEM_RECEIVER_TEMPLATES = {
    "direct": (1, 4, 5, 14, 15, 18, 19, 20, 21, 22, 26, 27, 28, 29, 30, 31),
    "gameLogic": (2, 16, 17, 39, 40, 42, 43),
    "localLogic": (),
}
SYSTEM_NAMED_FORMATS = {
    "direct": {
        35: ("ITEM", "NAME", False),
    },
    "gameLogic": {
        32: ("VNREVIVAL_CURRENCY", "NAME", False),
        33: ("VNREVIVAL_CURRENCY", "NAME", False),
        34: ("ITEM", "NAME", False),
        36: ("VNREVIVAL_CURRENCY", "NAME", True),
        37: ("ITEM", "NAME", False),
        38: ("ITEM", "NAME", False),
        45: ("VNREVIVAL_PROFESSION", "NAME", False),
        46: ("VNREVIVAL_PROFESSION", "NAME", False),
    },
    "localLogic": {},
}
# These game emitters share ServerMessage.servMsg with input typed by the
# host. The stock receiver gets no sender-purpose flag or message ID.
HOST_BROADCAST_EXCEPTIONS = (6, 7, 8, 9, 10, 11, 12, 13, 41, 44, 47, 48)
LOCAL_NOTICES = {
    "local-class-selection-notices/1": ("_className", "PLAYER_CLASS", "NAME", "ChatBehaviour::Init_GameLogicMessage"),
    "local-class-selection-notices/2": ("_classTierName", "PLAYER_CLASS_TIER", "NAME", "ChatBehaviour::Init_GameLogicMessage"),
    "skill-scroll-learning/1": ("_skillName", "SKILL", "NAME", "ChatBehaviour::Init_GameLogicMessage"),
    "vanity-cost/1": ("_itemName", "ITEM", "NAME", "ErrorPromptTextManager::Init_ErrorPrompt"),
}
CAMERA_COUNTERS = {
    "SETTINGS_VIDEO_CELL_CAMERA_HORIZ": ("_cell_cameraHoriz", "_text_cameraHorizCounter"),
    "SETTINGS_VIDEO_CELL_CAMERA_VERT": ("_cell_cameraVert", "_text_cameraVertCounter"),
    "SETTINGS_VIDEO_CELL_CAMERA_SMOOTHING": ("_cell_cameraSmoothing", "_text_cameraSmoothCounter"),
    "SETTINGS_VIDEO_CELL_FIELD_OF_VIEW": ("_cell_fieldOfView", "_text_fovCounter"),
    "SETTINGS_INPUT_CELL_CAMERA_SENSITIVITY": ("_cell_cameraSensitivity", "Text_02"),
}
# Localyssation 2.4.4 already uses these keys for the matching stock
# literals or recreates the same display with the same source arguments.
UPSTREAM_LOCAL_LITERALS = {
    ("LobbyListManager", "Handle_HostingParameters", "Host Lobby"): "STEAM_LOBBY_LOBBY_HOST_HEADER",
    ("LobbyListManager", "Handle_HostingParameters", "Steam is not Initialized."): "STEAM_LOBBY_LOBBY_HOST_HEADER_STEAM_UNAVAILABLE",
    ("LobbyListManager", "Handle_HostingParameters", "Public lobbies will be advertised for anyone to join."): "STEAM_LOBBY_LOBBY_TYPE_DESCRIPTION_PUBLIC",
    ("LobbyListManager", "Handle_HostingParameters", "Friend lobbies are joinable by invite or from the Steam friends list."): "STEAM_LOBBY_LOBBY_TYPE_DESCRIPTION_FRIENDS",
    ("LobbyListManager", "Handle_HostingParameters", "Private lobbies are by invitation from Host only."): "STEAM_LOBBY_LOBBY_TYPE_DESCRIPTION_PRIVATE",
    ("LobbyListManager", "Init_RefreshLobbyList", "Steam is not initialized."): "STEAM_LOBBY_STEAM_NOT_INITIALIZED",
    ("LobbyListManager", "Init_RefreshLobbyList", "Searching..."): "STEAM_LOBBY_SEARCHING_FOR_LOBBIES",
    ("LobbyListManager", "Init_ClearHiddenLobbyCache", "Cleared hidden lobby cache..."): "STEAM_LOBBY_CLEARED_HIDDEN_LOBBY_CACHE",
    ("QuestSelectionManager", "Handle_QuestSelector", "Complete Quest"): "QUEST_SELECTION_MANAGER_QUEST_ACCEPT_BUTTON_TURN_IN",
    ("QuestSelectionManager", "Handle_QuestSelector", "Quest Incomplete"): "QUEST_SELECTION_MANAGER_QUEST_ACCEPT_BUTTON_INCOMPLETE",
    ("QuestSelectionManager", "Handle_QuestSelector", "Select a Quest"): "QUEST_SELECTION_MANAGER_QUEST_ACCEPT_BUTTON_UNSELECTED",
    ("QuestSelectionManager", "Select_QuestEntry", "Accept Quest"): "QUEST_SELECTION_MANAGER_QUEST_ACCEPT_BUTTON_ACCEPT",
    ("QuestSelectionManager", "Select_QuestEntry", "Quest Locked"): "QUEST_SELECTION_MANAGER_QUEST_ACCEPT_BUTTON_LOCKED",
    ("DeathPromptManager", "Handle_DeathPromptWindow", "Use Tear (x{0})"): "USER_TIER_PROMPT_FORMAT",
    ("DungeonPortalManager", "Update", "Enter Dungeon (LV {0}-{1})"): "DUNGEON_PORTAL_ENTER_LEVELED_FORMAT",
    ("QuestMenuCell", "Handle_CellUpdate", "Quest Log ({0} / {1})"): "FORMAT_QUEST_MENU_CELL_QUEST_LOG_COUNTER",
    ("QuestMenuCell", "Handle_QuestProgressTracking", "Completed Quests: {0}"): "FORMAT_QUEST_MENU_CELL_FINISHED_QUEST_COUNTER",
    ("QuestMenuCell", "Apply_QuestInfo", "{0} exp"): "FORMAT_QUEST_MENU_CELL_REWARD_EXP",
    ("SkillsMenuCell", "Handle_CellUpdate", "Page ( {0} / {1} )"): "PAGER_FORMAT",
    ("SkillListDataEntry", "Update", "Point Cost: {0}"): "SKILL_POINT_COST_FORMAT",
    ("SkillToolTip", "Apply_SkillStats", "{0} Mana"): "FORMAT_SKILL_TOOLTIP_MANA_COST",
    ("SkillToolTip", "Apply_SkillStats", "{0} Health"): "FORMAT_SKILL_TOOLTIP_HEALTH_COST",
    ("SkillToolTip", "Apply_SkillStats", "{0} Stamina"): "FORMAT_SKILL_TOOLTIP_STAMINA_COST",
    ("SkillToolTip", "Apply_SkillStats", "{0} {1}"): "FORMAT_SKILL_TOOLTIP_ITEM_COST",
    ("SkillToolTip", "Apply_SkillStats", "{0} sec Cast"): "FORMAT_SKILL_TOOLTIP_CAST_TIME",
    ("SkillToolTip", "Apply_SkillStats", "{0} sec Cooldown"): "FORMAT_SKILL_TOOLTIP_COOLDOWN",
    ("LobbyListManager", "Update", "Hidden Lobbies: {0}"): "STEAM_LOBBY_HIDDEN_LOBBY_COUNT_FORMAT",
    ("LobbyDataEntry", "SetLobbyData", "Ping: {0}ms"): "STEAM_LOBBY_LOBBY_PING_FORMAT",
    ("LobbyDataEntry", "SetLobbyData", "Players: "): "STEAM_LOBBY_LOBBY_PLAYER_COUNT",
    ("CharacterSelectManager", "Update", "Page ( {0} / 15 )"): "MAIN_MENU_PAGER",
    ("CharacterSelectManager", "<Handle_CharacterSelectControl>g__Handle_ButtonControl|50_0", "Create Character"):
        "CHARACTER_SELECT_BUTTON_CREATE_CHARACTER",
    ("CharacterSelectListDataEntry", "<Update>g__Handle_EmptySlotDisplay|11_0", "Empty Slot"):
        "CHARACTER_SELECT_DATA_ENTRY_EMPTY_SLOT",
    ("CharacterSelectListDataEntry", "<Update>g__Handle_FilledSlotDisplay|11_1", "Lv-{0} {1} {2}"):
        "FORMAT_CHARACTER_SELECT_DATA_ENTRY_INFO",
    ("EquipToolTip", "<Apply_EquipStats>g__Init_ShieldToolTip|87_3", "Shield (Off Hand)"): "EQUIP_TOOLTIP_TYPE_SHIELD",
    ("EquipToolTip", "<Apply_EquipStats>g__Init_WeaponTooltip|87_2", "Damage Transmute: {0}"):
        "FORMAT_EQUIP_STATS_WEAPON_TRASMUTE_TYPE",
    ("ItemToolTip", "Apply_ItemStats", "[{0}]"): "FORMAT_ITEM_RARITY",
    ("PatternInstanceManager", "On_DungeonKeyChange", "You received a dungeon key."): "CHAT_MESSAGE_RECIEVE_DUNGEON_KEY",
    ("PatternInstanceManager", "On_DungeonKeyChange", "A dungeon key dissipates..."): "CHAT_MESSAGE_DUNGEON_KEY_DISSIPATES",
    ("ChatBehaviour", "OnClick_GlobalChannel", "<color=yellow>Disabled #Global Chat Channel.</color>"):
        "CHAT_BEHAVIOUR_DISABLE_GLOBAL_CHANNEL_MESSAGE",
    ("ChatBehaviour", "OnClick_GlobalChannel", "<color=yellow>Enabled #Global Chat Channel.</color>"):
        "CHAT_BEHAVIOUR_ENABLE_GLOBAL_CHANNEL_MESSAGE",
    **{("EnchanterManager", "Handle_EnchanterBehavior", f"Transmute {stat} (x{{0}})"):
       f"ENCHANTER_GUI_BUTTON_TRANSMUTE_{stat.upper()}_FORMAT" for stat in ("Strength", "Dexterity", "Mind")},
}
UPSTREAM_DISPLAY_FRAGMENTS = {
    "CHAT_MESSAGE_UNMUTE_PLAYER_FORMAT": (100665888, (74,), "Unmuted ", "", "{0}."),
    "CHAT_MESSAGE_MUTE_PLAYER_FORMAT": (100665888, (233,), "Muted ", "", "{0}."),
    "TAB_MENU_DROP_ITEM_ABANDON_QUEST_FORMAT": (100665708, (180,), "Abandoned Quest: ", "", "{0}"),
    "FORMAT_EQUIP_CLASS_REQUIREMENT": (100666231, (586,), "Class: ", "", "{0}"),
    "TAB_MENU_CELL_SKILLS_CLASS_TAB_TOOLTIP": (100665830, (84, 155), " Skills", "{0}", ""),
}
COMPARE_PREFIX_ID = ["managed", "Assembly-CSharp.dll", 100666230, 659]
QUANTITY_ENTRY_ID = ["managed", "Assembly-CSharp.dll", 100665699, 178]
LOADER_MENU_LABELS = {
    "CHARACTER_SELECT_HEADER": (["asset", "level1", 20215, ["m_Text"]], "Character Select"),
    "ENCHANTER_GUI_BUTTON_TRANSMUTE_STRENGTH_FREE":
        (["managed", "Assembly-CSharp.dll", 100665477, 899], "Transmute Strength (Free)"),
    "ENCHANTER_GUI_BUTTON_TRANSMUTE_DEXTERITY_FREE":
        (["managed", "Assembly-CSharp.dll", 100665477, 948], "Transmute Dexterity (Free)"),
    "ENCHANTER_GUI_BUTTON_TRANSMUTE_MIND_FREE":
        (["managed", "Assembly-CSharp.dll", 100665477, 997], "Apply Flux Stone (Free)"),
    "DEATH_PROMPT_HEADER": (["asset", "level1", 19261, ["m_Text"]], "You Died."),
    "DEATH_PROMPT_RELEASE_SOUL_BUTTON": (["asset", "level1", 19447, ["m_Text"]], "Release Soul"),
    "INTERACT_REEL": (["managed", "Assembly-CSharp.dll", 100667166, 134], "REEL"),
    "INTERACT_CANCEL": (["managed", "Assembly-CSharp.dll", 100667166, 151], "CANCEL"),
    "INTERACT_REVIVE": (["managed", "Assembly-CSharp.dll", 100667167, 29], "REVIVE"),
    "INTERACT_INTERACT": (["managed", "Assembly-CSharp.dll", 100667169, 29], "INTERACT"),
    "INTERACT_HOLD": (["managed", "Assembly-CSharp.dll", 100667171, 29], "HOLD"),
    "INTERACT_TELEPORT": (["managed", "Assembly-CSharp.dll", 100667178, 47], "TELEPORT"),
    "INTERACT_OPEN": (["managed", "Assembly-CSharp.dll", 100667181, 29], "OPEN"),
    "INTERACT_PICK_UP": (["managed", "Assembly-CSharp.dll", 100667185, 126], "PICK UP"),
    "SETTINGS_INPUT_CELL_KEYBINDING_STRAFE_MODE_OPTION_1":
        (["asset", "level0", 2970, ["m_Options", "m_Options", 0, "m_Text"]], "Hold Strafe Key"),
    "SETTINGS_INPUT_CELL_KEYBINDING_STRAFE_MODE_OPTION_2":
        (["asset", "level0", 2970, ["m_Options", "m_Options", 1, "m_Text"]], "Toggle Strafe Key"),
    "VNREVIVAL_SETTINGS_GAMEPAD_TOGGLE": (["asset", "level0", 2293, ["m_Text"]], "Toggle On / Off"),
    "VNREVIVAL_SETTINGS_GAMEPAD_SELECT": (["asset", "level0", 2815, ["m_Text"]], "Select Option"),
    "STEAM_LOBBY_TAG_LOBBY_NAME": (["asset", "level1", 16546, ["m_Text"]], "Lobby Name"),
    "STEAM_LOBBY_TAG_LOBBY_PASSWORD": (["asset", "level1", 19897, ["m_Text"]], "Public Lobby Password"),
    "STEAM_LOBBY_TAG_MOTD": (["asset", "level1", 17252, ["m_Text"]], "Message Of The Day"),
    "STEAM_LOBBY_TAG_LOBBY_TYPE": (["asset", "level1", 17802, ["m_Text"]], "Lobby Type"),
    "STEAM_LOBBY_TAG_MAX_PLAYERS": (["asset", "level1", 21148, ["m_Text"]], "Max Players"),
    "STEAM_LOBBY_TAG_STREAM_MODE": (["asset", "level1", 20543, ["m_Text"]], "Stream Mode (Disable Chat)"),
    "STEAM_LOBBY_TAG_LOBBY_REALM": (["asset", "level1", 17468, ["m_Text"]], "Lobby Realm"),
    "STEAM_LOBBY_BUTTON_RETURN": (["asset", "level1", 17798, ["m_Text"]], "Return"),
    "STEAM_LOBBY_BUTTON_HOST_LOBBY": (["asset", "level1", 18057, ["m_Text"]], "Host"),
    "STEAM_LOBBY_PLACEHOLDER_LOBBY_NAME": (["asset", "level1", 18751, ["m_Text"]], "Enter text..."),
    "STEAM_LOBBY_PLACEHOLDER_LOBBY_PASSWORD": (["asset", "level1", 17339, ["m_Text"]], "Enter Password..."),
    "STEAM_LOBBY_PLACEHOLDER_MOTD": (["asset", "level1", 18664, ["m_Text"]], "Enter Message..."),
    "STEAM_LOBBY_PLACEHOLDER_LOBBY_NAME_SEARCH": (["asset", "level1", 21142, ["m_Text"]], "Search Lobby Name..."),
    "STEAM_LOBBY_CLEAR_HIDDEN_LOBBY_BUTTON": (["asset", "level1", 21129, ["m_Text"]], "Clear All"),
    # Steam dropdowns use the loader's zero-based TranslationKey.Option index.
    "STEAM_LOBBY_LOBBY_TYPE_OPTION_0": (["asset", "level1", 20037, ["m_Options", "m_Options", 0, "m_Text"]], "Public"),
    "STEAM_LOBBY_LOBBY_TYPE_OPTION_1": (["asset", "level1", 20037, ["m_Options", "m_Options", 1, "m_Text"]], "Friends"),
    "STEAM_LOBBY_LOBBY_TYPE_OPTION_2": (["asset", "level1", 20037, ["m_Options", "m_Options", 2, "m_Text"]], "Private"),
    "STEAM_LOBBY_LOBBY_LIST_FILTER_OPTION_0": (["asset", "level1", 18023, ["m_Options", "m_Options", 0, "m_Text"]], "Nearby"),
    "STEAM_LOBBY_LOBBY_LIST_FILTER_OPTION_1": (["asset", "level1", 18023, ["m_Options", "m_Options", 1, "m_Text"]], "Far"),
    "STEAM_LOBBY_LOBBY_LIST_FILTER_OPTION_2": (["asset", "level1", 18023, ["m_Options", "m_Options", 2, "m_Text"]], "Worldwide"),
    "TAB_MENU_CELL_STATS_HEADER": (["asset", "level1", 16350, ["m_Text"]], "Stats"),
    "TAB_MENU_CELL_SKILLS_SKILL_POINT_COUNTER": (["asset", "level1", 16738, ["m_Text"]], "Skill Points"),
    "TAB_MENU_CELL_SKILLS_CLASS_HEADER_NOVICE": (["managed", "Assembly-CSharp.dll", 100665823, 99], "General Skillbook"),
    "SKILL_RANK_SOULBOUND": (["asset", "level1", 15980, ["m_text"]], "Soulbound Skill"),
    "TAB_MENU_CELL_ITEMS_INVENTORY_SORT_ITEMS": (["managed", "Assembly-CSharp.dll", 100665733, 44], "Sort Items"),
    "TAB_MENU_CELL_ITEMS_HEADER": (["asset", "level1", 17160, ["m_Text"]], "Items"),
    "TAB_MENU_CELL_QUESTS_HEADER": (["asset", "level1", 18314, ["m_Text"]], "Quests"),
    "TAB_MENU_CELL_SKILLS_HEADER": (["asset", "level1", 20443, ["m_Text"]], "Skills"),
    "TAB_MENU_CELL_WHO_HEADER": (["asset", "level1", 19995, ["m_Text"]], "Who"),
    "TAB_MENU_CELL_QUESTS_BUTTON_ABANDON": (["asset", "level1", 17455, ["m_Text"]], "Abandon"),
    "QUEST_MENU_CELL_REWARD_HEADER": (["asset", "level1", 19120, ["m_Text"]], "Rewards:"),
    "QUEST_MENU_CELL_SLOT_EMPTY": (["managed", "Assembly-CSharp.dll", 100665809, 655], "Empty Slot"),
    "MAIN_MENU_BUTTON_JOIN_SERVER": (["asset", "level1", 20478, ["m_Text"]], "Join"),
    "MAIN_MENU_BUTTON_HOST_SERVER": (["asset", "level1", 16668, ["m_Text"]], "Host"),
    "MAIN_MENU_BUTTON_RETURN": (["asset", "level1", 20694, ["m_Text"]], "Return"),
    "TAB_MENU_CELL_OPTIONS_HEADER": (["asset", "level1", 16453, ["m_Text"]], "Options"),
    "TAB_MENU_CELL_OPTIONS_BUTTON_SETTINS": (["asset", "level1", 20903, ["m_Text"]], "Settings"),
    "TAB_MENU_CELL_OPTIONS_BUTTON_SAVE_FILE": (["asset", "level1", 19108, ["m_Text"]], "Save File"),
    "TAB_MENU_CELL_OPTIONS_BUTTON_INVITE_TO_LOBBY": (["asset", "level1", 17594, ["m_Text"]], "Invite to Lobby"),
    "TAB_MENU_CELL_OPTIONS_BUTTON_HOST_CONSOLE": (["asset", "level1", 20766, ["m_Text"]], "Host Console"),
    "TAB_MENU_CELL_OPTIONS_CONFIRM_QUIT_HEADER": (["asset", "level1", 18172, ["m_Text"]], "Save and Quit Game?"),
    "TAB_MENU_CELL_OPTIONS_CONFIRM_QUIT_CONFIRM": (["asset", "level1", 18721, ["m_Text"]], "Confirm"),
    "TAB_MENU_CELL_OPTIONS_CONFIRM_QUIT_CANCEL": (["asset", "level1", 17066, ["m_Text"]], "Cancel"),
    "TAB_MENU_CELL_STATS_ATTRIBUTE_POINT_COUNTER": (["asset", "level1", 17985, ["m_Text"]], "Points"),
    "TAB_MENU_CELL_STATS_BUTTON_APPLY_ATTRIBUTE_POINTS": (["asset", "level1", 16852, ["m_Text"]], "Apply"),
    "STORAGE_HEADER_ITEM_STORAGE": (["asset", "level1", 19634, ["m_Text"]], "Item Storage"),
    "SHOP_BUTTON_PURCHASE_SINGLE": (["asset", "level1", 16511, ["m_Text"]], "Buy"),
    "SHOP_BUTTON_PURCHASE_QUANTITY": (["asset", "level1", 19168, ["m_Text"]], "Quantity"),
    "SHOP_BUTTON_CANCEL_PURCHASE": (["asset", "level1", 18573, ["m_Text"]], "Cancel"),
    "SHOP_BUTTON_SELL_SINGLE": (["asset", "level1", 17831, ["m_Text"]], "Sell"),
    "SHOP_BUTTON_SELL_QUANTITY": (["asset", "level1", 19389, ["m_Text"]], "Quantity"),
    "SHOP_BUTTON_CANCEL_SELL": (["asset", "level1", 18932, ["m_Text"]], "Cancel"),
    "GAMBLING_SHOP_BUTTON_REROLL": (["asset", "level1", 17769, ["m_Text"]], "Re-roll Stock"),
    "QUEST_SELECTION_HEADER": (["asset", "level1", 18913, ["m_Text"]], "Quest Selection"),
    "ENCHANTER_GUI_HEADER": (["asset", "level1", 19773, ["m_Text"]], "Item Enchant"),
    "WORLDPORTAL_TITLE": (["asset", "level1", 19366, ["m_Text"]], "World Portal"),
    "WORLDPORTAL_TELEPORT": (["asset", "level1", 17308, ["m_Text"]], "Teleport"),
    "TAB_MENU_CELL_STATS_INFO_CELL_NICK_NAME": (["asset", "level1", 20502, ["m_Text"]], "Nickname"),
    "TAB_MENU_CELL_STATS_INFO_CELL_RACE_NAME": (["asset", "level1", 19715, ["m_Text"]], "Race"),
    "TAB_MENU_CELL_STATS_INFO_CELL_CLASS_NAME": (["asset", "level1", 18799, ["m_Text"]], "Class"),
    "TAB_MENU_CELL_STATS_INFO_CELL_LEVEL_COUNTER": (["asset", "level1", 18374, ["m_Text"]], "Level"),
    "TAB_MENU_CELL_STATS_INFO_CELL_EXPERIENCE": (["asset", "level1", 17392, ["m_Text"]], "EXP Next Lv"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MAX_HEALTH": (["asset", "level1", 20086, ["m_Text"]], "Max Health"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MAX_MANA": (["asset", "level1", 16693, ["m_Text"]], "Max Mana"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MAX_STAMINA": (["asset", "level1", 16894, ["m_Text"]], "Max Stamina"),
    "TAB_MENU_CELL_STATS_INFO_CELL_ATTACK": (["asset", "level1", 20300, ["m_Text"]], "Attack Power"),
    "TAB_MENU_CELL_STATS_INFO_CELL_RANGED_POWER": (["asset", "level1", 18694, ["m_Text"]], "Dex Power"),
    "TAB_MENU_CELL_STATS_INFO_CELL_PHYS_CRITICAL": (["asset", "level1", 16368, ["m_Text"]], "Phys. Crit %"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MAGIC_POW": (["asset", "level1", 20801, ["m_Text"]], "Mgk. Power"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MAGIC_CRIT": (["asset", "level1", 19177, ["m_Text"]], "Mgk. Crit %"),
    "TAB_MENU_CELL_STATS_INFO_CELL_DEFENSE": (["asset", "level1", 16340, ["m_Text"]], "Defense"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MAGIC_DEF": (["asset", "level1", 16724, ["m_Text"]], "Mgk. Defense"),
    "TAB_MENU_CELL_STATS_INFO_CELL_EVASION": (["asset", "level1", 18322, ["m_Text"]], "Evasion %"),
    "TAB_MENU_CELL_STATS_INFO_CELL_MOVE_SPD": (["asset", "level1", 16489, ["m_Text"]], "Mov Spd %"),
    "TAB_MENU_CELL_OPTIONS_BUTTON_SAVE_AND_QUIT": (["managed", "Assembly-CSharp.dll", 100665768, 194], "Save & Quit"),
    "SHOP_TAB_GEAR": (["managed", "Assembly-CSharp.dll", 100665555, 111], "Equipment"),
    "SHOP_TAB_CONSUMABLE": (["managed", "Assembly-CSharp.dll", 100665555, 219], "Consumables"),
    "SHOP_TAB_TRADE": (["managed", "Assembly-CSharp.dll", 100665555, 327], "Trade Items"),
    "SHOP_TAB_BUYBACK": (["managed", "Assembly-CSharp.dll", 100665555, 435], "Sold Items"),
    "ENCHANTER_GUI_BUTTON_ENCHANT_INSERT_ITEM": (["managed", "Assembly-CSharp.dll", 100665477, 2441], "Insert item to enchant"),
    "ENCHANTER_GUI_BUTTON_ENCHANT_ENCHANT": (["managed", "Assembly-CSharp.dll", 100665477, 1359], "Enchant Item"),
    "ENCHANTER_GUI_BUTTON_ENCHANT_REROLL": (["managed", "Assembly-CSharp.dll", 100665477, 1313], "Re-roll Enchant"),
    "ENCHANTER_GUI_BUTTON_ENCHANT_UNABLE": (["managed", "Assembly-CSharp.dll", 100665477, 1426], "Cannot enchant"),
    "ENCHANTER_GUI_STATUS_NO_ENCHANT": (["managed", "Assembly-CSharp.dll", 100665477, 1375], "No enchantment applied on this item"),
    "ENCHANTER_GUI_STATUS_UNABLE_TO_ENCHANT": (["managed", "Assembly-CSharp.dll", 100665477, 1442], "Item cannot be enchanted"),
    "SKILL_CONTROL_TYPE_PASSIVE": (["managed", "Assembly-CSharp.dll", 100666244, 136], "Passive Skill"),
    "COMBAT_COLLIDER_TYPE_OFFENSIVE": (["managed", "Assembly-CSharp.dll", 100666244, 175], "Action Skill"),
    "COMBAT_COLLIDER_TYPE_SUPPORT": (["managed", "Assembly-CSharp.dll", 100666244, 193], "Support Skill"),
    "SETTINGS_VIDEO_CELL_SCREEN_MODE_OPTION_1": (["asset", "level0", 2829, ["m_Options", "m_Options", 0, "m_Text"]], "Windowed"),
    "SETTINGS_VIDEO_CELL_SCREEN_MODE_OPTION_2": (["asset", "level0", 2829, ["m_Options", "m_Options", 1, "m_Text"]], "Fullscreen (Borderless)"),
    "SETTINGS_VIDEO_CELL_SCREEN_MODE_OPTION_3": (["asset", "level0", 2829, ["m_Options", "m_Options", 2, "m_Text"]], "Fullscreen"),
    "SETTINGS_VIDEO_CELL_TEXTURE_FILTERING_OPTION_1": (["asset", "level0", 2775, ["m_Options", "m_Options", 0, "m_Text"]], "Bilinear (Smooth)"),
    "SETTINGS_VIDEO_CELL_TEXTURE_FILTERING_OPTION_2": (["asset", "level0", 2775, ["m_Options", "m_Options", 1, "m_Text"]], "Nearest (Crunchy)"),
}
ITEM_RARITIES = ("Common", "Rare", "Exotic", "Legendary", "Cosmetic", "Quest")
RARITY_LABELS = ROOT / "localization/item-rarity-labels.json"
SHARE_PROGRESS_TOKEN = 100667543
QUEST_PROGRESS_NOTE = ["managed", "Assembly-CSharp.dll", 100667502, 264]
LOCAL_PURCHASE_PREFIX = ["managed", "Assembly-CSharp.dll", 100667240, 225]
LOCAL_PURCHASE_KEY = "VNREVIVAL_LOCAL_PURCHASE_COST"
TOOLTIP_LABELS = (
    (100665477, 1822, "{0} {1}", "VNREVIVAL_ENCHANT_CURRENCY_PRICE"),
    (100665477, 2060, "{0}/{1} {2}", "VNREVIVAL_ENCHANT_TRADE_PRICE"),
    (100666230, 253, "{0} {1}", "VNREVIVAL_GEAR_VENDOR_PRICE"),
    (100666235, 110, "{0} ({1} Weapon)", "VNREVIVAL_TOOLTIP_WEAPON_TYPE"),
    (100666240, 225, "{0} {1}", "VNREVIVAL_ITEM_VENDOR_PRICE"),
    (100666240, 274, "{0} {1} <color=grey>({2} each)</color>", "VNREVIVAL_ITEM_VENDOR_PRICE_MULTIPLE"),
    (100666244, 254, "{0} Skill", "VNREVIVAL_TOOLTIP_SKILL_TYPE"),
)


def rows(path):
    with path.open() as stream:
        for line in stream:
            yield json.loads(line)


def normalize(value):
    return re.sub("[^A-Z_0-9]", "", value.upper().replace(" ", "_").replace("/", "_"))


def key_for(prefix, name, suffix):
    return "_".join(part for part in (prefix, normalize(name), suffix) if part)


def equipment_stat_aliases(static_rows):
    aliases = {}
    prefix = "Canvas_Tooltips/_dolly_tooltips/_tooltip_equip/_itemToolTipBase/_tab_equipStats/"
    for row in static_rows:
        if row["scene"] != "01_rootScene" or not row["path"].startswith(prefix):
            continue
        tag = re.fullmatch(r"_statCell_([A-Za-z]+)Tag", row["path"].rsplit("/", 1)[-1])
        if tag:
            name = re.sub(r"[A-Z]", lambda letter: "_" + letter.group(), tag[1])
            key = key_for("ITEM_STAT_DISPLAY", name, "")
            require(key not in aliases, f"Duplicate equipment stat caption: {key}")
            aliases[key] = row["key"]
    require(len(aliases) == 17, "Incomplete stock equipment stat caption set")
    return aliases


def dialog_key(base, path, local=None):
    if local:
        if len(path) < 4 or path[:2] != ["_localDialogBranch", "dialogs"]:
            return None
        prefix = f"{base}_{local}_DIALOG_{path[2]}"
        suffix = path[3:]
    else:
        if len(path) == 2 and path[0] in QUICK_KEYS:
            return f"{base}_{QUICK_KEYS[path[0]]}_{path[1]}"
        if len(path) < 5 or path[2] != "dialogs":
            return None
        branch = {"_dialogBranches": "BRANCH", "_introductionBranches": "INTRODUCTION_BRANCH"}.get(path[0])
        if not branch:
            return None
        prefix = f"{base}_{branch}_{path[1]}_DIALOG_{path[3]}"
        suffix = path[4:]
    if suffix == ["_dialogInput"]:
        return f"{prefix}_INPUT"
    if len(suffix) == 2 and suffix[0] == "_altInputs":
        return f"{prefix}_INPUT_ALT_{suffix[1]}"
    if len(suffix) == 3 and suffix[0] == "_dialogSelections" and suffix[2] == "_selectionCaption":
        return f"{prefix}_SELECTION_{suffix[1]}"
    return None


def runtime_key(unit, objects, fields, local_dialogue):
    locator = unit["id"]
    if locator[0] == "display-overlay":
        kind, file, number, _ = locator[1:]
        if kind in NAME_KEYS:
            return key_for(NAME_KEYS[kind][0], unit["sourceText"], NAME_KEYS[kind][1])
        if kind == "unassigned-class-name":
            return "PLAYER_CLASS_EMPTY_NAME"
        if kind == "dialogue-speaker-name" and (obj := objects.get((file, number))):
            return normalize(obj["name"]) + "_NAME_TAG"
        return None
    if locator[0] != "asset":
        return None
    file, number, path = locator[1:]
    obj = objects.get((file, number))
    if len(path) == 1 and path[0] in ASSET_KEYS:
        prefix, source_field, suffix = ASSET_KEYS[path[0]]
        stock = fields.get((file, number, source_field))
        if stock:
            return key_for(prefix, stock, suffix)
    if obj and obj["class"] == "ScriptableDialogData":
        return dialog_key(normalize(obj["name"]), path)
    if (scene := local_dialogue.get((file, number))) and obj["class"] == "DialogTrigger":
        path_suffix = "/".join(scene["path"][-3:])
        local = normalize(f'LOCAL_BRANCH_{scene["scene"]}_{path_suffix}')
        return dialog_key(normalize(scene["dialogName"]), path, local)
    if obj and obj["class"] == "ScriptableQuest" and len(path) == 4:
        if path[:2] == ["_questObjective", "_questTriggerRequirements"] and path[3] in ("_prefix", "_suffix"):
            trigger = obj["fields"][path[0]][path[1]][path[2]]["_questTriggerTag"]
            return key_for("QUEST_TRIGGER", trigger, path[3][1:].upper()) if trigger else None
    return None


def locale_names():
    source = CATALOG.read_text().split("export const SITE_LOCALE_NATIVE_NAMES:", 1)[1].split("};", 1)[0]
    pattern = r'^\s*(?:"([\w-]+)"|([\w-]+)):\s*("(?:[^"\\]|\\.)*"),'
    return {quoted or bare: json.loads(name) for quoted, bare, name in re.findall(pattern, source, re.M)}


def russian_targets():
    payloads()  # Recheck the original accepted Russian files and source fingerprints.
    coverage = read(ROOT / ".asset-work/ru-editorial-cycle03/derived/coverage.json")
    return {encoded(row["id"]): row["targetText"] for row in coverage["direct"]}


def template_contracts():
    cases = read(ROOT / "localization/ru/special-composed.json")["cases"]
    return {f"{case['id']}/{index}": row for case in cases
            for index, row in enumerate(case["variants"], 1)}


def target_layers(audit, units):
    for wave in range(1, 6):
        path = ROOT / f"localization/audit/text-acceptance-21474249-wave-{wave}.json"
        receipt = read(path)
        require(receipt["sourceInventorySha"] == audit["sourceInventorySha"], "Wave source changed")
        for lane in receipt["locales"]:
            locale = lane["locale"]
            require(lane["openTextFindings"] == 0, f"Open text findings in {locale}")
            targets = {}
            templates = {}
            for name, expected in lane["artifacts"].items():
                target = ROOT / name
                require(digest(target) == expected, f"Accepted locale bytes changed: {name}")
                if target.name == "templates.jsonl":
                    for row in rows(target):
                        require(row["id"] not in templates, f"Duplicate template ID: {row['id']}")
                        templates[row["id"]] = row["target"]
                    continue
                if target.parent.name != "packets":
                    continue
                for row in rows(target):
                    identity = encoded(row["id"])
                    require(identity in units and identity not in targets, f"Unbound or duplicate ID: {row['id']}")
                    targets[identity] = row["target"]
            require(set(targets) == {key for key, unit in units.items() if unit["id"][0] != "texture-wording"},
                    f"Accepted text coverage changed: {locale}")
            require(len(templates) == lane["templates"] == 125, f"Missing accepted templates for {locale}")
            yield locale, targets, templates
    yield "ru", russian_targets(), {key: row["targetTemplate"] for key, row in template_contracts().items()}


def bind_template(target, parameters):
    by_name = {name: str(i) for i, name in enumerate(parameters)}
    found = set()

    def replace(match):
        name, formatting = match.groups()
        require(name in by_name, f"Unexpected template parameter: {name}")
        found.add(name)
        return "{" + by_name[name] + (formatting or "") + "}"

    result = re.sub(r"\{(\w+)(:[^{}]+)?\}", replace, target)
    require(found == set(parameters), "Missing template parameters")
    return result


def tutorial_formats(contracts, template_routes):
    names = [name for name in contracts if name.startswith(("level-up-menu-tutorials/", "auto-pickup-tutorials/"))]
    stock = {(row["file"], row["methodToken"], row["ilOffset"]): row["value"]
             for row in rows(MANAGED_LITERALS)}
    for name in names:
        contract = contracts[name]
        tag, *segments = contract["sourceValues"]
        require([stock[tuple(source[1:])] for source in contract["sourceIds"]] == contract["sourceValues"],
                f"Stock tutorial changed: {name}")
        require(all(segments) and len(segments) == len(contract["parameters"]) + 1,
                f"Invalid tutorial format: {name}")
        key = "VNREVIVAL_TUTORIAL_" + name.replace("/", "_")
        template_routes[name] = key
        yield {"tag": tag, "key": key, "segments": segments}


def system_receiver_formats(contracts, template_routes):
    result = {}
    for channel, indices in SYSTEM_RECEIVER_TEMPLATES.items():
        shapes = {}
        for index in indices:
            name = f"generated-network-notices/{index}"
            contract = contracts[name]
            values = contract["sourceValues"]
            parameters = contract["parameters"]
            numeric = channel == "gameLogic" and bool(parameters)
            if numeric:
                require(len(values) == len(parameters) == 1 and values[0].count("{0}") == 1,
                        f"Unexpected numeric receiver format: {name}")
                prefix, suffix = values[0].split("{0}")
            else:
                require(len(values) <= 2 and len(parameters) <= 1, f"Unexpected receiver format: {name}")
                prefix, suffix = (("", values[0]) if parameters and len(values) == 1
                                  else (values[0], values[1] if len(values) == 2 else ""))
            shape = (prefix, suffix, bool(parameters), numeric)
            if shape not in shapes:
                shapes[shape] = {"prefix": prefix, "suffix": suffix, "key": f"VNREVIVAL_SYSTEM_NOTICE_{index}",
                                 "withNickname": bool(parameters), "numeric": numeric}
            template_routes[name] = shapes[shape]["key"]
        result[channel] = list(shapes.values())
        for index, (alias, suffix, number_first) in SYSTEM_NAMED_FORMATS[channel].items():
            name = f"generated-network-notices/{index}"
            contract = contracts[name]
            values = contract["sourceValues"]
            key = f"VNREVIVAL_SYSTEM_NOTICE_{index}"
            if len(contract["parameters"]) == 1:
                require(len(values) == 2 and all(values), f"Unexpected single-name notice: {name}")
                prefix, end = values
                middle = ""
            else:
                require(len(contract["parameters"]) == 2 and len(values) == 1
                        and values[0].count("{0}") == values[0].count("{1}") == 1,
                        f"Unexpected named numeric notice: {name}")
                prefix, remainder = values[0].split("{0}")
                middle, end = remainder.split("{1}")
                require(middle, f"Missing numeric delimiter: {name}")
            result[channel].append({"prefix": prefix, "suffix": end, "key": key, "withNickname": True,
                                    "middle": middle, "namePrefix": alias, "nameSuffix": suffix,
                                    "numberFirst": number_first, "fallbackNamePrefix": "ITEM" if index == 33 else ""})
            template_routes[name] = key
    return result


def yaml_line(key, value):
    # JSON-quoted strings are YAML double-quoted scalars. ASCII escaping avoids
    # line folding for NEL and Unicode separators inside translated content.
    return f"{json.dumps(key)}: {json.dumps(value)}\n"


def static_ui_groups(units, objects, display, upstream, stock_values):
    groups = defaultdict(set)
    already_routed = {identity for group in upstream.values() for identity, _ in group} | stock_values.keys()
    for entry in display["bindings"]:
        file, number, path, scene = (entry[name] for name in ("file", "pathId", "path", "scene"))
        if not scene and file != "resources.assets":
            continue
        obj = objects[(file, number)]
        kind = obj["class"]
        if any(not part or "/" in part or "\x1f" in part for part in path):
            continue
        if kind == "UnityEngine.UI.Dropdown":
            options = obj["fields"]["m_Options"]["m_Options"]
            for index in range(len(options)):
                identity = encoded(["asset", file, number, ["m_Options", "m_Options", index, "m_Text"]])
                if identity in units and identity not in already_routed:
                    stock = units[identity]["sourceText"]
                    slot = f"{kind}/{len(options)}/{index}"
                    groups[(slot, scene, "/".join(path), stock)].add((identity, stock))
            continue
        field = {"UnityEngine.UI.Text": "m_Text", "TMPro.TextMeshProUGUI": "m_text",
                 "TMPro.TextMeshPro": "m_text", "TextMesh": "m_Text"}.get(kind)
        if not field:
            continue
        identity = encoded(["asset", file, number, [field]])
        if identity in units and identity not in already_routed:
            stock = units[identity]["sourceText"]
            runtime_kind = "UnityEngine.TextMesh" if kind == "TextMesh" else kind
            groups[(runtime_kind, scene, "/".join(path), stock)].add((identity, stock))
    return groups


def ui_variant_groups(units, objects, display, ui, stock_values):
    locations = {(row["file"], row["pathId"]): row for row in display["bindings"]}
    variants = defaultdict(set)
    for row in ui["bindings"]:
        identity = encoded(row["id"])
        if "path" not in row or identity not in units or identity in stock_values:
            continue
        _, file, number, field = row["id"]
        location = locations.get((file, number))
        if not location or not location["scene"] and file != "resources.assets":
            continue
        path = location["path"]
        if not path or any(not part or "/" in part or "\x1f" in part for part in path):
            continue
        require(path == row["path"], f"Loader UI route differs from stock transform: {row['id']}")
        obj = objects[(file, number)]
        kind = obj["class"]
        if kind == "UnityEngine.UI.Dropdown":
            options = obj["fields"]["m_Options"]["m_Options"]
            require(field[:2] == ["m_Options", "m_Options"] and field[3:] == ["m_Text"]
                    and options[field[2]]["m_Text"] == row["stock"], f"Invalid dropdown route: {row['id']}")
            kind = f"{kind}/{len(options)}/{field[2]}"
        else:
            require(kind == "UnityEngine.UI.Text" and field == ["m_Text"], f"Invalid loader text route: {row['id']}")
        locator = (kind, location["scene"], "/".join(path), row["stock"])
        variants[locator].add(identity)
    for identity, unit in units.items():
        locator = unit["id"]
        if locator[0] != "asset" or locator[-1] != ["_resourceNodeTag"]:
            continue
        _, file, number, _ = locator
        obj = objects[(file, number)]
        require(obj["class"] == "ResourceEntity", f"Unexpected resource label owner: {locator}")
        location = locations[(file, number)]
        path = location["path"]
        if not path or any(not part or "/" in part or "\x1f" in part for part in path):
            continue
        stock = unit["sourceText"]
        require(obj["fields"]["_resourceNodeTag"] == stock, f"Unexpected stock resource label: {locator}")
        variants[("ResourceEntity", location["scene"], "/".join(path), stock)].add(identity)
    for locator, sources in sorted(variants.items()):
        kind, scene, path, stock = locator
        key = "VNREVIVAL_UI_VARIANT_" + sha256(encoded(locator)).hexdigest().upper()
        yield {"kind": kind, "scene": scene, "path": path, "stock": stock, "key": key}, sources


def local_managed_groups(units, upstream, contracts, template_routes):
    bound = {identity for group in upstream.values() for identity, _ in group}
    report = read(MANAGED_SETTERS)
    stock_inputs = read(ROOT / "assets/build-21474249/text/inventory.json")["inputs"]
    require(report["build"] == BUILD
            and report["assemblySha256"] == stock_inputs["Managed/Assembly-CSharp.dll"],
            "Local display setters must match the stock assembly")
    known = {(token, offset): call for token, offset, call in report["setters"]}
    composites = {(row["token"], row["offset"]): row for row in report["composites"]}
    methods = defaultdict(list)
    for row in rows(MANAGED_LITERALS):
        methods[row["methodToken"]].append(row)
    lobby_templates = {encoded(row["sourceIds"][0]): name for name, row in contracts.items()
                       if name.startswith("steam-lobby-join-status/")}
    notices = {}
    for template, (field, name_prefix, name_suffix, sink) in LOCAL_NOTICES.items():
        contract = contracts[template]
        prefix, *suffix = contract["sourceValues"]
        locations = contract["sourceIds"]
        token = locations[0][2]
        require(len(contract["parameters"]) == 1 and len(locations) == len(suffix) + 1 <= 2
                and all(row[0] == "managed" and row[2] == token for row in locations),
                f"Invalid local notice contract: {template}")
        stock = {row["ilOffset"]: row["value"] for row in methods[token]}
        require([stock[row[3]] for row in locations] == contract["sourceValues"],
                f"Stock local notice changed: {template}")
        key = f"VNREVIVAL_NOTICE_{token}_{locations[-1][3]}"
        template_routes[template] = key
        notices[encoded(locations[-1])] = {
            "key": key, "consumer": sink, "noticeField": field, "noticePrefix": prefix,
            "noticeSuffix": suffix[0] if suffix else "", "namePrefix": name_prefix, "nameSuffix": name_suffix,
        }
    token = LOCAL_PURCHASE_PREFIX[2]
    stock = {row["ilOffset"]: row["value"] for row in methods[token]}
    require(stock[225] == units[encoded(LOCAL_PURCHASE_PREFIX)]["sourceText"] == "Not enough "
            and stock[231] == ".", "Unexpected local purchase cost notice")
    notices[encoded(["managed", "Assembly-CSharp.dll", token, 231])] = {
        "key": LOCAL_PURCHASE_KEY, "consumer": "ChatBehaviour::Init_GameLogicMessage",
        "noticePrefix": "Not enough ", "noticeSuffix": ".", "noticeLocal": "ldloc.2",
        "namePrefix": "VNREVIVAL_CURRENCY", "fallbackNamePrefix": "ITEM", "nameSuffix": "NAME",
    }
    for token, literals in methods.items():
        values = [row["value"] for row in literals]
        bindings = []
        for ordinal, row in enumerate(literals):
            if row["type"] == "ChatBehaviour" and row["method"] not in {
                "OnClick_PartyChannel", "OnClick_ZoneChannel", "Send_ChatMessage", "New_ChatMessage",
                "<Client_HandleChatboxUpdate>g__Handle_ChatBoxControls|49_1",
            }:
                continue
            identity = encoded(["managed", row["file"], token, row["ilOffset"]])
            if identity in notices:
                bindings.append({"ordinal": ordinal, **notices[identity]})
                continue
            unit = units.get(identity)
            site = (token, row["ilOffset"])
            if (not unit or identity in bound or unit.get("delivery")
                    or (site not in known and site not in composites)):
                continue
            require(row["value"] == unit["sourceText"], f"Stock UI operand changed: {row['ilOffset']}")
            key = f"VNREVIVAL_LITERAL_{token}_{row['ilOffset']}"
            if site in composites:
                route = composites[site]
                upstream[key] = {(identity, row["value"])}
                bindings.append({"ordinal": ordinal, "key": key, "consumer": route["consumer"],
                                 "formatter": route["formatter"], "formatDistance": route["distance"],
                                 "followingOp": route.get("followingOp", ""), "intermediate": route.get("intermediate", "")})
                continue
            consumer = known[site]
            if consumer.startswith("lobby-status-"):
                template = lobby_templates[identity]
                contract = contracts[template]
                require(contract["sourceValues"] == [row["value"]] and not contract["parameters"],
                        f"Unexpected lobby status contract: {template}")
                template_routes[template] = key
            else:
                upstream[key] = {(identity, row["value"])}
            bindings.append({"ordinal": ordinal, "key": key, "consumer": consumer})
        if bindings:
            yield {"token": token, "stock": values, "bindings": bindings}


def local_field_groups(units, groups):
    by_field = {
        "TutorialTrigger": "_tutorialPrompt", "ResourceEntity": "_resourceNodeTag",
        "EquipUISlot": "_equipSlot_altTag",
        "ScriptableProfession": "_interactionTag",
    }
    field_names = {"equipment-slot-name": "_equipSlot_tag", "profession-name": "_professionName"}
    stock_classes = {(row["file"], row["pathId"]): row["class"] for row in rows(GAME_OBJECTS)}
    candidates = defaultdict(set)
    for identity, unit in units.items():
        locator = unit["id"]
        field = None
        if locator[0] == "display-overlay":
            field = field_names.get(locator[1])
        elif locator[0] == "asset" and len(locator[-1]) == 1:
            cls = stock_classes.get(tuple(locator[1:3]), "")
            name = locator[-1][0]
            if name == by_field.get(cls) or (name == "_menuCell_tag" and cls.endswith("MenuCell")):
                field = name
        if field:
            candidates[(field, unit["sourceText"])].add((identity, unit["sourceText"]))
    for (field, stock), ids in sorted(candidates.items()):
        key = "VNREVIVAL_FIELD_" + sha256(encoded([field, stock])).hexdigest().upper()
        groups[key] = ids
        yield {"field": field, "stock": stock, "key": key}


def stock_trigger_groups(units, objects, groups, contracts, template_routes):
    candidates = defaultdict(set)
    for identity, unit in units.items():
        locator = unit["id"]
        if locator[0] != "asset":
            continue
        obj = objects.get(tuple(locator[1:3]))
        if (obj and obj["class"] in ("CreepArena", "QuestTrigger", "NetTrigger")
                and locator[-1][0] == "_triggerMessage"):
            candidates[unit["sourceText"]].add((identity, unit["sourceText"]))
    colossus = {}
    for template, contract in contracts.items():
        if template.startswith("colossus-branch-pools/"):
            identity = encoded(contract["sourceIds"][0])
            stock = units[identity]["sourceText"]
            require(contract["sourceValues"] == [stock] and not contract["parameters"]
                    and stock not in candidates and stock not in colossus,
                    "Ambiguous Colossus stock notice")
            colossus[stock] = template
    for stock, bindings in sorted(candidates.items()):
        key = "VNREVIVAL_TRIGGER_" + sha256(encoded(stock)).hexdigest().upper()
        groups[key] = bindings
        yield {"stock": stock, "key": key}
    for stock, template in sorted(colossus.items()):
        key = "VNREVIVAL_TRIGGER_" + sha256(encoded(stock)).hexdigest().upper()
        template_routes[template] = key
        yield {"stock": stock, "key": key}


def skill_tooltip_formats(contracts, template_routes):
    stock = {(row["file"], row["methodToken"], row["ilOffset"]): row["value"]
             for row in rows(MANAGED_LITERALS)}
    result = []
    for index in (1, 2, 5, 6, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 21, 23):
        name = f"skill-tooltip-input-and-cost-macros/{index}"
        contract = contracts[name]
        require([stock[tuple(locator[1:])] for locator in contract["sourceIds"]] == contract["sourceValues"],
                f"Stock skill tooltip template changed: {name}")
        key = template_routes.setdefault(name, f"VNREVIVAL_SKILL_TOOLTIP_{index}")
        values = contract["sourceValues"]
        if index == 23:
            result.append({"key": key, "prefix": values[0], "conditionSeparator": values[1], "suffix": values[2]})
        elif index in (12, 13, 14):
            field = ("_recall", "_chargeAttack", "_dash")[index - 12]
            result.append({"key": key, "field": field, "prefix": values[1], "suffix": values[2]})
        elif index >= 16:
            requirement = ("MELEE", "HEAVY_MELEE", "RANGED", "HEAVY_RANGED", "MAGIC", "HEAVY_MAGIC")[index - 16]
            result.append({"key": key, "requirement": requirement})
        else:
            result.append({"key": key, "macro": values[0], "stock": values[1]})
    return result


def party_quest_formats(contracts, template_routes):
    stock = {(row["file"], row["methodToken"], row["ilOffset"]): row["value"]
             for row in rows(MANAGED_LITERALS) if row["method"] == "UserCode_Target_RecieveQuestShare__String"}
    for index in range(1, 5):
        name = f"party-quest-share/{index}"
        contract = contracts[name]
        require([stock[tuple(locator[1:])] for locator in contract["sourceIds"]] == contract["sourceValues"]
                and contract["parameters"] == ["sender", "quest"], f"Stock quest share template changed: {name}")
        prefix, separator, suffix = contract["sourceValues"]
        key = f"VNREVIVAL_PARTY_QUEST_SHARE_{index}"
        template_routes[name] = key
        yield {"prefix": prefix, "separator": separator, "suffix": suffix, "key": key}


def emote_formats(units, objects, groups):
    for identity, unit in units.items():
        locator = unit["id"]
        if locator[0] != "asset":
            continue
        obj = objects.get(tuple(locator[1:3]))
        path = locator[-1]
        if not obj or obj["class"] != "ScriptableEmoteList" or len(path) != 3 \
                or (path[0], path[-1]) != ("_emoteCommandList", "_emoteChatMessage"):
            continue
        stock = unit["sourceText"]
        require(obj["fields"][path[0]][path[1]][path[2]] == stock, f"Stock emote text changed: {locator}")
        key = f"VNREVIVAL_EMOTE_{path[1]}"
        require(key not in groups, f"Ambiguous stock emote text: {locator}")
        groups[key] = {(identity, stock)}
        yield {"prefix": "<color=yellow>", "suffix": f" {stock}</color>", "key": key, "withNickname": True}


def portal_dialog_formats(units, objects, groups):
    for path_id in (104733, 108037):
        obj = objects[("resources.assets", path_id)]
        require(obj["class"] == "DialogTrigger" and obj["fields"]["_useLocalDialogBranch"]
                and obj["fields"]["_scriptDialogData"]["m_PathID"] == 89438, f"Unexpected portal dialog: {path_id}")
        row = {"objectName": obj["gameObjectName"]}
        paths = {
            "prompt": (["_dialogInput"], "Where to?"),
            "cancel": (["_dialogSelections", 0, "_selectionCaption"], "Cancel"),
        }
        for kind, (fields, stock) in paths.items():
            locator = ["asset", "resources.assets", path_id, ["_localDialogBranch", "dialogs", 0, *fields]]
            identity = encoded(locator)
            require(units[identity]["sourceText"] == stock, f"Unexpected prompt in portal dialog: {path_id}")
            key = f"VNREVIVAL_PORTAL_DIALOG_{path_id}_{kind.upper()}"
            row[kind] = key
            groups[key] = {(identity, stock)}
        yield row


def quest_row_formats(units, groups):
    layouts = {
        100665522: ("list", {93: None, 307: None, 360: None, 413: None, 465: None, 520: None, 607: None,
                             673: "<color=#f7e98e>", 712: "<color=#f7e98e>", 866: "", 921: "<color=#e8f48c>"}),
        100665809: ("log", {289: None, 371: None, 437: "<color=#f7e98e>", 476: "<color=#f7e98e>"}),
    }
    for token, (surface, entries) in layouts.items():
        for offset, prefix in entries.items():
            identity = encoded(["managed", "Assembly-CSharp.dll", token, offset])
            stock = units[identity]["sourceText"]
            require(("{0}" in stock and "{1}" in stock) if prefix is None else "{" not in stock,
                    f"Unexpected quest row format: {token}/{offset}")
            key = f"VNREVIVAL_QUEST_ROW_{token}_{offset}"
            groups[key] = {(identity, stock)}
            yield {"surface": surface, "stock": stock, "key": key, "suffixOnly": prefix is not None,
                   "suffixPrefix": prefix or ""}


def scroll_trigger_labels(units, objects):
    labels = []
    keys = {}
    for (file, number), obj in objects.items():
        if obj["class"] != "ScriptableQuest":
            continue
        requirements = obj["fields"]["_questObjective"]["_questTriggerRequirements"]
        for index, trigger in enumerate(requirements):
            tag = trigger["_questTriggerTag"]
            if tag != "useScroll":
                continue
            prefix, suffix = trigger["_prefix"], trigger["_suffix"]
            key = "VNREVIVAL_SCROLL_TRIGGER_" + sha256(encoded([tag, prefix, suffix])).hexdigest().upper()
            required = trigger["_triggerEmitsNeeded"]
            quest = obj["fields"]["_questName"]
            require(required == 1 and quest, f"Unexpected stock scroll requirement: {number}")
            labels.append({"tag": tag, "prefix": prefix, "suffix": suffix, "key": key,
                           "quest": quest, "required": required})
            for field, stock in (("_prefix", prefix), ("_suffix", suffix)):
                identity = encoded(["asset", file, number, ["_questObjective", "_questTriggerRequirements", index, field]])
                require(units[identity]["sourceText"] == stock, f"Scroll trigger label changed: {number}/{field}")
                keys[identity] = key + field.upper()
    require(len(labels) == 9 and len({row["key"] for row in labels}) == 9, "Ambiguous stock scroll objectives")
    return labels, keys


def equipment_bonus_groups(units, objects, groups):
    armor_types = {"ScriptableHelm", "ScriptableChestpiece", "ScriptableLeggings"}
    fields = {
        "_equipConditionActivation": "_equipConditionDescription",
        "_equipSkillBonuses": "_skillBonusDescriptor",
        "_equipWeaponTypeBonuses": "_weaponTypeBonusDescriptor",
    }
    descriptors = defaultdict(set)
    for identity, unit in units.items():
        locator = unit["id"]
        if locator[0] != "asset":
            continue
        obj = objects.get(tuple(locator[1:3]))
        path = locator[-1]
        if obj and obj["class"] in armor_types and fields.get(path[0]) == path[-1]:
            descriptors[unit["sourceText"]].add((identity, unit["sourceText"]))
    require(sum(map(len, descriptors.values())) == 21, "Unexpected stock armor bonus inventory")
    for key, offsets, stock in (
        ("VNREVIVAL_EQUIPMENT_BONUS_PREFIX", (1000, 1190, 1604), "<color=lime>Equip: "),
        ("VNREVIVAL_EQUIPMENT_BONUS_DURATION", (935,), "<color=yellow> Lasts for <color=yellow>{0} sec.</color></color>"),
    ):
        for offset in offsets:
            identity = encoded(["managed", "Assembly-CSharp.dll", 100666231, offset])
            require(units[identity]["sourceText"] == stock, f"Stock tooltip format changed: {offset}")
            groups[key].add((identity, stock))
    for stock, bindings in sorted(descriptors.items()):
        key = "VNREVIVAL_EQUIPMENT_BONUS_" + sha256(encoded(stock)).hexdigest().upper()
        groups[key] = bindings
        yield {"stock": stock, "key": key}


def stock_display_exceptions(units, objects, contracts, template_routes):
    broadcasts = [
        {"template": name, "sourceIds": contracts[name]["sourceIds"],
         "stock": contracts[name]["sourceValues"],
         "reason": "These stock senders and AtlyssNetworkManager.ProcessInput host console text share "
                   "the ServerMessage.servMsg payload. The client message has no origin or notice identifier."}
        for index in HOST_BROADCAST_EXCEPTIONS
        if (name := f"generated-network-notices/{index}") not in template_routes
    ]
    exceptions = []
    for notice in broadcasts:
        for locator in notice["sourceIds"]:
            if (identity := encoded(locator)) in units:
                exceptions.append({"id": locator, "stock": units[identity]["sourceText"],
                                   "template": notice["template"], "reason": notice["reason"]})
    for file, path_id in (("level1", 16227), ("resources.assets", 90562), ("resources.assets", 106655)):
        locator = ["asset", file, path_id, ["m_Text"]]
        stock = units[encoded(locator)]["sourceText"]
        require(stock == "Atlyss Lobby", f"Unexpected editable lobby value: {locator}")
        exceptions.append({"id": locator, "stock": stock,
                           "reason": "MainMenuManager reads the editable LobbyListManager._lobbyNameInput.text "
                                     "into AtlyssNetworkManager._serverName when hosting and restores the saved "
                                     "host profile into the same field."})
    equipment = [obj for obj in objects.values() if "_equipSkillBonuses" in obj["fields"]]
    bonuses = [bonus for obj in equipment for bonus in obj["fields"]["_equipSkillBonuses"]]
    require(len(equipment) == 229 and len(bonuses) == 12, "Stock equipment evidence changed")
    for offset, field in ((1283, "_skillConditionPowerBonus"), (1405, "_skillConditionDurationBonus")):
        require(all(bonus[field] == 0 for bonus in bonuses), f"Stock equipment can display {field}")
        locator = ["managed", "Assembly-CSharp.dll", 100666231, offset]
        exceptions.append({"id": locator, "stock": units[encoded(locator)]["sourceText"],
                           "reason": f"EquipToolTip.Apply_EquipStats displays this format only when {field} "
                                     "is positive. All 12 skill-bonus entries across 229 stock equipment "
                                     "objects have zero in that field.",
                           "stockSourceObjectsSha256": digest(GAME_OBJECTS)})
    return broadcasts, exceptions


def build(output, ui_adapter=None, rtl_library=None, shaping_files=None):
    require(not rtl_library or ui_adapter, "The right-to-left library requires the UI adapter")
    require(not shaping_files or ui_adapter, "The shaping library requires the UI adapter")
    summary = ROOT / "localization/audit/text-acceptance-21474249-all-locales.json"
    audit = read(summary)
    require(audit["build"] == BUILD and audit["openTextFindings"] == 0, "Missing full text acceptance")
    for name, expected in audit["evidence"].items():
        require(digest(ROOT / name) == expected, f"Accepted receipt changed: {name}")
    source = ROOT / ".asset-work/atlyss-source-inventory-v6.json"
    require(digest(source) == audit["sourceInventorySha"], "Accepted English inventory changed")
    units = {encoded(unit["id"]): unit for unit in read(source)["units"]}
    objects = {(obj["file"], obj["pathId"]): obj for obj in rows(GAME_OBJECTS)}
    fields = {(file, number, key): value for (file, number), info in objects.items()
              for key, value in info["fields"].items() if isinstance(value, str)}
    for unit in units.values():
        locator = unit["id"]
        if locator[0] in ("asset", "display-overlay"):
            file, number, path = locator[-3:]
            if len(path) == 1:
                stock = unit["sourceText"]
                actual = fields.setdefault((file, number, path[0]), stock)
                require(actual == stock, f"Inconsistent stock field: {locator}")

    display = read(DISPLAY_PATHS)
    ui = read(UI_BINDINGS)
    require(display["stockSourceObjectsSha256"] == digest(GAME_OBJECTS)
            and ui["displayPathsSha256"] == digest(DISPLAY_PATHS) and ui["loaderRevision"] == REVISION,
            "Binding inputs changed")
    require(display["build"] == ui["build"] == BUILD and ui["loaderRevision"] == REVISION and
            display["stockSourceObjectsSha256"] == digest(GAME_OBJECTS) and
            ui["displayPathsSha256"] == digest(DISPLAY_PATHS), "Display binding provenance changed")
    local_dialogue = {(row["file"], row["pathId"]): row for row in display["bindings"] if "dialogName" in row}
    quest_labels, quest_keys = scroll_trigger_labels(units, objects) if ui_adapter else ([], {})
    groups = defaultdict(set)
    for identity, unit in units.items():
        if key := quest_keys.get(identity) or runtime_key(unit, objects, fields, local_dialogue):
            groups[key].add((identity, unit["sourceText"]))
            if key.endswith("_COMPLETE_RETURN_MESSAGE"):
                groups[key + "_TRACK"].add((identity, unit["sourceText"]))
    counter_paths = set(CAMERA_COUNTERS.values())
    camera_counters = {}
    if ui_adapter:
        for row in display["bindings"]:
            if tuple(row["path"][-2:]) not in counter_paths:
                continue
            if not ({"_dolly_videoSettingsTab", "_dolly_inputSettingsTab"} & set(row["path"])):
                continue
            identity = encoded(["asset", row["file"], row["pathId"], ["m_Text"]])
            if identity in units:
                camera_counters[identity] = units[identity]["sourceText"]
    boot_settings_labels = {}
    for row in ui["bindings"]:
        identity = encoded(row["id"])
        if identity in units:
            require(row["stock"] == units[identity]["sourceText"], f"Stock UI label changed: {row['id']}")
            if identity not in camera_counters:
                groups[row["key"]].add((identity, row["stock"]))
                if ui_adapter and row["key"].startswith("SETTINGS_") and row["id"][1] == "level0":
                    boot_settings_labels.setdefault(row["key"], set()).add(identity)
    require(not ui_adapter or len(camera_counters) == 20, "Unexpected stock camera counter coverage")
    require(not ui_adapter or all(len(boot_settings_labels.get(key, ())) == 1 for key in CAMERA_COUNTERS),
            "Incomplete boot camera label coverage")
    upstream_local_hits = set()
    for row in rows(MANAGED_LITERALS):
        entry = (row["type"], row["method"], row["value"])
        if entry in UPSTREAM_LOCAL_LITERALS:
            identity = encoded(["managed", row["file"], row["methodToken"], row["ilOffset"]])
            require(identity in units and units[identity]["sourceText"] == row["value"], f"Stock display source changed: {entry}")
            groups[UPSTREAM_LOCAL_LITERALS[entry]].add((identity, row["value"]))
            upstream_local_hits.add(entry)
    require(upstream_local_hits == UPSTREAM_LOCAL_LITERALS.keys(), "Incomplete pinned loader display matches")
    upstream_fragments = {}
    for key, (token, offsets, stock, prefix, suffix) in UPSTREAM_DISPLAY_FRAGMENTS.items():
        identities = {encoded(["managed", "Assembly-CSharp.dll", token, offset]) for offset in offsets}
        require(all(units[identity]["sourceText"] == stock for identity in identities),
                f"Unexpected loader display fragment: {key}")
        upstream_fragments[key] = (identities, prefix, suffix)
    compare_prefix = encoded(COMPARE_PREFIX_ID)
    quantity_entry = encoded(QUANTITY_ENTRY_ID)
    require(units[compare_prefix]["sourceText"] == "Compare Gear ["
            and units[quantity_entry]["sourceText"] == "1", "Unexpected stock comparison or quantity text")
    static_rows = []
    managed_rows = []
    field_rows = []
    trigger_rows = []
    equipment_rows = []
    variant_rows = []
    contracts = template_contracts()
    template_routes = dict(TEMPLATE_ROUTES)
    if ui_adapter:
        variant_rows = list(ui_variant_groups(units, objects, display, ui, camera_counters))
        for locator, bindings in sorted(static_ui_groups(units, objects, display, groups, camera_counters).items()):
            kind, scene, path, stock = locator
            key = "VNREVIVAL_STATIC_" + sha256(encoded(locator)).hexdigest().upper()
            groups[key] = bindings
            static_rows.append({"kind": kind, "scene": scene, "path": path, "stock": stock, "key": key})
        managed_rows = list(local_managed_groups(units, groups, contracts, template_routes))
        field_rows = list(local_field_groups(units, groups))
        trigger_rows = list(stock_trigger_groups(units, objects, groups, contracts, template_routes))
        equipment_rows = list(equipment_bonus_groups(units, objects, groups))
    equipment_aliases = equipment_stat_aliases(static_rows) if ui_adapter else {}
    names = locale_names()
    gallery_labels = read(ROOT / "localization/gallery-interface-labels.json")
    require(gallery_labels["source"] == ["Mods", "All", "Language", "Translator Mode", "WASD (8 Directional)", "- Select Waypoint -"]
            and gallery_labels["locales"].keys() == audit["locales"].keys(), "Incomplete gallery control labels")
    stat_caption_overrides = gallery_labels["statsOverrides"]
    require(stat_caption_overrides.keys() <= gallery_labels["locales"].keys(), "Unknown stats caption locale")
    player_column_overrides = gallery_labels["playerColumnOverrides"]
    require(player_column_overrides.keys() <= gallery_labels["locales"].keys(), "Unknown player column locale")
    host_connection_labels = gallery_labels["hostConnectionLabels"]
    require(host_connection_labels.keys() == gallery_labels["locales"].keys(), "Incomplete host connection labels")
    host_connection_source = encoded(["managed", "Assembly-CSharp.dll", 100666611, 69])
    require(units[host_connection_source]["sourceText"] == "[connID: {0}] {1} {2}", "Unexpected host client format")
    arena_status_captions = gallery_labels["arenaStatusCaptions"]
    require(arena_status_captions.keys() <= gallery_labels["locales"].keys(), "Unknown arena status locale")
    arena_status_source = encoded(["managed", "Assembly-CSharp.dll", 100665281, 83])
    require(units[arena_status_source]["sourceText"] == "SET", "Stock arena PvP status changed")
    strafe_mode_captions = gallery_labels["strafeModeCaptions"]
    require(strafe_mode_captions.keys() == gallery_labels["locales"].keys(), "Incomplete strafe mode captions")
    map_zone_captions = gallery_labels["mapZoneCaptions"]
    require(map_zone_captions.keys() == gallery_labels["locales"].keys(), "Incomplete map zone captions")
    lobby_search_captions = gallery_labels["lobbySearchCaptions"]
    require(lobby_search_captions.keys() == gallery_labels["locales"].keys(), "Incomplete lobby search captions")
    rarity_labels = read(RARITY_LABELS)
    require(tuple(rarity_labels["source"]) == ITEM_RARITIES
            and rarity_labels["locales"].keys() == audit["locales"].keys(), "Incomplete item rarity labels")
    loader_label_ids = {}
    for key, (locator, stock) in LOADER_MENU_LABELS.items():
        identity = encoded(locator)
        require(units[identity]["sourceText"] == stock, f"Stock menu label changed: {key}")
        loader_label_ids[key] = identity
    editions = {}
    receiver_formats = []
    tutorials = []
    system_formats = {}
    tooltip_formats = []
    party_formats = []
    chat_emotes = []
    portal_dialogs = []
    quest_captions = []
    stock_templates = {"condition-tooltip-repeat-and-duration/1": ""} if ui_adapter else {}
    if ui_adapter:
        tutorials = list(tutorial_formats(contracts, template_routes))
        system_formats = system_receiver_formats(contracts, template_routes)
        share_prefix = encoded(["managed", "Assembly-CSharp.dll", SHARE_PROGRESS_TOKEN, 144])
        share_middle = encoded(["managed", "Assembly-CSharp.dll", SHARE_PROGRESS_TOKEN, 166])
        require(units[share_prefix]["sourceText"] == "Sharing " and units[share_middle]["sourceText"] == " to ",
                "Unexpected stock quest share progress message")
        system_formats["direct"].append({
            "prefix": "Sharing ", "middle": " to ", "suffix": "...", "withNickname": True,
            "namePrefix": "QUEST", "nameSuffix": "NAME", "opaqueSecond": True,
            "key": "VNREVIVAL_QUEST_SHARING_PROGRESS",
        })
        progress_note = encoded(QUEST_PROGRESS_NOTE)
        progress_format = "{0}: ({1} / {2})"
        require(units[progress_note]["sourceText"] == progress_format, "Unexpected quest progress format")
        groups["FORMAT_QUEST_PROGRESS"] = {(progress_note, progress_format)}
        tooltip_formats = skill_tooltip_formats(contracts, template_routes)
        party_formats = list(party_quest_formats(contracts, template_routes))
        chat_emotes = list(emote_formats(units, objects, groups))
        portal_dialogs = list(portal_dialog_formats(units, objects, groups))
        quest_captions = list(quest_row_formats(units, groups))
        for token, offset, stock, key in TOOLTIP_LABELS:
            identity = encoded(["managed", "Assembly-CSharp.dll", token, offset])
            require(units[identity]["sourceText"] == stock, f"Unexpected stock tooltip label: {key}")
            groups[key] = {(identity, stock)}
        for offset, key, stock in (
            (38, "VNREVIVAL_QUEST_DETAILS_HEADER", "{0} (lv-{1})"),
            (106, "VNREVIVAL_QUEST_DETAILS_LOCKED", "Quest Locked."),
            (575, "VNREVIVAL_QUEST_DETAILS_CURRENCY", "{0} {1}"),
        ):
            identity = encoded(["managed", "Assembly-CSharp.dll", 100665800, offset])
            require(units[identity]["sourceText"] == stock, f"Unexpected quest details format: {offset}")
            groups[key] = {(identity, stock)}
        template_routes.update({f"crown-count/{index}": f"VNREVIVAL_CROWN_COUNT_{index}" for index in (1, 2, 3)})
        template_routes.update({
            "gear-modifier-display/1": "VNREVIVAL_MODIFIED_EQUIPMENT",
            "gear-modifier-display/2": "VNREVIVAL_MODIFIED_DROP",
            "creep-nameplate/1": "VNREVIVAL_MODIFIED_CREEP",
        })
        template_routes.update({f"creep-requirement-counter/{index}": f"VNREVIVAL_CREEP_COUNTER_{index}"
                                for index in (1, 2, 3)})
        for identity, unit in units.items():
            locator = unit["id"]
            if locator[0] == "asset" and locator[-1] == ["_currencyName"]:
                kind = "VNREVIVAL_CURRENCY"
            elif locator[:2] == ["display-overlay", "profession-name"]:
                kind = "VNREVIVAL_PROFESSION"
            else:
                continue
            groups[key_for(kind, unit["sourceText"], "NAME")].add((identity, unit["sourceText"]))
        for template, (prefix, suffix) in RECEIVER_TEMPLATES.items():
            key = "VNREVIVAL_RECEIVER_" + template.rsplit("/", 1)[1]
            template_routes[template] = key
            contract = contracts[template]
            require(contract["sourceValues"] == [part for part in (prefix, suffix) if part],
                    f"Receiver template source changed: {template}")
            receiver_formats.append({"prefix": prefix, "suffix": suffix, "key": key,
                                     "withNickname": contract["parameters"] == ["player"]})
    template_uses = defaultdict(set)
    for template, contract in contracts.items():
        for source_id in contract["sourceIds"]:
            template_uses[encoded(source_id)].add(template)
    bound_templates = template_routes.keys() | stock_templates.keys()
    for locale, targets, templates in target_layers(audit, units):
        require(locale not in editions and locale in names, f"Unexpected locale: {locale}")
        connection = host_connection_labels[locale]
        require(isinstance(connection, str) and connection.strip() and not any(c in connection for c in "\r\n{}[]<>"),
                f"Invalid host connection label: {locale}")
        separator = "：" if locale == "zh-TW" else ": "
        targets[host_connection_source] = f"[{connection}{separator}{{0}}] {{1}} {{2}}"
        if locale in arena_status_captions:
            caption = arena_status_captions[locale]
            require(arena_status_source in targets and isinstance(caption, str) and caption.strip()
                    and not any(character in caption for character in "\r\n<>"), f"Invalid arena status: {locale}")
            targets[arena_status_source] = caption
        strings, conflicts = {}, []
        for key, identity in loader_label_ids.items():
            strings[key] = targets[identity]
        for field, caption in stat_caption_overrides.get(locale, {}).items():
            key = "TAB_MENU_CELL_STATS_INFO_CELL_" + field
            require(key in loader_label_ids and isinstance(caption, str) and caption.strip()
                    and "\n" not in caption, f"Invalid stats caption override: {locale}/{field}")
            strings[key] = caption
        strafe_captions = strafe_mode_captions[locale]
        require(len(strafe_captions) == 2 and all(isinstance(label, str) and label.strip() and "\n" not in label
                for label in strafe_captions), f"Invalid strafe mode captions: {locale}")
        for index, caption in enumerate(strafe_captions, 1):
            strings[f"SETTINGS_INPUT_CELL_KEYBINDING_STRAFE_MODE_OPTION_{index}"] = caption
        zone_names = ("SAFE", "FIELD", "DUNGEON", "ARENA")
        zone_captions = map_zone_captions[locale]
        require(len(zone_captions) == len(zone_names) and all(isinstance(label, str) and label.strip()
                and "\n" not in label for label in zone_captions), f"Invalid map zone captions: {locale}")
        strings.update((f"VNREVIVAL_MAP_ZONE_{name}", label) for name, label in zip(zone_names, zone_captions))
        lobby_search = lobby_search_captions[locale]
        require(isinstance(lobby_search, str) and lobby_search.strip() and "\n" not in lobby_search,
                f"Invalid lobby search caption: {locale}")
        strings["STEAM_LOBBY_PLACEHOLDER_LOBBY_NAME_SEARCH"] = lobby_search
        gallery_values = gallery_labels["locales"][locale]
        mod_label, all_label, language_label, translator_mode_label, wasd_label, waypoint_label = gallery_values
        require(all(isinstance(label, str) and label.strip() and "\n" not in label
                    for label in gallery_values),
                f"Invalid gallery control labels: {locale}")
        strings["VNREVIVAL_SETTINGS_MODS"] = mod_label
        strings["VNREVIVAL_FILTER_ALL"] = all_label
        strings["SETTINGS_MOD_CELL_LOCALYSSATION_LANGUAGE"] = language_label
        strings["SETTINGS_MOD_CELL_LOCALYSSATION_TRANSLATOR_MODE"] = translator_mode_label
        strings["SETTINGS_INPUT_CELL_AXIS_TYPE_OPTION_1"] = wasd_label
        strings["WORLDPORTAL_SELECT_WAYPOINT"] = waypoint_label
        rarity_values = rarity_labels["locales"][locale]
        require(len(rarity_values) == len(ITEM_RARITIES)
                and all(isinstance(label, str) and label.strip() for label in rarity_values),
                f"Invalid item rarity labels: {locale}")
        strings.update((f"ITEM_RARITY_{normalize(stock)}", label)
                       for stock, label in zip(ITEM_RARITIES, rarity_values))
        require(all(targets.get(identity) == stock for identity, stock in camera_counters.items()),
                f"Camera counter needs translated text: {locale}")
        mapped = set(camera_counters)
        require(targets.get(quantity_entry) == "1", f"Native quantity entry differs from approval: {locale}")
        mapped.add(quantity_entry)
        compare = targets.get(compare_prefix, "")
        require(compare.endswith(" ["), f"Native comparison key bracket differs from approval: {locale}")
        strings["EQUIP_TOOLTIP_COMPARE"] = compare.removesuffix(" [")
        mapped.add(compare_prefix)
        for key, (identities, prefix, suffix) in upstream_fragments.items():
            values = {targets.get(identity) for identity in identities}
            if len(values) != 1 or None in values:
                continue
            strings[key] = prefix + values.pop() + suffix
            mapped.update(identities)
        if ui_adapter:
            share_parts = (targets.get(share_prefix), targets.get(share_middle))
            require(all(part is not None for part in share_parts), f"Missing approved quest share wording: {locale}")
            first, middle = (part.replace("{", "{{").replace("}", "}}") for part in share_parts)
            strings["VNREVIVAL_QUEST_SHARING_PROGRESS"] = first + "{0}" + middle + "{1}..."
            mapped.update((share_prefix, share_middle))
            purchase_prefix = encoded(LOCAL_PURCHASE_PREFIX)
            strings[LOCAL_PURCHASE_KEY] = targets[purchase_prefix].replace("{", "{{").replace("}", "}}") + "{0}."
            mapped.add(purchase_prefix)
        for index, stat in enumerate(("Strength", "Dexterity", "Mind")):
            prefix = encoded(["managed", "Assembly-CSharp.dll", 100665479, 351 + 43 * index])
            suffix = encoded(["managed", "Assembly-CSharp.dll", 100665479, 367 + 43 * index])
            require(units[prefix]["sourceText"] == "Your "
                    and units[suffix]["sourceText"] == f" now scale off {stat}!", f"Unexpected transmute notice: {stat}")
            if prefix in targets and suffix in targets:
                strings[f"ENCHANTER_GUI_TRANSMUTE_TO_{stat.upper()}_FORMAT"] = targets[prefix] + "{0}" + targets[suffix]
                mapped.update((prefix, suffix))
        for key, bindings in sorted(groups.items()):
            translations = {(stock, targets.get(identity)) for identity, stock in bindings}
            boot_labels = boot_settings_labels.get(key, ())
            if len(boot_labels) == 1 and len({stock for stock, _ in translations}) == 1:
                # Cloned settings panels may use the loader key before its path-specific
                # variants register. Use the reviewed boot-scene wording as the fallback.
                identity = next(iter(boot_labels))
                target = targets[identity]
                strings[key] = target
                mapped.update(source_id for source_id, _ in bindings if targets.get(source_id) == target)
                continue
            if len(translations) != 1 or any(t is None for _, t in translations):
                conflicts.append(key)
                continue
            _, value = translations.pop()
            strings[key] = value
            mapped.update(identity for identity, _ in bindings)
        # The loader formats weapon and skill captions from DamageType enum keys.
        # Their four attribute names already have reviewed translations.
        for attribute in ("STRENGTH", "DEXTERITY", "MIND", "VITALITY"):
            key = f"DAMAGE_TYPE_{attribute}"
            target = strings[f"STAT_ATTRIBUTE_{attribute}_NAME"]
            require(key not in strings or strings[key] == target, f"Conflicting damage type caption: {locale}/{attribute}")
            strings[key] = target
        if locale == "sr":
            require(strings.get("SETTINGS_BUTTON_RESET") == "Врати подразумевано",
                    "Serbian reset caption changed since the settings layout audit")
            strings["SETTINGS_BUTTON_RESET"] = "Ресетуј"
        variant_conflicts = []
        for row, sources in variant_rows:
            if sources <= mapped:
                continue
            values = {targets.get(identity) for identity in sources}
            if len(values) != 1 or None in values:
                variant_conflicts.append({"scene": row["scene"], "path": row["path"], "kind": row["kind"],
                                          "stock": row["stock"],
                                          "remainingIds": [units[identity]["id"] for identity in sorted(sources - mapped)]})
                continue
            strings[row["key"]] = values.pop()
            mapped.update(sources)
        for row in static_rows:
            if (row["stock"] == "Search Lobby Name..." and row["key"] in strings
                    and row["path"].endswith("/_input_findLobby/Placeholder")):
                strings[row["key"]] = lobby_search
        body_texture_key = "CHARACTER_CREATION_CUSTOMIZER_COLOR_BODY_TEXTURE"
        strings[body_texture_key] = re.sub(r" {2,}", " ", strings[body_texture_key])
        for row in [*static_rows, *(variant for variant, _ in variant_rows)]:
            if (row["stock"] == "Body  Texture" and row["key"] in strings
                    and row["path"].endswith("/_customizer_color/_dolly_bodyColor/_characterButtonSelector")):
                strings[row["key"]] = re.sub(r" {2,}", " ", strings[row["key"]])
        if locale == "tr":
            magic_power = stat_caption_overrides[locale]["MAGIC_POW"]
            strings["TAB_MENU_CELL_STATS_INFO_CELL_MAGIC_POW"] = magic_power
            for row in [*static_rows, *(variant for variant, _ in variant_rows)]:
                if row["stock"] == "Mgk. Power" and row["key"] in strings and row["path"].endswith(
                        ("/_statInfoCell_magicPow/Image_01/Text", "/_statCell_magicPower/_statCell_magicPowerTag")):
                    strings[row["key"]] = magic_power
        for stock, caption in player_column_overrides.get(locale, {}).items():
            suffix = {"Ping": "_listEntryHeader_ping", "Mute": "_listEntryHeader_muted"}.get(stock)
            require(suffix and isinstance(caption, str) and caption.strip() and "\n" not in caption,
                    f"Invalid player column caption: {locale}/{stock}")
            for row in [*static_rows, *(variant for variant, _ in variant_rows)]:
                if row["stock"] == stock and row["key"] in strings and row["path"].endswith("/_whoListEntryHeader/" + suffix):
                    strings[row["key"]] = caption
        for template, key in template_routes.items():
            value = bind_template(templates[template], contracts[template]["parameters"])
            if template == "gear-modifier-display/3":
                require(value.endswith("{0}") and value.count("{0}") == 1, f"Unsupported enchantment prefix: {locale}")
                value = value.removesuffix("{0}")
            if key in strings:
                require(strings[key] == value, f"Conflicting direct/template binding: {locale}/{key}")
            strings[key] = value
        for key, offset in (("QUEST_RETRIEVED_QUEST_OBJECTIVE_ITEM_FORMAT", 418),
                            ("QUEST_GAME_LOGIC_ACCEPT_QUEST_FORMAT", 492)):
            prefix = targets[encoded(["managed", "Assembly-CSharp.dll", 100667485, offset])]
            require("{" not in prefix and "}" not in prefix, f"Invalid quest message prefix: {locale}/{key}")
            strings[key] = prefix + "{0}."
        # These are single-line captions. A serialized final newline makes the
        # shaped text renderer center an extra empty line above the slider.
        for key in ("SETTINGS_AUDIO_CELL_AMBIENCE_VOLUME", "SETTINGS_AUDIO_CELL_GUI_VOLUME"):
            if key in strings:
                strings[key] = strings[key].rstrip("\r\n")
        # These labels sit under the hair controls and on the Recall skill card.
        # The neighboring headings supply the referent, leaving room for larger text.
        hair_lock = {"bg": "Заключване на цвета", "fr": "Verrouiller la couleur",
                     "ro": "Blochează culoarea"}.get(locale)
        if hair_lock:
            strings["CHARACTER_CREATION_CUSTOMIZER_COLOR_HAIR_LOCK_COLOR"] = hair_lock
            for row in static_rows:
                if row["stock"] == "Lock Hair Color" and row["path"].endswith("/Toggle_lockColor/Label") \
                        and row["key"] in strings:
                    strings[row["key"]] = hair_lock
        recall_rank = {"el": "Δεμένη με την ψυχή", "fa": "وابسته به روح",
                       "pl": "Związana z duszą", "uk": "Прив’язане до душі"}.get(locale)
        if recall_rank:
            strings["SKILL_RANK_SOULBOUND"] = recall_rank
        if locale == "es-419":
            strings["SKILL_POINT_COST_FORMAT"] = "Costo en puntos: {0}"
        if locale == "nl":
            strings["SKILL_POINT_COST_FORMAT"] = "Puntkosten: {0}"
        if locale == "zh-TW":
            key = "SKILL_RECALL_DESCRIPTION"
            restriction = "<color=lime>只能在聖所外施放。</color>"
            require(strings[key].count(restriction) == 1, "Traditional Chinese Recall restriction changed")
            strings[key] = strings[key].replace(restriction, "<color=lime>僅限聖所外施放。</color>")
        video_captions = {
            "cs": (("SETTINGS_VIDEO_HEADER_POST_PROCESSING", "Post Processing", "Následné zpracování"),),
            "fil": (
                ("SETTINGS_VIDEO_CELL_VERTICAL_SYNC", "Vertical Sync", "Patayong pag-sync (VSync)"),
                ("SETTINGS_VIDEO_CELL_HARDWARE_CURSOR", "Hardware Cursor Mode", "Gamitin ang cursor ng hardware"),
            ),
        }
        for key, stock, caption in video_captions.get(locale, ()):
            require(key in strings, f"Missing video caption binding: {locale}/{key}")
            strings[key] = caption
            for row in static_rows:
                if row["stock"] == stock and row["key"] in strings and "/Content_videoTab/" in "/" + row["path"]:
                    strings[row["key"]] = caption
        if locale == "fil":
            strings["SETTINGS_TAB_BUTTON_VIDEO"] = "Iskrin"
            strings["SKILL_RANK_SOULBOUND"] = "Nakabigkis sa Kaluluwa"
        if locale == "hi":
            strings["SETTINGS_TAB_BUTTON_VIDEO"] = "प्रदर्शन"
            strings["SETTINGS_AUDIO_CELL_MUTE_APPLICATION"] = "ऐप की आवाज़ बंद करें"
            strings["SETTINGS_AUDIO_CELL_AMBIENCE_VOLUME"] = "परिवेश की आवाज़"
        if locale == "vi":
            strings["MAIN_MENU_BUTTON_QUIT"] = "Thoát trò chơi"
        if locale == "ro":
            strings["SETTINGS_AUDIO_CELL_MUTE_APPLICATION"] = "Oprește sunetul jocului"
        if locale == "sw":
            strings["SETTINGS_AUDIO_CELL_GUI_VOLUME"] = "Kiwango cha sauti ya kiolesura"
            strings["SETTINGS_AUDIO_CELL_MASTER_VOLUME"] = "Kiwango cha Jumla cha Sauti"
            strings["QUEST_TRIGGER_GATEWAYDISCOVERTRIGGER_PREFIX"] = "Lango"
        for key, source in equipment_aliases.items():
            require(source in strings and (key not in strings or strings[key] == strings[source]),
                    f"Conflicting or missing equipment stat caption: {locale}/{key}")
            strings[key] = strings[source]
        require(all(templates[name] == stock for name, stock in stock_templates.items()),
                f"Native condition marker differs from the approved template: {locale}")
        mapped.update(identity for identity, uses in template_uses.items()
                      if identity in units and uses and uses <= bound_templates)
        require(len(strings) > 0, f"No translation keys for {locale}")
        editions[locale] = (strings, {"keys": len(strings), "boundSourceIds": len(mapped),
                                     "otherSourceIds": 6367 - len(mapped),
                                     "remainingIds": [unit["id"] for identity, unit in units.items()
                                                      if identity not in mapped and unit["id"][0] != "texture-wording"],
                                     "staticAdapterKeys": sum(key.startswith("VNREVIVAL_STATIC_") for key in strings),
                                     "localManagedKeys": sum(key.startswith("VNREVIVAL_LITERAL_") for key in strings),
                                     "localFieldKeys": sum(key.startswith("VNREVIVAL_FIELD_") for key in strings),
                                     "boundTemplates": sorted(bound_templates),
                                     "ambiguousKeysOmitted": conflicts, "uiVariantConflicts": variant_conflicts})
    require(len(editions) == 30 and editions.keys() == audit["locales"].keys() == names.keys() - {"en"},
            "Package does not contain the entire accepted locale set")
    broadcasts, exceptions = stock_display_exceptions(units, objects, contracts, template_routes)
    if ui_adapter:
        exception_ids = {encoded(row["id"]) for row in exceptions}
        require(len(exception_ids) == len(exceptions), "Duplicate source exception")
        require(all({encoded(locator) for locator in note["remainingIds"]} == exception_ids
                    for _, note in editions.values()), "Undocumented missing display route")
        require(contracts.keys() - bound_templates == {row["template"] for row in broadcasts},
                "Undocumented missing composed template")

    path_content = {}
    for locale, (strings, _) in sorted(editions.items()):
        prefix = f"{PLUGIN}/{locale}"
        code = f"{locale}-vnrevival"
        path_content[f"{prefix}/localyssationLanguage.json"] = encoded(
            {"code": code, "name": names[locale]})
        path_content[f"{prefix}/strings.{code}.yml"] = "".join(
            yaml_line(key, value) for key, value in strings.items()).encode()
    receipt = {"build": BUILD, "gameVersion": "12026.a3", "upstream": UPSTREAM,
               "loaderVersion": "2.4.4", "loaderRevision": REVISION,
               "acceptanceSha256": digest(summary),
               "displayPathsSha256": digest(DISPLAY_PATHS),
               "loaderUiBindingsSha256": digest(UI_BINDINGS),
               "locales": {locale: note for locale, (_, note) in sorted(editions.items())},
               "unboundTemplates": sorted(contracts.keys() - bound_templates),
               "stockTemplates": sorted(stock_templates),
               "unmarkedServerBroadcasts": broadcasts,
               "displayExceptions": exceptions,
               "stockCameraCounterIds": [units[identity]["id"] for identity in camera_counters],
               "stockQuantityEntryId": QUANTITY_ENTRY_ID,
               "itemRarityLabelsSha256": digest(RARITY_LABELS),
               "runtime": "unrun"}
    if ui_adapter:
        thai_prose = read(ROOT / "localization/thai-creation-breaks.json")
        thai_creation_breaks = {}
        for key, row in thai_prose.items():
            original = row["source"]
            with_breaks = row["withBreaks"]
            require(editions["th"][0].get(key) == original and with_breaks.replace("\u200b", "") == original,
                    f"Stale Thai UI line breaks: {key}")
            if key == "SKILL_RECALL_DESCRIPTION":
                thai_creation_breaks[original.split("\n\n", 1)[0]] = with_breaks.split("\n\n", 1)[0]
            else:
                thai_creation_breaks[original] = with_breaks

        def available(row):
            return any(row["key"] in strings for strings, _ in editions.values())

        bindings = [row for row in static_rows if available(row)]
        managed = []
        for method in managed_rows:
            entries = [row for row in method["bindings"] if available(row)]
            if entries:
                managed.append({**method, "bindings": entries})
        path_content[f"{PLUGIN}/static-ui.json"] = encoded(
            {"build": BUILD, "bindings": bindings, "managed": managed,
             "loaderUiVariants": [row for row, _ in variant_rows
                                  if row["kind"] != "ResourceEntity" and available(row)],
             "resourceLabelVariants": [row for row, _ in variant_rows
                                       if row["kind"] == "ResourceEntity" and available(row)],
             "displayFields": [row for row in field_rows if available(row)],
             "displayFieldMethods": read(MANAGED_SETTERS)["fieldReads"],
             "triggerMessages": [row for row in trigger_rows if available(row)],
             "receiverFormats": receiver_formats, "tutorialFormats": tutorials, "questTriggerLabels": quest_labels,
             "equipmentBonusText": [row for row in equipment_rows if available(row)],
             "preserveCameraCounters": bool(camera_counters),
             "directSystemFormats": system_formats.get("direct", []),
             "gameLogicFormats": system_formats.get("gameLogic", []),
             "localLogicFormats": system_formats.get("localLogic", []),
             "skillTooltipFormats": tooltip_formats, "currencyDropFormats": bool(ui_adapter),
             "modifiedNameFormats": bool(ui_adapter), "partyQuestFormats": party_formats,
             "creepCounterFormats": bool(ui_adapter), "chatEmoteFormats": chat_emotes,
             "portalDialogFormats": portal_dialogs, "questRowFormats": quest_captions,
             "questDetailsFormats": True, "tooltipLabels": True, "thaiCreationBreaks": thai_creation_breaks})
        path_content[f"{PLUGIN}/VNRevival.Atlyss.Ui.dll"] = ui_adapter.read_bytes()
        receipt["staticAdapterSha256"] = digest(ui_adapter)
        receipt["staticBindingCount"] = len(bindings)
        receipt["managedLiteralBindings"] = sum(len(method["bindings"]) for method in managed)
        receipt["managedSettersSha256"] = digest(MANAGED_SETTERS)
    if rtl_library:
        dll, license_file = rtl_library
        require(dll.name == "libfribidi-0.dll" and license_file.name == "COPYING",
                "Unexpected FriBidi distribution files")
        path_content[f"{PLUGIN}/{dll.name}"] = dll.read_bytes()
        path_content[f"{PLUGIN}/FriBidi-LICENSE.txt"] = license_file.read_bytes()
        receipt["rightToLeftLibrarySha256"] = digest(dll)
    if shaping_files:
        filenames = (
            "atlyss-shaping.dll", "HarfBuzz-LICENSE.txt", "libtess2-LICENSE.txt",
            "NotoSansThaiLooped.ttf", "NotoSansThaiLooped-OFL.txt",
            "NotoSansDevanagari-Regular.ttf", "NotoSansDevanagari-OFL.txt",
        )
        hashes = {}
        for filename, source in zip(filenames, shaping_files):
            path_content[f"{PLUGIN}/{filename}"] = source.read_bytes()
            hashes[filename] = digest(source)
        receipt["complexScriptFilesSha256"] = hashes
    path_content[f"{PLUGIN}/coverage.json"] = encoded(receipt)
    path_content[f"{PLUGIN}/README.md"] = (ROOT / "localization/atlyss-language-pack.md").read_bytes()
    output.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(output, "x") as archive:
        for name, content in path_content.items():
            archive.writestr(ZipInfo(name, (2026, 12, 3, 0, 0, 0)), content,
                             compress_type=ZIP_DEFLATED, compresslevel=9)
    print(f"{len(editions)} locales. Keys per locale: "
          f"{min(v[1]['keys'] for v in editions.values())}–{max(v[1]['keys'] for v in editions.values())}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--ui-adapter", type=Path)
    parser.add_argument("--rtl-library", type=Path, nargs=2, metavar=("DLL", "LICENSE"))
    parser.add_argument("--shaping-files", type=Path, nargs=7,
                        metavar=("DLL", "HB_LICENSE", "TESS_LICENSE", "THAI_TTF", "THAI_OFL", "HINDI_TTF", "HINDI_OFL"))
    args = parser.parse_args()
    build(args.output, args.ui_adapter, args.rtl_library, args.shaping_files)

using System;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class ScreenTextLayout
    {
        private static FieldInfo nameInput, raceDescription, skillDescription, createButton;
        private static FieldInfo skillName, skillRank, skillbookHeader;
        private static FieldInfo mapCaption, mapClock;
        private static FieldInfo mapBanner, mapBannerName, mapBannerZone, arenaFlagCaption;
        private static FieldInfo mainPlayer, playerCondition, playerZoneType;
        private static readonly string[] MapZoneKeys =
            { "VNREVIVAL_MAP_ZONE_SAFE", "VNREVIVAL_MAP_ZONE_FIELD", "VNREVIVAL_MAP_ZONE_DUNGEON", "VNREVIVAL_MAP_ZONE_ARENA" };
        private static FieldInfo selectionCanvas, selectionPage, previousSlotPage, nextSlotPage, deleteConfirmation, deletionOpen;
        private static FieldInfo selectionMode, slotAppearance, slotRace;
        private static FieldInfo slotCaption, slotDescription, slotClassIcon, slotNumber, slotSelection, slotFile, slotIndex, emptySlot;
        private static FieldInfo chatAssets, gameFeed, chatTranscript;
        private static readonly (string marker, string caption)[] ChatDockLabels =
        {
            ("_globalButton_highlight", "_text_globalButton"),
            ("_partyButton_highlight", "_text_partyButton"),
            ("_roomButton_highlight", "_text_roomButton"),
        };
        private static readonly ConditionalWeakTable<Component, object> ChatDockLayouts =
            new ConditionalWeakTable<Component, object>();
        private static FieldInfo consoleElement, consoleMapEntries, consoleEntryLabel, consoleMap, consolePeers;
        private static FieldInfo consoleMapName, consolePattern, consolePatternId;
        private static MethodInfo applyConsolePeer;
        private static readonly ConditionalWeakTable<Component, ConsoleLanguage> ConsoleLanguages =
            new ConditionalWeakTable<Component, ConsoleLanguage>();
        private static FieldInfo vanityRaceName;
        private static FieldInfo activeDialogue, dialogueActor, currentDialogue, dialogueText;
        private static FieldInfo menuElementEnabled;
        private static FieldInfo shopName;
        private static Type skillsMenu;
        private static Action<Text, Language> translatePlaceholder;
        private static readonly ConditionalWeakTable<Component, CreationLayout> Panels =
            new ConditionalWeakTable<Component, CreationLayout>();
        private static readonly ConditionalWeakTable<Text, SelectorLabel> SelectorLabels =
            new ConditionalWeakTable<Text, SelectorLabel>();
        private static readonly ConditionalWeakTable<Text, SliderLabel> SliderLabels =
            new ConditionalWeakTable<Text, SliderLabel>();
        private static readonly ConditionalWeakTable<RectTransform, ColorPanelLayout> ColorPanels =
            new ConditionalWeakTable<RectTransform, ColorPanelLayout>();
        private static readonly ConditionalWeakTable<Text, object> VerticallyCenteredLabels =
            new ConditionalWeakTable<Text, object>();
        private static readonly ConditionalWeakTable<Text, object> BoundedInkLabels =
            new ConditionalWeakTable<Text, object>();
        private static readonly ConditionalWeakTable<Text, HeadingFont> HeadingFonts =
            new ConditionalWeakTable<Text, HeadingFont>();
        private static readonly ConditionalWeakTable<Text, SingleLineLabel> SingleLineLabels =
            new ConditionalWeakTable<Text, SingleLineLabel>();
        private static readonly ConditionalWeakTable<Text, QuestSlotLabel> QuestSlotLabels =
            new ConditionalWeakTable<Text, QuestSlotLabel>();
        private static readonly ConditionalWeakTable<Text, SelectionFileNumber> SelectionFileNumbers =
            new ConditionalWeakTable<Text, SelectionFileNumber>();
        private static readonly ConditionalWeakTable<RectTransform, object> CharacterDeleteLayouts =
            new ConditionalWeakTable<RectTransform, object>();
        private static readonly ConditionalWeakTable<VerticalLayoutGroup, object> TutorialLayouts =
            new ConditionalWeakTable<VerticalLayoutGroup, object>();

        internal static void Register(Harmony harmony, Action<Text, Language> translate)
        {
            translatePlaceholder = translate;
            var vanity = AccessTools.TypeByName("VanityMirrorManager");
            vanityRaceName = AccessTools.Field(AccessTools.Field(vanity, "_scriptRace").FieldType, "_raceName");
            harmony.Patch(AccessTools.DeclaredMethod(vanity, "Update"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitVanityRaceLabels))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            var creation = AccessTools.TypeByName("CharacterCreationManager");
            nameInput = AccessTools.Field(creation, "_characterNameInputField");
            raceDescription = AccessTools.Field(creation, "_raceDescriptorField");
            skillDescription = AccessTools.Field(creation, "_raceInitialSkillDescriptor");
            createButton = AccessTools.Field(creation, "_createCharacterButton");
            harmony.Patch(AccessTools.DeclaredMethod(creation, "Update"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(UpdateCreation))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            harmony.Patch(AccessTools.PropertySetter(typeof(Text), nameof(Text.text)),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(RefitSingleLine)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Text), "OnPopulateMesh", new[] { typeof(VertexHelper) }),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(CenterLabelInk)));
            var selection = AccessTools.TypeByName("CharacterSelectManager");
            selectionCanvas = AccessTools.Field(selection, "_characterSelectCanvasObject");
            selectionPage = AccessTools.Field(selection, "_pageTextCounter");
            selectionMode = AccessTools.Field(selection, "_gameModeTypeHeader");
            previousSlotPage = AccessTools.Field(selection, "_previousSlotPageButton");
            nextSlotPage = AccessTools.Field(selection, "_nextSlotPageButton");
            deleteConfirmation = AccessTools.Field(selection, "_characterDeleteConfirmInput");
            deletionOpen = AccessTools.Field(selection, "_deleteCharacterPrompt");
            harmony.Patch(AccessTools.DeclaredMethod(selection, "Update"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitCharacterSelection))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            var slot = AccessTools.TypeByName("CharacterSelectListDataEntry");
            slotCaption = AccessTools.Field(slot, "_characterNicknameText");
            slotDescription = AccessTools.Field(slot, "_characterInfoText");
            slotClassIcon = AccessTools.Field(slot, "_classEmblemIcon");
            slotNumber = AccessTools.Field(slot, "_fileNumberText");
            slotSelection = AccessTools.Field(slot, "_selectedImage");
            slotFile = AccessTools.Field(slot, "_characterFileData");
            slotAppearance = AccessTools.Field(slotFile.FieldType, "_appearanceProfile");
            slotRace = AccessTools.Field(slotAppearance.FieldType, "_setRaceTag");
            slotIndex = AccessTools.Field(slot, "_dataID");
            emptySlot = AccessTools.Field(slotFile.FieldType, "_isEmptySlot");
            harmony.Patch(AccessTools.DeclaredMethod(slot, "Update"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitEmptySlot))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            var listEntry = AccessTools.TypeByName("SkillListDataEntry");
            skillsMenu = AccessTools.TypeByName("SkillsMenuCell");
            skillName = AccessTools.Field(listEntry, "_skillNameText");
            skillRank = AccessTools.Field(listEntry, "_skillRankText");
            skillbookHeader = AccessTools.Field(skillsMenu, "_skillsCell_classHeader");
            harmony.Patch(AccessTools.DeclaredMethod(listEntry, "Update"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitSkillEntry))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            harmony.Patch(AccessTools.DeclaredMethod(skillsMenu, "Handle_CellUpdate"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitRecallSubtitle))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            var items = AccessTools.TypeByName("ItemMenuCell");
            harmony.Patch(AccessTools.DeclaredMethod(items, "Handle_CellUpdate"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(LocalizeEquipTab))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            var hud = AccessTools.TypeByName("InGameUI");
            mapCaption = AccessTools.Field(hud, "_text_sceneCardName");
            mapClock = AccessTools.Field(hud, "_worldTimeCounterText");
            mapBanner = AccessTools.Field(hud, "_mapInstanceTitleGroup");
            mapBannerName = AccessTools.Field(hud, "_mapNameText");
            mapBannerZone = AccessTools.Field(hud, "_mapZoneTypeText");
            arenaFlagCaption = AccessTools.Field(hud, "_autoPVPFlagCounter");
            var player = AccessTools.TypeByName("Player");
            mainPlayer = AccessTools.Field(player, "_mainPlayer");
            playerCondition = AccessTools.Field(player, "_currentPlayerCondition");
            playerZoneType = AccessTools.Field(player, "_playerZoneType");
            harmony.Patch(AccessTools.DeclaredMethod(hud, "Handle_InGameUI"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitMapCaption))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            LocationDisplayText.Register(harmony, hud, player);
            var chat = AccessTools.TypeByName("ChatBehaviour");
            chatAssets = AccessTools.Field(chat, "_chatAssets");
            gameFeed = AccessTools.Field(chatAssets.FieldType, "_gameLogicText");
            chatTranscript = AccessTools.Field(chatAssets.FieldType, "_chatText");
            harmony.Patch(AccessTools.DeclaredMethod(chat, "Update"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitGameFeed)));
            var console = AccessTools.TypeByName("HostConsole");
            consoleElement = AccessTools.Field(console, "_hostConsoleElement");
            consoleMapEntries = AccessTools.Field(console, "_instanceListEntries");
            consolePeers = AccessTools.Field(console, "_peerListEntries");
            applyConsolePeer = AccessTools.DeclaredMethod(AccessTools.TypeByName("HC_PeerListEntry"), "Apply_PeerDataEntry");
            var consoleEntry = AccessTools.TypeByName("HC_InstanceListEntry");
            consoleEntryLabel = AccessTools.Field(consoleEntry, "_dataNameText");
            consoleMap = AccessTools.Field(consoleEntry, "_mapInstance");
            consoleMapName = AccessTools.Field(consoleMap.FieldType, "_mapName");
            consolePattern = AccessTools.Field(consoleMap.FieldType, "_patternInstance");
            consolePatternId = AccessTools.Field(consolePattern.FieldType, "_instancePatternID");
            harmony.Patch(AccessTools.DeclaredMethod(console, "Handle_ServerInfo"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(RefreshHostConsoleCaptions)));
            var shop = AccessTools.TypeByName("ShopkeepManager");
            shopName = AccessTools.Field(AccessTools.Field(shop, "_scriptShopkeep").FieldType, "_shopName");
            menuElementEnabled = AccessTools.Field(AccessTools.TypeByName("MenuElement"), "isEnabled");
            harmony.Patch(AccessTools.DeclaredMethod(shop, "Handle_ShopkeepPromptWindows"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(KeepShopPromptsOnScreen)));
            harmony.Patch(AccessTools.DeclaredMethod(shop, "Handle_ShopkeepUIBehavior"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(LocalizeShopName))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            ShopFreePrice.Register(harmony);
            var dialogue = AccessTools.TypeByName("DialogManager");
            currentDialogue = AccessTools.Field(dialogue, "_current");
            activeDialogue = AccessTools.Field(dialogue, "_isDialogEnabled");
            dialogueActor = AccessTools.Field(dialogue, "_currentDialogTrigger");
            dialogueText = AccessTools.Field(dialogue, "_dialogTextField");
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("DialogTrigger"), "Handle_NametagDistance"),
                postfix: new HarmonyMethod(typeof(ScreenTextLayout), nameof(FitActiveActorNametag)));
        }

        internal static void Prepare(Text text)
        {
            RepairHeadingAccents(text);
            var box = text.rectTransform;
            if (!(box.parent is RectTransform parent))
                return;

            if (text.name == "_confirmQuit_header" && parent.name == "_backdrop_confirmQuit"
                && Under(parent, "_cell_optionsMenu"))
            {
                float center = box.localPosition.y + box.rect.center.y;
                float halfHeight = box.rect.height / 2f;
                FitBoundedBox(text, parent,
                    Rect.MinMaxRect(parent.rect.xMin + 8f, center - halfHeight,
                        parent.rect.xMax - 8f, center + halfHeight), 21);
            }
            if (FitTabTitle(text, parent))
                return;
            if (FitNetworkText(text, parent))
                return;
            if (FitCharacterDeleteText(text, parent))
                return;
            if (FitEnchanterText(text, parent))
                return;
            if (parent.name == "_dolly_equipHeader" && parent.parent is RectTransform equipmentPanel
                && equipmentPanel.name == "equipToolTip_Interface" && equipmentPanel.parent?.name == "_itemToolTipBase"
                && (text.name == "_text_itemNametag" || text.name == "_text_itemRarity")
                && equipmentPanel.Find("_equip_iconBase") is RectTransform equipmentIcon)
            {
                var center = equipmentPanel.InverseTransformPoint(box.TransformPoint(box.rect.center)).y;
                var halfHeight = box.rect.height * box.localScale.y / 2f;
                var lane = Rect.MinMaxRect(RightEdge(equipmentPanel, equipmentIcon) + 7f, center - halfHeight,
                    equipmentPanel.rect.xMax - 6f, center + halfHeight);
                BoundedInkLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, equipmentPanel, lane, int.MaxValue, text.alignment);
                return;
            }
            if (text.name == "_text_compareEquip" && parent.name == "_dolly_compareEquipBk")
            {
                var lane = Inset(parent.rect, 4f, 1f);
                if (parent.Find("_ico_gamepad_compareEquip") is RectTransform compareIcon
                    && compareIcon.GetComponent<Image>() is Image image && image.isActiveAndEnabled)
                    lane.xMax = LeftEdge(parent, compareIcon) - 3f;
                BoundedInkLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, lane, 18);
                return;
            }
            if (parent.parent?.name == "_tab_equipStats" && parent.parent.parent is RectTransform statPanel
                && statPanel.name == "_itemToolTipBase" && text.name.StartsWith("_statCell_", StringComparison.Ordinal)
                && text.name.EndsWith("Tag", StringComparison.Ordinal)
                && parent.Find(text.name.Substring(0, text.name.Length - 3) + "Counter") is RectTransform statValue)
            {
                FitEquipmentStat(text, parent, statPanel, statValue);
                return;
            }
            if (parent.name == "Image_01" && Under(parent, "_statsCell_infoStatPanel"))
            {
                BoundedInkLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, Inset(parent.rect, 4f, 1f), 20, TextAnchor.MiddleLeft);
                return;
            }
            if (text.name == "_text_attributeTag" && parent.name == "_attributeTagPanel"
                && Under(parent, "_cell_statsMenu") && parent.Find("_attributeIcon") is RectTransform attributeIcon)
            {
                var space = Inset(parent.rect, 4f, 2f);
                space.xMin = RightEdge(parent, attributeIcon) + 4f;
                BoundedInkLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, space, 20);
                return;
            }
            if (text.name == "_text_attributePointCounter" && parent.name == "_button_applyAttributePoints"
                && Under(parent, "_cell_statsMenu"))
            {
                BoundedInkLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, Inset(parent.rect, 4f, 3f), 20);
                return;
            }
            if (text.name == "_text_tutorial" && parent.name == "_backdrop"
                && Under(parent, "Canvas_tutorialPanel") && parent.GetComponent<VerticalLayoutGroup>() is VerticalLayoutGroup tutorial)
            {
                TutorialLayouts.GetValue(tutorial, stack =>
                {
                    // The text's layout height excludes overhang from the stock shadows.
                    var padding = stack.padding;
                    stack.padding = new RectOffset(padding.left, padding.right, padding.top + 10, padding.bottom + 10);
                    // Each Shadow duplicates the entire mesh; retain one for long vector-script paragraphs.
                    foreach (var shadow in text.GetComponents<Shadow>().Skip(1))
                        shadow.enabled = false;
                    return new object();
                });
                return;
            }
            if (parent.parent?.name == "_skillToolTipBase"
                && ((text.name == "_castTimeCounter_text" && parent.name == "_tab_castTimeCounter")
                    || (text.name == "_cooldownCounter_text" && parent.name == "_tab_cooldownCounter")))
            {
                var row = parent.rect;
                var stockX = parent.InverseTransformPoint(box.position).x;
                var left = Mathf.Max(row.xMin, stockX + box.rect.xMin);
                var right = Mathf.Min(row.xMax, stockX + box.rect.xMax);
                BoundedInkLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, Rect.MinMaxRect(left, row.yMin + 1f, right, row.yMax - 1f),
                    22, TextAnchor.MiddleLeft);
                return;
            }
            if (text.name == "_deathPromptHeader" && parent.name == "Dolly_deathPromptWindow")
            {
                VerticallyCenteredLabels.GetValue(text, _ => new object());
                FitCreationSpan(text, parent, LabelEdge(text, parent, false) + 4f,
                    LabelEdge(text, parent, true) - 4f, 26);
                return;
            }
            if (Under(parent, "Dolly_deathPromptWindow") && parent.GetComponent<Button>())
            {
                var area = Inset(parent.rect, 8f, 3f);
                string gamepadIcon = parent.name == "_button_useTearPrompt" ? "_gamepadIco_useTear" : "_gamepadIco_releaseSoul";
                if (parent.Find(gamepadIcon) is RectTransform controller)
                    area.xMin = Mathf.Max(area.xMin, RightEdge(parent, controller) + 5f);
                if (parent.Find("_useTearIcon") is RectTransform tear)
                    area.xMax = Mathf.Min(area.xMax, LeftEdge(parent, tear) - 5f);
                FitBoundedBox(text, parent, area, 22);
                return;
            }
            if (text.name == "_contextPromptText" && parent.name == "_contextPromptBackdrop02")
            {
                FitBoundedBox(text, parent, Inset(parent.rect, 8f, 3f), 22);
                return;
            }
            if (text.name == "_text_dungeonName" && parent.name == "_header_dungeonName")
            {
                VerticallyCenteredLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, Inset(parent.rect, 8f, 1f), 24);
                return;
            }
            if (FitDungeonChoice(text, parent))
                return;
            if (FitsGameplayCaption(text, parent))
                FitControl(text);
            if (parent.name == "_whoListEntryHeader"
                && text.name.StartsWith("_listEntryHeader_", StringComparison.Ordinal))
            {
                FitPlayerColumn(text, parent);
                return;
            }

            if (Under(parent, "Canvas_characterSelect")
                && (parent.name == "_button_deleteCharacter" || parent.name == "_button_select"
                    || parent.name == "_text_header" && text.name == "_text_header"
                    || parent.name == "_text_header_gameMode" && text.name == "_text_header_gameMode"))
            {
                FitHorizontalSpan(text, parent, parent.rect.xMin + 8f, parent.rect.xMax - 8f);
                return;
            }

            switch (parent.name)
            {
                case "_button_previousCell":
                case "_button_nextCell":
                    SingleLineLabels.GetValue(text, label => new SingleLineLabel(label, 9f)).Fit();
                    return;
                case "_button_singleplay":
                case "_button_multiplay":
                case "_button_settings":
                case "_button_quit":
                    if (parent.parent?.name != "_backdrop_selectBar" || !text.name.StartsWith("_text_", StringComparison.Ordinal))
                        return;
                    var icon = Enumerable.Range(0, parent.childCount).Select(parent.GetChild).OfType<RectTransform>()
                        .FirstOrDefault(child => child.name.StartsWith("_menuButtonIco_bk", StringComparison.Ordinal));
                    if (icon)
                    {
                        var iconRight = parent.InverseTransformPoint(icon.TransformPoint(new Vector3(icon.rect.xMax, 0f))).x;
                        box.offsetMin = new Vector2(iconRight - parent.rect.xMin + 5f, box.offsetMin.y);
                        box.offsetMax = new Vector2(-6f, box.offsetMax.y);
                        FitLabel(text, 28);
                    }
                    return;
            }

            if (parent.parent?.name == "_dolly_tabButtons" && Under(parent, "Canvas_SettingsMenu")
                && (parent.name == "Button_videoTab" || parent.name == "Button_audioTab"
                    || parent.name == "Button_controlTab" || parent.name == "Button_gameTab"
                    || text.text == "Mods"))
            {
                var tab = SingleLineLabels.GetValue(text, label => new SingleLineLabel(label, 10f));
                tab.Fit();
                return;
            }

            if (Under(text.transform, "_cell_questMenu"))
            {
                switch (text.name)
                {
                    case "_gamepad_contextPromptText_00":
                        FitLabel(text, 17);
                        break;
                    case "_text_questLogCounter":
                    case "_text_finishedQuestsCounter":
                        SingleLineLabels.GetValue(text, label => new SingleLineLabel(label, 12f)).Fit();
                        break;
                    case "_buttonText_abandonQuest":
                    case "_buttonText_shareQuest":
                        FitLabel(text, 20);
                        break;
                }
            }

            if (text.name == "_text_skillPointsTag" && parent.name == "_backdrop_skillPoints"
                && Under(parent, "_cell_skillsMenu"))
            {
                box.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, parent.rect.width - 66f);
                FitControl(text);
            }

            if (text.name == "_text_fpsPingCounter" || text.name == "_text_exp" && Under(text.transform, "dolly_bottomBar"))
                HudLabels.GetValue(text, label => new HudLabel(label)).Fit();
            if (text.name == "_mapNameCard_text")
                FitControl(text);
            if (parent.name == "dolly_mapNameTitle"
                && (text.name == "_text_mapNameTitle" || text.name == "_text_mapZoneTypeTitle"))
            {
                bool title = text.name == "_text_mapNameTitle";
                float center = title ? 0f : -54f;
                float halfHeight = title ? 24f : 17f;
                var canvas = text.canvas;
                float halfWidth = canvas
                    ? Mathf.Min(340f, ((RectTransform)canvas.rootCanvas.transform).rect.width * .4f) : 340f;
                if (!title && !text.GetComponent<Outline>())
                {
                    foreach (var shadow in text.GetComponents<Shadow>())
                        shadow.enabled = false;
                    var outline = text.gameObject.AddComponent<Outline>();
                    outline.effectColor = new Color(.025f, .018f, .012f, .95f);
                    outline.effectDistance = new Vector2(2f, -2f);
                }
                VerticallyCenteredLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, Rect.MinMaxRect(-halfWidth, center - halfHeight,
                    halfWidth, center + halfHeight), title ? 36 : 22);
                return;
            }

            bool vanity = Under(parent, "_dolly_vanityMirrorBox_00") || Under(parent, "_dolly_vanityMirrorBox_01");
            if (!vanity && !Under(text.transform, "Canvas_characterCreation"))
                return;
            if (FitCreationTabText(text, parent))
                return;
            if (FitAppearanceColorText(text, parent))
                return;
            if (vanity)
            {
                if (parent.GetComponent<Button>())
                    FitControl(text);
                return;
            }
            if (text.name == "_initialSkill_nametag")
                SingleLineLabels.GetValue(text, label => new SingleLineLabel(label, 7f)).Fit();
            if (text.name == "_text_header" && parent.name == "_text_header")
            {
                FitLabel(text, 23);
                return;
            }
        }

        private static bool FitTabTitle(Text label, RectTransform parent)
        {
            RectTransform icon;
            switch (label.name)
            {
                case "_text_itemHeader" when parent.name == "_cell_itemMenu":
                    icon = parent.Find("_tabMenu_ItemIco") as RectTransform;
                    break;
                case "_text_skillsHeader" when parent.name == "_headerIcon"
                    && (parent.parent?.name == "_cell_skillsMenu" || parent.parent?.name == "_cell_optionsMenu"):
                    float center = parent.rect.center.y - 4f;
                    FitBoundedBox(label, parent, Rect.MinMaxRect(parent.rect.xMax + 6f, center - 20f,
                        LabelEdge(label, parent, true), center + 20f), 30, TextAnchor.MiddleLeft);
                    return true;
                case "_text_statsHeader" when parent.name == "_cell_statsMenu":
                    icon = parent.Find("_statsCell_header_ico") as RectTransform;
                    break;
                case "_text_questsHeader" when parent.name == "_cell_questMenu":
                case "_text_whoHeader" when parent.name == "_cell_whoMenu":
                    icon = parent.Find("_icon") as RectTransform;
                    break;
                default:
                    return false;
            }
            if (icon)
            {
                float center = icon.localPosition.y + icon.rect.center.y * icon.localScale.y - 4f;
                FitBoundedBox(label, parent, Rect.MinMaxRect(RightEdge(parent, icon) + 6f, center - 20f,
                    LabelEdge(label, parent, true), center + 20f), 30, TextAnchor.MiddleLeft);
            }
            return true;
        }

        private static bool FitNetworkText(Text label, RectTransform parent)
        {
            if (Under(parent, "Canvas_ServerConsole"))
            {
                if (label.name == "_text_networkStatus" && parent.name == "_dolly_promptInfo")
                {
                    BoundedInkLabels.GetValue(label, _ => new object());
                    SingleLineLabels.GetValue(label, value => new SingleLineLabel(value, 10f, 25)).Fit();
                    return true;
                }
                if (label.name == "_text_serverPort" || label.name == "_text_connectionCounter"
                    || label.name == "_text_serverPassword")
                {
                    BoundedInkLabels.GetValue(label, _ => new object());
                    SingleLineLabels.GetValue(label, value => new SingleLineLabel(value, 8f, 18)).Fit();
                    return true;
                }
                if (label.name == "Text" && parent.GetComponent<Button>())
                {
                    BoundedInkLabels.GetValue(label, _ => new object());
                    FitBoundedBox(label, parent, Inset(parent.rect, 4f, 2f), 18);
                }
                else if (label.name == "Placeholder" && parent.name == "_input_console")
                    FitBoundedBox(label, parent, Inset(parent.rect, 6f, 2f), 18, TextAnchor.MiddleLeft);
                else if (label.name != "_text_consoleTextField" && label.name != "Text")
                    FitControl(label);
                return true;
            }
            if (label.name == "text_partyInvitePrompt" && parent.name == "_backdrop_invitePrompt"
                && parent.Find("Button_acceptParty") is RectTransform accept)
            {
                var aboveButton = parent.InverseTransformPoint(accept.TransformPoint(0f, accept.rect.yMax, 0f)).y;
                var space = Rect.MinMaxRect(LeftEdge(parent, accept) + 6f, aboveButton + 4f,
                    RightEdge(parent, accept) - 6f, aboveButton + 48f);
                BoundedInkLabels.GetValue(label, _ => new object());
                bool rightToLeft = IsRightToLeft(LanguageManager.CurrentLanguage?.info.code);
                FitBoundedBox(label, parent, space, 22,
                    rightToLeft ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter, wrap: true);
                return true;
            }
            if (label.name == "Text (Legacy)" && parent.parent?.name == "_backdrop_invitePrompt"
                && (parent.name == "Button_acceptParty" || parent.name == "Button_declineParty"))
            {
                BoundedInkLabels.GetValue(label, _ => new object());
                FitBoundedBox(label, parent, Inset(parent.rect, 7f, 3f), 22);
                return true;
            }
            if ((label.name == "_text_globalButton" && parent.name == "_channelButton_global")
                || (label.name == "_text_partyButton" && parent.name == "_channelButton_party")
                || (label.name == "_text_roomButton" && parent.name == "_channelButton_zone"))
            {
                BoundedInkLabels.GetValue(label, _ => new object());
                FitBoundedBox(label, parent, Inset(parent.rect, 4f, 2f), 18);
                return true;
            }
            if (label.name == "Placeholder" && parent.name == "_chatbox_inputField")
            {
                var locale = LanguageManager.CurrentLanguage?.info.code;
                var alignment = IsRightToLeft(locale) ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                FitBoundedBox(label, parent, Inset(parent.rect, 6f, 3f), 18, alignment);
                return true;
            }
            if (label.name == "Placeholder" && parent.name == "_input_findLobby")
            {
                FitBoundedBox(label, parent, Inset(parent.rect, 8f, 3f), 20, TextAnchor.MiddleLeft);
                return true;
            }
            if (label.name == "Text (Legacy)" && parent.name == "_cancelLobbyFinderButton")
            {
                FitBoundedBox(label, parent, Inset(parent.rect, 4f, 3f), 20);
                return true;
            }
            const string channelPrefix = "_channelButton_";
            if (label.name == "_tag_lobbyFocusType" && parent.name == "_dolly_hostLobbyTags"
                && parent.parent is RectTransform backdrop && backdrop.name == "_backdrop_hostLobbySettings"
                && backdrop.Find("_dolly_hostLobbySettings/_dropdown_lobbyFocusType/_channelButton_gaia")
                    is RectTransform firstRealm)
            {
                var effect = label.GetComponent<HostRealmInk>() ?? label.gameObject.AddComponent<HostRealmInk>();
                effect.Configure(backdrop, firstRealm);
                FitControl(label);
                return true;
            }
            if (label.name == "Text (Legacy)" && parent.parent?.name == "_dropdown_lobbyFocusType"
                && parent.name.StartsWith(channelPrefix, StringComparison.Ordinal))
            {
                var area = Inset(parent.rect, 4f, 3f);
                foreach (var icon in parent.Cast<Transform>().OfType<RectTransform>()
                    .Where(child => child.name.StartsWith("_channelico_", StringComparison.OrdinalIgnoreCase)))
                    area.xMin = Mathf.Max(area.xMin, RightEdge(parent, icon) + 4f);
                BoundedInkLabels.GetValue(label, _ => new object());
                FitBoundedBox(label, parent, area, 18);
                return true;
            }
            if (label.name == "_realmButton_text" && parent.name.StartsWith(channelPrefix, StringComparison.Ordinal))
            {
                var name = parent.name.Substring(channelPrefix.Length);
                var icon = parent.Find("_channelIco_" + name) ?? parent.Find("_channelico_" + name);
                if (icon is RectTransform realmIcon)
                {
                    var area = Inset(parent.rect, 4f, 3f);
                    area.xMin = RightEdge(parent, realmIcon) + 4f;
                    FitBoundedBox(label, parent, area, 18);
                    return true;
                }
            }
            if (label.name == "_text_inputLobbyPassword" && parent.name == "_lobbyPasswordBackdrop")
            {
                var bounds = parent.rect;
                VerticallyCenteredLabels.GetValue(label, _ => new object());
                FitBoundedBox(label, parent,
                    Rect.MinMaxRect(bounds.xMin + 12f, bounds.yMax - 42f, bounds.xMax - 12f, bounds.yMax - 5f), 24);
                return true;
            }
            if (label.name == "Label" && parent.name == "_dropdown_lobbyFilter"
                && parent.Find("Arrow") is RectTransform filterArrow)
            {
                FitCreationSpan(label, parent, parent.rect.xMin + 5f, LeftEdge(parent, filterArrow) - 4f,
                    20, TextAnchor.MiddleLeft);
                return true;
            }
            if (parent.name == "_dolly_netplayDisclaimer")
            {
                if (label.name == "_text_netplayDisclaimerHeader")
                {
                    FitCreationSpan(label, parent, parent.rect.xMin + 22f, parent.rect.xMax - 22f, 30);
                    return true;
                }
                if (label.name == "_text_netplayDisclaimerDescriptor")
                {
                    FitBoundedBox(label, parent,
                        Rect.MinMaxRect(parent.rect.xMin + 28f, -128f, parent.rect.xMax - 28f, 148f),
                        20, TextAnchor.MiddleCenter, wrap: true);
                    return true;
                }
            }
            if (label.name == "_lobbyDropdownTooltip" && parent.name == "_backdrop_lobbyTypeInfo")
            {
                FitBoundedBox(label, parent, Inset(parent.rect, 10f, 2f), 18, wrap: true);
                return true;
            }
            if (parent.name == "_dolly_hostLobbyTags" || parent.name == "Toggle_dontDisplayNetplayDisclaimer"
                || (parent.GetComponent<Button>() &&
                    (Under(parent, "_dolly_hostWindow") || Under(parent, "_dolly_netplayDisclaimer"))))
            {
                FitControl(label);
                return true;
            }
            return false;
        }

        private static void FitPlayerColumn(Text label, RectTransform header)
        {
            float left = LabelEdge(label, header, false);
            float right = LabelEdge(label, header, true);
            float center = (left + right) / 2f;
            foreach (var neighbor in header.GetComponentsInChildren<Text>())
            {
                if (neighbor == label || neighbor.transform.parent != header
                    || !neighbor.name.StartsWith("_listEntryHeader_", StringComparison.Ordinal))
                    continue;
                float neighborLeft = LabelEdge(neighbor, header, false);
                float neighborRight = LabelEdge(neighbor, header, true);
                if ((neighborLeft + neighborRight) / 2f < center && neighborRight > left)
                    left = (left + neighborRight) / 2f + 1.5f;
                else if (neighborLeft < right && neighborLeft > center)
                    right = (right + neighborLeft) / 2f - 1.5f;
            }
            BoundedInkLabels.GetValue(label, _ => new object());
            FitCreationSpan(label, header, left, right, 20, padding: 2f);
        }

        private static bool FitEnchanterText(Text label, RectTransform parent)
        {
            if (label.name == "_button_enchantItemText"
                && (parent.name == "_button_applyMightStone" || parent.name == "_button_applyAgilityStone"
                    || parent.name == "_button_applyFluxStone")
                && parent.Find("Image") is RectTransform stone)
            {
                var area = Inset(parent.rect, 5f, 1f);
                area.xMin = RightEdge(parent, stone) + 5f;
                // The stock controller marker occupies the right edge of each button.
                if (parent.Find(parent.name == "_button_applyMightStone" ? "_gamepad_highlightIco_02"
                    : parent.name == "_button_applyAgilityStone" ? "_gamepad_highlightIco_03"
                    : "_gamepad_highlightIco_04") is RectTransform marker)
                    area.xMax = LeftEdge(parent, marker) - 4f;
                VerticallyCenteredLabels.GetValue(label, _ => new object());
                FitBoundedBox(label, parent, area, 20);
                return true;
            }
            if (label.name == "_text_currentEnchantment" && parent.name == "_dolly_enchanterBox"
                && parent.Find("_backdrop_00") is RectTransform backdrop)
            {
                FitCreationSpan(label, parent, LeftEdge(parent, backdrop) + 9f,
                    RightEdge(parent, backdrop) - 9f, 20);
                return true;
            }
            if (label.name == "_text_enchantTradeItemPrice" && parent.name == "_cell_enchantTradeItemPrice"
                && parent.Find("_ico_enchantTradeItemPrice") is RectTransform material)
            {
                var area = Inset(parent.rect, 5f, 0f);
                area.xMax = LeftEdge(parent, material) - 5f;
                VerticallyCenteredLabels.GetValue(label, _ => new object());
                FitBoundedBox(label, parent, area, 18, TextAnchor.MiddleLeft);
                return true;
            }
            return false;
        }

        private static bool FitDungeonChoice(Text label, RectTransform parent)
        {
            var iconName = label.name switch
            {
                "_buttonText_enterDungeon_easy" => "_ico_easyDungeon_bk",
                "_buttonText_enterDungeon_normal" => "_ico_normalDungeon_bk",
                "_buttonText_enterDungeon_hard" => "_icon_hardlDungeon_bk",
                _ => null
            };
            if (iconName == null || !(parent.Find(iconName) is RectTransform icon))
                return false;
            var area = Inset(parent.rect, 8f, 4f);
            area.xMin = RightEdge(parent, icon) + 6f;
            VerticallyCenteredLabels.GetValue(label, _ => new object());
            FitBoundedBox(label, parent, area, 22);
            return true;
        }

        private static bool FitCharacterDeleteText(Text label, RectTransform parent)
        {
            if (label.name == "_text_characterDeletePrompt" && parent.name == "_backdrop_deleteCharacter"
                && parent.parent?.name == "_dolly_characterDeletePrompt")
            {
                CharacterDeleteLayouts.GetValue(parent, backdrop =>
                {
                    const float instructionHeight = 50f;
                    float extraHeight = Mathf.Max(0f, instructionHeight - label.rectTransform.rect.height);
                    var stack = backdrop.GetComponent<VerticalLayoutGroup>();
                    if (stack && stack.childControlHeight)
                    {
                        var layout = label.GetComponent<LayoutElement>() ?? label.gameObject.AddComponent<LayoutElement>();
                        layout.minHeight = instructionHeight;
                        layout.preferredHeight = instructionHeight;
                    }
                    else
                        label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, instructionHeight);
                    backdrop.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, backdrop.rect.height + extraHeight);
                    LayoutRebuilder.MarkLayoutForRebuild(backdrop);
                    return new object();
                });
                label.alignment = TextAnchor.MiddleCenter;
                CenterInk(label);
                SingleLineLabels.GetValue(label, value => new SingleLineLabel(value, 8f, 23, wrap: true)).Fit();
                return true;
            }
            if (label.name == "Text" && (parent.name == "_button_confirmDeleteCharacter" || parent.name == "_button_deletePrompt_return")
                && parent.parent?.name == "_backdrop_deleteCharacter")
            {
                CenterInk(label);
                FitBoundedBox(label, parent, Inset(parent.rect, 7f, 3f), 22);
                return true;
            }
            return false;
        }

        private static bool FitAppearanceColorText(Text text, RectTransform parent)
        {
            if (parent.parent?.name == "_dolly_bodyColor" && parent.parent.parent is RectTransform panel
                && panel.name == "_customizer_color"
                && (text.name == "_text_bodyColor" && parent.name == "_divider_bodyColor"
                    || text.name == "_text_hairColor" && parent.name == "_divider_hairColor"
                    || text.name == "_text_miscColor" && parent.name == "_divider_miscColor"))
            {
                ColorPanels.GetValue(panel, value => new ColorPanelLayout(value));
                VerticallyCenteredLabels.GetValue(text, _ => new object());
                FitBoundedBox(text, parent, Inset(parent.rect, 12f, 2f), 20, TextAnchor.MiddleLeft);
                return true;
            }
            if (parent.name.StartsWith("_characterSlider_", StringComparison.Ordinal)
                && Under(parent, "_dolly_bodyColor") && text.name.StartsWith("Text (Legacy)", StringComparison.Ordinal))
            {
                SliderLabels.GetValue(text, value => new SliderLabel(value)).Fit();
                return true;
            }
            if (parent.name == "Toggle_lockColor" && text.name == "Label")
            {
                var box = text.rectTransform;
                box.offsetMin = new Vector2(30f, box.offsetMin.y);
                box.offsetMax = new Vector2(-4f, box.offsetMax.y);
                text.fontStyle = FontStyle.Normal;
                FitControl(text);
                return true;
            }
            if (text.name != "_characterButtonSelector" || parent.name != "_dolly_bodyColor")
                return false;
            SelectorLabels.GetValue(text, value => new SelectorLabel(value)).Fit();
            return true;
        }

        private static void CenterLabelInk(Text __instance, VertexHelper __0)
        {
            if (__0.currentVertCount == 0)
                return;
            if (__instance.rectTransform.parent is RectTransform itemButton
                && (itemButton.name == "_button_transmogrify" || itemButton.name == "HB_showItemButton")
                && itemButton.parent?.parent?.name == "_itemPromptWindow"
                && StaticTextPlugin.UsesPackLocale(LanguageManager.CurrentLanguage))
            {
                var label = __instance.rectTransform;
                BoundHorizontalInk(__0, LeftEdge(label, itemButton) + 3f, RightEdge(label, itemButton) - 3f);
            }
            if (SelectorLabels.TryGetValue(__instance, out var selector))
                selector.KeepInkClear(__0);
            if (__instance.name == "Placeholder" && __instance.transform.parent is RectTransform chatInput
                && chatInput.name == "_chatbox_inputField")
            {
                var labelBox = __instance.rectTransform;
                BoundHorizontalInk(__0, LeftEdge(labelBox, chatInput) + 6f, RightEdge(labelBox, chatInput) - 6f);
            }
            bool boundInk = BoundedInkLabels.TryGetValue(__instance, out _);
            if (!boundInk && !VerticallyCenteredLabels.TryGetValue(__instance, out _))
                return;

            // Font line boxes can leave uneven space around the visible glyphs.
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            var vertex = default(UIVertex);
            for (int index = 0; index < __0.currentVertCount; index++)
            {
                __0.PopulateUIVertex(ref vertex, index);
                left = Mathf.Min(left, vertex.position.x);
                right = Mathf.Max(right, vertex.position.x);
                bottom = Mathf.Min(bottom, vertex.position.y);
                top = Mathf.Max(top, vertex.position.y);
            }
            var box = __instance.rectTransform.rect;
            float center = (bottom + top) / 2f;
            float scale = 1f;
            float start = left;
            if (boundInk && right > left && top > bottom && box.width > 2f && box.height > 2f)
            {
                // TextGenerator can underestimate painted width, including italic overhang.
                scale = Mathf.Min(1f, (box.width - 2f) / (right - left),
                    (box.height - 2f) / (top - bottom));
                start = Mathf.Clamp(left, box.xMin + 1f, box.xMax - 1f - (right - left) * scale);
            }
            else if (SliderLabels.TryGetValue(__instance, out var slider) && slider.IsColorPanel
                && top > bottom && box.height > 0f)
                scale = Mathf.Min(1f, box.height / (top - bottom));
            for (int index = 0; index < __0.currentVertCount; index++)
            {
                __0.PopulateUIVertex(ref vertex, index);
                vertex.position.x = start + (vertex.position.x - left) * scale;
                vertex.position.y = box.center.y + (vertex.position.y - center) * scale;
                __0.SetUIVertex(vertex, index);
            }
        }

        private static void BoundHorizontalInk(VertexHelper vertices, float safeLeft, float safeRight)
        {
            if (safeRight <= safeLeft)
                return;

            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            var vertex = default(UIVertex);
            for (int index = 0; index < vertices.currentVertCount; index++)
            {
                vertices.PopulateUIVertex(ref vertex, index);
                min = Vector2.Min(min, vertex.position);
                max = Vector2.Max(max, vertex.position);
            }
            if (max.x <= safeRight && min.x >= safeLeft || max.x <= min.x)
                return;

            // Keep the full glyph proportions when italic strokes or shaping exceed measured width.
            float scale = Mathf.Min(1f, (safeRight - safeLeft) / (max.x - min.x));
            float start = Mathf.Clamp(min.x, safeLeft, safeRight - (max.x - min.x) * scale);
            float center = (min.y + max.y) / 2f;
            for (int index = 0; index < vertices.currentVertCount; index++)
            {
                vertices.PopulateUIVertex(ref vertex, index);
                vertex.position.x = start + (vertex.position.x - min.x) * scale;
                vertex.position.y = center + (vertex.position.y - center) * scale;
                vertices.SetUIVertex(vertex, index);
            }
        }

        private sealed class HostRealmInk : BaseMeshEffect
        {
            private RectTransform backdrop, first;
            private float paintedLeft = float.NaN, paintedRight = float.NaN;

            internal void Configure(RectTransform panel, RectTransform button)
            {
                if (backdrop == panel && first == button)
                    return;
                backdrop = panel;
                first = button;
                graphic.SetVerticesDirty();
            }

            private void LateUpdate()
            {
                if (!backdrop || !first)
                    return;
                var label = graphic.rectTransform;
                float left = LeftEdge(label, backdrop) + 12f;
                float right = LeftEdge(label, first) - 6f;
                // The independent stock layout groups can move after the caption mesh was built.
                if (!Mathf.Approximately(left, paintedLeft) || !Mathf.Approximately(right, paintedRight))
                    graphic.SetVerticesDirty();
            }

            public override void ModifyMesh(VertexHelper vertices)
            {
                if (!IsActive() || !backdrop || !first || vertices.currentVertCount == 0)
                    return;
                var label = graphic.rectTransform;
                paintedLeft = LeftEdge(label, backdrop) + 12f;
                paintedRight = LeftEdge(label, first) - 6f;
                BoundHorizontalInk(vertices, paintedLeft, paintedRight);
            }
        }

        private static void LocalizeShopName(UnityEngine.Object ____scriptShopkeep, Text ____shopkeepHeaderText)
        {
            var language = LanguageManager.CurrentLanguage;
            if (!StaticTextPlugin.UsesPackLocale(language) || !____scriptShopkeep || !____shopkeepHeaderText
                || !(shopName.GetValue(____scriptShopkeep) is string stock) || stock.Length == 0)
                return;
            var current = ____shopkeepHeaderText.text;
            var key = "SHOP_KEEP_" + KeyUtil.Normalize(stock) + "_SHOP_NAME";
            bool decorated = current == "- " + stock + " -" || current == "- " + key + " -";
            if ((current == stock || current == key || decorated) && language.TryGetString(key, out var translated))
                ____shopkeepHeaderText.text = decorated ? "- " + translated + " -" : translated;
        }

        private static void KeepShopPromptsOnScreen(Component ____promptWindowElement,
            Component ____sellPromptWindowElement)
        {
            KeepPromptOnScreen(____promptWindowElement, null);
            RectTransform dialogueBox = null;
            if (currentDialogue.GetValue(null) is Component dialogue && dialogue
                && (bool)activeDialogue.GetValue(dialogue) && dialogueText.GetValue(dialogue) is Text text && text
                && text.canvasRenderer.GetInheritedAlpha() > .35f)
                dialogueBox = text.rectTransform.parent as RectTransform;
            KeepPromptOnScreen(____sellPromptWindowElement, dialogueBox);
        }

        private static void KeepPromptOnScreen(Component prompt, RectTransform obstruction)
        {
            if (!prompt || !(bool)menuElementEnabled.GetValue(prompt)
                || !(prompt.transform.Find("_backdrop") is RectTransform backdrop))
                return;
            var canvas = prompt.GetComponentInParent<Canvas>()?.rootCanvas.transform as RectTransform;
            if (!canvas || !(prompt.transform is RectTransform box))
                return;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, backdrop);
            var viewport = Inset(canvas.rect, 4f, 4f);
            var shift = new Vector3(
                Mathf.Max(0f, viewport.xMin - bounds.min.x) - Mathf.Max(0f, bounds.max.x - viewport.xMax),
                Mathf.Max(0f, viewport.yMin - bounds.min.y) - Mathf.Max(0f, bounds.max.y - viewport.yMax));
            if (obstruction)
            {
                var blocked = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, obstruction);
                if (bounds.min.x + shift.x < blocked.max.x && bounds.max.x + shift.x > blocked.min.x
                    && bounds.min.y + shift.y < blocked.max.y + 5f && bounds.max.y + shift.y > blocked.min.y
                    && blocked.max.y + bounds.size.y + 5f <= viewport.yMax)
                    shift.y = blocked.max.y + 5f - bounds.min.y;
            }
            if (shift.sqrMagnitude > 0.01f)
                box.position += canvas.TransformVector(shift);
        }

        private static void FitActiveActorNametag(Component __instance, Component ____dialogManager,
            Renderer ____nameTagRenderer, Renderer ____subNameTagRenderer)
        {
            if (!____dialogManager || !(bool)activeDialogue.GetValue(____dialogManager)
                || dialogueActor.GetValue(____dialogManager) as Component != __instance)
                return;
            // The dialogue heading already names the speaker. Suppress its 3D duplicate during the conversation.
            if (____nameTagRenderer)
                ____nameTagRenderer.enabled = false;
            if (____subNameTagRenderer)
                ____subNameTagRenderer.enabled = false;
        }

        private static bool FitCreationTabText(Text text, RectTransform parent)
        {
            switch (text.name)
            {
                case "_customizer_header":
                    if (parent.Find("_ico") is RectTransform icon)
                        FitCreationSpan(text, parent, parent.rect.xMin + 8f, LeftEdge(parent, icon) - 5f, 30);
                    return true;
                case "_tag":
                    if (!parent.name.StartsWith("_characterSlider_", StringComparison.Ordinal)
                        || !(Under(parent, "_dolly_headCustomizer") || Under(parent, "_dolly_bodyCustomizer")))
                        return false;
                    FitCreationSpan(text, parent, LabelEdge(text, parent, false) + 3f,
                        LabelEdge(text, parent, true) - 4f, 19, TextAnchor.MiddleLeft);
                    return true;
                case "Label" when parent.name == "_toggle_leftHanded":
                    if (parent.Find("Background") is RectTransform check)
                        FitCreationSpan(text, parent, RightEdge(parent, check) + 5f,
                            parent.rect.xMax - 4f, 20, TextAnchor.MiddleLeft, wrap: true);
                    return true;
                case "_characterButtonSelector_tail" when parent.name == "_dolly_bodyCustomizer":
                case string selector when parent.name == "_dolly_headCustomizer"
                    && selector.StartsWith("_characterButtons_", StringComparison.Ordinal):
                    SelectorLabels.GetValue(text, label => new SelectorLabel(label, 22)).Fit();
                    return true;
                case "Text" when parent.name == "_button_resetAtbPoints"
                    && parent.parent?.name == "_dolly_traitCustomizer":
                    VerticallyCenteredLabels.GetValue(text, _ => new object());
                    FitBoundedBox(text, parent, Inset(parent.rect, 6f, 2f), 20);
                    return true;
                case "_customizer_header_01" when parent.name == "_header_equipment":
                case "_customizer_header_02" when parent.name == "_header_attributes":
                    FitBoundedBox(text, parent, Inset(parent.rect, 6f, 0f), 19);
                    return true;
                case "_text_gearDye" when parent.name == "_selector_gearDye":
                    if (parent.Find("_button_rightSelect") is RectTransform arrow)
                        FitCreationSpan(text, parent, parent.rect.xMin + 4f, LeftEdge(parent, arrow) - 5f, 19);
                    return true;
                case "_text_atbHeader" when parent.name == "_cell_atbPointCounter":
                    if (parent.Find("_atbCounter_backdrop") is RectTransform count)
                        FitCreationSpan(text, parent, parent.rect.xMin + 6f, LeftEdge(parent, count) - 5f, 21);
                    return true;
                case "_text_strengthAttribute":
                case "_text_mindAttribute":
                case "_text_dexterityAttribute":
                case "_text_vitalityAttribute":
                    if (!parent.name.StartsWith("_cc_attributeInputCell_", StringComparison.Ordinal))
                        return false;
                    FitBoundedBox(text, parent, Inset(parent.rect, 4f, 2f), 20);
                    return true;
                case "_text_header_01" when parent.name == "_dolly_confirmRandomize":
                    FitRandomizeHeader(text, parent, false);
                    return true;
                case "_text_header_02" when parent.name == "_text_header_01"
                    && parent.parent is RectTransform dialog && dialog.name == "_dolly_confirmRandomize":
                    FitRandomizeHeader(text, dialog, true);
                    return true;
                case "Text" when (parent.name == "_button_confirmRandomize" || parent.name == "_button_returnRandomize")
                    && Under(parent, "_dolly_confirmRandomize"):
                    BoundedInkLabels.GetValue(text, _ => new object());
                    FitBoundedBox(text, parent, Inset(parent.rect, 8f, 5f), 24);
                    return true;
                default:
                    return false;
            }
        }

        private static Rect Inset(Rect rect, float horizontal, float vertical) =>
            Rect.MinMaxRect(rect.xMin + horizontal, rect.yMin + vertical,
                rect.xMax - horizontal, rect.yMax - vertical);

        private static float LeftEdge(RectTransform reference, RectTransform element) =>
            element.parent == reference
                ? element.localPosition.x + element.rect.xMin * element.localScale.x
                : reference.InverseTransformPoint(element.TransformPoint(new Vector3(element.rect.xMin, 0f))).x;

        private static float RightEdge(RectTransform reference, RectTransform element) =>
            element.parent == reference
                ? element.localPosition.x + element.rect.xMax * element.localScale.x
                : reference.InverseTransformPoint(element.TransformPoint(new Vector3(element.rect.xMax, 0f))).x;

        private static float LabelEdge(Text label, RectTransform reference, bool right)
        {
            if (CreationFrames.TryGetValue(label, out var stock))
                return right ? stock.y : stock.x;
            var edges = new HorizontalEdges(LeftEdge(reference, label.rectTransform),
                RightEdge(reference, label.rectTransform));
            CreationFrames.Add(label, edges);
            return right ? edges.y : edges.x;
        }

        private sealed class HorizontalEdges
        {
            internal readonly float x, y;
            internal HorizontalEdges(float x, float y) { this.x = x; this.y = y; }
        }

        private static readonly ConditionalWeakTable<Text, HorizontalEdges> CreationFrames =
            new ConditionalWeakTable<Text, HorizontalEdges>();

        private static void FitCreationSpan(Text label, RectTransform reference, float left, float right, int max,
            TextAnchor alignment = TextAnchor.MiddleCenter, bool wrap = false, float padding = 4f)
        {
            var box = label.rectTransform;
            var bottom = box.localPosition.y + box.rect.yMin * box.localScale.y;
            var top = box.localPosition.y + box.rect.yMax * box.localScale.y;
            FitBoundedBox(label, reference, Rect.MinMaxRect(left, bottom, right, top), max, alignment, wrap, padding);
        }

        private static void FitRandomizeHeader(Text label, RectTransform popup, bool hint)
        {
            var bounds = popup.rect;
            var left = bounds.xMin + 12f;
            if (!hint && popup.Find("_ico_confirmRandomizeBk") is RectTransform icon)
                left = Mathf.Max(left, RightEdge(popup, icon) + 7f);
            var bottom = bounds.yMax - (hint ? 84f : 52f);
            var top = bounds.yMax - (hint ? 53f : 12f);
            FitBoundedBox(label, popup, Rect.MinMaxRect(left, bottom, bounds.xMax - 12f, top),
                hint ? 16 : 23, wrap: true);
            if (!hint && label.transform.Find("_text_header_02") is Transform help)
            {
                var helpText = help.GetComponent<Text>();
                if (helpText)
                    FitRandomizeHeader(helpText, popup, true);
            }
        }

        internal static void FitBoundedBox(Text label, RectTransform reference, Rect area, int max,
            TextAnchor alignment = TextAnchor.MiddleCenter, bool wrap = false, float padding = 4f)
        {
            if (area.width <= 0f || area.height <= 0f || !(label.transform.parent is RectTransform parent))
                return;
            var min = reference == parent ? (Vector3)area.min : parent.InverseTransformPoint(reference.TransformPoint(area.min));
            var upper = reference == parent ? (Vector3)area.max : parent.InverseTransformPoint(reference.TransformPoint(area.max));
            var box = label.rectTransform;
            if (box.localScale.x <= 0f || box.localScale.y <= 0f)
                return;
            var size = new Vector2((upper.x - min.x) / box.localScale.x, (upper.y - min.y) / box.localScale.y);
            if (size.x <= 0f || size.y <= 0f)
                return;
            if (Mathf.Abs(box.rect.width - size.x) > 0.01f)
                box.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
            if (Mathf.Abs(box.rect.height - size.y) > 0.01f)
                box.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
            var center = ((Vector2)min + (Vector2)upper) / 2f;
            var delta = center - (Vector2)box.localPosition
                - Vector2.Scale(box.rect.center, (Vector2)box.localScale);
            if (delta.sqrMagnitude > 0.0001f)
                box.anchoredPosition += delta;
            if (label.alignment != alignment)
                label.alignment = alignment;
            SingleLineLabels.GetValue(label, value => new SingleLineLabel(value, padding, max, wrap)).Fit();
        }

        private static readonly ConditionalWeakTable<Text, HudLabel> HudLabels =
            new ConditionalWeakTable<Text, HudLabel>();

        private sealed class HudLabel
        {
            private readonly Text label;
            private readonly Vector2 position;

            internal HudLabel(Text label)
            {
                this.label = label;
                position = label.rectTransform.anchoredPosition;
            }

            internal void Fit()
            {
                if (label.name == "_text_fpsPingCounter")
                    label.rectTransform.anchoredPosition = position -
                        (LanguageManager.CurrentLanguage?.info.code == "ar-vnrevival"
                            ? new Vector2(16f, 5f) : new Vector2(9f, 3f));
                else
                    label.rectTransform.anchoredPosition = position + new Vector2(0f, 8f);
            }
        }

        internal static bool IsCreationProse(Text text) =>
            (text.name == "_raceDescriptor" || text.name == "_initialSkillDescriptor")
            && Under(text.transform, "Canvas_characterCreation");

        private static readonly ConditionalWeakTable<TMP_Text, Text> LegacyCaptions =
            new ConditionalWeakTable<TMP_Text, Text>();
        private static readonly ConditionalWeakTable<TMP_Text, TmpCaptionFit> TmpCaptions =
            new ConditionalWeakTable<TMP_Text, TmpCaptionFit>();
        private static readonly ConditionalWeakTable<Component, TMP_Text> RecallSubtitles =
            new ConditionalWeakTable<Component, TMP_Text>();
        private static readonly ConditionalWeakTable<TMP_Text, GameFeedDisplay> GameFeedLabels =
            new ConditionalWeakTable<TMP_Text, GameFeedDisplay>();
        private static readonly ConditionalWeakTable<TMP_Text, GameFeedAppearance> GameFeedAppearances =
            new ConditionalWeakTable<TMP_Text, GameFeedAppearance>();
        private static readonly Color GameFeedInk = new Color(1f, .97f, .88f);
        private static readonly Color GameFeedOutline = new Color(.025f, .018f, .012f, 1f);
        private const float GameFeedWidth = 540f, GameFeedHeight = 225f;
        private static readonly ConditionalWeakTable<TMP_Text, ChatTranscript> ChatTranscripts =
            new ConditionalWeakTable<TMP_Text, ChatTranscript>();

        private static bool IsRightToLeft(string locale) =>
            locale == "ar-vnrevival" || locale == "fa-vnrevival" || locale == "he-vnrevival";

        private static bool NeedsComplexCaption(string locale) =>
            IsRightToLeft(locale)
            || locale == "hi-vnrevival" || locale == "th-vnrevival" || locale == "ro-vnrevival";

        internal static Font PreferBundledFont(Font fallback)
        {
            return FontManager.Fonts.TryGetValue("unifont", out var font) && font ? font : fallback;
        }

        private sealed class ConsoleLanguage
        {
            internal Language Current;
        }

        private static void RefreshHostConsoleCaptions(Component __instance)
        {
            if (!(consoleElement.GetValue(__instance) is Component panel) || !panel
                || !(bool)menuElementEnabled.GetValue(panel)
                || !(consoleMapEntries.GetValue(__instance) is System.Collections.IList entries))
                return;
            var language = LanguageManager.CurrentLanguage;
            var previous = ConsoleLanguages.GetOrCreateValue(__instance);
            if (previous.Current != language)
            {
                previous.Current = language;
                if (consolePeers.GetValue(__instance) is System.Collections.IList peers)
                    foreach (var peer in peers)
                        if (peer is Component entry && entry)
                            applyConsolePeer.Invoke(entry, null);
            }
            foreach (var entry in entries)
            {
                if (!(entry is Component item) || !item || !(consoleMap.GetValue(item) is Component map) || !map
                    || !(consoleEntryLabel.GetValue(item) is Text label) || !label)
                    continue;
                string stock = consoleMapName.GetValue(map) as string;
                if (string.IsNullOrEmpty(stock))
                    continue;
                string name = language != null && language.TryGetString("MAP_NAME_" + KeyUtil.Normalize(stock), out var local)
                    ? local : stock;
                string caption = name;
                if (consolePattern.GetValue(map) is Component pattern && pattern)
                {
                    string format = language != null && language.TryGetString("VNREVIVAL_LITERAL_100666606_102", out var localized)
                        ? localized : "{0} [Pattern: {1}]";
                    caption = string.Format(CultureInfo.InvariantCulture, format, name, consolePatternId.GetValue(pattern));
                }
                if (label.text != caption)
                    label.text = caption;
            }
        }

        private static void FitGameFeed(object __instance)
        {
            if (!(chatAssets.GetValue(__instance) is Component assets) || !assets
                || !(gameFeed.GetValue(assets) is TMP_Text stock) || !stock)
                return;

            ChatDockLayouts.GetValue(assets, target =>
            {
                foreach (var (markerField, caption) in ChatDockLabels)
                {
                    if (!(AccessTools.Field(target.GetType(), markerField)?.GetValue(target) is Image marker)
                        || !marker || !(marker.transform.parent is RectTransform button)
                        || !(button.Find(caption)?.GetComponent<Text>() is Text label))
                        continue;
                    var effect = label.GetComponent<ControlCaptionInk>() ?? label.gameObject.AddComponent<ControlCaptionInk>();
                    effect.Configure(button, marker.rectTransform, null);
                }
                return new object();
            });

            var language = LanguageManager.CurrentLanguage;
            var code = language?.info.code;
            bool rightToLeft = IsRightToLeft(code);
            bool needsShaping = rightToLeft || code == "hi-vnrevival" || code == "th-vnrevival";
            var font = needsShaping ? PreferBundledFont(null) : null;
            if (chatTranscript.GetValue(assets) is TMP_Text transcript && transcript)
            {
                if (font)
                    ChatTranscripts.GetValue(transcript, source => new ChatTranscript(source))
                        .Render(font, rightToLeft);
                else if (ChatTranscripts.TryGetValue(transcript, out var previousTranscript))
                    previousTranscript.Restore();
            }
            if (!font)
            {
                if (StaticTextPlugin.UsesPackLocale(language))
                    GameFeedAppearances.GetValue(stock, source => new GameFeedAppearance(source)).Apply();
                else if (GameFeedAppearances.TryGetValue(stock, out var appearance))
                    appearance.Restore();
                if (GameFeedLabels.TryGetValue(stock, out var previous))
                    previous.Restore();
                return;
            }

            GameFeedLabels.GetValue(stock, source => new GameFeedDisplay(source)).Render(font, rightToLeft);
        }

        private sealed class GameFeedDisplay
        {
            private readonly TMP_Text source;
            private readonly RectTransform box;
            private readonly Image backdrop;
            private readonly Text label;
            private const float Padding = 6f;

            internal GameFeedDisplay(TMP_Text source)
            {
                this.source = source;
                var child = new GameObject("VNRevival Feed Panel", typeof(RectTransform));
                child.transform.SetParent(source.transform, false);
                box = (RectTransform)child.transform;
                // The stock TMP box shrinks to its content and collapses when disabled.
                box.anchorMin = box.anchorMax = box.pivot = Vector2.zero;
                box.anchoredPosition = new Vector2(6f, 8f);
                box.sizeDelta = new Vector2(GameFeedWidth, GameFeedHeight);

                var background = new GameObject("Backdrop", typeof(RectTransform));
                background.transform.SetParent(box, false);
                backdrop = background.AddComponent<Image>();
                var backgroundBox = backdrop.rectTransform;
                backgroundBox.anchorMin = Vector2.zero;
                backgroundBox.anchorMax = Vector2.right;
                backgroundBox.pivot = Vector2.zero;
                backgroundBox.anchoredPosition = Vector2.zero;
                backdrop.raycastTarget = false;
                backdrop.color = new Color(.025f, .018f, .012f, .88f);

                var caption = new GameObject("VNRevival Game Feed", typeof(RectTransform));
                caption.transform.SetParent(box, false);
                label = caption.AddComponent<Text>();
                var labelBox = label.rectTransform;
                labelBox.anchorMin = Vector2.zero;
                labelBox.anchorMax = Vector2.one;
                labelBox.offsetMin = new Vector2(Padding, Padding);
                labelBox.offsetMax = new Vector2(-Padding, 0f);
                label.raycastTarget = false;
                label.supportRichText = source.richText;
                label.fontSize = Mathf.Max(28, Mathf.RoundToInt(source.fontSize));
                label.color = GameFeedInk;
                FitLabel(label, label.fontSize);
            }

            internal void Render(Font font, bool rightToLeft)
            {
                box.gameObject.SetActive(true);
                label.alignment = rightToLeft ? TextAnchor.LowerRight : TextAnchor.LowerLeft;
                label.font = font;
                var text = source.text?.TrimStart('\n') ?? string.Empty;
                if (label.text != text)
                    label.text = text;
                var height = Mathf.Min(GameFeedHeight, label.preferredHeight + Padding * 2f);
                if (backdrop.rectTransform.sizeDelta.y != height)
                    backdrop.rectTransform.sizeDelta = new Vector2(0f, height);
                backdrop.enabled = text.Length > 0;
                source.enabled = false;
            }

            internal void Restore()
            {
                if (!box.gameObject.activeSelf)
                    return;
                box.gameObject.SetActive(false);
                source.enabled = true;
            }
        }

        private sealed class GameFeedAppearance
        {
            private readonly TMP_Text text;
            private readonly float size, outlineWidth;
            private readonly Color color;
            private readonly Color32 outlineColor;
            private readonly Vector2 boxSize;
            private readonly bool autoSize, wrapping;
            private readonly ContentSizeFitter fitter;
            private readonly ContentSizeFitter.FitMode horizontalFit, verticalFit;
            private bool applied;

            internal GameFeedAppearance(TMP_Text text)
            {
                this.text = text;
                size = text.fontSize;
                color = text.color;
                outlineWidth = text.outlineWidth;
                outlineColor = text.outlineColor;
                boxSize = text.rectTransform.sizeDelta;
                autoSize = text.autoSizeTextContainer;
                wrapping = text.enableWordWrapping;
                fitter = text.GetComponent<ContentSizeFitter>();
                if (fitter)
                {
                    horizontalFit = fitter.horizontalFit;
                    verticalFit = fitter.verticalFit;
                }
            }

            internal void Apply()
            {
                if (applied)
                    return;
                text.fontSize = Mathf.Max(28f, size);
                text.color = GameFeedInk;
                text.outlineColor = GameFeedOutline;
                text.outlineWidth = Mathf.Max(.18f, outlineWidth);
                text.autoSizeTextContainer = false;
                text.enableWordWrapping = true;
                if (fitter)
                {
                    fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                    fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
                }
                text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, GameFeedWidth);
                text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, GameFeedHeight);
                applied = true;
            }

            internal void Restore()
            {
                if (!applied)
                    return;
                text.fontSize = size;
                text.color = color;
                text.outlineColor = outlineColor;
                text.outlineWidth = outlineWidth;
                text.autoSizeTextContainer = autoSize;
                text.enableWordWrapping = wrapping;
                if (fitter)
                {
                    fitter.horizontalFit = horizontalFit;
                    fitter.verticalFit = verticalFit;
                }
                text.rectTransform.sizeDelta = boxSize;
                applied = false;
            }
        }

        private sealed class ChatTranscript
        {
            private readonly TMP_Text stock;
            private readonly LayoutElement stockLayout;
            private readonly CanvasGroup stockFade, displayFade;
            private readonly Text display;

            internal ChatTranscript(TMP_Text stock)
            {
                this.stock = stock;
                stockLayout = stock.gameObject.AddComponent<LayoutElement>();
                stockFade = stock.GetComponent<CanvasGroup>();
                var child = new GameObject("VNRevival Chat Transcript", typeof(RectTransform));
                child.transform.SetParent(stock.transform.parent, false);
                child.transform.SetSiblingIndex(stock.transform.GetSiblingIndex() + 1);
                displayFade = child.AddComponent<CanvasGroup>();
                displayFade.interactable = false;
                displayFade.blocksRaycasts = false;
                display = child.AddComponent<Text>();
                display.horizontalOverflow = HorizontalWrapMode.Wrap;
                display.verticalOverflow = VerticalWrapMode.Overflow;
                display.raycastTarget = false;
                display.supportRichText = stock.richText;
            }

            internal void Render(Font font, bool rightToLeft)
            {
                stockLayout.ignoreLayout = true;
                stock.enabled = false;
                display.gameObject.SetActive(true);
                display.alignment = rightToLeft ? TextAnchor.LowerRight : TextAnchor.LowerLeft;
                display.font = font;
                display.fontSize = Mathf.Max(1, Mathf.RoundToInt(stock.fontSize));
                displayFade.alpha = stockFade ? stockFade.alpha : 1f;
                display.color = stock.color;
                display.text = stock.text?.TrimStart('\n') ?? string.Empty;
            }

            internal void Restore()
            {
                if (!display.gameObject.activeSelf)
                    return;
                display.gameObject.SetActive(false);
                stockLayout.ignoreLayout = false;
                stock.enabled = true;
            }
        }

        private static void FitSkillEntry(Component __instance)
        {
            if (!(__instance.GetComponentInParent(skillsMenu) is Component menu)
                || !(skillbookHeader.GetValue(menu) is Text header) || !header.font)
                return;
            var locale = LanguageManager.CurrentLanguage?.info.code;
            bool needsLegacy = NeedsComplexCaption(locale);
            var font = needsLegacy ? PreferBundledFont(header.font) : header.font;
            FitCaption(skillName.GetValue(__instance) as TMP_Text, font, needsLegacy, false);
            FitCaption(skillRank.GetValue(__instance) as TMP_Text, font, needsLegacy, false);
        }

        private static void FitRecallSubtitle(Component __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language == null || !(skillbookHeader.GetValue(__instance) is Text header) || !header.font)
                return;
            var caption = RecallSubtitles.GetValue(__instance, menu =>
                menu.transform.Find("_skillContentGroups/Content_generalSkills/_skillsCell_skillListObject_recall/_text_skillRank")
                    ?.GetComponent<TMP_Text>());
            if (!caption || !caption.gameObject.activeInHierarchy)
                return;
            if (language.TryGetString("SKILL_RANK_SOULBOUND", out var localized) && caption.text != localized)
                caption.text = localized;
            var needsLegacy = NeedsComplexCaption(language.info.code);
            FitCaption(caption, needsLegacy ? PreferBundledFont(header.font) : header.font, needsLegacy, false);
        }

        private static void LocalizeEquipTab(Text ____equipTabHeader)
        {
            var language = LanguageManager.CurrentLanguage;
            if (!____equipTabHeader || !StaticTextPlugin.UsesPackLocale(language))
                return;
            string key = ____equipTabHeader.text switch
            {
                "Equipment" => "TAB_MENU_CELL_ITEMS_EQUIP_TAB_HEADER_EQUIPMENT",
                "Vanity" => "TAB_MENU_CELL_ITEMS_EQUIP_TAB_HEADER_VANITY",
                _ => null,
            };
            if (key != null && language.TryGetString(key, out var translated))
                ____equipTabHeader.text = translated;
        }

        private static void FitMapCaption(object __instance)
        {
            if (arenaFlagCaption.GetValue(__instance) is Text flag && flag.isActiveAndEnabled
                && flag.transform.parent is RectTransform bannerField
                && bannerField.Find("_arenaPvpIcon") is RectTransform icon)
            {
                var area = Inset(bannerField.rect, 5f, 2f);
                area.xMin = RightEdge(bannerField, icon) + 5f;
                // The stock shadow extends below the centered text mesh.
                area.yMin += 3f;
                BoundedInkLabels.GetValue(flag, _ => new object());
                FitBoundedBox(flag, bannerField, area, 24);
            }
            var language = LanguageManager.CurrentLanguage;
            var name = mapCaption.GetValue(__instance) as TMP_Text;
            var player = mainPlayer.GetValue(null) as Component;
            LocationDisplayText.ApplyHud(language, __instance, player, name);
            if (!(mapClock.GetValue(__instance) is Text clock) || !clock.font)
                return;
            if (name && name.canvas && name.rectTransform.parent is RectTransform card
                && card.Find("_dayNightPendulum") is RectTransform clockIcon)
            {
                var canvas = (RectTransform)name.canvas.rootCanvas.transform;
                float left = card.InverseTransformPoint(canvas.TransformPoint(new Vector3(canvas.rect.xMin + 8f, 0f))).x;
                var clockBounds = clockIcon.rect;
                float Project(float x, float y) => card.InverseTransformPoint(clockIcon.TransformPoint(x, y, 0f)).x;
                // The animated clock changes its projected width as it swings.
                float clockLeft = Mathf.Min(Mathf.Min(Project(clockBounds.xMin, clockBounds.yMin),
                    Project(clockBounds.xMin, clockBounds.yMax)), Mathf.Min(Project(clockBounds.xMax, clockBounds.yMin),
                    Project(clockBounds.xMax, clockBounds.yMax)));
                SetHorizontalSpan(name.rectTransform, card, left, Mathf.Floor(clockLeft) - 9f);
            }
            var locale = language?.info.code;
            bool legacyMap = NeedsComplexCaption(locale)
                || locale == "ja-vnrevival" || locale == "ko-vnrevival"
                || locale == "zh-vnrevival" || locale == "zh-TW-vnrevival";
            FitCaption(name, PreferBundledFont(clock.font), legacyMap, true);
            if (language == null || !name || !player
                || !(mapBanner.GetValue(__instance) is CanvasGroup banner) || !banner)
                return;
            bool show = playerCondition.GetValue(player)?.ToString() != "DEAD";
            if (banner.gameObject.activeSelf != show)
                banner.gameObject.SetActive(show);
            if (!show || banner.alpha <= 0f)
                return;
            if (mapBannerName.GetValue(__instance) is Text title && title && !string.IsNullOrWhiteSpace(name.text)
                && title.text != name.text)
                title.text = name.text;
            int zone = Convert.ToInt32(playerZoneType.GetValue(player), CultureInfo.InvariantCulture);
            if (zone >= 0 && zone < MapZoneKeys.Length && language.TryGetString(MapZoneKeys[zone], out var localized)
                && mapBannerZone.GetValue(__instance) is Text subtitle && subtitle)
            {
                var caption = "- " + localized + " -";
                if (subtitle.text != caption)
                    subtitle.text = caption;
            }
        }

        private static void FitCharacterSelection(object __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            if ((bool)deletionOpen.GetValue(__instance)
                && deleteConfirmation.GetValue(__instance) is InputField input && input
                && input.placeholder is Text hint && hint)
                translatePlaceholder(hint, language);
            if (selectionCanvas.GetValue(__instance) is GameObject selection && selection.activeInHierarchy
                && selection.transform is RectTransform canvas)
            {
                if (StaticTextPlugin.UsesPackLocale(language))
                    CharacterSelectionLabels.ApplyMenu(language, canvas,
                        selectionMode.GetValue(__instance) as Text, selectionPage.GetValue(__instance) as Text);
                FitSelectionButton(canvas, "_button_select", "_text_button_selectCharacter", "_gamepadIco_selectSlot");
                FitSelectionButton(canvas, "_button_return", "_text_button_return", "_gamepadIco_return");
            }
            if (!(selectionPage.GetValue(__instance) is Text label) || !label.isActiveAndEnabled
                || !(label.rectTransform.parent is RectTransform parent)
                || !(previousSlotPage.GetValue(__instance) is Button previous)
                || !(nextSlotPage.GetValue(__instance) is Button next))
                return;
            var left = (RectTransform)previous.transform;
            var right = (RectTransform)next.transform;
            var minimum = parent.InverseTransformPoint(left.TransformPoint(new Vector3(left.rect.xMax, 0f))).x;
            var maximum = parent.InverseTransformPoint(right.TransformPoint(new Vector3(right.rect.xMin, 0f))).x;
            FitHorizontalSpan(label, parent, minimum + 5f, maximum - 5f);
        }

        private static void FitSelectionButton(RectTransform canvas, string buttonName, string captionName, string iconName)
        {
            if (!(canvas.Find(buttonName) is RectTransform button)
                || !(button.Find(captionName)?.GetComponent<Text>() is Text caption) || !caption.isActiveAndEnabled)
                return;
            var area = Inset(button.rect, 6f, 3f);
            var icon = button.Find(iconName)?.GetComponent<Image>();
            if (icon && icon.isActiveAndEnabled)
                area.xMin = Mathf.Max(area.xMin, RightEdge(button, icon.rectTransform) + 5f);
            BoundedInkLabels.GetValue(caption, _ => new object());
            FitBoundedBox(caption, button, area, 24);
        }

        private static void FitHorizontalSpan(Text label, RectTransform parent, float left, float right)
        {
            SetHorizontalSpan(label.rectTransform, parent, left, right);
            label.alignment = TextAnchor.MiddleCenter;
            FitControl(label);
        }

        private static void SetHorizontalSpan(RectTransform box, RectTransform parent, float left, float right)
        {
            var width = parent.rect.width;
            if (width <= 0f || left >= right)
                return;
            var min = new Vector2((left - parent.rect.xMin) / width, box.anchorMin.y);
            var max = new Vector2((right - parent.rect.xMin) / width, box.anchorMax.y);
            if (box.anchorMin != min || box.anchorMax != max || box.offsetMin.x != 0f || box.offsetMax.x != 0f)
            {
                var bottom = box.offsetMin.y;
                var top = box.offsetMax.y;
                box.anchorMin = min;
                box.anchorMax = max;
                box.offsetMin = new Vector2(0f, bottom);
                box.offsetMax = new Vector2(0f, top);
            }
        }

        private static void FitEmptySlot(object __instance)
        {
            var file = slotFile.GetValue(__instance);
            if (file == null || !(slotCaption.GetValue(__instance) is TMP_Text caption)
                || !(slotNumber.GetValue(__instance) is Text number))
                return;
            var language = LanguageManager.CurrentLanguage;
            SelectionFileNumbers.GetValue(number, label => new SelectionFileNumber(label.rectTransform.anchoredPosition.y))
                .Refresh(number, language, (int)slotIndex.GetValue(__instance));
            if (number.rectTransform.parent is RectTransform parent
                && slotSelection.GetValue(__instance) is Image decoration && decoration)
            {
                var border = decoration.rectTransform;
                float left = LeftEdge(parent, border);
                float right = RightEdge(parent, border);
                // The selected sprite's corner ornaments extend inward from both edges.
                float inset = (right - left) * .11f;
                BoundedInkLabels.GetValue(number, _ => new object());
                FitCreationSpan(number, parent, left + inset, right - inset, 20, number.alignment);
            }
            else
                FitControl(number);
            var locale = language?.info.code;
            var font = PreferBundledFont(number.font);
            bool useLegacy = NeedsComplexCaption(locale);
            bool vacant = (bool)emptySlot.GetValue(file);
            if (vacant)
                FitCaption(caption, font, useLegacy, false);
            else if (LegacyCaptions.TryGetValue(caption, out var overlay))
            {
                overlay.enabled = false;
                caption.enabled = true;
            }
            if (slotDescription.GetValue(__instance) is TMP_Text info && info)
            {
                var current = info.text;
                if (!vacant && StaticTextPlugin.UsesPackLocale(language) && current?.StartsWith("Lv-", StringComparison.Ordinal) == true
                    && slotAppearance.GetValue(file) is object appearance && slotRace.GetValue(appearance) is string race)
                {
                    var translated = CharacterSelectionLabels.LocalizeSlot(language, current, race);
                    if (translated != current)
                        info.text = translated;
                }
                if (!vacant && info.rectTransform.parent is RectTransform row
                    && slotClassIcon.GetValue(__instance) is Image emblem && emblem)
                {
                    SetHorizontalSpan(info.rectTransform, row, row.rect.xMin + 5f, LeftEdge(row, emblem.rectTransform) - 5f);
                    FitCaption(info, font, useLegacy, false);
                }
                else if (vacant && LegacyCaptions.TryGetValue(info, out var infoOverlay))
                    infoOverlay.enabled = false;
            }
        }

        private sealed class SelectionFileNumber
        {
            private readonly float stockY;
            private Language language;
            private int index = -1;
            private string caption;

            internal SelectionFileNumber(float stockY) => this.stockY = stockY;

            public void Refresh(Text label, Language current, int slot)
            {
                if (language != current || index != slot)
                {
                    language = current;
                    index = slot;
                    if (current == null || !current.TryGetString("VNREVIVAL_LITERAL_100666108_30", out var format))
                        format = "File {0}";
                    caption = string.Format(CultureInfo.InvariantCulture, format, slot + 1);
                }
                if (label.text != caption)
                    label.text = caption;
                // Keep the Persian heading's lower strokes clear of the stock card rule.
                float captionY = stockY + (current?.info.code == "fa-vnrevival" ? 8f : 0f);
                var box = label.rectTransform;
                if (!Mathf.Approximately(box.anchoredPosition.y, captionY))
                    box.anchoredPosition = new Vector2(box.anchoredPosition.x, captionY);
            }
        }

        private static void FitCaption(TMP_Text label, Font font, bool needsLegacy, bool map)
        {
            if (!label)
                return;
            if (!needsLegacy)
            {
                if (LegacyCaptions.TryGetValue(label, out var previous))
                {
                    previous.enabled = false;
                    label.enabled = true;
                }
                TmpCaptions.GetValue(label, value => new TmpCaptionFit(value, map)).Fit();
                return;
            }
            var display = LegacyCaptions.GetValue(label, stock =>
            {
                var child = new GameObject("VNRevival Legacy Caption", typeof(RectTransform));
                child.transform.SetParent(stock.transform, false);
                var box = (RectTransform)child.transform;
                box.anchorMin = Vector2.zero;
                box.anchorMax = Vector2.one;
                box.offsetMin = Vector2.zero;
                box.offsetMax = new Vector2(-6f, 0f);
                var overlay = child.AddComponent<Text>();
                overlay.alignment = map ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                overlay.raycastTarget = false;
                overlay.fontSize = Mathf.Max(map ? 22 : 16, Mathf.RoundToInt(stock.fontSize));
                return overlay;
            });
            display.font = font;
            display.color = Color.Lerp(label.color, Color.white, 0.25f);
            display.text = label.text;
            display.enabled = label.gameObject.activeInHierarchy && !string.IsNullOrEmpty(label.text);
            SingleLineLabels.GetValue(display, value => new SingleLineLabel(value, 3f)).Fit();
            label.enabled = false;
        }

        private sealed class TmpCaptionFit
        {
            private readonly TMP_Text label;
            private readonly int originalSize;
            private readonly bool checkPaintedWidth;
            private string caption;
            private TMP_FontAsset font;
            private float width;

            internal TmpCaptionFit(TMP_Text label, bool checkPaintedWidth)
            {
                this.label = label;
                this.checkPaintedWidth = checkPaintedWidth;
                originalSize = Mathf.RoundToInt(label.fontSize);
            }

            internal void Fit()
            {
                float available = label.rectTransform.rect.width - 8f;
                if (available <= 0f || string.IsNullOrEmpty(label.text)
                    || caption == label.text && font == label.font && width == available)
                    return;
                caption = label.text;
                font = label.font;
                width = available;
                label.enableAutoSizing = false;
                label.enableWordWrapping = false;
                label.margin = new Vector4(0f, 0f, 6f, 0f);
                for (var size = originalSize; size >= 7; --size)
                {
                    label.fontSize = size;
                    if (label.GetPreferredValues(caption, float.PositiveInfinity, float.PositiveInfinity).x <= width
                        && (!checkPaintedWidth || PaintedTitleFits()))
                        break;
                }
            }

            private bool PaintedTitleFits()
            {
                // TMP's preferred size measures advances rather than the painted glyph bounds.
                label.ForceMeshUpdate();
                var rect = label.rectTransform.rect;
                var info = label.textInfo;
                for (int index = 0; index < info.characterCount; index++)
                {
                    var character = info.characterInfo[index];
                    if (character.isVisible && (character.bottomLeft.x < rect.xMin
                        || character.topRight.x > rect.xMax))
                        return false;
                }
                return true;
            }
        }

        private static bool Under(Transform item, string ancestor)
        {
            for (; item != null; item = item.parent)
                if (item.name == ancestor)
                    return true;
            return false;
        }

        private static void FitLabel(Text text, int maximum)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextMinSize = 7;
            text.resizeTextMaxSize = maximum;
            text.resizeTextForBestFit = true;
        }

        internal static void FitEquipmentType(Text label, RectTransform damageIcon, RectTransform weaponIcon)
        {
            if (!label || !(label.transform.parent is RectTransform row) || row.name != "_tab_equipType")
                return;
            var effect = label.GetComponent<ControlCaptionInk>() ?? label.gameObject.AddComponent<ControlCaptionInk>();
            effect.Configure(row, damageIcon, weaponIcon);
        }

        internal static void FitItemTooltipTitle(Text label, RectTransform description, RectTransform panel)
        {
            var box = label.rectTransform;
            var min = panel.InverseTransformPoint(box.TransformPoint(box.rect.min));
            var max = panel.InverseTransformPoint(box.TransformPoint(box.rect.max));
            FitBoundedBox(label, panel,
                Rect.MinMaxRect(min.x, min.y, RightEdge(panel, description), max.y),
                int.MaxValue, label.alignment);
        }

        private static void FitEquipmentStat(Text label, RectTransform row, RectTransform panel, RectTransform value)
        {
            // The row is a zero-size anchor. Use the tooltip backdrop for the width
            // while retaining the stock icon clearance and the value's own field.
            var caption = label.rectTransform;
            float left = LeftEdge(row, caption);
            float valueShift = RightEdge(row, panel) - 10f - RightEdge(row, value);
            float right = LeftEdge(row, value) + valueShift - 6f;
            if (panel.rect.width > 0f && right > left && caption.localScale.x > 0f)
            {
                if (Mathf.Abs(valueShift) > .01f)
                    value.anchoredPosition += new Vector2(valueShift, 0f);
                float width = (right - left) / caption.localScale.x;
                if (Mathf.Abs(caption.rect.width - width) > .01f)
                {
                    caption.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                    caption.anchoredPosition += new Vector2(left - LeftEdge(row, caption), 0f);
                }
            }
            BoundedInkLabels.GetValue(label, _ => new object());
            FitControl(label);
        }

        private sealed class ControlCaptionInk : BaseMeshEffect
        {
            private RectTransform row, firstIcon, secondIcon;
            private Rect painted;

            internal void Configure(RectTransform field, RectTransform first, RectTransform second)
            {
                if (row == field && firstIcon == first && secondIcon == second)
                    return;
                row = field;
                firstIcon = first;
                secondIcon = second;
                graphic.SetVerticesDirty();
            }

            private Rect CaptionLane()
            {
                var area = Inset(row.rect, 5f, 1.5f);
                void Reserve(RectTransform icon)
                {
                    if (!icon || !icon.gameObject.activeInHierarchy)
                        return;
                    float left = LeftEdge(row, icon);
                    float right = RightEdge(row, icon);
                    if (right <= area.xMin || left >= area.xMax)
                        return;
                    if ((left + right) / 2f < row.rect.center.x)
                        area.xMin = Mathf.Max(area.xMin, right + 4f);
                    else
                        area.xMax = Mathf.Min(area.xMax, left - 4f);
                }
                Reserve(firstIcon);
                Reserve(secondIcon);
                var box = graphic.rectTransform;
                var minimum = box.InverseTransformPoint(row.TransformPoint(area.min));
                var maximum = box.InverseTransformPoint(row.TransformPoint(area.max));
                return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
            }

            private void LateUpdate()
            {
                // The stock layout group and size fitter drive the label's rect after text updates.
                if (row && CaptionLane() != painted)
                    graphic.SetVerticesDirty();
            }

            public override void ModifyMesh(VertexHelper vertices)
            {
                if (!IsActive() || !row || vertices.currentVertCount == 0)
                    return;
                painted = CaptionLane();
                if (painted.width <= 0f || painted.height <= 0f)
                    return;
                var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                var vertex = default(UIVertex);
                for (int i = 0; i < vertices.currentVertCount; i++)
                {
                    vertices.PopulateUIVertex(ref vertex, i);
                    min = Vector2.Min(min, vertex.position);
                    max = Vector2.Max(max, vertex.position);
                }
                var size = max - min;
                if (size.x <= 0f || size.y <= 0f)
                    return;
                float scale = Mathf.Min(1f, painted.width / size.x, painted.height / size.y);
                float leftEdge = Mathf.Clamp(min.x, painted.xMin, painted.xMax - size.x * scale);
                float bottomEdge = painted.center.y - size.y * scale / 2f;
                for (int i = 0; i < vertices.currentVertCount; i++)
                {
                    vertices.PopulateUIVertex(ref vertex, i);
                    vertex.position.x = leftEdge + (vertex.position.x - min.x) * scale;
                    vertex.position.y = bottomEdge + (vertex.position.y - min.y) * scale;
                    vertices.SetUIVertex(vertex, i);
                }
            }
        }

        internal static void FitControl(Text label) =>
            SingleLineLabels.GetValue(label, value => new SingleLineLabel(value, 3f)).Fit();

        internal static void CenterInk(Text label) => VerticallyCenteredLabels.GetValue(label, _ => new object());

        private static bool FitsGameplayCaption(Text label, RectTransform parent)
        {
            if (label.name == "_dialogSelectionText" && parent.GetComponent<Button>())
                return true;
            if (Under(parent, "_cell_optionsMenu") || Under(parent, "_dolly_multiplayerMenu"))
                return parent.GetComponent<Button>();
            if (Under(parent, "_sellPromptWindow"))
                return parent.GetComponent<Button>();
            if (Under(parent, "_dolly_worldPortal") || Under(parent, "_dolly_enchanterBox")
                || Under(parent, "_dolly_storeBox") || Under(parent, "_dolly_storageBox"))
                return parent.GetComponent<Button>() || label.name == "_text_mapName"
                    || label.name == "_header_storeNameText" || label.name == "_header_storeTabText"
                    || label.name == "_text_worldPortal_header" || label.name == "_text_header";
            return label.name == "_text_questSelectionHeader" && Under(parent, "_dolly_questBox");
        }

        private static void FitVanityRaceLabels(bool ____isOpen, object ____scriptRace, Text ____colorMiscTag, Text ____miscTag)
        {
            if (!____isOpen || !(____scriptRace is UnityEngine.Object race) || !race)
                return;
            var key = "RACE_" + KeyUtil.Normalize((string)vanityRaceName.GetValue(race)) + "_MISC";
            var language = LanguageManager.CurrentLanguage;
            if (language == null || !language.TryGetString(key, out var caption))
                return;
            if (____colorMiscTag.text != caption)
                ____colorMiscTag.text = caption;
            if (____miscTag.text != caption)
                ____miscTag.text = caption;
            FitControl(____colorMiscTag);
            FitControl(____miscTag);
        }

        internal static void FitQuestSlot(Text label) =>
            QuestSlotLabels.GetValue(label, value => new QuestSlotLabel(value.rectTransform)).Fit(label);

        private sealed class QuestSlotLabel
        {
            private readonly Vector2 stockMin, stockMax;
            private string caption, locale;
            private Vector2 extent;
            private float panelHeight;
            private Font font;

            internal QuestSlotLabel(RectTransform box)
            {
                stockMin = box.offsetMin;
                stockMax = box.offsetMax;
            }

            internal void Fit(Text label)
            {
                const int maximum = 28;
                var activeLocale = LanguageManager.CurrentLanguage?.info.code;
                var box = label.rectTransform;
                if (!(box.parent is RectTransform panel))
                    return;
                var height = panel.rect.height;
                var bounds = box.rect.size;
                if (bounds.x <= 0f || bounds.y <= 0f
                    || caption == label.text && font == label.font && extent == bounds && locale == activeLocale
                        && panelHeight == height)
                    return;

                // The selected row paints corner ornaments inside its stock border.
                const float cornerClearance = 12f;
                var bottom = height * box.anchorMin.y + stockMin.y;
                var top = height * box.anchorMax.y + stockMax.y;
                var left = panel.rect.width * box.anchorMin.x + stockMin.x;
                var right = panel.rect.width * box.anchorMax.x + stockMax.x;
                box.offsetMin = stockMin + new Vector2(Mathf.Max(0f, cornerClearance - left),
                    -Mathf.Clamp(bottom - 2f, 0f, 6f));
                box.offsetMax = stockMax + new Vector2(-Mathf.Max(0f, right + cornerClearance - panel.rect.width),
                    Mathf.Clamp(height - top - 2f, 0f, 6f));
                bounds = box.rect.size;
                caption = label.text;
                font = label.font;
                extent = bounds;
                locale = activeLocale;
                panelHeight = height;
                FitLabel(label, maximum);
                if (!ComplexScriptText.TryMeasure(label, maximum, out _, out var renderedHeight))
                    return;
                var size = maximum;
                while (renderedHeight > bounds.y && size > 7)
                    ComplexScriptText.TryMeasure(label, --size, out _, out renderedHeight);
                label.fontSize = size;
                label.resizeTextForBestFit = false;
            }
        }

        private static void RefitSingleLine(Text __instance)
        {
            RepairHeadingAccents(__instance);
            if (SingleLineLabels.TryGetValue(__instance, out var layout))
                layout.Fit();
            if (SliderLabels.TryGetValue(__instance, out var slider))
                slider.Fit();
            if (SelectorLabels.TryGetValue(__instance, out var selector))
                selector.Fit();
        }

        private static void RepairHeadingAccents(Text label)
        {
            if (!label.font)
                return;
            if (label.font.name == "OLDSH___" || label.font.name == "terminal-grotesque" && label.text.Contains('Ü')
                || UseStockRomanianFont(label)
                || HeadingFonts.TryGetValue(label, out _))
                HeadingFonts.GetValue(label, text => new HeadingFont(text.font)).Apply(label);
        }

        private static bool UseStockRomanianFont(Text label)
        {
            if (LanguageManager.CurrentLanguage?.info.code != "ro-vnrevival")
                return false;
            var parent = label.transform.parent;
            return parent && (parent.name == "_whoListEntryHeader"
                && label.name.StartsWith("_listEntryHeader_", StringComparison.Ordinal)
                || UsesDecorativeCreationFont(label)
                || parent.name.StartsWith("_characterSlider_", StringComparison.Ordinal)
                && Under(parent, "_customizer_color"));
        }

        internal static bool UsesStockRomanianFont(Text label) =>
            label.font && label.font.name == "LiberationSans" && UseStockRomanianFont(label);

        private static bool UsesDecorativeCreationFont(Text label) =>
            (label.font && label.font.name == "OLDSH___"
                || HeadingFonts.TryGetValue(label, out var heading) && heading.IsDecorative)
            && Under(label.transform, "Canvas_characterCreation");

        private sealed class HeadingFont
        {
            // These stock OLDSH letters have a bare composite or no glyph in the font.
            private const string IncompleteOldSheetGlyphs = "âãäêëçüÜöőűşğİıó";
            private readonly Font original;
            private Font substitute;
            private string value;
            private bool needsSubstitute;
            private bool useCompleteCreationFont;

            internal HeadingFont(Font original) => this.original = original;
            internal bool IsDecorative => original.name == "OLDSH___";

            internal void Apply(Text label)
            {
                if (label.font != original && label.font != substitute)
                    return;
                var caption = label.text ?? string.Empty;
                var locale = LanguageManager.CurrentLanguage?.info.code;
                // Keep the slider and selector families consistent where their stock face lacks
                // letters or has uneven spacing in the localized captions.
                bool complete = UseStockRomanianFont(label)
                    || (locale == "cs-vnrevival" || locale == "hu-vnrevival"
                    || locale == "pl-vnrevival" || locale == "pt-BR-vnrevival"
                    || locale == "tr-vnrevival" || locale == "vi-vnrevival")
                    && UsesDecorativeCreationFont(label);
                if (value != caption || complete != useCompleteCreationFont)
                {
                    value = caption;
                    useCompleteCreationFont = complete;
                    needsSubstitute = complete || value.Any(character => IncompleteGlyph(original, character)
                        || character > 127 && char.IsLetter(character) && !original.HasCharacter(character));
                    if (needsSubstitute)
                    {
                        var fonts = Resources.FindObjectsOfTypeAll<Font>();
                        bool CoversCaption(Font font) => font && value.All(character => !char.IsLetter(character)
                            || font.HasCharacter(character) && !IncompleteGlyph(font, character));
                        substitute = (complete ? null
                                : fonts.FirstOrDefault(font => font.name == "terminal-grotesque" && CoversCaption(font)))
                            ?? fonts.FirstOrDefault(font => font.name == "LiberationSans" && CoversCaption(font))
                            ?? PreferBundledFont(original);
                    }
                }
                var font = needsSubstitute && substitute ? substitute : original;
                if (label.font != font)
                    label.font = font;
            }

            private static bool IncompleteGlyph(Font font, char character) =>
                font.name == "terminal-grotesque" && character == 'Ü'
                || font.name == "OLDSH___" && IncompleteOldSheetGlyphs.IndexOf(character) >= 0;
        }

        private sealed class SingleLineLabel
        {
            private readonly Text label;
            private readonly int originalSize;
            private readonly float padding;
            private readonly bool wrap, bounded;
            private readonly TextGenerator measure = new TextGenerator();
            private string caption;
            private Font font;
            private float width, scale, height;
            private int fittedSize;

            internal SingleLineLabel(Text label, float padding, int maximum = int.MaxValue, bool wrap = false)
            {
                this.label = label;
                this.padding = padding;
                this.wrap = wrap;
                bounded = maximum != int.MaxValue;
                originalSize = Mathf.Min(label.fontSize, maximum);
            }

            internal void Fit()
            {
                float available = label.rectTransform.rect.width - padding;
                if (available <= 0f || !label.font || string.IsNullOrEmpty(label.text))
                    return;
                float availableHeight = label.rectTransform.rect.height;
                if (caption == label.text && font == label.font && width == available && scale == label.pixelsPerUnit
                    && (!bounded || height == availableHeight && label.fontSize == fittedSize
                        && !label.resizeTextForBestFit))
                    return;
                caption = label.text;
                font = label.font;
                width = available;
                scale = label.pixelsPerUnit;
                height = availableHeight;
                label.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
                var settings = label.GetGenerationSettings(wrap ? new Vector2(available, 0f) : Vector2.zero);
                settings.verticalOverflow = VerticalWrapMode.Overflow;
                settings.resizeTextForBestFit = false;
                var size = originalSize;
                for (; size > 1; --size)
                {
                    settings.fontSize = size;
                    bool shaped = ComplexScriptText.TryMeasure(label, size, out var preferred, out var preferredHeight);
                    if (!shaped)
                    {
                        if (!wrap)
                            preferred = measure.GetPreferredWidth(caption, settings) / scale;
                        if (bounded)
                            preferredHeight = measure.GetPreferredHeight(caption, settings) / scale;
                    }
                    if ((wrap || preferred <= width) && (!bounded || preferredHeight <= height))
                        break;
                }
                label.resizeTextForBestFit = false;
                label.fontSize = size;
                fittedSize = size;
            }
        }

        private static void UpdateCreation(Component __instance)
        {
            if (!(nameInput.GetValue(__instance) is InputField input) || !input || !input.gameObject.activeInHierarchy)
                return;
            if (input.placeholder is Text hint && hint)
            {
                translatePlaceholder(hint, LanguageManager.CurrentLanguage);
                FitLabel(hint, 25);
            }
            Panels.GetValue(__instance, component => new CreationLayout(
                input, (Text)raceDescription.GetValue(component), (Text)skillDescription.GetValue(component),
                (Button)createButton.GetValue(component))).Update();
        }

        private sealed class CreationLayout
        {
            private readonly Text race, skill;
            private readonly RectTransform panel, button;
            private readonly VerticalLayoutGroup stack;
            private readonly SelectorLabel[] selectors;
            private readonly SliderLabel[] sliders;
            private readonly Text[] captions;
            private readonly TextGenerator measure = new TextGenerator();
            private string raceText, skillText;
            private Font raceFont, skillFont;
            private float lastWidth, lastBudget;

            internal CreationLayout(InputField input, Text race, Text skill, Button create)
            {
                this.race = race;
                this.skill = skill;
                panel = race.rectTransform.parent as RectTransform;
                stack = panel ? panel.GetComponent<VerticalLayoutGroup>() : null;
                button = create.transform as RectTransform;
                var canvasLabels = input.transform.parent.parent.GetComponentsInChildren<Text>(true);
                selectors = canvasLabels
                    .Where(label => label.name == "_characterButtonSelector" && label.transform.parent?.name == "_dolly_bodyColor")
                    .Select(label => SelectorLabels.GetValue(label, value => new SelectorLabel(value))).ToArray();
                sliders = canvasLabels
                    .Where(label => label.name.StartsWith("Text (Legacy)", StringComparison.Ordinal)
                        && label.transform.parent.name.StartsWith("_characterSlider_", StringComparison.Ordinal)
                        && Under(label.transform.parent, "_dolly_bodyColor"))
                    .Select(label => SliderLabels.GetValue(label, value => new SliderLabel(value))).ToArray();
                captions = canvasLabels.Where(label => label.rectTransform.parent is RectTransform parent
                    && FitCreationTabText(label, parent)).ToArray();
            }

            internal void Update()
            {
                if (!stack || !button || !race.font || !skill.font)
                    return;
                foreach (var selector in selectors)
                    selector.Fit();
                foreach (var slider in sliders)
                    slider.Fit();
                foreach (var caption in captions)
                    if (caption && caption.isActiveAndEnabled && caption.rectTransform.parent is RectTransform parent)
                        FitCreationTabText(caption, parent);
                var buttonTop = panel.InverseTransformPoint(button.TransformPoint(new Vector3(0f, button.rect.yMax))).y;
                var budget = panel.rect.yMax - buttonTop - stack.padding.vertical - 6f;
                var count = 0;
                for (var i = 0; i < panel.childCount; i++)
                {
                    if (!(panel.GetChild(i) is RectTransform child) || !child.gameObject.activeSelf)
                        continue;
                    count++;
                    if (child != race.rectTransform && child != skill.rectTransform)
                        budget -= child.rect.height;
                }
                budget -= Mathf.Max(0, count - 1) * stack.spacing;
                var width = race.rectTransform.rect.width;
                if (budget <= 0f || width <= 0f || skill.rectTransform.rect.width <= 0f)
                    return;
                if (raceText == race.text && skillText == skill.text && raceFont == race.font && skillFont == skill.font
                    && Mathf.Abs(lastWidth - width) < 0.5f && Mathf.Abs(lastBudget - budget) < 0.5f)
                    return;
                raceText = race.text;
                skillText = skill.text;
                raceFont = race.font;
                skillFont = skill.font;
                lastWidth = width;
                lastBudget = budget;
                for (var size = 20; size >= 8; size--)
                {
                    var skillSize = Mathf.Max(7, size - 2);
                    if (size > 8 && (Height(race, size) + Height(skill, skillSize) > budget
                        || BreaksBeforePunctuation(race, size) || BreaksBeforePunctuation(skill, skillSize)))
                        continue;
                    if (race.fontSize != size)
                        race.fontSize = size;
                    if (skill.fontSize != skillSize)
                        skill.fontSize = skillSize;
                    break;
                }
            }

            private float Height(Text text, int size)
            {
                if (ComplexScriptText.TryMeasure(text, size, out _, out var height))
                    return height;
                var settings = text.GetGenerationSettings(new Vector2(text.rectTransform.rect.width, 0f));
                settings.resizeTextForBestFit = false;
                settings.fontSize = size;
                return measure.GetPreferredHeight(text.text, settings) / text.pixelsPerUnit;
            }

            private bool BreaksBeforePunctuation(Text label, int size)
            {
                var locale = LanguageManager.CurrentLanguage?.info.code;
                if (locale != "zh-vnrevival" && locale != "zh-TW-vnrevival" && locale != "ja-vnrevival")
                    return false;
                var settings = label.GetGenerationSettings(new Vector2(label.rectTransform.rect.width, 0f));
                settings.resizeTextForBestFit = false;
                settings.verticalOverflow = VerticalWrapMode.Overflow;
                settings.fontSize = size;
                measure.Populate(label.text, settings);
                const string closing = "，。、；：！？）》」』】〉〕］”’";
                for (var index = 1; index < measure.lineCount; index++)
                {
                    int start = measure.lines[index].startCharIdx;
                    if (start >= 0 && start < label.text.Length && closing.IndexOf(label.text[start]) >= 0)
                        return true;
                }
                return false;
            }
        }

        private sealed class SliderLabel
        {
            private readonly Text label;
            private readonly RectTransform row, track;
            private readonly Vector2 stockSpan;
            private readonly RectTransform colorPanel;
            private readonly Vector2 trackCenter, stockTrackSize;
            private readonly TextGenerator measure = new TextGenerator();
            private string lastText;
            private Font lastFont;
            private Rect lastRow;

            internal bool IsColorPanel => colorPanel;
            private int lastSize;

            internal SliderLabel(Text label)
            {
                this.label = label;
                row = label.rectTransform.parent as RectTransform;
                var slider = row ? row.GetComponentInChildren<Slider>(true) : null;
                track = slider ? slider.transform as RectTransform : null;
                if (!track || track.parent != row)
                    return;
                var caption = label.rectTransform;
                var left = Mathf.Min(caption.localPosition.x + caption.rect.xMin, track.localPosition.x + track.rect.xMin);
                var right = Mathf.Max(caption.localPosition.x + caption.rect.xMax, track.localPosition.x + track.rect.xMax);
                stockSpan = new Vector2(left, right) - Vector2.one * row.rect.center.x;
                stockTrackSize = track.rect.size;
                trackCenter = (Vector2)track.localPosition + track.rect.center;
                if (row.parent?.name == "_dolly_bodyColor" && row.parent.parent is RectTransform panel
                    && panel.name == "_customizer_color")
                    colorPanel = panel;
            }

            internal void Fit()
            {
                if (!label || !label.isActiveAndEnabled || !label.font || !track
                    || track.parent != row || stockSpan.y <= stockSpan.x || row.rect.height <= 0f)
                    return;
                var bounds = row.rect;
                if (lastText == label.text && lastFont == label.font && lastSize == label.fontSize && lastRow == bounds)
                    return;
                int targetSize = colorPanel ? 16 : 14;
                var box = label.rectTransform;
                float width;
                if (colorPanel)
                {
                    ColorPanels.GetValue(colorPanel, panel => new ColorPanelLayout(panel));
                    var center = trackCenter + new Vector2(ColorPanelLayout.AddedWidth / 2f, 0f);
                    float left = bounds.center.x + stockSpan.x - ColorPanelLayout.AddedWidth / 2f;
                    float right = center.x - stockTrackSize.x / 2f - 7f;
                    width = right - left;
                    Place(box, new Vector2((left + right) / 2f, bounds.center.y), width,
                        Mathf.Clamp(bounds.height - 2f, 1f, 22f));
                    Place(track, center, stockTrackSize.x, stockTrackSize.y);
                    label.alignment = TextAnchor.MiddleLeft;
                    label.fontStyle = FontStyle.Normal;
                    VerticallyCenteredLabels.GetValue(label, _ => new object());
                }
                else
                {
                    // Use the combined stock span for both bands, preserving the panel's outer edges.
                    width = stockSpan.y - stockSpan.x;
                    float center = bounds.center.x + (stockSpan.x + stockSpan.y) * 0.5f;
                    Place(box, new Vector2(center, bounds.center.y + 12f), width, 16f);
                    Place(track, new Vector2(center, bounds.center.y - 6f), width, track.rect.height);
                    label.alignment = TextAnchor.MiddleCenter;
                }
                label.raycastTarget = false;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.resizeTextForBestFit = false;
                var settings = label.GetGenerationSettings(Vector2.zero);
                var size = targetSize;
                for (; size > 8; size--)
                {
                    settings.fontSize = size;
                    float textWidth = ComplexScriptText.TryMeasure(label, size, out var shaped, out _)
                        ? shaped : measure.GetPreferredWidth(label.text, settings) / label.pixelsPerUnit;
                    if (textWidth <= width - 3f)
                        break;
                }
                label.fontSize = size;
                lastText = label.text;
                lastFont = label.font;
                lastSize = size;
                lastRow = bounds;
            }

            private static void Place(RectTransform element, Vector2 center, float width, float height)
            {
                element.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                element.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                element.anchoredPosition += center - (Vector2)element.localPosition - element.rect.center;
            }
        }

        private sealed class ColorPanelLayout
        {
            internal const float AddedWidth = 64f;
            private const float DividerHeight = 30f;

            internal ColorPanelLayout(RectTransform panel)
            {
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, panel.rect.width + AddedWidth);
                panel.anchoredPosition += Vector2.right * (AddedWidth * panel.pivot.x);
                var content = panel.Find("_dolly_bodyColor") as RectTransform;
                if (!content)
                    return;
                float addedHeight = 0f;
                foreach (var row in content.Cast<Transform>().OfType<RectTransform>())
                {
                    if (row.name == "_divider_bodyColor" || row.name == "_divider_hairColor" || row.name == "_divider_miscColor")
                    {
                        addedHeight += DividerHeight - row.rect.height;
                        row.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, row.rect.width + AddedWidth);
                        row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, DividerHeight);
                    }
                    else if (row.name == "_button_randomizeColor")
                        row.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, row.rect.width + AddedWidth);
                }
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, panel.rect.height + addedHeight);
                panel.anchoredPosition += Vector2.down * (addedHeight * (1f - panel.pivot.y));
                foreach (var name in new[] { "_customizer_header", "_ico" })
                {
                    if (!(panel.Find(name) is RectTransform header))
                        continue;
                    float anchor = Mathf.Lerp(header.anchorMin.y, header.anchorMax.y, header.pivot.y);
                    header.anchoredPosition += Vector2.up * (addedHeight * (1f - anchor));
                }
                LayoutRebuilder.MarkLayoutForRebuild(content);
            }
        }

        private sealed class SelectorLabel
        {
            private readonly Text label;
            private readonly RectTransform arrow;
            private readonly int maximumSize;
            private readonly TextGenerator measure = new TextGenerator();
            private string lastText;
            private Font lastFont;
            private float lastWidth;

            internal SelectorLabel(Text label, int maximumSize = 16)
            {
                this.label = label;
                this.maximumSize = maximumSize;
                arrow = label.transform.Find("_button_rightSelect") as RectTransform;
            }

            internal void Fit()
            {
                if (!label || !label.isActiveAndEnabled || !arrow || !label.font)
                    return;
                var box = label.rectTransform;
                var width = box.InverseTransformPoint(arrow.TransformPoint(new Vector3(arrow.rect.xMin, 0f))).x
                    - box.rect.xMin - 5f;
                if (width <= 0f || (lastText == label.text && lastFont == label.font && Mathf.Abs(lastWidth - width) < 0.5f))
                    return;
                lastText = label.text;
                lastFont = label.font;
                lastWidth = width;
                var settings = label.GetGenerationSettings(Vector2.zero);
                settings.resizeTextForBestFit = false;
                var size = maximumSize;
                for (; size > 7; size--)
                {
                    settings.fontSize = size;
                    var preferred = ComplexScriptText.TryMeasure(label, size, out var shaped, out _)
                        ? shaped : measure.GetPreferredWidth(label.text, settings) / label.pixelsPerUnit;
                    if (preferred <= width)
                        break;
                }
                label.fontSize = size;
            }

            internal void KeepInkClear(VertexHelper vertices)
            {
                if (!arrow)
                    return;
                var box = label.rectTransform;
                BoundHorizontalInk(vertices, box.rect.xMin + 2f, LeftEdge(box, arrow) - 5f);
            }
        }
    }
}

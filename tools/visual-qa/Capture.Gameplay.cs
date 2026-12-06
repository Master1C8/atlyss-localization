using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private DialogUIPrompt gameplayService;

    private string AuditGameplay(string command, MainMenuManager menu)
    {
        if (command.StartsWith("gameplay-multiplayer-", StringComparison.Ordinal))
        {
            Require(menu._mainMenuCondition == MainMenuCondition.MainMenu && !testPlayer, "Expected main menu");
            var multiplayer = Field<MenuElement>(menu, "_multiplayerSelectionMenu");
            switch (command)
            {
                case "gameplay-multiplayer-open":
                    Field<Button>(menu, "_multiplayerButton").onClick.Invoke();
                    return "opened multiplayer menu";
                case "gameplay-multiplayer-check":
                    Require(multiplayer.isEnabled, "Multiplayer menu did not open");
                    return AuditSurface("multiplayer-menu", multiplayer.transform);
                case "gameplay-multiplayer-verify":
                    Require(multiplayer.isEnabled, "Multiplayer menu did not open");
                    return CheckGameplayCaptions(multiplayer.transform, "MAIN_MENU_BUTTON_",
                        "JOIN_SERVER", "HOST_SERVER", "RETURN");
                case "gameplay-multiplayer-back":
                    Require(multiplayer.isEnabled, "Expected open multiplayer menu");
                    Field<Button>(menu, "_multiplayer_returnButton").onClick.Invoke();
                    return "returned from multiplayer menu";
            }
        }
        Require(testPlayer && menu._mainMenuCondition == MainMenuCondition.In_Game
            && Player._mainPlayer && !Player._mainPlayer._bufferingStatus, "Expected a ready disposable solo session");
        var args = command.Split(' ');
        var tabs = TabMenu._current;
        var dialog = DialogManager._current;
        switch (args[0])
        {
            case "gameplay-reset-quest":
                var questing = Player._mainPlayer._pQuest;
                var quests = questing._questProgressData;
                Require(quests.Count <= 1 && (quests.Count == 0 || quests[0]._questTag == "A Warm Welcome"),
                    "The disposable profile contains an unexpected quest");
                if (quests.Count == 1)
                    questing.Abandon_Quest(0);
                Require(quests.Count == 0, "The fixture quest was not cleared");
                return "fixture journal empty";
            case "gameplay-quest-ready":
                var progress = Player._mainPlayer._pQuest;
                var warmWelcome = GameManager._current.Locate_Quest("A Warm Welcome");
                Require(warmWelcome && !warmWelcome._autoFinishQuest && progress._questProgressData.Count == 1
                    && progress._questProgressData[0]._questTag == warmWelcome._questName
                    && warmWelcome._questObjective._questItemRequirements.Length == 0
                    && warmWelcome._questObjective._questCreepRequirements.Length == 0,
                    "Expected only the stock introductory quest without automatic turn-in");
                foreach (var objective in warmWelcome._questObjective._questTriggerRequirements)
                    for (int count = 0; count < objective._triggerEmitsNeeded; count++)
                        progress.Apply_QuestTriggerProgress(objective._questTriggerTag);
                Require(progress._questProgressData[0]._questComplete && progress._finishedQuests.Count == 0,
                    "The quest did not reach the stock ready-to-turn-in state");
                return "the in-memory quest is ready to turn in";
            case "gameplay-tab":
                ClearTooltip();
                sceneSkill = null;
                OpenTab(int.Parse(args[1]));
                return "opened stock tab";
            case "gameplay-tab-check":
            case "gameplay-title-frame":
                var index = int.Parse(args[1]);
                Require(tabs._isOpen && tabs.CurrentCellSelection == index && tabs._selectedMenuCell, "Expected active stock tab");
                string layout = null;
                if (args[0] == "gameplay-title-frame")
                {
                    var title = GameplayTitles[index];
                    layout = HeadingClearance(tabs._selectedMenuCell.transform, title.icon, title.caption);
                    if (index == 0)
                        layout += PauseVersionOrder(tabs._optionsCell);
                    if (index == 1)
                    {
                        ClearTooltip();
                        ToolTipManager._current._genericToolTip._tooltipGroup.alpha = 0f;
                        var fields = tabs._statsCell.transform.Find("_statsCell_infoStatPanel");
                        Require(fields, "The stock statistics caption panel is missing");
                        foreach (var caption in fields.GetComponentsInChildren<Text>().Where(text =>
                            text.isActiveAndEnabled && text.transform.parent.name == "Image_01"))
                            CheckAppearanceCaptionInk(caption, (RectTransform)caption.transform.parent, "statistics");
                        Require(fields.GetComponentsInChildren<Text>().Any(text => text.isActiveAndEnabled
                            && text.text == SceneText("TAB_MENU_CELL_STATS_INFO_CELL_MAGIC_POW")),
                            "The displayed magic power caption does not match the active locale");
                        foreach (var caption in tabs._statsCell.GetComponentsInChildren<Text>().Where(text =>
                            text.isActiveAndEnabled && text.name == "_text_attributeTag"))
                        {
                            var field = (RectTransform)caption.transform.parent;
                            var icon = (RectTransform)field.Find("_attributeIcon");
                            Require(icon, "The stock attribute icon is missing");
                            CheckAppearanceCaptionInk(caption, field, "attribute label");
                            var mesh = caption.canvasRenderer.GetMesh();
                            var inkStart = field.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.min)).x;
                            var iconEnd = field.InverseTransformPoint(icon.TransformPoint(icon.rect.max)).x;
                            Require(inkStart >= iconEnd + 1f, "Attribute label overlaps its icon: " + caption.text);
                        }
                        var apply = Field<Button>(tabs._statsCell, "_statsCell_applyAttributePointsButton");
                        CheckAppearanceCaptionInk(apply.GetComponentInChildren<Text>(), (RectTransform)apply.transform,
                            "apply attribute points", 2f);
                        layout += "; statistics captions fit their row backgrounds and the apply button";
                    }
                    if (index == 5)
                    {
                        CheckPlayerColumns(tabs._selectedMenuCell.transform);
                        layout += "; visible player headings have full ink height and clear adjacent columns";
                    }
                }
                return AuditSurface(args[2], tabs._selectedMenuCell.transform, layout);
            case "gameplay-journal-scroll-bottom":
            case "gameplay-journal-bottom-frame":
                var errands = Field<Text>(tabs._questCell, "_questErrandsText");
                Require(tabs._isOpen && tabs.CurrentCellSelection == 4 && errands.isActiveAndEnabled
                    && !string.IsNullOrWhiteSpace(errands.text), "Expected an active journal entry");
                var scroll = errands.GetComponentInParent<ScrollRect>();
                Require(scroll && scroll.content && scroll.viewport, "Journal details scroll view is missing");
                Canvas.ForceUpdateCanvases();
                if (scroll.content.rect.height <= scroll.viewport.rect.height + 1f)
                    return "all details fit at the initial scroll position";
                if (args[0] == "gameplay-journal-scroll-bottom")
                {
                    scroll.StopMovement();
                    scroll.verticalNormalizedPosition = 0f;
                    return "scrolled the stock quest details to the bottom";
                }
                Require(scroll.verticalNormalizedPosition < 0.01f, "Expected the bottom of the journal details");
                return AuditSurface("quest-journal-bottom", tabs._questCell.transform);
            case "gameplay-journal-select-active":
            case "gameplay-journal-scroll-position":
            case "gameplay-journal-position-frame":
                return CheckJournalPosition(args, tabs);
            case "gameplay-pause-verify":
                Require(tabs._isOpen && tabs.CurrentCellSelection == 0, "Expected active pause tab");
                return CheckGameplayCaptions(tabs._optionsCell.transform, "TAB_MENU_CELL_OPTIONS_",
                    "HEADER", "BUTTON_SETTINS", "BUTTON_SAVE_FILE", "BUTTON_INVITE_TO_LOBBY",
                    "BUTTON_HOST_CONSOLE", "BUTTON_SAVE_AND_QUIT");
            case "gameplay-stats-verify":
                Require(tabs._isOpen && tabs.CurrentCellSelection == 1, "Expected active stats tab");
                return CheckGameplayCaptions(tabs._statsCell.transform, "TAB_MENU_CELL_STATS_",
                    "ATTRIBUTE_POINT_COUNTER", "BUTTON_APPLY_ATTRIBUTE_POINTS", "INFO_CELL_NICK_NAME",
                    "INFO_CELL_RACE_NAME", "INFO_CELL_CLASS_NAME", "INFO_CELL_LEVEL_COUNTER",
                    "INFO_CELL_EXPERIENCE", "INFO_CELL_MAX_HEALTH", "INFO_CELL_MAX_MANA", "INFO_CELL_MAX_STAMINA",
                    "INFO_CELL_ATTACK", "INFO_CELL_RANGED_POWER", "INFO_CELL_PHYS_CRITICAL", "INFO_CELL_MAGIC_POW",
                    "INFO_CELL_MAGIC_CRIT", "INFO_CELL_DEFENSE", "INFO_CELL_MAGIC_DEF", "INFO_CELL_EVASION", "INFO_CELL_MOVE_SPD");
            case "gameplay-skill-verify":
                var tooltip = ToolTipManager._current._skillToolTip;
                Require(tooltip._toolTipMenuElement.isEnabled && tooltip._toolTipSubName.text == SceneText("COMBAT_COLLIDER_TYPE_SUPPORT"),
                    "Support skill caption is stale");
                return "support caption verified";
            case "gameplay-inventory-filter":
                Require(tabs._isOpen && tabs.CurrentCellSelection == 3, "Expected the inventory tab");
                ClearTooltip();
                var filter = int.Parse(args[1]);
                tabs._itemCell.Init_InventoryTab(filter);
                return "inventory filter " + tabs._itemCell._currentTab;
            case "gameplay-inventory-sort":
                Require(tabs._isOpen && tabs.CurrentCellSelection == 3, "Expected the inventory tab");
                tabs._itemCell._itemCell_SortButton.onClick.Invoke();
                return "stock sort button invoked";
            case "gameplay-quit-prompt":
                Require(tabs._isOpen && tabs.CurrentCellSelection == 0, "Expected the options tab");
                Field<Button>(tabs._optionsCell, "_saveQuitButton").onClick.Invoke();
                return "opened save-and-quit confirmation";
            case "gameplay-quit-check":
                var prompt = Field<MenuElement>(tabs._optionsCell, "_saveAndQuitPromptElement");
                Require(prompt.isEnabled, "Save-and-quit confirmation did not open");
                return AuditSurface("pause-quit-confirmation", prompt.transform);
            case "gameplay-quit-verify":
                var confirmation = Field<MenuElement>(tabs._optionsCell, "_saveAndQuitPromptElement");
                Require(confirmation.isEnabled, "Save-and-quit confirmation did not open");
                return CheckGameplayCaptions(confirmation.transform, "TAB_MENU_CELL_OPTIONS_CONFIRM_QUIT_",
                    "HEADER", "CONFIRM", "CANCEL");
            case "gameplay-quit-cancel":
                Require(Field<MenuElement>(tabs._optionsCell, "_saveAndQuitPromptElement").isEnabled,
                    "Expected save-and-quit confirmation");
                Field<Button>(tabs._optionsCell, "_cancelSaveQuitPromptButton").onClick.Invoke();
                Require(!Field<MenuElement>(tabs._optionsCell, "_saveAndQuitPromptElement").isEnabled,
                    "Cancel did not close save-and-quit confirmation");
                return "cancelled without saving or leaving";
            case "gameplay-hud":
                ClearTooltip();
                tabs.Close_TabMenu();
                if (dialog._isDialogEnabled)
                    dialog.End_Dialog();
                return "closed overlays";
            case "gameplay-hud-check":
                Require(!tabs._isOpen && !dialog._isDialogEnabled && InGameUI._current, "Expected clear HUD");
                return AuditSurface("hud", InGameUI._current.transform);
            case "gameplay-service":
                gameplayService = (DialogUIPrompt)Enum.Parse(typeof(DialogUIPrompt), args[1]);
                var itemType = args.Length > 2 ? (ItemType?)Enum.Parse(typeof(ItemType), args[2]) : null;
                ClearTooltip();
                sceneSkill = null;
                if (dialog._isDialogEnabled)
                    dialog.End_Dialog();
                var currentScene = Player._mainPlayer.gameObject.scene;
                foreach (var trigger in UnityEngine.Object.FindObjectsOfType<DialogTrigger>()
                    .Where(t => t.gameObject.scene == currentScene).OrderBy(t => t.name, StringComparer.Ordinal))
                {
                    var data = trigger._scriptDialogData;
                    if (!data)
                        continue;
                    if (gameplayService == DialogUIPrompt.WORLDPORTAL && !trigger._worldPortalMapData)
                        continue;
                    var branches = (data._dialogBranches ?? Array.Empty<DialogBranch>())
                        .Concat(data._introductionBranches ?? Array.Empty<DialogBranch>())
                        .Append(Field<DialogBranch>(trigger, "_localDialogBranch"));
                    var branch = branches.FirstOrDefault(b => b?.dialogs != null
                        && b.dialogs.Any(d => d != null && d._dialogUI == gameplayService));
                    if (branch == null)
                        continue;
                    if (gameplayService == DialogUIPrompt.SHOP && (!data._scriptableShopkeep || !trigger.GetComponentInParent<NetNPC>()))
                        continue;
                    if (itemType.HasValue && !data._scriptableShopkeep._shopkeepItemTables
                        .Where(table => table._levelRequirement <= Player._mainPlayer._pStats._currentLevel)
                        .SelectMany(table => table._shopkeepItems).Any(item => item._scriptItem && item._scriptItem._itemType == itemType))
                        continue;
                    if (gameplayService == DialogUIPrompt.WORLDPORTAL
                        && trigger._useLocalDialogBranch && branch == trigger._localDialogBranch)
                    {
                        trigger.BeginDialog(data);
                        return "stock waypoint interaction " + trigger.name;
                    }
                    dialog._scriptableDialog = data;
                    trigger._triggerActive = true;
                    if (gameplayService == DialogUIPrompt.VANITY_MIRROR)
                    {
                        var serviceLine = branch.dialogs.First(line => line != null && line._dialogUI == gameplayService);
                        dialog.Start_Dialog(new DialogBranch { dialogs = new[] { serviceLine } }, trigger);
                        return "isolated stock vanity mirror prompt " + data.name;
                    }
                    dialog.Start_Dialog(branch, trigger);
                    return "stock dialogue " + data.name;
                }
                return "unavailable in current map";
            case "gameplay-service-reveal":
                Require(dialog._isDialogEnabled, "Expected service dialogue");
                AccessTools.Field(typeof(DialogManager), "_skipPresses").SetValue(dialog, 2);
                return "requested stock text reveal";
            case "gameplay-service-state":
                if (!dialog._isDialogEnabled)
                    return "closed";
                if (dialog._currentDialogUIPrompt != gameplayService && dialog._isDialogEnabled)
                {
                    var field = Field<Text>(dialog, "_dialogTextField");
                    var reference = Field<string>(dialog, "_dialogReference");
                    if (!string.IsNullOrWhiteSpace(reference) && field.text == reference
                        && Field<GameObject>(dialog, "_dialogNextIndicator").activeSelf
                        && !Field<MenuElement>(dialog, "_dialogSelectionElement").isEnabled)
                        AccessTools.DeclaredMethod(typeof(DialogManager), "Display_NextSentence").Invoke(dialog, null);
                    if (!dialog._isDialogEnabled)
                        return "closed";
                }
                return dialog._currentDialogUIPrompt.ToString();
            case "gameplay-service-check":
                Require(dialog._isDialogEnabled && dialog._currentDialogUIPrompt == gameplayService,
                    "Stock dialogue did not open the expected service");
                Transform surface;
                switch (gameplayService)
                {
                    case DialogUIPrompt.QUEST:
                        surface = QuestSelectionManager._current.transform;
                        break;
                    case DialogUIPrompt.STORAGE:
                        Require(ItemStorageManager._current._isOpen, "Storage did not open");
                        surface = ItemStorageManager._current.transform;
                        break;
                    case DialogUIPrompt.SHOP:
                        Require(ShopkeepManager._current._isOpen && ShopkeepManager._current._listDataEntries.Count > 0,
                            "Shop did not populate");
                        surface = ShopkeepManager._current.transform;
                        break;
                    case DialogUIPrompt.ENCHANT:
                        Require(EnchanterManager._current._isOpen, "Enchanter did not open");
                        surface = EnchanterManager._current.transform;
                        break;
                    case DialogUIPrompt.VANITY_MIRROR:
                        Require(VanityMirrorManager._current._isOpen, "Vanity mirror did not open");
                        surface = VanityMirrorManager._current.transform;
                        break;
                    case DialogUIPrompt.WORLDPORTAL:
                        Require(WorldPortalManager._current._isOpen, "Waypoint list did not open");
                        surface = WorldPortalManager._current.transform;
                        break;
                    case DialogUIPrompt.DUNGEON_PORTAL:
                        Require(DungeonPortalManager._current._isOpen, "Dungeon menu did not open");
                        surface = DungeonPortalManager._current.transform;
                        break;
                    default:
                        throw new ArgumentException("Unsupported service");
                }
                return AuditSurface(args[1], surface);
            case "gameplay-quest-selector-frame":
            case "gameplay-quest-selector-ready-frame":
                Require(dialog._isDialogEnabled && dialog._currentDialogUIPrompt == DialogUIPrompt.QUEST,
                    "Expected the stock quest selector");
                var stats = Player._mainPlayer._pStats;
                var limit = stats._statStruct._experience;
                var percent = ((float)stats._currentExp / limit * 100f).ToString("F2");
                var expectedExperience = string.Format(SceneText("VNREVIVAL_LITERAL_100665537_119"),
                    stats._currentExp, limit, percent);
                var questExperience = Field<Text>(QuestSelectionManager._current, "_text_experienceCounter");
                Require(questExperience.text == expectedExperience,
                    "Unexpected quest selector experience caption: " + questExperience.text);
                if (args[0] == "gameplay-quest-selector-ready-frame")
                {
                    var turnIn = Field<Text>(QuestSelectionManager._current, "_questAcceptButtonText");
                    Require(turnIn.text == SceneText("QUEST_SELECTION_MANAGER_QUEST_ACCEPT_BUTTON_TURN_IN"),
                        "Expected a localized ready-to-turn-in button, got: " + turnIn.text);
                    return AuditSurface("npc-quest-ready", QuestSelectionManager._current.transform);
                }
                return AuditSurface("npc-quest-list", QuestSelectionManager._current.transform);
            case "gameplay-shop-filter":
                var shop = ShopkeepManager._current;
                Require(shop._isOpen, "Expected the open shop");
                var button = Field<Button>(shop, args[1]);
                if (!button.IsInteractable() || !button.gameObject.activeInHierarchy)
                    return "unavailable for this vendor";
                button.onClick.Invoke();
                return "stock shop category opened";
            case "gameplay-shop-prompt":
            case "gameplay-shop-prompt-edge":
                Require(ShopkeepManager._current._isOpen, "Expected the open shop");
                var entry = ShopkeepManager._current._listDataEntries.FirstOrDefault(e => !e._isbuybackItem
                    && e._scriptableItem && e.gameObject.activeInHierarchy);
                if (!entry)
                    return "unavailable for this category";
                if (args[0] == "gameplay-shop-prompt")
                    ShopkeepManager._current.Init_PurchasePromptWindow(entry);
                else
                {
                    var offset = AccessTools.Field(typeof(ShopkeepManager), "_promptOffsetPosition");
                    var stockOffset = (Vector3)offset.GetValue(ShopkeepManager._current);
                    try
                    {
                        var anchor = new Vector3(Screen.width - 2f, 2f, Input.mousePosition.z + stockOffset.z);
                        offset.SetValue(ShopkeepManager._current, anchor - Input.mousePosition);
                        ShopkeepManager._current.Init_PurchasePromptWindow(entry);
                    }
                    finally
                    {
                        offset.SetValue(ShopkeepManager._current, stockOffset);
                    }
                }
                return "stock purchase prompt requested";
            case "gameplay-shop-prompt-check":
            case "gameplay-shop-prompt-frame":
                var purchase = Field<MenuElement>(ShopkeepManager._current, "_promptWindowElement");
                Require(purchase.isEnabled, "Purchase prompt did not open");
                if (args[0] == "gameplay-shop-prompt-frame")
                {
                    Canvas.ForceUpdateCanvases();
                    var canvas = (RectTransform)purchase.GetComponentInParent<Canvas>().rootCanvas.transform;
                    var backdrop = purchase.transform.Find("_backdrop");
                    Require(backdrop, "Purchase prompt backdrop is missing");
                    var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, backdrop);
                    Require(bounds.min.x >= canvas.rect.xMin - 0.5f && bounds.max.x <= canvas.rect.xMax + 0.5f
                        && bounds.min.y >= canvas.rect.yMin - 0.5f && bounds.max.y <= canvas.rect.yMax + 0.5f,
                        $"Purchase prompt is outside the visible canvas: {bounds}; canvas={canvas.rect}");
                }
                return AuditSurface("shop-purchase-confirmation", purchase.transform);
            default:
                throw new ArgumentException("Unknown gameplay audit action");
        }
    }

    private string CheckJournalPosition(string[] args, TabMenu tabs)
    {
        Require(sceneQuest && tabs._isOpen && tabs.CurrentCellSelection == 4, "Expected the temporary quest journal");
        var journal = tabs._questCell;
        var slot = Field<QuestMenuCellSlot[]>(journal, "_questMenuCellSlots")
            .Single(candidate => candidate._scriptQuest == sceneQuest);
        if (args[0] == "gameplay-journal-select-active")
        {
            slot.OnClick_QuestCellButton();
            return "selected the quest through its stock slot";
        }

        var summary = Field<Text>(journal, "_questSummaryText");
        var scroll = summary.GetComponentInParent<ScrollRect>();
        Require(scroll && scroll.content && scroll.viewport && summary.isActiveAndEnabled
            && !string.IsNullOrWhiteSpace(summary.text), "Expected the stock journal summary scroll view");
        Require(slot._isHighlighted, "The selected journal slot is not highlighted");
        float position = args[1] == "top" ? 1f : args[1] == "middle" ? .5f : 0f;
        Canvas.ForceUpdateCanvases();
        bool scrollable = scroll.content.rect.height > scroll.viewport.rect.height + 1f;
        if (args[0] == "gameplay-journal-scroll-position")
        {
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = position;
            return scrollable ? "scrolled the stock journal to " + args[1] : "all details fit in the journal";
        }
        Require(!scrollable || Mathf.Abs(scroll.verticalNormalizedPosition - position) < .02f,
            "The journal did not retain its requested scroll position");
        var locale = LanguageManager.CurrentLanguage.info.code;
        if (args[1] == "bottom" && (locale == "th-vnrevival" || locale == "hi-vnrevival"))
            CheckJournalMeshBudget(summary, scroll, locale);

        var label = Field<Text>(slot, "_slotTag");
        var highlight = Field<Image>(slot, "_slotHighlight");
        var mesh = label.canvasRenderer.GetMesh();
        Require(highlight.isActiveAndEnabled && mesh && mesh.vertexCount > 0
            && label.text.Contains(SceneText("QUEST_A_WARM_WELCOME_NAME")),
            "Expected readable localized ink in the selected quest slot");
        var border = highlight.rectTransform;
        var minimum = border.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.min));
        var maximum = border.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.max));
        Require(minimum.x >= border.rect.xMin + 8f && maximum.x <= border.rect.xMax - 8f,
            $"Selected quest ink crosses the corner reserve: {minimum.x:0.0}–{maximum.x:0.0} vs {border.rect}");
        return AuditSurface("quest-journal-" + args[1], journal.transform, "localized quest row clears selected corners");
    }

    private void CheckJournalMeshBudget(Text summary, ScrollRect scroll, string locale)
    {
        var renderer = AccessTools.TypeByName("VNRevival.Atlyss.ComplexScriptText");
        var populate = AccessTools.DeclaredMethod(renderer, "Populate");
        var original = summary.text;
        string longest = locale == "th-vnrevival" ? "QUEST_GATLING_GALIUS_DESCRIPTION" : "QUEST_DIVA_MUST_DIE_DESCRIPTION";
        var rows = new List<string>();
        void CheckText(string name)
        {
            using var geometry = new VertexHelper();
            var rendered = summary.canvasRenderer.GetMesh();
            int actualVertices = rendered ? rendered.vertexCount : 0;
            bool unityFallback = (bool)populate.Invoke(null, new object[] { summary, geometry });
            var enabledShadows = summary.GetComponents<Shadow>().Count(shadow => shadow.isActiveAndEnabled);
            var status = $"{name}: painted={actualVertices}; generated={geometry.currentVertCount}; "
                + $"indices={geometry.currentIndexCount}; shadows={enabledShadows}; Unity fallback={unityFallback}";
            rows.Add(status);
            File.WriteAllLines(Path.Combine(root, locale + "-journal-summary-geometry.txt"), rows);
            int canvasVertices = enabledShadows == 0 ? geometry.currentVertCount : geometry.currentIndexCount * 2;
            Require(actualVertices > 0 && !unityFallback && canvasVertices < 65000, status);
        }

        CheckText("visible quest summary");
        try
        {
            summary.text = SceneText(longest);
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 0;
            Canvas.ForceUpdateCanvases();
            CheckText(longest);
        }
        finally
        {
            summary.text = original;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 0;
            Canvas.ForceUpdateCanvases();
        }
    }

    private static readonly (string icon, string caption)[] GameplayTitles =
    {
        ("_headerIcon", "_headerIcon/_text_skillsHeader"),
        ("_statsCell_header_ico", "_text_statsHeader"),
        ("_headerIcon", "_headerIcon/_text_skillsHeader"),
        ("_tabMenu_ItemIco", "_text_itemHeader"),
        ("_icon", "_text_questsHeader"),
        ("_icon", "_text_whoHeader"),
    };

    private static string HeadingClearance(Transform scope, string iconPath, string captionPath)
    {
        var icon = scope.Find(iconPath) as RectTransform;
        var caption = scope.Find(captionPath)?.GetComponent<Text>();
        Require(icon && caption, "Expected the stock heading and emblem");
        Canvas.ForceUpdateCanvases();
        var mesh = caption.canvasRenderer.GetMesh();
        Require(mesh && mesh.vertexCount > 0, "Heading does not render: " + caption.text);
        float left = icon.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.min)).x;
        float fieldLeft = icon.InverseTransformPoint(caption.rectTransform.TransformPoint(caption.rectTransform.rect.min)).x;
        var state = left >= icon.rect.xMax + 1f ? "heading clears emblem" : "heading overlaps emblem";
        return FormattableString.Invariant($"{state}; ink starts {left:F1}; field starts {fieldLeft:F1}; emblem ends {icon.rect.xMax:F1}");
    }

    private static string PauseVersionOrder(Component options)
    {
        var caption = Field<Text>(options, "_gameVersionText");
        var version = Application.version;
        Require(caption && caption.text.Contains(version), "The pause footer lacks the stock game version");
        var locale = LanguageManager.CurrentLanguage.info.code;
        if (locale != "ar-vnrevival" && locale != "fa-vnrevival" && locale != "he-vnrevival")
            return string.Empty;
        var visual = RenderedRtlCaption(caption);
        Require(visual != null && visual.Contains(version),
            "The bidirectional pause footer visually reordered the stock game version: " + visual);
        return "; game version order verified";
    }

    private static string RenderedRtlCaption(Text caption)
    {
        // Inspect the visual text cached by the last mesh pass.
        var renderer = AccessTools.TypeByName("VNRevival.Atlyss.RightToLeftText");
        var cache = AccessTools.Field(renderer, "Cache").GetValue(null);
        var entry = new object[] { caption, null };
        var rendered = (bool)cache.GetType().GetMethod("TryGetValue").Invoke(cache, entry);
        return rendered ? Field<string>(entry[1], "output") : caption.text;
    }

    private static void CheckPlayerColumns(Transform panel)
    {
        var header = panel.Find("_panel_whoList/_whoListEntryHeader");
        Require(header, "The stock player-list column header is missing");
        float previousEnd = float.NegativeInfinity;
        foreach (var name in new[] { "_listEntryHeader_inParty_01", "_listEntryHeader_ping", "_listEntryHeader_muted" })
        {
            var label = header.Find(name)?.GetComponent<Text>();
            var mesh = label ? label.canvasRenderer.GetMesh() : null;
            Require(label && label.isActiveAndEnabled && mesh && mesh.vertexCount > 0,
                "Expected rendered text in the stock player-list column " + name);
            var canvas = label.canvas.rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var ink = ScreenBounds(label.rectTransform, mesh.bounds.min, mesh.bounds.max, camera);
            Require(ink.height >= 7.75f && ink.xMin >= previousEnd + 1f,
                $"Player-list caption is too small or crosses its neighbor: {label.text}; {ink}");
            previousEnd = ink.xMax;
        }
    }

    private static string CheckGameplayCaptions(Transform scope, string prefix, params string[] keys)
    {
        Canvas.ForceUpdateCanvases();
        var labels = scope.GetComponentsInChildren<Text>().Where(label => label.isActiveAndEnabled
            && label.canvasRenderer.GetInheritedAlpha() > .25f).ToArray();
        var findings = new List<string>();
        foreach (var key in keys)
        {
            var expected = SceneText(prefix + key);
            var label = labels.FirstOrDefault(item => item.text == expected);
            Require(label, "Expected current visible caption: " + prefix + key);
            var finding = InspectCreationCaption(label);
            if (finding != null)
                findings.Add(key + " " + finding + " rect=" + label.rectTransform.rect);
        }
        return keys.Length + " translated captions; " + (findings.Count == 0 ? "bounds-ok" : string.Join(" | ", findings));
    }

    private string AuditSurface(string scene, Transform scope, string layout = null, string screenshotPrefix = "qa-",
        Graphic hiddenLabel = null)
    {
        Canvas.ForceUpdateCanvases();
        bool Visible(Graphic label) => label != hiddenLabel && label.isActiveAndEnabled && !label.canvasRenderer.cull
            && label.canvasRenderer.GetInheritedAlpha() > .35f;
        var labels = scope.GetComponentsInChildren<Text>().Where(label => Visible(label)
            && !string.IsNullOrWhiteSpace(label.text)).ToArray();
        var tmp = scope.GetComponentsInChildren<TMPro.TMP_Text>().Where(label => Visible(label)
            && !string.IsNullOrWhiteSpace(label.text)).ToArray();
        Require(labels.Length + tmp.Length > 0, "No visible text under " + scope.name);
        foreach (var label in labels.Where(label => label.text.Contains('Ü')))
        {
            Require(label.font && label.font.name != "terminal-grotesque" && label.font.name != "OLDSH___",
                "The caption uses a stock font without a complete Ü: " + label.text);
        }
        string Line(Graphic graphic, string value) => string.Join("\t", graphic.name, graphic.transform.parent.name,
            graphic.rectTransform.rect.width.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
            value.Replace("\r", "").Replace("\n", " ⏎ "));
        var code = LanguageManager.CurrentLanguage.info.code;
        File.WriteAllLines(Path.Combine(root, code + "-" + scene + "-labels.tsv"),
            labels.Select(label => Line(label, label.text)).Concat(tmp.Select(label => Line(label, label.text))));
        RecordPaintedBounds(code, scene, labels.Cast<Graphic>().Concat(tmp));
        var summary = $"{scope.name}; {labels.Length + tmp.Length} visible text components";
        return SaveStoryFrame(screenshotPrefix + scene, layout == null ? summary : summary + "; " + layout);
    }
}

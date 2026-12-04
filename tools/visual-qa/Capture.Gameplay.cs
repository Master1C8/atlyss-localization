using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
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
            case "gameplay-tab":
                ClearTooltip();
                sceneSkill = null;
                OpenTab(int.Parse(args[1]));
                return "opened stock tab";
            case "gameplay-tab-check":
                var index = int.Parse(args[1]);
                Require(tabs._isOpen && tabs.CurrentCellSelection == index && tabs._selectedMenuCell, "Expected active stock tab");
                return AuditSurface(args[2], tabs._selectedMenuCell.transform);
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
                foreach (var trigger in UnityEngine.Object.FindObjectsOfType<DialogTrigger>().OrderBy(t => t.name))
                {
                    var data = trigger._scriptDialogData;
                    if (!data)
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
            case "gameplay-shop-filter":
                var shop = ShopkeepManager._current;
                Require(shop._isOpen, "Expected the open shop");
                var button = Field<Button>(shop, args[1]);
                if (!button.IsInteractable() || !button.gameObject.activeInHierarchy)
                    return "unavailable for this vendor";
                button.onClick.Invoke();
                return "stock shop category opened";
            case "gameplay-shop-prompt":
                Require(ShopkeepManager._current._isOpen, "Expected the open shop");
                var entry = ShopkeepManager._current._listDataEntries.FirstOrDefault(e => !e._isbuybackItem
                    && e._scriptableItem && e.gameObject.activeInHierarchy);
                if (!entry)
                    return "unavailable for this category";
                ShopkeepManager._current.Init_PurchasePromptWindow(entry);
                return "stock purchase prompt requested";
            case "gameplay-shop-prompt-check":
                var purchase = Field<MenuElement>(ShopkeepManager._current, "_promptWindowElement");
                Require(purchase.isEnabled, "Purchase prompt did not open");
                return AuditSurface("shop-purchase-confirmation", purchase.transform);
            default:
                throw new ArgumentException("Unknown gameplay audit action");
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

    private string AuditSurface(string scene, Transform scope)
    {
        Canvas.ForceUpdateCanvases();
        bool Visible(Graphic label) => label.isActiveAndEnabled && !label.canvasRenderer.cull
            && label.canvasRenderer.GetInheritedAlpha() > .35f;
        var labels = scope.GetComponentsInChildren<Text>().Where(label => Visible(label)
            && !string.IsNullOrWhiteSpace(label.text)).ToArray();
        var tmp = scope.GetComponentsInChildren<TMPro.TMP_Text>().Where(label => Visible(label)
            && !string.IsNullOrWhiteSpace(label.text)).ToArray();
        Require(labels.Length + tmp.Length > 0, "No visible text under " + scope.name);
        string Line(Graphic graphic, string value) => string.Join("\t", graphic.name, graphic.transform.parent.name,
            graphic.rectTransform.rect.width.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
            value.Replace("\r", "").Replace("\n", " ⏎ "));
        var code = Localyssation.LanguageModule.LanguageManager.CurrentLanguage.info.code;
        File.WriteAllLines(Path.Combine(root, code + "-" + scene + "-labels.tsv"),
            labels.Select(label => Line(label, label.text)).Concat(tmp.Select(label => Line(label, label.text))));
        return SaveStoryFrame("qa-" + scene, $"{scope.name}; {labels.Length + tmp.Length} visible text components");
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using Mirror;
using UnityEngine;
using UnityEngine.UI;

[BepInPlugin("fun.vnrevival.atlyss.capture-session", "VN Revival temporary capture session", "1.0.0")]
[BepInDependency("fun.vnrevival.atlyss.static-text")]
[DefaultExecutionOrder(10000)]
public sealed partial class Capture : BaseUnityPlugin
{
    private string root;
    private float nextCheck;
    private bool testPlayer;
    private CharacterFile testCharacterFile;
    private int storyCaptureScale = 1;
    private Font probeFont;
    private readonly Dictionary<Text, Font> originalFonts = new Dictionary<Text, Font>();
    private static ScriptableItem frameItem;
    private static Capture active;

    private void Awake()
    {
        root = Path.Combine(Paths.ConfigPath, "vnrevival-capture");
        Directory.CreateDirectory(root);
        var harmony = new Harmony("fun.vnrevival.atlyss.capture-session");
        var preventWrite = new HarmonyMethod(typeof(Capture), nameof(PreventPersistentWrite));
        foreach (var name in new[] { "Save_ProfileData", "Save_BackupFile", "Save_ItemStorageData",
                                     "Save_HostSettingsData", "Save_TutorialData", "Delete_ProfileData" })
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ProfileDataManager), name), prefix: preventWrite);
        foreach (var name in new[] { "Init_EarnAchievement", "AddStatValue" })
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SteamAchievementManager), name), prefix: preventWrite);
        active = this;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ToolTipManager), "Update"),
            postfix: new HarmonyMethod(typeof(Capture), nameof(KeepCaptureTooltips)));
        File.WriteAllText(Path.Combine(root, "ready"), "Profile and Steam progress writes intercepted");
    }

    private static bool PreventPersistentWrite() => false;

    private static void KeepCaptureTooltips(ToolTipManager __instance)
    {
        KeepItemTooltip(__instance);
        if (active && active.sceneSkill && TabMenu._current && TabMenu._current._isOpen
            && TabMenu._current.CurrentCellSelection == 2)
            active.PositionSkillTooltip();
    }

    private static void KeepItemTooltip(ToolTipManager __instance)
    {
        if (!active || !frameItem || !TabMenu._current || !TabMenu._current._isOpen)
            return;
        if (frameItem is ScriptableWeapon weapon && active.auditWeapon != null)
        {
            __instance.Apply_EquipDataToolTip(weapon, false);
            var gear = __instance._equipToolTip;
            gear._setItemData = active.auditWeapon;
            gear._toolTipMenuElement.isEnabled = true;
            gear._tooltipGroup.alpha = 1f;
            var cursor = Cursor.visible ? Input.mousePosition : new Vector3(Screen.width / 2f, Screen.height / 2f);
            gear.Set_TooltipAnchorPos(new Vector3(Screen.width * .22f, Screen.height * .42f) - cursor);
            return;
        }
        var tooltip = __instance._itemToolTip;
        __instance.Apply_ItemDataToolTip(frameItem, false);
        if (active.probeFont)
        {
            active.ApplyProbeFont(tooltip._toolTipName);
            active.ApplyProbeFont(tooltip._toolTipSubName);
            active.ApplyProbeFont(tooltip._toolTipDescription);
        }
        tooltip._toolTipMenuElement.isEnabled = true;
        tooltip._tooltipGroup.alpha = 1f;
        var origin = Cursor.visible ? Input.mousePosition : new Vector3(Screen.width / 2f, Screen.height / 2f);
        tooltip.Set_TooltipAnchorPos(new Vector3(Screen.width * 0.20f, Screen.height * 0.36f) - origin);
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup < nextCheck)
            return;
        nextCheck = Time.realtimeSinceStartup + 0.3f;
        string request = Path.Combine(root, "request");
        if (!File.Exists(request))
            return;
        string command = File.ReadAllText(request).Trim();
        File.Delete(request);
        try
        {
            string result = Run(command);
            File.WriteAllText(Path.Combine(root, "response"), command + ": " + result);
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(root, "response"), command + ": ERROR " + error);
        }
    }

    private static T Field<T>(object instance, string name) =>
        (T)AccessTools.Field(instance.GetType(), name).GetValue(instance);

    private static void Require(bool value, string message)
    {
        if (!value)
            throw new InvalidOperationException(message);
    }

    private static T Find<T>() where T : Component =>
        Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(value => value.gameObject.scene.isLoaded);

    private static void OpenTab(int index)
    {
        var menu = TabMenu._current;
        Require(menu && Player._mainPlayer && !Player._mainPlayer._bufferingStatus, "Player is still loading");
        if (DialogManager._current._isDialogEnabled)
            DialogManager._current.End_Dialog();
        menu.CurrentCellSelection = index;
        Field<MenuElement>(menu, "_dollyElement").isEnabled = true;
    }

    private void ClearTooltip()
    {
        frameItem = null;
        if (ToolTipManager._current)
            ToolTipManager._current.Disable_AllTooltips();
    }

    private static string DescribeGlyphCoverage(Text label)
    {
        var characters = label.text
            .Where(character => char.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.Format)
            .Where(character => character > 127 && !char.IsWhiteSpace(character))
            .Distinct()
            .ToArray();
        var missing = characters.Where(character => !label.font.HasCharacter(character))
            .Select(character => ((int)character).ToString("X4"));
        return $"{label.name}: font={label.font.name} fallback={string.Join(",", label.font.fontNames)} " +
            $"mainTexture={label.mainTexture?.name} vertices={label.canvasRenderer.GetMesh()?.vertexCount ?? 0} " +
            $"checked={characters.Length} missing={string.Join(",", missing)}";
    }

    private void ApplyProbeFont(Text label)
    {
        if (!originalFonts.ContainsKey(label))
            originalFonts.Add(label, label.font);
        if (label.font != probeFont)
            label.font = probeFont;
    }

    private void ResetProbeFont()
    {
        foreach (var original in originalFonts)
            if (original.Key)
                original.Key.font = original.Value;
        originalFonts.Clear();
        probeFont = null;
    }

    private string CaptureFrame(string kind)
    {
        var language = LanguageManager.CurrentLanguage;
        Require(testPlayer && TabMenu._current && TabMenu._current._isOpen
            && TabMenu._current.CurrentCellSelection == 3, "Expected the stock item tab");
        Require(language != null && language.info.code.EndsWith("-vnrevival", StringComparison.Ordinal),
            "Expected an active package locale");
        var code = language.info.code;
        var rawLocale = code.Substring(0, code.Length - "-vnrevival".Length);
        Require(rawLocale.All(character => char.IsLetterOrDigit(character) || character == '-'),
            "Invalid capture locale identifier");
        string Get(string key) => language.TryGetString(key, out var value) ? value : null;
        var header = TabMenu._current._itemCell.transform.Find("_text_itemHeader").GetComponent<Text>();
        Require(header && header.text == Get("TAB_MENU_CELL_ITEMS_HEADER"), "Inventory title is stale or missing");
        if (kind == "item-tooltip")
        {
            var tooltip = ToolTipManager._current._itemToolTip;
            var rarityTemplate = Get("FORMAT_ITEM_RARITY");
            var rarityText = Get("ITEM_RARITY_COMMON");
            Require(tooltip._toolTipMenuElement.isEnabled && tooltip._tooltipGroup.alpha > 0.9f, "Tooltip is hidden");
            Require(tooltip._toolTipName.text == Get("ITEM_BUNPOT_NAME"), "Bunpot name is stale or missing");
            Require(tooltip._toolTipDescription.text == Get("ITEM_BUNPOT_DESCRIPTION"), "Bunpot description is stale or missing");
            Require(rarityTemplate != null && rarityText != null && tooltip._toolTipSubName.text == string.Format(rarityTemplate, rarityText),
                "Bunpot rarity is stale or missing");
            var chat = Player._mainPlayer._chatBehaviour?._chatAssets;
            if (chat)
                File.WriteAllLines(Path.Combine(root, rawLocale + "-item-footer.txt"), new[]
                {
                    $"Chat alpha={chat._chatboxTextGroup.alpha}: {chat._chatText.text}",
                    $"Game logic alpha={chat._gameLogicGroup.alpha}: {chat._gameLogicText.text}",
                    $"Trigger alpha={chat._triggerMessageText.canvasRenderer.GetInheritedAlpha()}: {chat._triggerMessageText.text}",
                });
            File.WriteAllLines(Path.Combine(root, rawLocale + "-font-coverage.txt"), new[]
            {
                DescribeGlyphCoverage(header),
                DescribeGlyphCoverage(tooltip._toolTipName),
                DescribeGlyphCoverage(tooltip._toolTipSubName),
                DescribeGlyphCoverage(tooltip._toolTipDescription),
            });
        }
        var index = kind == "item-tooltip" ? "01" : "02";
        var file = rawLocale + "-" + index + "-" + kind + ".png";
        var destination = Path.Combine(root, file);
        Require(!File.Exists(destination), "Capture already exists");
        ScreenCapture.CaptureScreenshot(destination);
        return code + " " + file + " header=" + header.text;
    }

    private string Run(string command)
    {
        var menu = MainMenuManager._current;
        Require(menu, "Main menu is not initialized");
        if (command.StartsWith("locale ", StringComparison.Ordinal))
        {
            Require(menu._mainMenuCondition == MainMenuCondition.MainMenu
                || (menu._mainMenuCondition == MainMenuCondition.CharacterCreation && !testPlayer)
                || (menu._mainMenuCondition == MainMenuCondition.CharacterSelect
                    && !Player._mainPlayer && !NetworkServer.active && !NetworkClient.active)
                || (menu._mainMenuCondition == MainMenuCondition.ServerMenu && !testPlayer
                    && !Player._mainPlayer && !NetworkServer.active && !NetworkClient.active
                    && LobbyListManager._current
                    && (LobbyListManager._current._lobbyHostWindow_element.isEnabled
                        || LobbyListManager._current.lobbyListWindow_element.isEnabled
                        || LobbyListManager._current.passwordWindow_element.isEnabled))
                || (testPlayer && Player._mainPlayer && !Player._mainPlayer._bufferingStatus
                    && TabMenu._current && !DialogManager._current._isDialogEnabled),
                "Expected a menu or a ready disposable solo scene");
            var code = command.Substring("locale ".Length);
            Require(code.EndsWith("-vnrevival", StringComparison.Ordinal)
                && LanguageManager.GetLanguage(code, out _), "Unknown package locale");
            ClearTooltip();
            ResetProbeFont();
            if (testPlayer && Player._mainPlayer && Player._mainPlayer._chatBehaviour is ChatBehaviour chat)
            {
                chat._chatMessages.Clear();
                chat._gameLogicMessages.Clear();
                chat._textFadeTimer = chat._logicFadeTimer = 0f;
                chat._chatAssets._chatText.text = string.Empty;
                chat._chatAssets._gameLogicText.text = string.Empty;
            }
            LanguageManager.ChangeLanguage(code);
            return LanguageManager.CurrentLanguage.info.code;
        }
        if (command.StartsWith("gameplay-", StringComparison.Ordinal))
            return AuditGameplay(command, menu);
        if (command.StartsWith("extended-", StringComparison.Ordinal))
            return AuditExtendedGameplay(command, menu);
        if (command.StartsWith("item-audit-", StringComparison.Ordinal))
            return AuditItems(command, menu);
        if (command.StartsWith("travel-", StringComparison.Ordinal))
            return AuditTravelFixture(command, menu);
        if (command.StartsWith("network-ui-", StringComparison.Ordinal))
            return AuditNetworkMenus(command, menu);
        if (command.StartsWith("network-session-", StringComparison.Ordinal))
            return AuditPrivateNetworkSession(command, menu);
        if (command.StartsWith("selection-audit-", StringComparison.Ordinal))
            return AuditCharacterSelection(command, menu);
        if (command.StartsWith("settings-audit-", StringComparison.Ordinal))
            return AuditSettings(command, menu);
        if (command.StartsWith("tab-", StringComparison.Ordinal))
            return AuditCreationTab(command, menu);
        if (command.StartsWith("scene-", StringComparison.Ordinal))
            return RunStory(command, menu);
        if (command.StartsWith("probe-font ", StringComparison.Ordinal)
            || command.StartsWith("probe-bundled-font ", StringComparison.Ordinal)
            || command.StartsWith("probe-system-font ", StringComparison.Ordinal))
        {
            var code = LanguageManager.CurrentLanguage?.info.code;
            Require(!probeFont && testPlayer && TabMenu._current && TabMenu._current._isOpen
                && (code == "hi-vnrevival" || code == "th-vnrevival"), "Expected the Thai or Hindi test inventory");
            if (command.StartsWith("probe-bundled-font ", StringComparison.Ordinal))
            {
                var name = command.Substring("probe-bundled-font ".Length);
                Require(FontManager.Fonts.TryGetValue(name, out probeFont) && probeFont,
                    "Localyssation did not register the requested bundled font");
            }
            else if (command.StartsWith("probe-system-font ", StringComparison.Ordinal))
            {
                var name = command.Substring("probe-system-font ".Length);
                Require(Font.GetOSInstalledFontNames().Contains(name, StringComparer.OrdinalIgnoreCase),
                    "Unity could not enumerate the requested system font");
                probeFont = Font.CreateDynamicFontFromOSFont(new[] { name, "Arial" }, 16);
                Require(probeFont && probeFont.dynamic, "Unity did not create the registered dynamic font");
            }
            else
            {
                var path = command.Substring("probe-font ".Length);
                Require(Path.IsPathRooted(path) && File.Exists(path), "Expected a local font file");
                probeFont = new Font(path);
                Require(probeFont && probeFont.dynamic, "Unity did not load the dynamic font");
                probeFont.fontNames = probeFont.fontNames.Concat(new[] { "Arial" }).Distinct().ToArray();
            }
            var header = TabMenu._current._itemCell.transform.Find("_text_itemHeader").GetComponent<Text>();
            ApplyProbeFont(header);
            return DescribeGlyphCoverage(header);
        }
        var character = Find<CharacterCreationManager>();
        switch (command)
        {
            case "status":
                return menu._mainMenuCondition + " player=" + (Player._mainPlayer ? Player._mainPlayer._bufferingStatus ? "loading" : "ready" : "none")
                    + " test=" + testPlayer + " settings=" + Field<GameObject>(menu, "_mainMenuCanvasObject").activeSelf
                    + " creationReady=" + (menu._mainMenuCondition == MainMenuCondition.CharacterCreation
                        || menu._mainMenuCondition == MainMenuCondition.CharacterSelect && menu._menuInputBuffer <= 0f);
            case "capture-render-2x":
                Require(menu._mainMenuCondition == MainMenuCondition.MainMenu && !testPlayer,
                    "Set the verification capture scale only at the main menu");
                Require(Screen.width == 1280 && Screen.height == 720, "Unexpected game view size before high-detail capture");
                storyCaptureScale = 2;
                return "enabled the Unity screenshot renderer at 2x";
            case "open-selection":
            case "creation":
                Require(menu._mainMenuCondition == MainMenuCondition.MainMenu, "Expected main menu");
                var profiles = ProfileDataManager._current;
                var emptySlot = Array.FindIndex(profiles._characterFiles, file => file._isEmptySlot);
                Require(emptySlot >= 0, "No verified empty profile slot is available");
                SettingsManager._current.Close_SettingsMenu();
                Field<Button>(menu, "_singleplayerButton").onClick.Invoke();
                profiles.Set_FileIndex(emptySlot);
                Require(profiles._characterFile._isEmptySlot, "Selected disposable profile slot is occupied");
                if (command == "creation")
                    character._charSelectManager.Select_CharacterFile();
                return "empty character slot selected: " + emptySlot;
            case "select-empty":
                if (menu._mainMenuCondition == MainMenuCondition.CharacterCreation)
                    return "already in the stock character creation screen";
                Require(menu._mainMenuCondition == MainMenuCondition.CharacterSelect, "Expected stock character selection");
                Require(menu._menuInputBuffer <= 0f, "Stock menu is still applying the transition");
                Require(ProfileDataManager._current._characterFile._isEmptySlot, "Expected empty character file");
                character._charSelectManager.Select_CharacterFile();
                Require(menu._mainMenuCondition == MainMenuCondition.CharacterCreation, "Stock character creation screen did not open");
                return "empty profile selected through the stock menu";
            case "imp":
                Require(menu._mainMenuCondition == MainMenuCondition.CharacterCreation, "Expected character creation");
                var imp = Array.FindIndex(character._scriptablePlayerRaces, race => race._raceName == "Imp");
                Require(imp >= 0, "Stock Imp race was not found");
                character.SelectRace(imp);
                return "stock Imp selected";
            case "start-test":
                Require(menu._mainMenuCondition == MainMenuCondition.CharacterCreation && !testPlayer
                    && ProfileDataManager._current._characterFile._isEmptySlot, "Expected unused test slot");
                Field<InputField>(character, "_characterNameInputField").text = "VNReview";
                var points = Field<int>(character, "_availableAttributePoints");
                Require(points >= 0 && points <= 32, "Unexpected character creation points");
                for (var index = 0; index < points; index++)
                    character.Add_PointToAttribute(index % 4);
                return "temporary test name and stats ready for validation";
            case "create-test":
                Require(menu._mainMenuCondition == MainMenuCondition.CharacterCreation && !testPlayer
                    && ProfileDataManager._current._characterFile._isEmptySlot
                    && string.Equals(Field<InputField>(character, "_characterNameInputField").text, "VNReview", StringComparison.OrdinalIgnoreCase)
                    && Field<bool>(character, "_canCreateCharacter"), "Test character is not ready");
                character.Create_Character();
                var file = ProfileDataManager._current._characterFile;
                Require(string.Equals(file._nickName, "VNReview", StringComparison.OrdinalIgnoreCase) && file._isNewCharacter, "Stock creation did not complete");
                file._isEmptySlot = false;
                testCharacterFile = file;
                testPlayer = true;
                return "test character created in memory";
            case "enter-test":
                Require(testPlayer && menu._mainMenuCondition == MainMenuCondition.CharacterSelect, "Expected test selection");
                Require(menu._menuInputBuffer <= 0f, "Stock character selection is still buffered");
                if (auditHosting)
                {
                    var lobby = LobbyListManager._current;
                    Require(menu._networkInitCondition == NetworkInitCondition.Host_Multiplayer
                        && lobby._lobbyTypeDropdown.value == 2 && lobby._lobbyNameInput.text == AuditLobbyName,
                        $"Expected the private QA host before starting: mode {menu._networkInitCondition}, "
                        + $"privacy {lobby._lobbyTypeDropdown.value}, audit name {lobby._lobbyNameInput.text == AuditLobbyName}");
                }
                var selection = character._charSelectManager;
                selection.Select_CharacterFile();
                Require(!selection._characterSelectCanvasObject.activeSelf,
                    "Stock character selection did not start the test session");
                return auditHosting ? "starting the private test lobby" : "starting local solo session";
            case "item":
                Require(testPlayer, "Expected test player");
                OpenTab(3);
                return "inventory opened";
            case "sort-state":
                Require(testPlayer && TabMenu._current && TabMenu._current._isOpen, "Expected test inventory");
                var sortButton = TabMenu._current._itemCell._itemCell_SortButton;
                var inventoryWordmark = sortButton.transform.Find("_sortIco_01").GetComponent<Image>();
                var inventoryIcon = sortButton.transform.Find("_sortIco").GetComponent<Image>();
                Require(!inventoryWordmark.enabled && inventoryIcon.enabled
                    && inventoryIcon.rectTransform.anchoredPosition == Vector2.zero
                    && sortButton.interactable && sortButton.targetGraphic != inventoryWordmark,
                    "Inventory sort icon state is unexpected");
                var storage = Find<ItemStorageManager>();
                if (!storage)
                    return "inventory icon centered, wordmark hidden, button enabled; storage unavailable";
                var storageSort = Field<Button>(storage, "_sortItemButton");
                var storageWordmark = storageSort.transform.Find("Image (2)_01").GetComponent<Image>();
                var storageIcon = storageSort.transform.Find("Image (2)").GetComponent<Image>();
                return "inventory icon centered, wordmark hidden, button enabled; storage active="
                    + storage.gameObject.activeInHierarchy + " wordmark hidden=" + !storageWordmark.enabled
                    + " icon centered=" + (storageIcon.rectTransform.anchoredPosition == Vector2.zero);
            case "item-detail":
                Require(testPlayer && TabMenu._current._isOpen, "Expected inventory");
                frameItem = Resources.FindObjectsOfTypeAll<ScriptableItem>().FirstOrDefault(asset =>
                    asset._itemName == "Bunpot" || asset.name.EndsWith("_Bunpot", StringComparison.Ordinal));
                Require(frameItem && !(frameItem is ScriptableEquipment), "Stock Bunpot fixture was not found");
                KeepItemTooltip(ToolTipManager._current);
                return frameItem._itemName;
            case "capture-inventory":
                Require(!frameItem, "Inventory frame must not contain the item tooltip");
                return CaptureFrame("inventory");
            case "capture-tooltip":
                Require(frameItem, "Expected the Bunpot tooltip");
                return CaptureFrame("item-tooltip");
            case "quit":
                LeaveAuditLobby();
                Application.Quit();
                return "quit requested";
            default:
                throw new InvalidOperationException("Unknown capture request");
        }
    }
}

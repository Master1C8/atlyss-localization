using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Localyssation.LanguageModule;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private static readonly string[] EnchanterWeapons = { "Amberite Sword", "Amberite Boomstick", "Wooden Bell" };
    private static readonly string[] EnchanterButtons = { "_mightStoneButtonText", "_agilityStoneButtonText", "_fluxStoneButtonText" };
    private static readonly string[] EnchanterStats = { "STRENGTH", "DEXTERITY", "MIND" };

    private string AuditExtendedGameplay(string command, MainMenuManager menu)
    {
        var player = Player._mainPlayer;
        Require(testPlayer && menu._mainMenuCondition == MainMenuCondition.In_Game
            && AtlyssNetworkManager._current && AtlyssNetworkManager._current._soloMode
            && player && !player._bufferingStatus, "Expected a ready disposable solo session");
        var args = command.Split(' ');
        switch (args[0])
        {
            case "extended-town-fixture-items":
                Require(player.isServer && player.isLocalPlayer && player.gameObject.scene.name == "_zone00_sanctum",
                    "Expected the disposable host in Sanctum");
                foreach (var name in EnchanterWeapons.Prepend("Bunpot"))
                {
                    var stock = GameManager._current.Locate_Item(name);
                    Require(stock && stock._itemRarity == ItemRarity.Common,
                        "Expected an ordinary stock test item: " + name);
                    if (!player._pInventory._heldItems.Any(item => item._itemName == name))
                        player._pInventory.Add_Item(new ItemData { _itemName = name, _quantity = Math.Min(3, stock._maxStackAmount) },
                            _autoStack: false);
                    Require(player._pInventory._heldItems.Any(item => item._itemName == name),
                        "The item did not reach the in-memory inventory: " + name);
                }
                return "stock items present in the disposable inventory";
            case "extended-shop-sell-open":
                var shop = ShopkeepManager._current;
                var tradeMenu = TabMenu._current;
                Require(shop && shop._isOpen && tradeMenu._itemTradeMode
                    && tradeMenu._isOpen && tradeMenu.CurrentCellSelection == 3,
                    "Expected the stock trade inventory alongside the merchant");
                var inventory = tradeMenu._itemCell;
                inventory.Init_InventoryTab(1);
                var bunpot = inventory.GetComponentsInChildren<ItemListDataEntry>(true).FirstOrDefault(entry =>
                    entry._entryType == ItemListEntryType.INVENTORY && entry._scriptableItem
                    && entry._scriptableItem._itemName == "Bunpot");
                Require(bunpot, "The stock inventory entry for Bunpot is missing");
                var offset = HarmonyLib.AccessTools.Field(typeof(ShopkeepManager), "_promptOffsetPosition");
                var previous = (Vector3)offset.GetValue(shop);
                try
                {
                    // Exercise the lower dialog boundary deterministically instead of using the desktop pointer.
                    var anchor = new Vector3(Screen.width / 2f, 76f, Input.mousePosition.z + previous.z);
                    offset.SetValue(shop, anchor - Input.mousePosition);
                    shop.Init_SellPromptWindow(bunpot);
                }
                finally
                {
                    offset.SetValue(shop, previous);
                }
                return "opened stock sell options for the test item";
            case "extended-shop-sell-frame":
                var seller = ShopkeepManager._current;
                Require(seller._isOpen && seller._sellPromptWindowElement.isEnabled, "Expected the sell confirmation");
                var prompt = seller._sellPromptWindowElement.transform;
                var backdrop = prompt.Find("_backdrop") as RectTransform;
                var dialogue = Field<Text>(DialogManager._current, "_dialogTextField").rectTransform.parent as RectTransform;
                Require(backdrop && dialogue, "Expected the sale panel and shopkeeper dialogue");
                Canvas.ForceUpdateCanvases();
                var canvas = seller._sellPromptWindowElement.GetComponentInParent<Canvas>().rootCanvas;
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var panel = ScreenBounds(backdrop, backdrop.rect.min, backdrop.rect.max, camera);
                var dialogueArea = ScreenBounds(dialogue, dialogue.rect.min, dialogue.rect.max, camera);
                Require(panel.xMin >= 0f && panel.xMax <= Screen.width && panel.yMin >= 0f && panel.yMax <= Screen.height
                    && !panel.Overlaps(dialogueArea), $"Sale prompt is hidden or obstructed: {panel} vs. {dialogueArea}");
                var saleControls = prompt.GetComponentsInChildren<Text>().Where(label => label.isActiveAndEnabled
                    && !string.IsNullOrWhiteSpace(label.text) && label.canvasRenderer.GetInheritedAlpha() > .85f).ToArray();
                foreach (var key in new[] { "SELL_SINGLE", "SELL_QUANTITY", "CANCEL_SELL" })
                {
                    var label = saleControls.SingleOrDefault(control => control.text == SceneText("SHOP_BUTTON_" + key));
                    Require(label, "Expected the authored sale control " + key);
                    var saleIssue = InspectCreationCaption(label);
                    Require(saleIssue == null, "Sale caption: " + saleIssue);
                }
                return AuditSurface("shop-sell-confirmation", prompt, "three authored captions; clear of shopkeeper dialogue");
            case "extended-shop-sell-close":
                ShopkeepManager._current.Cancel_SellPrompt();
                return "closed stock sell options without selling";
            case "extended-enchanter-item":
                var enchanter = EnchanterManager._current;
                Require(enchanter && enchanter._isOpen, "Expected the stock enchanter window");
                var stat = int.Parse(args[1], CultureInfo.InvariantCulture);
                Require(stat >= 0 && stat < EnchanterWeapons.Length, "Expected a stock weapon stat");
                var weapon = player._pInventory._heldItems.FirstOrDefault(item => item._itemName == EnchanterWeapons[stat]);
                Require(weapon != null, "The disposable inventory weapon is missing");
                enchanter.Clear_EnchantOption();
                enchanter._setItemData = weapon;
                return "selected the stock weapon " + weapon._itemName;
            case "extended-enchanter-item-frame":
                var enchant = EnchanterManager._current;
                var selectedStat = int.Parse(args[1], CultureInfo.InvariantCulture);
                var selectedWeapon = enchant._scriptEquipment as ScriptableWeapon;
                Require(selectedStat >= 0 && selectedStat < EnchanterWeapons.Length && enchant._isOpen
                    && selectedWeapon
                    && enchant._setItemData._itemName == EnchanterWeapons[selectedStat]
                    && (int)selectedWeapon.weaponType._combatType == selectedStat,
                    "Expected the selected weapon with the stock combat type");
                var free = Field<Text>(enchant, EnchanterButtons[selectedStat]);
                var expected = SceneText("ENCHANTER_GUI_BUTTON_TRANSMUTE_" + EnchanterStats[selectedStat] + "_FREE");
                Require(free.isActiveAndEnabled && free.text == expected,
                    "The free transmutation caption did not follow the active locale: " + free.text);
                Canvas.ForceUpdateCanvases();
                foreach (var field in EnchanterButtons)
                {
                    var caption = Field<Text>(enchant, field);
                    var stoneButton = (RectTransform)caption.transform.parent;
                    CheckCaptionIconGap(caption, stoneButton.Find("Image") as RectTransform, true);
                }
                var status = Field<Text>(enchant, "_currentEnchantmentText");
                var statusIssue = InspectCreationCaption(status);
                Require(statusIssue == null, "Current enchantment caption: " + statusIssue);
                var tradeCell = Field<MenuElement>(enchant, "_tradeItemPriceCell");
                var expectedTrade = selectedWeapon._statModifierTable && selectedWeapon._statModifierCost != null
                    && selectedWeapon._statModifierCost._scriptItem;
                Require(tradeCell.isEnabled == expectedTrade, "Unexpected material-cost state for the stock weapon");
                var tradeLabel = Field<Text>(enchant, "_tradeItemPriceText");
                float tradeHeight = ((RectTransform)tradeCell.transform).localScale.y;
                if (expectedTrade)
                {
                    Require(tradeHeight > .85f && tradeLabel.canvasRenderer.GetInheritedAlpha() > .85f,
                        "Expected the visible material cost");
                    CheckCaptionIconGap(tradeLabel, Field<Image>(enchant, "_tradeItemPriceIcon").rectTransform, false);
                }
                else
                    Require(tradeHeight < .05f, $"The stock material cost row should collapse: scale {tradeHeight:F3}");
                if (selectedStat == 0)
                    CheckVivianWorldCaptions();
                return AuditSurface("enchanter-" + EnchanterStats[selectedStat].ToLowerInvariant(), enchant.transform,
                    "localized free transmutation caption; stone icons clear; material cost "
                    + (expectedTrade ? "visible and clear of icon" : "hidden for this weapon"),
                    hiddenLabel: expectedTrade ? null : tradeLabel);
            case "extended-portal-list":
                var portals = FindLocalPortals().Select(portal =>
                    portal._scenePortal._portalType + " | " + portal._scenePortal._subScene + " | "
                    + portal._scenePortal._portalCaptionTitle + " | open=" + portal._isPortalOpen
                    + " | disabled=" + portal._netDisablePortal + " | quest="
                    + (portal._scriptQuestOverride ? portal._scriptQuestOverride._questName : "(none)"));
                return player.gameObject.scene.path + " || " + string.Join(" || ", portals);
            case "extended-portal-travel":
                Require(args.Length == 2, "Expected the stock destination scene path");
                var exits = FindLocalPortals().Where(portal => portal._isPortalOpen
                    && portal._scenePortal._portalType == PortalType.NORMAL
                    && portal._scenePortal._subScene == args[1]).ToArray();
                Require(exits.Length == 1, "Expected one open stock exit for the requested destination");
                player._pInteract.Cmd_InteractWithPortal(exits[0], ZoneDifficulty.NORMAL);
                return "stock portal activated for " + exits[0]._scenePortal._subScene;
            case "extended-location":
                return player.gameObject.scene.path;
            case "extended-vanity-tab":
                var vanity = VanityMirrorManager._current;
                Require(vanity && vanity._isOpen, "Expected the vanity mirror");
                var tab = int.Parse(args[1], CultureInfo.InvariantCulture);
                Require(tab >= 0 && tab <= 2, "Expected the color, head, or body tab");
                vanity.Set_CustomizationTab(tab);
                return "vanity tab " + tab;
            case "extended-vanity-check":
                var mirror = VanityMirrorManager._current;
                var selectedTab = int.Parse(args[1], CultureInfo.InvariantCulture);
                var tabs = Field<MenuElement[]>(mirror, "_customizationTabs");
                Require(mirror._isOpen && selectedTab >= 0 && selectedTab <= 2
                    && tabs[selectedTab].isEnabled, "Expected the requested vanity tab");
                var randomize = mirror.GetComponentsInChildren<Text>(true).FirstOrDefault(label =>
                    label.name == "VNRevival All Filter" && label.transform.parent.name == "_button_randomizeAll");
                Require(randomize && randomize.isActiveAndEnabled
                    && randomize.text == SceneText("VNREVIVAL_FILTER_ALL"),
                    "Mirror randomize-all caption did not follow the active locale");
                if (selectedTab == 1 || selectedTab == 2)
                    CheckAppearanceSelectors(tabs[selectedTab].transform);
                return AuditSurface("vanity-tab-" + selectedTab, mirror.transform);
            case "extended-vanity-color-bounds":
                var color = Field<MenuElement[]>(VanityMirrorManager._current, "_customizationTabs")[0];
                Require(VanityMirrorManager._current._isOpen && color.isEnabled, "Expected the mirror color tab");
                return CheckAppearanceColorBounds((RectTransform)color.transform);
            case "extended-storage-tab":
                var storage = ItemStorageManager._current;
                Require(storage && storage._isOpen, "Expected the opened storage window");
                var page = int.Parse(args[1], CultureInfo.InvariantCulture);
                Require(page >= 0 && page <= 7, "Expected a stock storage tab");
                var button = Field<Button>(storage, "_storageTabButton_0" + page);
                Require(button.isActiveAndEnabled, "Storage tab button is hidden");
                if (storage._selectedStorageTab != page)
                {
                    Require(button.IsInteractable(), "Storage tab is disabled");
                    button.onClick.Invoke();
                }
                Require(storage._selectedStorageTab == page, "Storage tab did not open");
                return "storage tab " + page;
            case "extended-storage-check":
                var opened = ItemStorageManager._current;
                var checkedPage = int.Parse(args[1], CultureInfo.InvariantCulture);
                Require(opened._isOpen && opened._selectedStorageTab == checkedPage, "Expected the requested storage tab");
                return AuditSurface("storage-tab-" + checkedPage, opened.transform);
            default:
                throw new ArgumentException("Unknown extended audit action");
        }
    }

    private void CheckVivianWorldCaptions()
    {
        var locale = LanguageManager.CurrentLanguage.info.code;
        if (locale != "ar-vnrevival" && locale != "fa-vnrevival" && locale != "he-vnrevival")
            return;
        var actor = GameObject.Find("_npc_Vivian");
        Require(actor, "Expected the live Sanctum enchanter");
        var authoredKeys = new[]
        {
            "VNREVIVAL_STATIC_27831DE82872AB617492F23E7FC920E7A53BA31D796656BC6A8B8CE04FD106AD",
            "VNREVIVAL_STATIC_584F79D38E7E57B8AFA8410CC920621B63EB735AB7D00938E2C0BBEA3F216612"
        };
        var names = new[] { "_text_npcName", "_text_npcSubtitle" };
        var text = actor.GetComponentsInChildren<TextMeshPro>(true);
        var lines = new string[names.Length];
        for (int index = 0; index < names.Length; index++)
        {
            var label = text.Single(item => item.name == names[index]);
            var authored = SceneText(authoredKeys[index]);
            Require(label.text != authored && !string.IsNullOrWhiteSpace(label.text),
                $"The scoped right-to-left nametag still uses logical order: {label.text}");
            label.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: true);
            var glyphs = label.textInfo.characterInfo.Take(label.textInfo.characterCount);
            Require(glyphs.Any(glyph => glyph.isVisible) && glyphs.All(glyph => glyph.character != '\u25a1'),
                "The world-space label has a missing glyph: " + label.text);
            lines[index] = $"{label.name}\t{authored}\t{label.text}";
        }
        File.WriteAllLines(Path.Combine(root, locale + "-enchanter-strength-world-captions.tsv"), lines);
    }

    private static string CheckAppearanceColorBounds(RectTransform panel)
    {
        Canvas.ForceUpdateCanvases();
        var content = panel.Find("_dolly_bodyColor");
        var firstDivider = content?.Find("_divider_bodyColor") as RectTransform;
        var title = panel.Find("_customizer_header")?.GetComponent<Text>();
        var icon = panel.Find("_ico") as RectTransform;
        var titleMesh = title ? title.canvasRenderer.GetMesh() : null;
        Require(firstDivider && icon && titleMesh && titleMesh.vertexCount > 0, "The stock color title is missing");
        float dividerTop = panel.InverseTransformPoint(firstDivider.TransformPoint(firstDivider.rect.max)).y;
        float titleBottom = panel.InverseTransformPoint(title.rectTransform.TransformPoint(titleMesh.bounds.min)).y;
        float iconBottom = panel.InverseTransformPoint(icon.TransformPoint(icon.rect.min)).y;
        Require(Mathf.Min(titleBottom, iconBottom) >= dividerTop + 1f,
            $"The color title or icon touches its first divider: title {titleBottom:F1}, icon {iconBottom:F1}, divider {dividerTop:F1}");
        var rows = panel.GetComponentsInChildren<Text>().Where(label => label.isActiveAndEnabled
            && label.name.StartsWith("Text (Legacy)", StringComparison.Ordinal)
            && label.transform.parent.name.StartsWith("_characterSlider_", StringComparison.Ordinal)).ToArray();
        Require(rows.Length == 12, "Expected twelve stock color slider captions");
        foreach (var label in rows)
        {
            var row = label.rectTransform.parent;
            var slider = row.GetComponentInChildren<Slider>();
            var track = slider ? slider.transform as RectTransform : null;
            var mesh = label.canvasRenderer.GetMesh();
            Require(track && track.rect.width >= 119.5f && mesh && mesh.vertexCount > 0,
                "A stock slider was narrowed or its label is not rendered: " + label.text);
            float textRight = row.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.max)).x;
            var rowBox = (RectTransform)row;
            float textBottom = row.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.min)).y;
            float textTop = row.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.max)).y;
            Require(textBottom >= rowBox.rect.yMin && textTop <= rowBox.rect.yMax,
                $"The caption extends into an adjacent color row: {label.text}, ink={textBottom:F2}..{textTop:F2}, row={rowBox.rect}");
            float trackLeft = row.InverseTransformPoint(track.TransformPoint(track.rect.min)).x;
            var handle = slider.handleRect;
            Require(handle, "The stock slider handle is missing");
            float current = slider.value;
            float controlLeft = trackLeft;
            try
            {
                slider.SetValueWithoutNotify(slider.minValue);
                controlLeft = Mathf.Min(controlLeft, row.InverseTransformPoint(handle.TransformPoint(handle.rect.min)).x);
                slider.SetValueWithoutNotify(slider.maxValue);
                controlLeft = Mathf.Min(controlLeft, row.InverseTransformPoint(handle.TransformPoint(handle.rect.min)).x);
            }
            finally
            {
                slider.SetValueWithoutNotify(current);
            }
            Require(textRight <= controlLeft - 2f, "The caption overlaps the stock-width track or its handle: " + label.text);
            float trackBottom = panel.InverseTransformPoint(track.TransformPoint(track.rect.min)).y;
            Require(trackBottom >= panel.rect.yMin, "The slider extends below the color panel: " + label.text);
        }
        foreach (var section in new[] { "bodyColor", "hairColor", "miscColor" })
        {
            var divider = panel.Find("_dolly_bodyColor/_divider_" + section) as RectTransform;
            var label = divider?.Find("_text_" + section)?.GetComponent<Text>();
            var painted = label ? label.canvasRenderer.GetMesh() : null;
            Require(divider && painted && painted.vertexCount > 0, "Missing rendered color section: " + section);
            var inkBottom = divider.InverseTransformPoint(label.rectTransform.TransformPoint(painted.bounds.min)).y;
            var inkTop = divider.InverseTransformPoint(label.rectTransform.TransformPoint(painted.bounds.max)).y;
            Require(inkBottom >= divider.rect.yMin + .5f && inkTop <= divider.rect.yMax - .5f,
                $"Color section crosses the divider border: {label.text}; {inkBottom:F1}..{inkTop:F1}; {divider.rect}");
        }
        return "color title clears the first divider; 12 slider labels clear the stock-width tracks and handles; 3 section headings fit";
    }

    private static void CheckCaptionIconGap(Text label, RectTransform icon, bool iconOnLeft)
    {
        var issue = InspectCreationCaption(label);
        Require(issue == null && icon, "Caption and icon layout: " + issue + " / " + label.text);
        var ink = label.canvasRenderer.GetMesh().bounds;
        var row = (RectTransform)label.transform.parent;
        float left = row.InverseTransformPoint(label.rectTransform.TransformPoint(ink.min)).x;
        float right = row.InverseTransformPoint(label.rectTransform.TransformPoint(ink.max)).x;
        float iconEdge = row.InverseTransformPoint(icon.TransformPoint(iconOnLeft ? icon.rect.max : icon.rect.min)).x;
        Require(left >= row.rect.xMin && right <= row.rect.xMax
            && (iconOnLeft ? left >= iconEdge + 2f : right + 2f <= iconEdge),
            "Caption is outside the stock field or overlaps its icon: " + label.text);
    }

    private static Portal[] FindLocalPortals() => UnityEngine.Object.FindObjectsOfType<Portal>()
        .Where(portal => portal._scenePortal != null && portal.gameObject.scene == Player._mainPlayer.gameObject.scene)
        .OrderBy(portal => portal._scenePortal._subScene, StringComparer.Ordinal).ToArray();
}

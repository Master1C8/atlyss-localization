using System;
using System.Linq;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private ItemData auditWeapon;
    private ItemData auditStoredItem;
    private const string StorageQuestItem = "Epic Carrot";

    private string AuditItems(string command, MainMenuManager menu)
    {
        var player = Player._mainPlayer;
        Require(testPlayer && menu._mainMenuCondition == MainMenuCondition.In_Game && player
            && player.isServer && player.isLocalPlayer && !player._bufferingStatus
            && AtlyssNetworkManager._current._soloMode
            && player.gameObject.scene.name == "_zone00_sanctum",
            "Expected the disposable Sanctum fixture");
        var held = player._pInventory._heldItems;
        var storage = ItemStorageManager._current;
        var tabs = TabMenu._current;

        switch (command)
        {
            case "item-audit-seed":
                foreach (var itemName in new[] { StorageQuestItem, "Amberite Sword", "Bunpot" })
                {
                    var item = GameManager._current.Locate_Item(itemName);
                    Require(item && !held.Any(value => value._itemName == itemName),
                        "Expected an unoccupied disposable inventory entry for " + itemName);
                    if (itemName == StorageQuestItem)
                    {
                        var quest = item._scriptableQuest;
                        Require(quest && quest._questName == "Up and Over It" && quest._questLevel == 15
                            && !quest._autoFinishQuest, "The storage rejection fixture must have its stock quest association");
                        if (!player._pQuest.Check_HasQuest(quest))
                        {
                            // Seed the stock log entry directly on the disposable profile.
                            // This fixture exercises storage, independent of the quest giver's level gate.
                            player._pQuest.Accept_Quest(quest);
                        }
                        Require(player._pQuest.Check_HasQuest(quest),
                            "The disposable player must hold the stock quest before receiving its item");
                    }
                    if (!held.Any(value => value._itemName == itemName))
                        player._pInventory.Add_Item(new ItemData { _itemName = itemName, _quantity = 1 }, _autoStack: false);
                    Require(held.Any(value => value._itemName == itemName),
                        "The stock inventory did not retain the disposable fixture item " + itemName);
                }
                return "seeded three stock entries in the disposable inventory";
            case "item-audit-gear-open":
                ClearTooltip();
                OpenTab(3);
                tabs._itemCell.Init_InventoryTab(0);
                auditWeapon = held.Single(value => value._itemName == "Amberite Sword");
                frameItem = GameManager._current.Locate_Item(auditWeapon._itemName);
                Require(frameItem is ScriptableWeapon, "Expected the stock Amberite Sword");
                KeepItemTooltip(ToolTipManager._current);
                return "opened the stock equipment tooltip";
            case "item-audit-gear-settled":
                return Field<float>(ToolTipManager._current._equipToolTip, "_dataDisplayBuffer") >= .8f
                    ? "ready" : "pending";
            case "item-audit-gear-frame":
                var gear = ToolTipManager._current._equipToolTip;
                var weapon = frameItem as ScriptableWeapon;
                Require(weapon && gear._setItemData == auditWeapon && gear._toolTipMenuElement.isEnabled,
                    "Expected the selected stock equipment tooltip");
                var weaponType = weapon.weaponType;
                var expected = string.Format(SceneText("VNREVIVAL_TOOLTIP_WEAPON_TYPE"),
                    SceneText("WEAPON_TYPE_" + KeyUtil.Normalize(weaponType._weaponTypeClassTag)),
                    SceneText("DAMAGE_TYPE_" + KeyUtil.Normalize(weaponType._combatType.ToString())));
                var expectedName = SceneText("ITEM_AMBERITE_SWORD_NAME");
                var observedType = Field<Text>(gear, "_equipToolTipType").text;
                Require(gear._toolTipName.text.Contains(expectedName) && observedType == expected,
                    $"Equipment tooltip name {gear._toolTipName.text} / {expectedName}; "
                    + $"weapon caption {observedType} / {expected}; stock buffer {Field<float>(gear, "_dataDisplayBuffer"):F2}");
                Canvas.ForceUpdateCanvases();
                var typeLabel = Field<Text>(gear, "_equipToolTipType");
                foreach (var label in new[] { gear._toolTipName, gear._toolTipSubName, typeLabel }
                    .Concat(gear.GetComponentsInChildren<Text>().Where(text => text.name == "_text_compareEquip")))
                {
                    if (!label.isActiveAndEnabled || label.canvasRenderer.GetInheritedAlpha() <= .35f)
                        continue;
                    var box = label.rectTransform;
                    var panel = (RectTransform)box.parent;
                    bool header = panel.name == "_dolly_equipHeader";
                    if (header)
                        panel = (RectTransform)panel.parent;
                    var mesh = label.canvasRenderer.GetMesh();
                    Require(mesh && mesh.vertexCount > 0, "No painted equipment caption: " + label.name);
                    var canvas = label.canvas.rootCanvas;
                    var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    var ink = ScreenBounds(box, mesh.bounds.min, mesh.bounds.max, camera);
                    var backdrop = ScreenBounds(panel, panel.rect.min, panel.rect.max, camera);
                    Require(ink.xMin >= backdrop.xMin + 1f && ink.xMax <= backdrop.xMax - 1f,
                        $"Equipment caption crosses its panel: {label.name} {ink} vs {panel.name} {backdrop}; "
                            + $"effects={string.Join(",", label.GetComponents<BaseMeshEffect>().Select(effect => effect.GetType().Name))}");
                    if (header && panel.Find("_equip_iconBase") is RectTransform itemIcon)
                    {
                        var iconBounds = ScreenBounds(itemIcon, itemIcon.rect.min, itemIcon.rect.max, camera);
                        Require(ink.xMin > iconBounds.xMax + 1f,
                            $"Equipment header intersects the item icon: {label.name} {ink} vs {iconBounds}");
                    }
                    if (label == typeLabel)
                        foreach (var field in new[] { "_damageTypeIconParent", "_weaponTypeIconObject" })
                        {
                            var icon = Field<GameObject>(gear, field).transform as RectTransform;
                            if (!icon || !icon.gameObject.activeInHierarchy)
                                continue;
                            var iconBounds = ScreenBounds(icon, icon.rect.min, icon.rect.max, camera);
                            Require(!iconBounds.Overlaps(ink), $"Equipment type intersects {field}: {ink} vs {iconBounds}");
                        }
                }
                foreach (var (field, key) in new[] { ("_attackPowerTag", "ATTACK_POWER"), ("_maxStaminaTag", "MAX_STAMINA") })
                {
                    var stat = Field<Text>(gear, field);
                    Require(stat.isActiveAndEnabled && stat.text == SceneText("ITEM_STAT_DISPLAY_" + key),
                        "The stock equipment stat caption is missing: " + stat.text);
                    var row = (RectTransform)stat.transform.parent;
                    var mesh = stat.canvasRenderer.GetMesh();
                    Require(mesh && mesh.vertexCount > 0 && stat.fontSize >= 7,
                        "The equipment stat caption was reduced below its readable size: " + stat.text);
                    var count = row.Find(stat.name.Substring(0, stat.name.Length - 3) + "Counter") as RectTransform;
                    Require(count, "Expected the stock value beside " + stat.name);
                    var canvas = stat.canvas.rootCanvas;
                    var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    var statBox = stat.rectTransform;
                    var ink = ScreenBounds(statBox, mesh.bounds.min, mesh.bounds.max, camera);
                    var fieldBounds = ScreenBounds(statBox, statBox.rect.min, statBox.rect.max, camera);
                    var counter = ScreenBounds(count, count.rect.min, count.rect.max, camera);
                    Require(ink.xMin >= fieldBounds.xMin - 2f && ink.xMax + 1f <= counter.xMin && ink.yMin >= fieldBounds.yMin - 2f
                        && ink.yMax <= fieldBounds.yMax + 2f, "The equipment stat caption escapes its row: " + stat.text);
                }
                return AuditSurface("gear-tooltip", gear.transform, "localized name and weapon type");
            case "item-audit-storage-deposit":
                Require(storage && storage._isOpen && storage._selectedStorageTab == 7
                    && storage._storageListEntries.Count == 0 && auditStoredItem == null,
                    "Expected an empty eighth storage page for the disposable test item");
                tabs._itemCell.Init_InventoryTab(1);
                var inventoryEntry = AuditInventoryEntry(tabs, "Bunpot");
                auditStoredItem = inventoryEntry._itemData;
                inventoryEntry.Init_PutItemIntoStorage(0);
                Require(!held.Any(value => ReferenceEquals(value, auditStoredItem))
                    && storage._storageListEntries.Any(entry => ReferenceEquals(entry._itemData, auditStoredItem)),
                    "The stock transfer did not move the disposable stack into storage");
                return "deposited Bunpot through the stock storage action";
            case "item-audit-storage-deposit-frame":
                Require(storage._isOpen && storage._selectedStorageTab == 7 && auditStoredItem != null
                    && tabs._itemCell._currentTab == ItemType.CONSUMABLE
                    && storage._storageListEntries.Any(entry => entry.isActiveAndEnabled
                        && ReferenceEquals(entry._itemData, auditStoredItem)),
                    "Expected the deposited stack in storage");
                CheckStorageDialoguePunctuation();
                return AuditSurface("storage-deposit", storage.transform);
            case "item-audit-storage-withdraw":
                Require(storage._isOpen && storage._selectedStorageTab == 7 && auditStoredItem != null,
                    "Expected the test item on the verified storage page");
                var entry = storage._storageListEntries.Single(value => ReferenceEquals(value._itemData, auditStoredItem));
                int quantity = auditStoredItem._quantity;
                entry.Init_TakeItemFromStorage();
                Require(!storage._storageListEntries.Any(value => ReferenceEquals(value._itemData, auditStoredItem))
                    && held.Any(value => value._itemName == "Bunpot" && value._quantity == quantity),
                    "The stock action did not return the correct test quantity from storage");
                auditStoredItem = null;
                return "withdrew the same Bunpot quantity through the stock storage action";
            case "item-audit-storage-withdraw-frame":
                Require(storage._isOpen && storage._selectedStorageTab == 7 && auditStoredItem == null,
                    "Expected the stock storage window after the withdrawal");
                return AuditSurface("storage-withdraw", storage.transform);
            case "item-audit-storage-reject":
                Require(storage._isOpen && storage._selectedStorageTab == 7 && auditStoredItem == null,
                    "Expected the storage window without a pending fixture item");
                tabs._itemCell.Init_InventoryTab(2);
                var questItem = AuditInventoryEntry(tabs, StorageQuestItem);
                Require(questItem._scriptableItem._scriptableQuest, "Expected the original quest restriction");
                questItem.Init_PutItemIntoStorage(0);
                Require(held.Any(value => ReferenceEquals(value, questItem._itemData))
                    && !storage._storageListEntries.Any(value => ReferenceEquals(value._itemData, questItem._itemData)),
                    "Stock storage did not reject the restricted quest item");
                return "the stock storage rule rejected the quest item without transferring it";
            case "item-audit-storage-reject-frame":
                var prompt = ErrorPromptTextManager.current;
                var group = Field<CanvasGroup>(prompt, "errorPromptGroup");
                var promptLabel = Field<Text>(prompt, "errorPromptText");
                Require(group.alpha >= .65f && promptLabel.text == SceneText("VNREVIVAL_LITERAL_100665946_34"),
                    "Expected the localized stock storage rejection prompt: " + promptLabel.text);
                Canvas.ForceUpdateCanvases();
                string issue = InspectCreationCaption(promptLabel);
                Require(issue == null, "Storage error caption layout: " + issue);
                return AuditSurface("storage-rejection", group.transform, "authored error caption; bounds-ok");
            default:
                throw new ArgumentException("Unknown inventory or storage audit action");
        }
    }

    private static ItemListDataEntry AuditInventoryEntry(TabMenu tabs, string name)
    {
        return tabs._itemCell.GetComponentsInChildren<ItemListDataEntry>(true).Single(entry =>
            entry._entryType == ItemListEntryType.INVENTORY && entry._scriptableItem && entry._scriptableItem._itemName == name);
    }

    private static void CheckStorageDialoguePunctuation()
    {
        var locale = LanguageManager.CurrentLanguage.info.code;
        if (locale != "ja-vnrevival" && locale != "ko-vnrevival"
            && locale != "zh-vnrevival" && locale != "zh-TW-vnrevival")
            return;
        var label = Field<Text>(DialogManager._current, "_dialogTextField");
        Require(label && label.isActiveAndEnabled && label.canvasRenderer.GetInheritedAlpha() > .35f
            && !string.IsNullOrWhiteSpace(label.text), "Expected Spike's visible storage dialogue");
        string logical = label.text;
        var adapter = HarmonyLib.AccessTools.TypeByName("VNRevival.Atlyss.RightToLeftText");
        var format = HarmonyLib.AccessTools.DeclaredMethod(adapter, "KeepDialoguePunctuationTogether");
        var display = (string)format.Invoke(null, new object[] { label, logical }) ?? logical;
        var generator = new TextGenerator();
        Require(generator.Populate(display, label.GetGenerationSettings(label.rectTransform.rect.size)),
            "Could not lay out Spike's dialogue text");
        const string Closing = "、。，．！？：；）］｝〉》」』】〕〗〙〛….,!?)]}";
        foreach (var line in generator.lines.Skip(1))
            Require(line.startCharIdx >= display.Length || Closing.IndexOf(display[line.startCharIdx]) < 0,
                "Storage dialogue wraps before closing punctuation: " + display);
        Canvas.ForceUpdateCanvases();
        Require(label.text == logical, "The rendered line break must preserve the typewriter source string");
    }
}

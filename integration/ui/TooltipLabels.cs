using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class TooltipLabels
    {
        private static FieldInfo currentMenu, menuOpen, selectedCell, itemCell;
        private static FieldInfo currentGame, statLogics, currencyName, mainPlayer;
        private static FieldInfo weaponType, weaponTag, combatType;
        private static FieldInfo itemFields, itemType, gambleItem, skillFields, skillDamage, cellEnabled;
        private static PriceFields itemPrice, gearPrice;

        internal static void Register(Harmony harmony)
        {
            FieldInfo Field(string type, string name) => AccessTools.Field(AccessTools.TypeByName(type), name);
            currentMenu = Field("TabMenu", "_current");
            menuOpen = Field("TabMenu", "_isOpen");
            selectedCell = Field("TabMenu", "_selectedMenuCell");
            itemCell = Field("TabMenu", "_itemCell");
            currentGame = Field("GameManager", "_current");
            statLogics = Field("GameManager", "_statLogics");
            currencyName = AccessTools.Field(statLogics.FieldType, "_currencyName");
            mainPlayer = Field("Player", "_mainPlayer");
            weaponType = Field("ScriptableWeapon", "weaponType");
            weaponTag = AccessTools.Field(weaponType.FieldType, "_weaponTypeClassTag");
            combatType = AccessTools.Field(weaponType.FieldType, "_combatType");
            itemFields = Field("ItemToolTip", "_scriptItem");
            itemType = AccessTools.Field(itemFields.FieldType, "_itemType");
            gambleItem = Field("ItemToolTip", "_isGambleItem");
            skillFields = Field("SkillToolTip", "_scriptSkill");
            skillDamage = AccessTools.Field(skillFields.FieldType, "_skillDamageType");
            cellEnabled = Field("MenuElement", "isEnabled");
            itemPrice = new PriceFields(AccessTools.TypeByName("ItemToolTip"));
            gearPrice = new PriceFields(AccessTools.TypeByName("EquipToolTip"));
            void Patch(string type, string method, string postfix)
            {
                harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName(type), method),
                    postfix: new HarmonyMethod(typeof(TooltipLabels), postfix)
                    { after = new[] { "org.sallys-workshop.localyssation" } });
            }
            if (LocalyssationBuild.IsDesperaskiCompatibility)
            {
                var replacer = typeof(KeyUtil).Assembly.GetType("Localyssation.Patches.ReplaceText.RTReplacer");
                var itemOverlay = AccessTools.DeclaredMethod(replacer, "ItemToolTip_Apply_ItemStats",
                    new[] { itemFields.DeclaringType });
                harmony.Patch(itemOverlay, prefix: new HarmonyMethod(typeof(TooltipLabels), nameof(KeepMysteryItemHidden)));
            }
            Patch("ItemToolTip", "Apply_ItemStats", nameof(ItemStats));
            Patch("EquipToolTip", "Update", nameof(GearPrice));
            Patch("EquipToolTip", "Apply_EquipStats", nameof(WeaponType));
            Patch("SkillToolTip", "Apply_SkillStats", nameof(SkillType));
            Patch("EnchanterManager", "Handle_EnchanterBehavior", nameof(EnchantPrice));
        }

        private sealed class PriceFields
        {
            internal readonly FieldInfo Label, Tab, SpecialCurrency, Value;

            internal PriceFields(Type type)
            {
                Label = AccessTools.Field(type, "_vendorValueCounter");
                Tab = AccessTools.Field(type, "_vendorValueTab");
                SpecialCurrency = AccessTools.Field(type, "_specialCurrencyItem");
                Value = AccessTools.Field(type, "_vendorValue");
            }
        }

        private static bool Alive(object value) => value is UnityEngine.Object obj && obj;

        private static bool IsLocalizedMysteryItem(bool isGambleItem) =>
            isGambleItem && StaticTextPlugin.UsesPackLocale(LanguageManager.CurrentLanguage);

        private static bool KeepMysteryItemHidden(object __0) =>
            // The loader's ordinary-item overlay reads the hidden asset and can call Replace with an empty description.
            !IsLocalizedMysteryItem((bool)gambleItem.GetValue(__0));

        private static void ItemStats(object __instance, int ____setItemQuantity, bool ____isGambleItem,
            Text ____toolTipName, Text ____toolTipSubName, Text ____toolTipDescription, Text ____itemToolTipType)
        {
            var item = itemFields.GetValue(__instance);
            if (!Alive(item))
                return;
            DisplayPrice(__instance, itemPrice, ____setItemQuantity, "VNREVIVAL_ITEM_VENDOR_PRICE");
            if (!IsLocalizedMysteryItem(____isGambleItem))
                return;

            Display(____toolTipName, "ITEM_TOOLTIP_GAMBLE_ITEM_NAME");
            Display(____toolTipSubName, "ITEM_TOOLTIP_GAMBLE_ITEM_RARITY");
            Display(____toolTipDescription, "ITEM_TOOLTIP_GAMBLE_ITEM_DESCRIPTION");
            Display(____itemToolTipType, "ITEM_TOOLTIP_TYPE_" + KeyUtil.Normalize(itemType.GetValue(item).ToString()));
        }

        private static void GearPrice(object __instance)
        {
            var menu = currentMenu.GetValue(null);
            if (Alive(menu) && (bool)menuOpen.GetValue(menu)
                && ReferenceEquals(selectedCell.GetValue(menu), itemCell.GetValue(menu)))
                DisplayPrice(__instance, gearPrice, 1, "VNREVIVAL_GEAR_VENDOR_PRICE");
        }

        private static void DisplayPrice(object tooltip, PriceFields fields, int quantity, string key)
        {
            if (!(fields.Tab.GetValue(tooltip) is UnityEngine.GameObject tab) || !tab || !tab.activeSelf
                || Alive(fields.SpecialCurrency.GetValue(tooltip)))
                return;
            int each = (int)fields.Value.GetValue(tooltip);
            int total = quantity <= 1 ? each : unchecked(each * quantity);
            DisplayCurrency(fields.Label.GetValue(tooltip) as Text,
                quantity <= 1 ? key : key + "_MULTIPLE", total, each);
        }

        private static void WeaponType(object __0, object __1, bool ____isGambleItem, Text ____equipToolTipType,
            GameObject ____damageTypeIconParent, GameObject ____weaponTypeIconObject)
        {
            // The loader refreshes this caption even when the stock tooltip paint is throttled.
            if (!Alive(__0) || __1 == null || ____isGambleItem || !weaponType.DeclaringType.IsInstanceOfType(__0))
                return;
            var type = weaponType.GetValue(__0);
            if (Alive(type) && weaponTag.GetValue(type) is string name && name.Length > 0)
            {
                Display(____equipToolTipType, "VNREVIVAL_TOOLTIP_WEAPON_TYPE", Translate("WEAPON_TYPE_", name),
                    Translate("DAMAGE_TYPE_", combatType.GetValue(type).ToString()));
                ScreenTextLayout.FitEquipmentType(____equipToolTipType,
                    ____damageTypeIconParent ? ____damageTypeIconParent.transform as RectTransform : null,
                    ____weaponTypeIconObject ? ____weaponTypeIconObject.transform as RectTransform : null);
            }
        }

        private static void SkillType(object __instance, UnityEngine.GameObject ____skillScaleTypeTabObject,
            Text ____scaleTypeText)
        {
            var skill = skillFields.GetValue(__instance);
            if (Alive(mainPlayer.GetValue(null)) && Alive(skill) && ____skillScaleTypeTabObject
                && ____skillScaleTypeTabObject.activeSelf)
                Display(____scaleTypeText, "VNREVIVAL_TOOLTIP_SKILL_TYPE",
                    Translate("DAMAGE_TYPE_", skillDamage.GetValue(skill).ToString()));
        }

        private static void EnchantPrice(bool ____isOpen, int ____setEnchantPrice,
            object ____currencyPriceCell, object ____tradeItemPriceCell,
            Text ____currencyPriceText, Text ____tradeItemPriceText)
        {
            if (!____isOpen)
                return;
            if (Alive(____currencyPriceCell) && (bool)cellEnabled.GetValue(____currencyPriceCell))
                DisplayCurrency(____currencyPriceText, "VNREVIVAL_ENCHANT_CURRENCY_PRICE", ____setEnchantPrice);
            if (Alive(____tradeItemPriceCell) && (bool)cellEnabled.GetValue(____tradeItemPriceCell)
                && ____tradeItemPriceText
                && TryTradePrice(____tradeItemPriceText.text, out var owned, out var required, out var item))
                Display(____tradeItemPriceText, "VNREVIVAL_ENCHANT_TRADE_PRICE", owned, required, item);
        }

        internal static bool TryTradePrice(string value, out string owned, out string required, out string item)
        {
            owned = required = item = null;
            if (string.IsNullOrEmpty(value))
                return false;
            int slash = value.IndexOf('/');
            int space = value.IndexOf(' ');
            if (slash <= 0 || space <= slash + 1 || space == value.Length - 1)
                return false;
            var first = value.Substring(0, slash);
            var second = value.Substring(slash + 1, space - slash - 1);
            if (!int.TryParse(first, NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out _)
                || !int.TryParse(second, NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out _))
                return false;
            owned = first;
            required = second;
            item = value.Substring(space + 1);
            return true;
        }

        private static void DisplayCurrency(Text label, string key, int total, int each = 0)
        {
            var manager = currentGame.GetValue(null);
            if (!Alive(manager) || !(currencyName.GetValue(statLogics.GetValue(manager)) is string currency)
                || currency.Length == 0)
                return;
            string unit = CurrencyDisplay.CountedName(LanguageManager.CurrentLanguage, currency, total);
            Display(label, key, total, unit, each);
        }

        private static string Translate(string prefix, string stock)
        {
            var key = prefix + KeyUtil.Normalize(stock);
            return LanguageManager.CurrentLanguage?.TryGetString(key, out var value) == true ? value : stock;
        }

        private static void Display(Text label, string key, params object[] arguments)
        {
            if (label && LanguageManager.CurrentLanguage?.TryGetString(key, out var format) == true)
                label.text = Format(label.text, format, arguments);
        }

        internal static string Format(string stock, string format, params object[] arguments)
        {
            try
            {
                return string.Format(format, arguments);
            }
            catch (FormatException)
            {
                return stock;
            }
        }
    }
}

using System;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using TMPro;
using UnityEngine;

namespace VNRevival.Atlyss
{
    internal static class CurrencyDropFormats
    {
        private static FieldInfo itemObjectField;
        private static FieldInfo amountField;
        private static FieldInfo labelField;

        internal static void Register(Harmony harmony)
        {
            var type = AccessTools.TypeByName("ItemObjectVisual");
            var method = AccessTools.DeclaredMethod(type, "Apply_ItemObjectVisual");
            itemObjectField = AccessTools.Field(type, "_itemObject");
            amountField = AccessTools.Field(itemObjectField.FieldType, "_currencyDropAmount");
            labelField = AccessTools.Field(type, "_itemNametagTextMesh");
            var display = new HarmonyMethod(typeof(CurrencyDropFormats), nameof(Display))
            {
                after = new[] { "org.sallys-workshop.localyssation" },
            };
            harmony.Patch(method, postfix: display);
        }

        private static void Display(object __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            var code = language?.info.code;
            const string packSuffix = "-vnrevival";
            if (code == null || !code.EndsWith(packSuffix, StringComparison.Ordinal)
                || !(itemObjectField.GetValue(__instance) is UnityEngine.Object itemObject) || !itemObject
                || !(amountField.GetValue(itemObject) is int amount) || amount <= 0
                || !(labelField.GetValue(__instance) is TextMeshPro label) || !label)
                return;
            var locale = code.Substring(0, code.Length - packSuffix.Length);
            label.text = Render(amount, locale, label.text,
                key => language.TryGetString(key, out var text) ? text : null);
        }

        internal static string Render(int amount, string locale, string stock, Func<string, string> translate)
        {
            var format = translate("VNREVIVAL_CROWN_COUNT_" + Variant(amount, locale));
            if (format == null)
                return stock;
            try
            {
                return string.Format(format, amount.ToString("n0"));
            }
            catch (FormatException)
            {
                return stock;
            }
        }

        internal static int Variant(int amount, string locale)
        {
            int last = amount % 10;
            int lastTwo = amount % 100;
            bool fewSlavic = last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14);
            switch (locale)
            {
                case "ru":
                case "uk":
                case "sr":
                    return last == 1 && lastTwo != 11 ? 1 : (fewSlavic ? 2 : 3);
                case "pl":
                    return amount == 1 ? 1 : (fewSlavic ? 2 : 3);
                case "cs":
                    return amount == 1 ? 1 : (amount >= 2 && amount <= 4 ? 2 : 3);
                case "ro":
                    return amount == 1 ? 1 : (amount == 0 || lastTwo >= 1 && lastTwo <= 19 ? 2 : 3);
                default:
                    return amount == 1 ? 1 : 2;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class EquipmentBonusText
    {
        private const string Loader = "org.sallys-workshop.localyssation";
        private const string Opening = "<color=lime>Equip: ";
        private const string Closing = "</color>";
        private const string Duration = "<color=yellow> Lasts for <color=yellow>";
        private const string DurationEnd = " sec.</color></color>";

        [Serializable]
        internal sealed class Row
        {
            public string stock = null;
            public string key = null;
        }

        private sealed class Capture
        {
            public Text Label;
            public string Original;
            public string Bonuses;
        }

        private static Dictionary<string, string> keys;
        private static Type armorType;
        private static FieldInfo descriptionField;
        private static FieldInfo labelField;
        private static FieldInfo gambleField;

        internal static void Register(Harmony harmony, Row[] rows, Action<string> warn)
        {
            var tooltip = AccessTools.TypeByName("EquipToolTip");
            var equipment = AccessTools.TypeByName("ScriptableEquipment");
            var method = AccessTools.DeclaredMethod(tooltip, "Apply_EquipStats",
                new[] { equipment, AccessTools.TypeByName("ItemData") });
            var upstream = method == null ? null : Harmony.GetPatchInfo(method)?.Postfixes
                .FirstOrDefault(patch => patch.owner == Loader && patch.PatchMethod.Name == "EquipToolTip_Apply_EquipStats");
            if (upstream == null)
            {
                warn("The expected Localyssation equipment description postfix is absent.");
                return;
            }
            armorType = AccessTools.TypeByName("ScriptableArmor");
            descriptionField = AccessTools.Field(equipment, "_itemDescription");
            labelField = AccessTools.Field(tooltip, "_toolTipDescription");
            gambleField = AccessTools.Field(tooltip, "_isGambleItem");
            keys = rows.ToDictionary(row => row.stock, row => row.key, StringComparer.Ordinal);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(EquipmentBonusText), nameof(Begin)),
                postfix: new HarmonyMethod(typeof(EquipmentBonusText), nameof(ReadStock)) { before = new[] { Loader } });
            harmony.Patch(method,
                postfix: new HarmonyMethod(typeof(EquipmentBonusText), nameof(Restore)) { after = new[] { Loader } });
        }

        internal static void Clear() => keys = null;

        private static void Begin(out Capture __state) => __state = new Capture();

        private static void ReadStock(object __instance, object __0, Capture __state)
        {
            var language = LanguageManager.CurrentLanguage;
            if (__state == null || language == null || keys == null || !armorType.IsInstanceOfType(__0)
                || (bool)gambleField.GetValue(__instance) || !(labelField.GetValue(__instance) is Text label))
                return;
            var stock = label.text;
            var description = (string)descriptionField.GetValue(__0);
            var bonuses = TranslateBonuses(stock, description, keys,
                key => language.TryGetString(key, out var text) ? text : null);
            if (bonuses != null)
            {
                __state.Label = label;
                __state.Original = stock;
                __state.Bonuses = bonuses;
            }
        }

        private static void Restore(Capture __state)
        {
            if (__state?.Label && __state.Label.text != __state.Original)
                __state.Label.text = string.IsNullOrEmpty(__state.Label.text)
                    ? __state.Bonuses : __state.Bonuses + "\n\n" + __state.Label.text;
        }

        internal static string TranslateBonuses(string stock, string description, IDictionary<string, string> lookup,
            Func<string, string> translate)
        {
            if (string.IsNullOrEmpty(stock))
                return null;
            if (!string.IsNullOrEmpty(description))
            {
                var suffix = "\n\n" + description;
                if (!stock.EndsWith(suffix, StringComparison.Ordinal))
                    return null;
                stock = stock.Substring(0, stock.Length - suffix.Length);
            }

            var lines = stock.Split('\n');
            bool matched = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (!line.StartsWith(Opening, StringComparison.Ordinal) || !line.EndsWith(Closing, StringComparison.Ordinal))
                    continue;
                var content = line.Substring(Opening.Length, line.Length - Opening.Length - Closing.Length);
                var duration = content.IndexOf(Duration, StringComparison.Ordinal);
                var descriptor = duration < 0 ? content : content.Substring(0, duration);
                if (!lookup.TryGetValue(descriptor, out var key) || !(translate(key) is string target))
                    continue;
                var opening = translate("VNREVIVAL_EQUIPMENT_BONUS_PREFIX") ?? Opening;
                lines[i] = opening + target + (duration < 0 ? "" : TranslateDuration(content.Substring(duration), translate)) + Closing;
                matched = true;
            }
            return matched ? string.Join("\n", lines) : null;
        }

        private static string TranslateDuration(string stock, Func<string, string> translate)
        {
            var length = stock.Length - Duration.Length - DurationEnd.Length;
            if (length <= 0 || !stock.EndsWith(DurationEnd, StringComparison.Ordinal))
                return stock;
            var number = stock.Substring(Duration.Length, length);
            var format = translate("VNREVIVAL_EQUIPMENT_BONUS_DURATION");
            if (!number.All(char.IsDigit) || format == null)
                return stock;
            try
            {
                return string.Format(format, number);
            }
            catch (FormatException)
            {
                return stock;
            }
        }
    }
}

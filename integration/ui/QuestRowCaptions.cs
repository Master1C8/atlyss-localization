using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class QuestRowCaptions
    {
        [Serializable]
        internal sealed class Row
        {
            public string surface = null;
            public string key = null;
            public string stock = null;
            public string suffixPrefix = null;
            public bool suffixOnly = false;
        }

        private sealed class Capture
        {
            public Text Label;
            public string Text;
            public bool IsJournalSlot;
        }

        private static FieldInfo entryQuest;
        private static FieldInfo entryLabel;
        private static FieldInfo slotQuest;
        private static FieldInfo slotLabel;
        private static FieldInfo questName;
        private static FieldInfo questLevel;
        private static Dictionary<string, Row[]> formats;

        internal static void Register(Harmony harmony, Row[] rows)
        {
            var entry = AccessTools.TypeByName("QuestListDataEntry");
            var slot = AccessTools.TypeByName("QuestMenuCellSlot");
            var quest = AccessTools.TypeByName("ScriptableQuest");
            entryQuest = AccessTools.Field(entry, "_scriptableQuest");
            entryLabel = AccessTools.Field(entry, "_dataNameText");
            slotQuest = AccessTools.Field(slot, "_scriptQuest");
            slotLabel = AccessTools.Field(slot, "_slotTag");
            questName = AccessTools.Field(quest, "_questName");
            questLevel = AccessTools.Field(quest, "_questLevel");
            formats = rows.GroupBy(row => row.surface).ToDictionary(group => group.Key, group => group.ToArray());
            Patch(entry, nameof(ReadEntry));
            Patch(slot, nameof(ReadSlot));

            void Patch(Type type, string read)
            {
                const string loader = "org.sallys-workshop.localyssation";
                var method = AccessTools.DeclaredMethod(type, "Update", Type.EmptyTypes);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(QuestRowCaptions), nameof(Begin)),
                    postfix: new HarmonyMethod(typeof(QuestRowCaptions), read) { before = new[] { loader } });
                harmony.Patch(method,
                    postfix: new HarmonyMethod(typeof(QuestRowCaptions), nameof(Restore)) { after = new[] { loader } });
            }
        }

        internal static void Clear() => formats = null;

        private static void Begin(out Capture __state) => __state = null;

        private static void ReadEntry(object __instance, ref Capture __state) =>
            __state = Read(__instance, entryQuest, entryLabel, "list");

        private static void ReadSlot(object __instance, ref Capture __state) =>
            __state = Read(__instance, slotQuest, slotLabel, "log");

        private static Capture Read(object instance, FieldInfo questField, FieldInfo labelField, string surface)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language == null || formats == null || !formats.TryGetValue(surface, out var rows)
                || !(questField.GetValue(instance) is UnityEngine.Object quest) || !quest
                || !(labelField.GetValue(instance) is Text label) || !label
                || !(questName.GetValue(quest) is string name) || string.IsNullOrEmpty(name)
                || !language.TryGetString("QUEST_" + KeyUtil.Normalize(name) + "_NAME", out var localizedName))
                return null;
            var translated = Render(label.text, name, localizedName, (int)questLevel.GetValue(quest), rows,
                key => language.TryGetString(key, out var value) ? value : null);
            return translated == null ? null : new Capture
            {
                Label = label,
                Text = translated,
                IsJournalSlot = surface == "log",
            };
        }

        private static void Restore(Capture __state)
        {
            if (__state?.Label)
            {
                var label = __state.Label;
                label.text = __state.Text;
                if (__state.IsJournalSlot)
                    ScreenTextLayout.FitQuestSlot(label);
            }
        }

        internal static string Render(string current, string stockQuest, string localizedQuest, int level,
            IEnumerable<Row> rows, Func<string, string> translate)
        {
            foreach (var row in rows)
            {
                if (current != Format(row.stock, stockQuest))
                    continue;
                var target = translate(row.key);
                if (target == null)
                    return null;
                try
                {
                    return Format(target, localizedQuest);
                }
                catch (FormatException)
                {
                    return null;
                }

                string Format(string value, string title) => row.suffixOnly
                    ? row.suffixPrefix + title + value : string.Format(value, title, level);
            }
            return null;
        }
    }
}

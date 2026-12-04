using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class QuestTriggerLabels
    {
        [Serializable]
        internal sealed class Row
        {
            public string tag = null;
            public string prefix = null;
            public string suffix = null;
            public string key = null;
            public string quest = null;
            public int required = 0;
        }

        private static FieldInfo tagField;
        private static FieldInfo prefixField;
        private static FieldInfo suffixField;
        private static Dictionary<(string, string, string), TranslationKey> aliases;
        private static Dictionary<string, Row> notes;
        private static FieldInfo progressField;
        private static FieldInfo questField;

        internal static void Register(Harmony harmony, Row[] rows)
        {
            var type = AccessTools.TypeByName("QuestTriggerRequirement");
            var method = AccessTools.DeclaredMethod(typeof(KeyUtil), "GetForAsset", new[] { type });
            var constructor = AccessTools.Constructor(typeof(TranslationKey), new[] { typeof(string) });
            if (method == null || constructor == null)
                throw new MissingMethodException("Localyssation quest trigger key API");
            tagField = AccessTools.Field(type, "_questTriggerTag");
            prefixField = AccessTools.Field(type, "_prefix");
            suffixField = AccessTools.Field(type, "_suffix");
            aliases = rows.ToDictionary(row => (row.tag, row.prefix, row.suffix),
                row => (TranslationKey)constructor.Invoke(new object[] { row.key }));
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(QuestTriggerLabels), nameof(Resolve)));

            var playerQuesting = AccessTools.TypeByName("PlayerQuesting");
            var note = AccessTools.DeclaredMethod(playerQuesting, "Apply_QuestProgressNote",
                new[] { typeof(string), typeof(int) });
            progressField = AccessTools.Field(playerQuesting, "_questProgressData");
            questField = AccessTools.Field(AccessTools.TypeByName("QuestProgressStruct"), "_questTag");
            if (note == null || progressField == null || questField == null)
                throw new MissingMethodException("ATLYSS quest progress note API");
            notes = rows.Where(row => !string.IsNullOrEmpty(row.quest))
                .ToDictionary(row => row.quest, StringComparer.Ordinal);
            harmony.Patch(note, prefix: new HarmonyMethod(typeof(QuestTriggerLabels), nameof(ResolveNote)));
        }

        internal static void Clear()
        {
            aliases = null;
            notes = null;
        }

        private static void Resolve(object __0, ref TranslationKey __result)
        {
            var language = LanguageManager.CurrentLanguage;
            if (__0 == null || language == null || aliases == null)
                return;
            var identity = ((string)tagField.GetValue(__0), (string)prefixField.GetValue(__0),
                (string)suffixField.GetValue(__0));
            if (aliases.TryGetValue(identity, out var scoped)
                && HasLabels(scoped.key, key => language.TryGetString(key, out _)))
                __result = scoped;
        }

        internal static string KeyFor(object requirement, Language language)
        {
            var identity = ((string)tagField.GetValue(requirement), (string)prefixField.GetValue(requirement),
                (string)suffixField.GetValue(requirement));
            if (aliases != null && aliases.TryGetValue(identity, out var scoped)
                && HasLabels(scoped.key, key => language.TryGetString(key, out _)))
                return scoped.key;
            return "QUEST_TRIGGER_" + KeyUtil.Normalize(identity.Item1);
        }

        internal static bool HasLabels(string key, Func<string, bool> contains) =>
            contains(key + "_PREFIX") && contains(key + "_SUFFIX");

        private static void ResolveNote(object __instance, ref string __0, int __1)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language == null || notes == null || !(progressField.GetValue(__instance) is IList progress)
                || __1 < 0 || __1 >= progress.Count || progress[__1] == null)
                return;
            if (questField.GetValue(progress[__1]) is string quest && notes.TryGetValue(quest, out var row))
                __0 = RenderNote(__0, row, key => language.TryGetString(key, out var value) ? value : null,
                    Localyssation.Localyssation.GetString("FORMAT_QUEST_PROGRESS"));
        }

        internal static string RenderNote(string stock, Row row, Func<string, string> translate,
            string progressFormat = "{0}: ({1} / {2})")
        {
            if (row.required != 1)
                return stock;
            const string stockFormat = "{0}: ({1} / {2})";
            var stockLabel = row.prefix + " " + row.suffix;
            if (stock != QuestCreepFormats.Render(stockFormat, stockLabel, 1, 1)
                && stock != QuestCreepFormats.Render(progressFormat, stockLabel, 1, 1))
                return stock;
            var prefix = translate(row.key + "_PREFIX");
            var suffix = translate(row.key + "_SUFFIX");
            return prefix != null && suffix != null
                ? QuestCreepFormats.Render(progressFormat, prefix + " " + suffix, 1, 1) ?? stock : stock;
        }
    }
}

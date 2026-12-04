using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Localyssation.LanguageModule;

namespace VNRevival.Atlyss
{
    internal static class TutorialMessages
    {
        [Serializable]
        internal sealed class Format
        {
            public string tag = null;
            public string key = null;
            public string[] segments = null;
        }

        private static Dictionary<string, Format> formats;

        internal static void Register(Harmony harmony, Format[] rows)
        {
            formats = rows.ToDictionary(row => row.tag, StringComparer.Ordinal);
            var method = AccessTools.DeclaredMethod(AccessTools.TypeByName("TutorialManager"),
                "Init_TutorialMessage", new[] { typeof(string), typeof(string) });
            if (method == null)
                throw new MissingMethodException("TutorialManager.Init_TutorialMessage(string, string)");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(TutorialMessages), nameof(Display)));
        }

        internal static void Clear() => formats = null;

        private static void Display(ref string __0, string __1)
        {
            var language = LanguageManager.CurrentLanguage;
            if (__0 != null && __1 != null && language != null && formats != null && formats.TryGetValue(__1, out var row)
                && language.TryGetString(row.key, out var translated))
                __0 = Render(__0, row.segments, translated);
        }

        internal static string Render(string original, string[] segments, string target)
        {
            if (segments.Length == 1)
                return original == segments[0] ? target : original;
            if (!original.StartsWith(segments[0], StringComparison.Ordinal))
                return original;

            var values = new object[segments.Length - 1];
            var start = segments[0].Length;
            for (var i = 1; i < segments.Length; i++)
            {
                var next = original.IndexOf(segments[i], start, StringComparison.Ordinal);
                if (next <= start)
                    return original;
                var value = original.Substring(start, next - start);
                if (value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
                    return original;
                values[i - 1] = value;
                start = next + segments[i].Length;
            }
            if (start != original.Length)
                return original;
            try
            {
                return string.Format(target, values);
            }
            catch (FormatException)
            {
                return original;
            }
        }
    }
}

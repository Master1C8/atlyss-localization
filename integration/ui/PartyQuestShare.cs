using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class PartyQuestShare
    {
        [Serializable]
        internal sealed class Row
        {
            public string prefix = null;
            public string separator = null;
            public string suffix = null;
            public string key = null;
        }

        private static Row[] formats;

        internal static void Register(Harmony harmony, Row[] rows)
        {
            var method = AccessTools.DeclaredMethod(AccessTools.TypeByName("PlayerQuesting"),
                "UserCode_Target_RecieveQuestShare__String", new[] { typeof(string) });
            if (method == null || Harmony.GetPatchInfo(method)?.Transpilers.Any() == true)
                return;
            formats = rows;
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(PartyQuestShare), nameof(Transpile)));
        }

        internal static void Clear() => formats = null;

        private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var chat = AccessTools.DeclaredMethod(AccessTools.TypeByName("ChatBehaviour"), "New_ChatMessage",
                new[] { typeof(string) });
            var targets = new List<int>();
            var literals = new List<string>();
            for (var i = 0; i + 1 < code.Count; i++)
            {
                if (code[i].opcode == OpCodes.Ldstr)
                    literals.Add(code[i].operand as string);
                if (!Equals(code[i + 1].operand, chat))
                    continue;
                if (!Equals(code[i].operand, concat) || targets.Count >= formats.Length)
                    return code;
                var row = formats[targets.Count];
                if (!literals.SequenceEqual(new[] { row.prefix, row.separator, row.suffix }))
                    return code;
                literals.Clear();
                targets.Add(i);
            }
            if (targets.Count != formats.Length || literals.Count != 0)
                return code;
            var display = AccessTools.Method(typeof(PartyQuestShare), nameof(Display));
            foreach (var i in targets)
                code[i].operand = display;
            return code;
        }

        private static string Display(string[] parts)
        {
            var language = LanguageManager.CurrentLanguage;
            return language == null || formats == null ? string.Concat(parts)
                : Render(parts, formats, key => language.TryGetString(key, out var text) ? text : null);
        }

        internal static string Render(string[] parts, IEnumerable<Row> rows, Func<string, string> translate)
        {
            if (parts.Length == 5 && !string.IsNullOrEmpty(parts[3]))
            {
                var row = rows.FirstOrDefault(format =>
                    format.prefix == parts[0] && format.separator == parts[2] && format.suffix == parts[4]);
                if (row != null)
                {
                    var title = translate("QUEST_" + KeyUtil.Normalize(parts[3]) + "_NAME");
                    var template = translate(row.key);
                    if (title != null && template != null)
                    {
                        try
                        {
                            return string.Format(template, parts[1], title);
                        }
                        catch (FormatException) { }
                    }
                }
            }
            return string.Concat(parts);
        }
    }
}

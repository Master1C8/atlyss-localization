using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class SkillTooltipFormats
    {
        private const string LoaderId = "org.sallys-workshop.localyssation";
        private const string LoaderSha = "02c65c25229eecc33aff4c59a0b38fd225caf08c08b24f7d14aec0eb8df89b56";
        private const string LoaderType = "Localyssation.Patches.ReplaceText.SkillToolTip_Apply_SkillDescriptorInfo";

        [Serializable]
        internal sealed class Row
        {
            public string key = null;
            public string macro = null;
            public string stock = null;
            public string requirement = null;
            public string field = null;
            public string prefix = null;
            public string suffix = null;
            public string conditionSeparator = null;
        }

        private static Dictionary<(string, string), string> macros;
        private static Dictionary<string, string> requirements;
        private static Dictionary<string, Row> keyboard;
        private static MethodInfo convertKey;
        private static Row condition;

        internal static void Register(Harmony harmony, Row[] rows, Action<string> warn)
        {
            var assembly = typeof(KeyUtil).Assembly;
            using (var stream = File.OpenRead(assembly.Location))
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != LoaderSha)
                {
                    warn("Additional skill tooltip formats require the pinned Localyssation 2.4.4 DLL.");
                    return;
                }
            var owner = assembly.GetType(LoaderType);
            var target = AccessTools.DeclaredMethod(AccessTools.TypeByName("SkillToolTip"),
                "<Apply_SkillDescriptorInfo>g__Init_TermMacros|23_0");
            if (owner == null || target == null || Harmony.GetPatchInfo(target)?.Transpilers
                    .Any(patch => patch.owner == LoaderId && patch.PatchMethod.DeclaringType == owner) != true)
            {
                warn("The pinned skill tooltip transpiler is absent.");
                return;
            }
            var macro = AccessTools.DeclaredMethod(owner, "AlterSkillDescription", new[] { typeof(string), typeof(string) });
            var weapon = AccessTools.DeclaredMethod(owner, "<PatchWeaponRequirement>g__Localize|4_1",
                new[] { AccessTools.TypeByName("SkillToolTipRequirement") });
            convertKey = AccessTools.DeclaredMethod(AccessTools.TypeByName("InputControlManager"),
                "Convert_KeyCodeName", new[] { typeof(string) });
            if (macro == null || weapon == null || convertKey == null)
            {
                warn("The expected skill tooltip format methods are absent.");
                return;
            }
            macros = rows.Where(row => !string.IsNullOrEmpty(row.macro))
                .ToDictionary(row => (row.macro, row.stock), row => row.key);
            requirements = rows.Where(row => !string.IsNullOrEmpty(row.requirement))
                .ToDictionary(row => row.requirement, row => row.key, StringComparer.Ordinal);
            keyboard = rows.Where(row => !string.IsNullOrEmpty(row.field))
                .ToDictionary(row => row.field, StringComparer.Ordinal);
            condition = rows.SingleOrDefault(row => !string.IsNullOrEmpty(row.conditionSeparator));
            harmony.Patch(macro, prefix: new HarmonyMethod(typeof(SkillTooltipFormats), nameof(ResolveMacro)));
            harmony.Patch(weapon, prefix: new HarmonyMethod(typeof(SkillTooltipFormats), nameof(ResolveRequirement)));
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(SkillTooltipFormats), nameof(TranspileKeyboard))
                { after = new[] { LoaderId } });
        }

        internal static void Clear()
        {
            macros = null;
            requirements = null;
            keyboard = null;
            condition = null;
        }

        private static string Translate(string key)
        {
            var language = LanguageManager.CurrentLanguage;
            return language != null && language.TryGetString(key, out var text) ? text : null;
        }

        private static bool ResolveMacro(string __0, string __1, ref string __result)
        {
            if (macros == null || !macros.TryGetValue((__1, __0), out var key))
                return true;
            var translated = Translate(key);
            if (translated == null)
                return true;
            __result = translated;
            return false;
        }

        private static bool ResolveRequirement(object __0, ref string __result)
        {
            if (__0 == null || requirements == null || !requirements.TryGetValue(__0.ToString(), out var key))
                return true;
            var translated = Translate(key);
            if (translated == null)
                return true;
            __result = translated;
            return false;
        }

        private static IEnumerable<CodeInstruction> TranspileKeyboard(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var replace = AccessTools.Method(typeof(string), nameof(string.Replace),
                new[] { typeof(string), typeof(string) });
            var render = AccessTools.Method(typeof(SkillTooltipFormats), nameof(ResolveKeyboard));
            var inserts = new Dictionary<int, string>();
            for (var i = 4; i + 2 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldstr || !Equals(code[i - 1].operand, convertKey)
                    || code[i - 4].opcode != OpCodes.Ldflda || !(code[i - 4].operand is FieldInfo field)
                    || !keyboard.TryGetValue(field.Name, out var row) || !Equals(code[i].operand, row.suffix)
                    || !Equals(code[i + 1].operand, concat) || !Equals(code[i + 2].operand, replace)
                    || code[i + 2].labels.Count != 0)
                    continue;
                inserts.Add(i + 1, row.field);
            }
            if (inserts.Count != keyboard.Count || inserts.Values.Distinct().Count() != keyboard.Count)
                return code;
            if (condition != null)
            {
                var conditions = FindConditionConcat(code, condition);
                if (conditions.Count == 1)
                    code[conditions[0]].operand = AccessTools.Method(typeof(SkillTooltipFormats), nameof(ResolveCondition));
            }
            var patched = new List<CodeInstruction>(code.Count + inserts.Count * 2);
            for (var i = 0; i < code.Count; i++)
            {
                patched.Add(code[i]);
                if (inserts.TryGetValue(i, out var field))
                {
                    patched.Add(new CodeInstruction(OpCodes.Ldstr, field));
                    patched.Add(new CodeInstruction(OpCodes.Call, render));
                }
            }
            return patched;
        }

        private static List<int> FindConditionConcat(IReadOnlyList<CodeInstruction> code, Row row)
        {
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var matches = new List<int>();
            for (var start = 3; start + 4 < code.Count; start++)
            {
                if (!ArrayLiteral(code, start, row.prefix, OpCodes.Ldc_I4_0)
                    || code[start - 3].opcode != OpCodes.Newarr || !Equals(code[start - 3].operand, typeof(string)))
                    continue;
                var end = Math.Min(code.Count - 1, start + 40);
                int separator = -1;
                int suffix = -1;
                for (var i = start + 1; i < end; i++)
                {
                    if (code[i].opcode == OpCodes.Newarr)
                        break;
                    if (ArrayLiteral(code, i, row.conditionSeparator, OpCodes.Ldc_I4_2))
                        separator = i;
                    if (ArrayLiteral(code, i, row.suffix, OpCodes.Ldc_I4_4))
                        suffix = i;
                    if (Equals(code[i].operand, concat))
                    {
                        if (separator > start && suffix > separator && code[i - 1].opcode == OpCodes.Stelem_Ref)
                            matches.Add(i);
                        break;
                    }
                }
            }
            return matches;
        }

        private static bool ArrayLiteral(IReadOnlyList<CodeInstruction> code, int index, string value, OpCode slot) =>
            code[index - 2].opcode == OpCodes.Dup && code[index - 1].opcode == slot
            && code[index].opcode == OpCodes.Ldstr && Equals(code[index].operand, value)
            && code[index + 1].opcode == OpCodes.Stelem_Ref;

        private static string ResolveCondition(string[] values) =>
            condition == null ? string.Concat(values) : RenderCondition(values, condition, Translate(condition.key));

        internal static string RenderCondition(string[] values, Row row, string target)
        {
            if (target != null && values.Length == 6 && values[0] == row.prefix
                && values[2] == row.conditionSeparator && values[4] == row.suffix)
            {
                try
                {
                    return string.Format(target, values[1], values[3]) + values[5];
                }
                catch (FormatException) { }
            }
            return string.Concat(values);
        }

        private static string ResolveKeyboard(string stock, string field) =>
            keyboard != null && keyboard.TryGetValue(field, out var row)
                ? RenderKeyboard(stock, row, Translate(row.key)) : stock;

        internal static string RenderKeyboard(string stock, Row row, string target)
        {
            if (target == null || !stock.StartsWith(row.prefix, StringComparison.Ordinal)
                || !stock.EndsWith(row.suffix, StringComparison.Ordinal))
                return stock;
            var count = stock.Length - row.prefix.Length - row.suffix.Length;
            if (count <= 0)
                return stock;
            try
            {
                return string.Format(target, stock.Substring(row.prefix.Length, count));
            }
            catch (FormatException)
            {
                return stock;
            }
        }
    }
}

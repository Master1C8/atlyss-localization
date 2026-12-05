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
    internal static class LocalDisplayLiterals
    {
        [Serializable]
        internal sealed class MethodBinding
        {
            public int token = 0;
            public string[] stock = null;
            public LiteralBinding[] bindings = null;
        }

        [Serializable]
        internal sealed class LiteralBinding
        {
            public int ordinal = 0;
            public string key = null;
            public string consumer = null;
            public string noticeField = null;
            public string noticePrefix = null;
            public string noticeSuffix = null;
            public string namePrefix = null;
            public string nameSuffix = null;
            public string fallbackNamePrefix = null;
            public string noticeLocal = null;
            public string formatter = null;
            public int formatDistance = 0;
            public string followingOp = null;
            public string intermediate = null;
        }

        private static readonly Dictionary<MethodBase, MethodBinding> Methods =
            new Dictionary<MethodBase, MethodBinding>();
        private static readonly HashSet<MethodBase> CompatibilityMethods = new HashSet<MethodBase>();
        private static readonly Dictionary<string, LiteralBinding> Notices =
            new Dictionary<string, LiteralBinding>(StringComparer.Ordinal);

        internal static void Register(Harmony harmony, IEnumerable<MethodBinding> entries, Action<string> warn)
        {
            var module = Assembly.Load("Assembly-CSharp").ManifestModule;
            const string loader = "org.sallys-workshop.localyssation";
            var transpiler = new HarmonyMethod(typeof(LocalDisplayLiterals), nameof(Transpile)) { after = new[] { loader } };
            var beforeLoader = new HarmonyMethod(typeof(LocalDisplayLiterals), nameof(Transpile)) { before = new[] { loader } };
            foreach (var entry in entries)
            {
                var method = module.ResolveMethod(entry.token);
                if (method.DeclaringType?.Name == "ChatBehaviour" && method.Name == "OnClick_PartyChannel")
                {
                    // The pinned loader searches for the old yellow notices. Match the current
                    // stock messages at their display sink without changing the channel action.
                    var sink = AccessTools.DeclaredMethod(method.DeclaringType, "New_ChatMessage", new[] { typeof(string) });
                    harmony.Patch(sink, prefix: new HarmonyMethod(typeof(LocalDisplayLiterals), nameof(ResolvePartyChannelNotice)));
                    continue;
                }
                var patches = Harmony.GetPatchInfo(method)?.Transpilers;
                bool composeWithCompatibilityLoader = LocalyssationBuild.IsDesperaskiCompatibility
                    && patches?.Count > 0 && patches.All(patch => patch.owner == loader);
                bool preserveStockOrdinals = LocalyssationBuild.IsAlhenix && patches?.Count == 1
                    && IsAlhenixNameLabelPatch(method, patches[0], loader);
                if (!composeWithCompatibilityLoader && !preserveStockOrdinals && patches?.Any(patch =>
                    !IsCompatibleLoaderPatch(method, patch, loader)) == true)
                {
                    if (LocalyssationBuild.IsAlhenix && (entry.token == 100666001 || entry.token == 100666776))
                        warn($"Existing transpilers own method {entry.token}: {LocalyssationBuild.DescribePatches(patches)}.");
                    else
                        warn($"Existing transpiler owns method {entry.token}.");
                    continue;
                }
                Methods.Add(method, entry);
                if (composeWithCompatibilityLoader)
                    CompatibilityMethods.Add(method);
                foreach (var row in entry.bindings.Where(IsNotice))
                    Notices.Add(row.key, row);
                harmony.Patch(method, transpiler: preserveStockOrdinals ? beforeLoader : transpiler);
            }
        }

        private static bool IsAlhenixNameLabelPatch(MethodBase method, Patch patch, string loader)
        {
            return (method.DeclaringType?.Name == "WhoListDataEntry" && method.Name == "Handle_WhoDataEntry"
                && LocalyssationBuild.MatchesTranspiler(patch, loader,
                    "Localyssation.Patches.ReplaceText.RTWhoListDataEntryPatch", "Transpiler"))
                || (method.DeclaringType?.Name == "Player" && method.Name == "<Handle_ClientParameters>g__Handle_NameTagDisplay|81_0"
                && LocalyssationBuild.MatchesTranspiler(patch, loader,
                    "Localyssation.Patches.ReplaceText.RTPlayerNameTagPatch", "Transpiler"));
        }

        private static bool IsCompatibleLoaderPatch(MethodBase method, Patch patch, string loader)
        {
            if (patch.owner != loader
                || patch.PatchMethod.DeclaringType?.FullName != "Localyssation.Patches.ReplaceText.RTReplacer")
                return false;
            // These loader patches search for older stock strings. The
            // full literal inventory is still checked when our patch runs.
            return method.DeclaringType?.Name == "ChatBehaviour"
                && method.Name == "Send_ChatMessage"
                && patch.PatchMethod.Name == "ChatBehaviour__" + method.Name + "__Transpiler"
                || method.DeclaringType?.Name == "SkillToolTip" && method.Name == "Apply_ConditionRankInfo"
                && patch.PatchMethod.Name == "SkillToolTip__Apply_ConditionRankInfo__Transpiler";
        }

        internal static void Clear()
        {
            Methods.Clear();
            CompatibilityMethods.Clear();
            Notices.Clear();
        }

        private static IEnumerable<CodeInstruction> Transpile(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
            => ApplyBindings(instructions.ToList(), Methods[__originalMethod],
                CompatibilityMethods.Contains(__originalMethod));

        internal static List<CodeInstruction> ApplyBindings(List<CodeInstruction> original, MethodBinding entry,
            bool composeWithLoader = false)
        {
            var literals = original.Select((instruction, index) => (instruction, index))
                .Where(item => item.instruction.opcode == OpCodes.Ldstr).ToArray();
            bool sameInventory = entry.stock.SequenceEqual(literals.Select(item => item.instruction.operand as string));
            if (!sameInventory && !composeWithLoader)
                return original;

            var inserts = new Dictionary<int, LiteralBinding>();
            foreach (var row in entry.bindings)
            {
                if (row.ordinal < 0 || row.ordinal >= entry.stock.Length)
                    return original;
                int site;
                if (sameInventory)
                    site = literals[row.ordinal].index;
                else
                {
                    // A loader rewrite may remove literals or insert its own. Only
                    // bind a surviving unique literal with its original display sink.
                    string stock = entry.stock[row.ordinal];
                    if (entry.stock.Count(value => value == stock) != 1)
                        continue;
                    var candidates = literals.Where(item => Equals(item.instruction.operand, stock)).ToArray();
                    if (candidates.Length != 1)
                        continue;
                    site = candidates[0].index;
                }
                if (IsNotice(row))
                    site = FindNoticeConcat(original, site, row);
                else if (row.formatDistance > 0 || !string.IsNullOrEmpty(row.followingOp))
                {
                    if (!MatchesCompositeDisplay(original, site, row))
                        site = -1;
                }
                else if (!MatchesLocalDisplay(original, site, row.consumer))
                    site = -1;
                if (site < 0)
                {
                    if (composeWithLoader)
                        continue;
                    return original;
                }
                inserts.Add(site, row);
            }

            var resolve = AccessTools.Method(typeof(LocalDisplayLiterals), nameof(Resolve));
            var compose = AccessTools.Method(typeof(LocalDisplayLiterals), nameof(ResolveNotice));
            var patched = new List<CodeInstruction>(original.Count + inserts.Count * 2);
            for (var index = 0; index < original.Count; index++)
            {
                patched.Add(original[index]);
                if (inserts.TryGetValue(index, out var row))
                {
                    patched.Add(new CodeInstruction(OpCodes.Ldstr, row.key));
                    patched.Add(new CodeInstruction(OpCodes.Call, IsNotice(row) ? compose : resolve));
                }
            }
            return patched;
        }

        private static bool MatchesCompositeDisplay(IReadOnlyList<CodeInstruction> code, int site, LiteralBinding row)
        {
            var format = site + row.formatDistance;
            if (format + 1 >= code.Count || row.formatDistance > 0 && !Calls(code[format], row.formatter))
                return false;
            if (!string.IsNullOrEmpty(row.intermediate))
                return format + 2 < code.Count && Calls(code[format + 1], row.intermediate)
                    && Calls(code[format + 2], row.consumer);
            return
                (string.IsNullOrEmpty(row.followingOp)
                    ? Calls(code[format + 1], row.consumer) : code[format + 1].opcode.Name == row.followingOp);
        }

        private static bool IsNotice(LiteralBinding row) =>
            !string.IsNullOrEmpty(row.noticeField) || !string.IsNullOrEmpty(row.noticeLocal);

        private static int FindNoticeConcat(IReadOnlyList<CodeInstruction> code, int anchor, LiteralBinding row)
        {
            bool hasSuffix = row.noticeSuffix.Length != 0;
            var concat = anchor + (hasSuffix ? 1 : 4);
            var field = concat - (hasSuffix ? 2 : 1);
            if (field < 0 || concat + 1 >= code.Count || !Calls(code[concat], "System.String::Concat")
                || !(code[concat].operand is MethodInfo function) || function.ReturnType != typeof(string)
                || function.GetParameters().Length != (hasSuffix ? 3 : 2)
                || function.GetParameters().Any(parameter => parameter.ParameterType != typeof(string))
                || !Calls(code[concat + 1], row.consumer))
                return -1;
            var argument = code[field];
            if (!string.IsNullOrEmpty(row.noticeLocal))
                return argument.opcode.Name == row.noticeLocal && field > 0 && code[field - 1].opcode == OpCodes.Ldstr
                    && Equals(code[field - 1].operand, row.noticePrefix) ? concat : -1;
            if (argument.opcode != OpCodes.Ldfld || !(argument.operand is FieldInfo member)
                || member.FieldType != typeof(string) || member.Name != row.noticeField)
                return -1;
            return concat;
        }

        private static bool MatchesLocalDisplay(IReadOnlyList<CodeInstruction> code, int site, string consumer)
        {
            if (site + 1 >= code.Count)
                return false;
            var instruction = code[site + 1];
            if (consumer == "lobby-status-slot")
                return instruction.opcode == OpCodes.Stelem_Ref;
            if (consumer == "lobby-status-suffix")
                return site > 0 && site + 2 < code.Count
                    && code[site - 1].opcode == OpCodes.Ldelem_Ref
                    && Calls(instruction, "System.String::Concat")
                    && Calls(code[site + 2], "HostConsole::Init_NetworkStatusMessage");
            if (consumer == "key-label-return")
            {
                if (site + 2 >= code.Count || instruction.opcode != OpCodes.Stloc_0)
                    return false;
                var branch = code[site + 2];
                var load = code[code.Count - 2];
                return (branch.opcode == OpCodes.Br || branch.opcode == OpCodes.Br_S)
                    && branch.operand is Label label && load.labels.Contains(label)
                    && load.opcode == OpCodes.Ldloc_0 && code[code.Count - 1].opcode == OpCodes.Ret;
            }
            return Calls(instruction, consumer);
        }

        private static bool Calls(CodeInstruction instruction, string consumer)
        {
            if (instruction.opcode != OpCodes.Callvirt && instruction.opcode != OpCodes.Call)
                return false;
            if (!(instruction.operand is MethodInfo method))
                return false;
            return method.DeclaringType?.FullName + "::" + method.Name == consumer;
        }

        private static string Resolve(string stock, string key)
        {
            var selected = LanguageManager.CurrentLanguage;
            return selected != null && selected.TryGetString(key, out var translated) ? translated : stock;
        }

        private static void ResolvePartyChannelNotice(ref string __0)
        {
            switch (__0)
            {
                case "<color=#B2EC5D>Disabled #Party Chat Channel.</color>":
                    __0 = Resolve(__0, "VNREVIVAL_LITERAL_100666468_9");
                    break;
                case "<color=#B2EC5D>Enabled #Party Chat Channel.</color>":
                    __0 = Resolve(__0, "VNREVIVAL_LITERAL_100666468_22");
                    break;
            }
        }

        private static string ResolveNotice(string stock, string key)
        {
            var language = LanguageManager.CurrentLanguage;
            return language != null && Notices.TryGetValue(key, out var row)
                ? RenderNotice(stock, row, id => language.TryGetString(id, out var value) ? value : null)
                : stock;
        }

        internal static string RenderNotice(string stock, LiteralBinding row, Func<string, string> translate)
        {
            if (!stock.StartsWith(row.noticePrefix, StringComparison.Ordinal)
                || !stock.EndsWith(row.noticeSuffix, StringComparison.Ordinal))
                return stock;
            var length = stock.Length - row.noticePrefix.Length - row.noticeSuffix.Length;
            if (length <= 0)
                return stock;
            var name = stock.Substring(row.noticePrefix.Length, length);
            var identity = "_" + KeyUtil.Normalize(name) + "_" + row.nameSuffix;
            var translatedName = translate(row.namePrefix + identity)
                ?? (string.IsNullOrEmpty(row.fallbackNamePrefix) ? null : translate(row.fallbackNamePrefix + identity));
            var format = translate(row.key);
            if (translatedName == null || format == null)
                return stock;
            try
            {
                return string.Format(format, translatedName);
            }
            catch (FormatException)
            {
                return stock;
            }
        }
    }
}

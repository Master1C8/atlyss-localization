using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;

namespace VNRevival.Atlyss
{
    internal static class LocalDisplayFields
    {
        [Serializable]
        internal sealed class DisplayRow
        {
            public string field = null;
            public string stock = null;
            public string key = null;
        }

        [Serializable]
        internal sealed class MethodBinding
        {
            public int token = 0;
            public string[] stockFields = null;
            public FieldRead[] bindings = null;
        }

        [Serializable]
        internal sealed class FieldRead
        {
            public int ordinal = 0;
            public string field = null;
        }

        private static Dictionary<string, Dictionary<string, string>> keys;
        private static Dictionary<string, Dictionary<string, string>> resourceKeys;
        private static readonly Dictionary<MethodBase, MethodBinding> Methods =
            new Dictionary<MethodBase, MethodBinding>();
        private static Dictionary<int, LocalDisplayLiterals.MethodBinding> literals;

        internal static void Register(Harmony harmony, DisplayRow[] rows, MethodBinding[] entries,
            LoaderUiVariants.Row[] variants, LocalDisplayLiterals.MethodBinding[] managedLiterals, Action<string> warn)
        {
            keys = rows.GroupBy(row => row.field)
                .ToDictionary(group => group.Key, group => group.ToDictionary(row => row.stock, row => row.key));
            resourceKeys = (variants ?? Array.Empty<LoaderUiVariants.Row>())
                .GroupBy(row => StaticTextMatch.Locator(row.kind, row.scene, row.path))
                .ToDictionary(group => group.Key, group => group.ToDictionary(row => row.stock, row => row.key));
            var module = Assembly.Load("Assembly-CSharp").ManifestModule;
            literals = (managedLiterals ?? Array.Empty<LocalDisplayLiterals.MethodBinding>()).ToDictionary(row => row.token);
            var transpiler = new HarmonyMethod(typeof(LocalDisplayFields), nameof(Transpile));
            const string loader = "org.sallys-workshop.localyssation";
            var beforeLoader = new HarmonyMethod(typeof(LocalDisplayFields), nameof(Transpile)) { before = new[] { loader } };
            foreach (var entry in entries)
            {
                var method = module.ResolveMethod(entry.token);
                var patches = Harmony.GetPatchInfo(method)?.Transpilers;
                bool preserveResourceRead = LocalyssationBuild.IsAlhenix && patches?.Count == 1
                    && method.DeclaringType?.Name == "PlayerInteract" && method.Name == "InteractQueue_ResourceEntity"
                    && LocalyssationBuild.MatchesTranspiler(patches[0], loader,
                        "Localyssation.Patches.ReplaceText.RTReplacer", "PlayerInteract_InteractQueue_ResourceEntity_Transpiler");
                if (!preserveResourceRead && patches?.Any() == true)
                {
                    if (LocalyssationBuild.IsAlhenix && entry.token == 100667168)
                        warn($"Existing transpilers own display-field method {entry.token}: {LocalyssationBuild.DescribePatches(patches)}.");
                    else
                        warn($"Existing transpiler owns display-field method {entry.token}.");
                    continue;
                }
                Methods.Add(method, entry);
                harmony.Patch(method, transpiler: preserveResourceRead ? beforeLoader : transpiler);
            }
        }

        internal static void Clear()
        {
            Methods.Clear();
            keys = null;
            resourceKeys = null;
            literals = null;
        }

        private static IEnumerable<CodeInstruction> Transpile(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var original = instructions.ToList();
            var entry = Methods[__originalMethod];
            if (literals.TryGetValue(entry.token, out var literal))
                original = LocalDisplayLiterals.ApplyBindings(original, literal);
            var reads = original.Select((instruction, index) => (instruction, index))
                .Where(item => item.instruction.opcode == OpCodes.Ldfld).ToArray();
            if (!entry.stockFields.SequenceEqual(reads.Select(item => (item.instruction.operand as FieldInfo)?.Name)))
                return original;
            var inserts = new Dictionary<int, string>();
            foreach (var read in entry.bindings)
            {
                if (read.ordinal < 0 || read.ordinal >= reads.Length)
                    return original;
                var site = reads[read.ordinal];
                if (!(site.instruction.operand is FieldInfo field) ||
                    field.FieldType != typeof(string) || field.Name != read.field)
                    return original;
                inserts.Add(site.index, read.field);
            }
            var resolve = AccessTools.Method(typeof(LocalDisplayFields), nameof(Resolve));
            var resolveResource = AccessTools.Method(typeof(LocalDisplayFields), nameof(ResolveResource));
            var patched = new List<CodeInstruction>(original.Count + inserts.Count * 2);
            for (var index = 0; index < original.Count; index++)
            {
                if (inserts.TryGetValue(index, out var field))
                {
                    var source = original[index];
                    if (field == "_resourceNodeTag" && resourceKeys.Count != 0
                        && source.labels.Count == 0 && source.blocks.Count == 0)
                    {
                        patched.Add(new CodeInstruction(OpCodes.Dup));
                        patched.Add(source);
                        patched.Add(new CodeInstruction(OpCodes.Call, resolveResource));
                    }
                    else
                    {
                        patched.Add(source);
                        patched.Add(new CodeInstruction(OpCodes.Ldstr, field));
                        patched.Add(new CodeInstruction(OpCodes.Call, resolve));
                    }
                }
                else
                    patched.Add(original[index]);
            }
            return patched;
        }

        private static string Resolve(string stock, string field)
        {
            var current = LanguageManager.CurrentLanguage;
            if (stock == null || current == null || keys == null ||
                !keys.TryGetValue(field, out var byStock) || !byStock.TryGetValue(stock, out var key))
                return stock;
            return current.TryGetString(key, out var translated) ? translated : stock;
        }

        private static string ResolveResource(Component resource, string stock)
        {
            var language = LanguageManager.CurrentLanguage;
            if (resource && language != null && resourceKeys != null)
            {
                var segments = new List<string>();
                for (var node = resource.transform; node != null; node = node.parent)
                    segments.Add(node.name);
                segments.Reverse();
                var key = StaticTextMatch.Find(resourceKeys, "ResourceEntity", resource.gameObject.scene.name, segments, stock);
                if (key != null && language.TryGetString(key, out var localized))
                    return localized;
            }
            return Resolve(stock, "_resourceNodeTag");
        }
    }
}

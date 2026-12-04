using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Localyssation.LangAdjutable;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class LoaderUiVariants
    {
        [Serializable]
        internal sealed class Row
        {
            public string kind = null;
            public string scene = null;
            public string path = null;
            public string stock = null;
            public string key = null;
        }

        private sealed class SceneOrigin
        {
            public string Scene;
        }

        private sealed class RegisteredLabel
        {
            public string Stock;
            public string LastValue;
        }

        private static readonly ConditionalWeakTable<Component, SceneOrigin> SettingsOrigins =
            new ConditionalWeakTable<Component, SceneOrigin>();
        private static readonly ConditionalWeakTable<Component, Dictionary<int, RegisteredLabel>> Labels =
            new ConditionalWeakTable<Component, Dictionary<int, RegisteredLabel>>();
        private static Dictionary<string, Dictionary<string, string>> bindings;
        private static Type settingsType;

        internal static void Register(Harmony harmony, Row[] rows)
        {
            bindings = rows.GroupBy(row => StaticTextMatch.Locator(row.kind, row.scene, row.path))
                .ToDictionary(group => group.Key, group => group.ToDictionary(row => row.stock, row => row.key));
            settingsType = AccessTools.TypeByName("SettingsManager");
            harmony.Patch(AccessTools.DeclaredMethod(settingsType, "Awake"),
                prefix: new HarmonyMethod(typeof(LoaderUiVariants), nameof(RememberSettingsScene)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LangAdjustables), nameof(LangAdjustables.RegisterText),
                    new[] { typeof(Text), typeof(Func<int, string>) }),
                prefix: new HarmonyMethod(typeof(LoaderUiVariants), nameof(RegisterText)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LangAdjustables), nameof(LangAdjustables.RegisterDropdown),
                    new[] { typeof(Dropdown), typeof(List<Func<int, string>>) }),
                prefix: new HarmonyMethod(typeof(LoaderUiVariants), nameof(RegisterDropdown)));
        }

        internal static void Clear() => bindings = null;

        private static void RememberSettingsScene(Component __instance)
        {
            if (__instance)
                SettingsOrigins.GetValue(__instance, _ => new SceneOrigin()).Scene = __instance.gameObject.scene.name;
        }

        private static void RegisterText(Text __0, ref Func<int, string> __1)
        {
            if (__0 && __1 != null && __0.GetComponents<Text>().Length == 1)
                __1 = Wrap(__0, -1, typeof(Text).FullName, __0.text, __1);
        }

        private static void RegisterDropdown(Dropdown __0, ref List<Func<int, string>> __1)
        {
            if (!__0 || __1 == null || __1.Count != __0.options.Count || __0.GetComponents<Dropdown>().Length != 1)
                return;
            List<Func<int, string>> replacements = null;
            for (var i = 0; i < __1.Count; i++)
            {
                if (__1[i] == null)
                    continue;
                var kind = $"{typeof(Dropdown).FullName}/{__1.Count}/{i}";
                var updated = Wrap(__0, i, kind, __0.options[i].text, __1[i]);
                if (updated == __1[i])
                    continue;
                if (replacements == null)
                    replacements = new List<Func<int, string>>(__1);
                replacements[i] = updated;
            }
            if (replacements != null)
                __1 = replacements;
        }

        private static Func<int, string> Wrap(Component component, int slot, string kind, string current,
            Func<int, string> original)
        {
            if (bindings == null)
                return original;
            Labels.TryGetValue(component, out var existing);
            RegisteredLabel previous = null;
            existing?.TryGetValue(slot, out previous);
            var stock = StaticTextMatch.StockForRetry(current, previous?.Stock, previous?.LastValue);
            var segments = new List<string>();
            for (var node = component.transform; node != null; node = node.parent)
                segments.Add(node.name);
            segments.Reverse();
            var scene = component.gameObject.scene.name;
            if (scene == "DontDestroyOnLoad" && component.GetComponentInParent(settingsType) is Component settings
                && SettingsOrigins.TryGetValue(settings, out var origin))
                scene = origin.Scene;
            var key = StaticTextMatch.Find(bindings, kind, scene, segments, stock);
            if (key == null)
                return original;
            var entry = new RegisteredLabel { Stock = stock, LastValue = current };
            Labels.GetOrCreateValue(component)[slot] = entry;
            return fontSize =>
            {
                var fallback = original(fontSize);
                var language = LanguageManager.CurrentLanguage;
                entry.LastValue = bindings != null && language != null && language.ContainsKey(key)
                    ? Localyssation.Localyssation.GetString(key, fallback, fontSize) : fallback;
                return entry.LastValue;
            };
        }
    }
}

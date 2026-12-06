using System.Runtime.CompilerServices;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class GalleryControlLabels
    {
        private static readonly ConditionalWeakTable<Text, object> ModTabs = new ConditionalWeakTable<Text, object>();
        private static readonly ConditionalWeakTable<Text, string> ShowItemCaptions = new ConditionalWeakTable<Text, string>();
        private static readonly ConditionalWeakTable<Image, Text> Filters = new ConditionalWeakTable<Image, Text>();
        private static readonly ConditionalWeakTable<RectTransform, ArrowPlacement> Arrows =
            new ConditionalWeakTable<RectTransform, ArrowPlacement>();

        internal static void Register(Harmony harmony)
        {
            harmony.Patch(AccessTools.PropertySetter(typeof(Text), nameof(Text.text)),
                postfix: new HarmonyMethod(typeof(GalleryControlLabels), nameof(RecaptionText)));
            harmony.Patch(AccessTools.Method(typeof(Image), "OnEnable"),
                postfix: new HarmonyMethod(typeof(GalleryControlLabels), nameof(ApplyFilterOnEnable)));
        }

        private static void RecaptionText(Text __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            ApplyMods(__instance, language);
            ApplyShowItem(__instance, language);
        }

        internal static void ApplyShowItem(Text label, Language language)
        {
            const string stock = "Show Off";
            if (!label || label.transform.parent?.name != "HB_showItemButton"
                || label.transform.parent.parent?.parent?.name != "_itemPromptWindow")
                return;
            ShowItemCaptions.TryGetValue(label, out var previous);
            if (label.text != stock && label.text != previous)
                return;
            var caption = StaticTextPlugin.UsesPackLocale(language)
                && language.TryGetString("VNREVIVAL_HOMEBREWERY_SHOW_ITEM", out var translated) ? translated : stock;
            if (label.text == caption)
                return;
            ShowItemCaptions.Remove(label);
            ShowItemCaptions.Add(label, caption);
            label.text = caption;
        }

        internal static void ApplyMods(Text label, Language language)
        {
            if (!label || label.transform.parent?.parent?.name != "_dolly_tabButtons")
                return;
            if (label.text == "Mods")
                ModTabs.GetValue(label, _ => new object());
            if (!ModTabs.TryGetValue(label, out _))
                return;
            var caption = language != null && language.TryGetString("VNREVIVAL_SETTINGS_MODS", out var translated)
                ? translated : "Mods";
            if (label.text != caption)
                label.text = caption;
            ScreenTextLayout.FitControl(label);
        }

        internal static void RefreshFilters(Language language)
        {
            foreach (var icon in Resources.FindObjectsOfTypeAll<Image>())
                ApplyFilter(icon, language);
        }

        private static void ApplyFilterOnEnable(Image __instance) => ApplyFilter(__instance, LanguageManager.CurrentLanguage);

        private static void ApplyFilter(Image icon, Language language)
        {
            if (!icon || !icon.sprite || !icon.gameObject.scene.isLoaded)
                return;
            var button = icon.GetComponentInParent<Button>(includeInactive: true);
            bool randomizeAll = button && (button.name == "_button_randomize" || button.name == "_button_randomizeAll")
                && icon.name == "_ico01_01" && icon.sprite.name == "_ico_allFilter";
            if (!button || !randomizeAll && icon.sprite.name != "equipCell_filter_all")
                return;
            RectTransform arrow = null;
            if (randomizeAll && button.transform.Find("_ico01")?.GetComponent<Image>() is Image stockArrow
                && stockArrow.sprite && stockArrow.sprite.name == "customizeIco_randomize")
                arrow = stockArrow.rectTransform;
            if (language == null || !language.TryGetString("VNREVIVAL_FILTER_ALL", out var caption))
            {
                if (Filters.TryGetValue(icon, out var previous))
                {
                    previous.enabled = false;
                    icon.enabled = true;
                }
                if (arrow && Arrows.TryGetValue(arrow, out var stock))
                    stock.Restore(arrow);
                return;
            }
            var canvas = icon.GetComponentInParent<Canvas>(includeInactive: true);
            if (!canvas)
                return;
            var fontLabel = canvas.GetComponentInChildren<Text>(true);
            if (!fontLabel || !fontLabel.font)
                return;
            var label = Filters.GetValue(icon, stock =>
            {
                var child = new GameObject("VNRevival All Filter", typeof(RectTransform));
                child.transform.SetParent(randomizeAll ? button.transform : stock.transform, false);
                var box = (RectTransform)child.transform;
                box.anchorMin = Vector2.zero;
                box.anchorMax = randomizeAll ? new Vector2(1f, 0.36f) : Vector2.one;
                box.offsetMin = new Vector2(2f, 1f);
                box.offsetMax = new Vector2(-2f, -1f);
                var replacement = child.AddComponent<Text>();
                replacement.alignment = TextAnchor.MiddleCenter;
                replacement.raycastTarget = stock.raycastTarget;
                replacement.fontSize = randomizeAll ? 14 : 16;
                replacement.color = Color.white;
                return replacement;
            });
            label.font = fontLabel.font;
            label.text = caption;
            label.enabled = true;
            icon.enabled = false;
            if (arrow)
                Arrows.GetValue(arrow, stock => new ArrowPlacement(stock)).Place(arrow);
            ScreenTextLayout.FitControl(label);
        }

        private sealed class ArrowPlacement
        {
            private readonly Vector2 min, max, position, size, pivot;

            internal ArrowPlacement(RectTransform arrow)
            {
                min = arrow.anchorMin;
                max = arrow.anchorMax;
                position = arrow.anchoredPosition;
                size = arrow.sizeDelta;
                pivot = arrow.pivot;
            }

            internal void Place(RectTransform arrow)
            {
                arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0.68f);
                arrow.pivot = new Vector2(0.5f, 0.5f);
                arrow.anchoredPosition = Vector2.zero;
                arrow.sizeDelta = new Vector2(30f, 30f);
            }

            internal void Restore(RectTransform arrow)
            {
                arrow.anchorMin = min;
                arrow.anchorMax = max;
                arrow.pivot = pivot;
                arrow.anchoredPosition = position;
                arrow.sizeDelta = size;
            }
        }
    }
}

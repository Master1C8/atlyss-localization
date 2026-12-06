using System.Runtime.CompilerServices;
using HarmonyLib;
using Localyssation.LanguageModule;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal sealed class ShopFreePrice
    {
        private const string FreeKey = "VNREVIVAL_LITERAL_100665985_461";
        private static readonly ConditionalWeakTable<TMP_Text, ShopFreePrice> Layouts =
            new ConditionalWeakTable<TMP_Text, ShopFreePrice>();

        private readonly Vector2 anchorMin, anchorMax, offsetMin, offsetMax;
        private readonly Vector4 margin;
        private readonly bool wrap, autoSize, iconEnabled;
        private readonly float fontSize;
        private readonly TextAlignmentOptions alignment;
        private TMP_FontAsset font;
        private Rect fittedBounds;
        private string fittedCaption;

        internal static void Register(Harmony harmony)
        {
            var entry = AccessTools.TypeByName("ShopListDataEntry");
            harmony.Patch(AccessTools.DeclaredMethod(entry, "Update"),
                postfix: new HarmonyMethod(typeof(ShopFreePrice), nameof(FitEntry))
                { after = new[] { "org.sallys-workshop.localyssation" } });
        }

        private static void FitEntry(Component __instance, TMP_Text ____priceText, Image ____priceIcon)
        {
            if (!____priceText || !____priceIcon)
                return;
            var language = LanguageManager.CurrentLanguage;
            if (StaticTextPlugin.UsesPackLocale(language) && language.TryGetString(FreeKey, out var free)
                && (____priceText.text == free || ____priceText.text == "FREE")
                && __instance.transform is RectTransform cell
                && ____priceText.rectTransform.parent is RectTransform parent)
            {
                if (____priceText.text != free)
                    ____priceText.text = free;
                Layouts.GetValue(____priceText, label => new ShopFreePrice(label, ____priceIcon))
                    .Fit(____priceText, ____priceIcon, cell, parent);
            }
            else if (Layouts.TryGetValue(____priceText, out var previous))
            {
                previous.Restore(____priceText, ____priceIcon);
                Layouts.Remove(____priceText);
            }
        }

        private ShopFreePrice(TMP_Text label, Image icon)
        {
            var box = label.rectTransform;
            anchorMin = box.anchorMin;
            anchorMax = box.anchorMax;
            offsetMin = box.offsetMin;
            offsetMax = box.offsetMax;
            margin = label.margin;
            wrap = label.enableWordWrapping;
            autoSize = label.enableAutoSizing;
            fontSize = label.fontSize;
            alignment = label.alignment;
            iconEnabled = icon.enabled;
        }

        private void Fit(TMP_Text label, Image icon, RectTransform cell, RectTransform parent)
        {
            var rect = cell.rect;
            var min = parent.InverseTransformPoint(cell.TransformPoint(new Vector2(rect.xMin + 2f, rect.yMin + 1f)));
            var max = parent.InverseTransformPoint(cell.TransformPoint(new Vector2(rect.xMax - 2f, rect.yMin + 13f)));
            var bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            if (bounds.width <= 0f || bounds.height <= 0f)
                return;
            if (icon.enabled)
                icon.enabled = false;
            if (font == label.font && fittedCaption == label.text && fittedBounds == bounds)
                return;
            fittedCaption = label.text;
            fittedBounds = bounds;
            font = label.font;

            var box = label.rectTransform;
            box.anchorMin = box.anchorMax = Vector2.zero;
            box.offsetMin = bounds.min - parent.rect.min;
            box.offsetMax = bounds.max - parent.rect.min;
            label.margin = Vector4.zero;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.enableAutoSizing = false;
            for (float size = fontSize; size >= 1f; size -= 0.5f)
            {
                label.fontSize = size;
                var preferred = label.GetPreferredValues(fittedCaption, float.PositiveInfinity, float.PositiveInfinity);
                if (preferred.x <= bounds.width - 2f && preferred.y <= bounds.height)
                    break;
            }
        }

        private void Restore(TMP_Text label, Image icon)
        {
            var box = label.rectTransform;
            box.anchorMin = anchorMin;
            box.anchorMax = anchorMax;
            box.offsetMin = offsetMin;
            box.offsetMax = offsetMax;
            label.margin = margin;
            label.alignment = alignment;
            label.enableWordWrapping = wrap;
            label.fontSize = fontSize;
            label.enableAutoSizing = autoSize;
            icon.enabled = iconEnabled;
        }
    }
}

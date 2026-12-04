using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Localyssation.LangAdjutable;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class SettingsTextLayout
    {
        private const string RefreshRateUnitKey = "VNREVIVAL_LITERAL_100666219_261";
        private sealed class PickerLabel { }
        private sealed class LayoutRefresh
        {
            internal Text[] Labels;
            internal string Locale;
            internal object Tab;
            internal int Remaining;
        }
        private static readonly ConditionalWeakTable<Text, PickerLabel> LanguageLabels =
            new ConditionalWeakTable<Text, PickerLabel>();
        private static readonly ConditionalWeakTable<Component, LayoutRefresh> SettingsLabels =
            new ConditionalWeakTable<Component, LayoutRefresh>();
        private static FieldInfo openMenu, menuEnabled, currentTab;
        private static readonly string[] PickerScripts = { "ar-vnrevival", "fa-vnrevival", "he-vnrevival",
            "hi-vnrevival", "th-vnrevival" };

        internal static void Register(Harmony harmony)
        {
            var settings = AccessTools.TypeByName("SettingsManager");
            openMenu = AccessTools.Field(settings, "_settingsMenuElement");
            menuEnabled = AccessTools.Field(openMenu.FieldType, "isEnabled");
            currentTab = AccessTools.Field(settings, "_currentSettingsMenuSelection");
            harmony.Patch(AccessTools.DeclaredMethod(settings, "Start"),
                postfix: new HarmonyMethod(typeof(SettingsTextLayout), nameof(RegisterSettingsLabels))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            harmony.Patch(AccessTools.DeclaredMethod(settings, "Update"),
                postfix: new HarmonyMethod(typeof(SettingsTextLayout), nameof(RefreshSettings)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Dropdown), nameof(Dropdown.Show)),
                postfix: new HarmonyMethod(typeof(SettingsTextLayout), nameof(RefreshDropdown)));
        }

        private static void RegisterSettingsLabels(Component __instance, Dropdown ____fullScreenResolutionDropdown,
            List<Resolution> ____filteredResolutions)
        {
            var resolutionDropdown = ____fullScreenResolutionDropdown;
            var resolutions = ____filteredResolutions;
            if (resolutionDropdown && resolutions != null && resolutions.Count == resolutionDropdown.options.Count)
            {
                var captions = resolutions.Select<Resolution, Func<int, string>>(resolution => size =>
                    string.Format(CultureInfo.InvariantCulture, "{0}x{1} {2}", resolution.width, resolution.height,
                        resolution.refreshRate) + Localyssation.Localyssation.GetString(RefreshRateUnitKey, " Hz", size));
                LangAdjustables.RegisterDropdown(resolutionDropdown, captions.ToList());
                LangAdjustables.registeredDropdowns[resolutionDropdown].AdjustToLanguage(LanguageManager.CurrentLanguage);
            }
            var canvas = __instance.transform.Find("Canvas_SettingsMenu");
            if (!canvas)
                return;
            foreach (var (name, key) in new[]
            {
                ("_gamepad_context_toggle", "VNREVIVAL_SETTINGS_GAMEPAD_TOGGLE"),
                ("_gamepad_context_horizontalSelect", "VNREVIVAL_SETTINGS_GAMEPAD_SELECT"),
            })
            {
                var label = canvas.Find(name + "/Text (Legacy)")?.GetComponent<Text>();
                if (!label)
                    continue;
                var stock = label.text;
                LangAdjustables.RegisterText(label, size => Localyssation.Localyssation.GetString(key, stock, size));
            }
        }

        private static bool InSettings(Transform child)
        {
            for (var parent = child; parent; parent = parent.parent)
                if (parent.name == "Canvas_SettingsMenu")
                    return true;
            return false;
        }

        private static void RefreshSettings(Component __instance)
        {
            var cache = SettingsLabels.GetValue(__instance, _ => new LayoutRefresh());
            var menu = openMenu.GetValue(__instance);
            if (menu == null || !(bool)menuEnabled.GetValue(menu))
            {
                cache.Tab = null;
                return;
            }
            var activeTab = currentTab.GetValue(__instance);
            var language = LanguageManager.CurrentLanguage?.info.code;
            if (!Equals(cache.Tab, activeTab) || cache.Locale != language)
            {
                var settings = __instance.transform.Find("Canvas_SettingsMenu");
                if (!settings)
                    return;
                cache.Labels = settings.GetComponentsInChildren<Text>(true);
                cache.Tab = activeTab;
                cache.Locale = language;
                cache.Remaining = 24;
            }
            if (cache.Remaining <= 0)
                return;
            cache.Remaining--;
            foreach (var label in cache.Labels)
                if (label && label.isActiveAndEnabled && label.canvasRenderer.GetInheritedAlpha() > .05f)
                    Prepare(label);
        }

        internal static void Prepare(Text label)
        {
            if (!label || !label.font || !InSettings(label.transform)
                || !(label.transform.parent is RectTransform row))
                return;

            if (row.GetComponent<Button>())
            {
                if (row.parent?.name != "_dolly_tabButtons")
                    Fit(label, row, row.rect.xMax, 22, TextAnchor.MiddleCenter);
                return;
            }
            if (label.name == "Text (Legacy)"
                && (row.name == "_gamepad_context_toggle" || row.name == "_gamepad_context_horizontalSelect"))
            {
                ScreenTextLayout.FitControl(label);
                return;
            }
            if (row.name.StartsWith("_header", StringComparison.OrdinalIgnoreCase))
            {
                Fit(label, row, row.rect.xMax, 24, TextAnchor.MiddleCenter);
                return;
            }
            if (label.name == "Text" && row.name.StartsWith("Header_", StringComparison.Ordinal))
            {
                ScreenTextLayout.CenterInk(label);
                Fit(label, row, row.rect.xMax, 22, TextAnchor.MiddleCenter);
                return;
            }
            if (row.GetComponent<Dropdown>() is Dropdown dropdown && dropdown.captionText == label)
            {
                if (IsLanguagePicker(dropdown))
                    RegisterPickerLabel(label);
                var arrow = row.Find("Arrow") as RectTransform;
                Fit(label, row, arrow ? Left(row, arrow) - 3f : row.rect.xMax - 24f, 20, TextAnchor.MiddleLeft);
                return;
            }
            if (!row.name.StartsWith("_cell_", StringComparison.OrdinalIgnoreCase)
                || !(label.name == "Text" || label.name.StartsWith("Text (", StringComparison.Ordinal)))
                return;

            var caption = label.text.TrimEnd('\r', '\n');
            if (caption != label.text)
                label.text = caption;
            float right = row.rect.xMax;
            for (int index = 0; index < row.childCount; index++)
            {
                if (!(row.GetChild(index) is RectTransform control) || control == label.transform
                    || !control.gameObject.activeSelf)
                    continue;
                if (control.GetComponent<Selectable>())
                {
                    var graphic = control.GetComponent<Toggle>()?.targetGraphic as Graphic;
                    var occupied = graphic ? graphic.rectTransform : control;
                    if (Right(row, occupied) > row.rect.center.x)
                        right = Mathf.Min(right, Left(row, occupied) - 5f);
                }
                else if (control.GetComponent<Text>()
                    && (control.name.EndsWith("Counter", StringComparison.OrdinalIgnoreCase)
                        || row.name == "_cell_cameraSensitivity" && control.name == "Text_02"))
                    right = Mathf.Min(right, Left(row, control) - 5f);
            }
            Fit(label, row, right, 23, TextAnchor.MiddleLeft);
        }

        private static float Left(RectTransform row, RectTransform control) =>
            row.InverseTransformPoint(control.TransformPoint(new Vector3(control.rect.xMin, 0f))).x;

        private static float Right(RectTransform row, RectTransform control) =>
            row.InverseTransformPoint(control.TransformPoint(new Vector3(control.rect.xMax, 0f))).x;

        private static void Fit(Text label, RectTransform row, float right, int size, TextAnchor anchor)
        {
            var bounds = row.rect;
            ScreenTextLayout.FitBoundedBox(label, row,
                Rect.MinMaxRect(bounds.xMin + 6f, bounds.yMin + 2f, right - 5f, bounds.yMax - 2f), size, anchor);
        }

        private static bool IsLanguagePicker(Dropdown dropdown) =>
            dropdown.options.Count >= 30 && LanguageManager.GetLanguage("hi-vnrevival", out var hindi)
                && dropdown.options.Any(option => option.text == hindi.info.name);

        private static void RegisterPickerLabel(Text label)
        {
            if (!LanguageLabels.TryGetValue(label, out _))
                LanguageLabels.Add(label, new PickerLabel());
            if (!string.IsNullOrEmpty(ScriptForPickerLabel(label))
                && FontManager.Fonts.TryGetValue("unifont", out var font) && font && label.font != font)
                label.font = font;
        }

        private static void RefreshDropdown(Dropdown __instance)
        {
            if (!InSettings(__instance.transform))
                return;
            var list = __instance.transform.Find("Dropdown List");
            if (!list)
                return;

            bool picker = IsLanguagePicker(__instance);
            foreach (var label in list.GetComponentsInChildren<Text>())
            {
                if (label.name != "Item Label")
                    continue;
                if (picker)
                    RegisterPickerLabel(label);
                ScreenTextLayout.FitControl(label);
                label.SetVerticesDirty();
            }
        }

        internal static string ScriptForPickerLabel(Text label)
        {
            if (!LanguageLabels.TryGetValue(label, out _))
                return null;
            foreach (var code in PickerScripts)
                if (LanguageManager.GetLanguage(code, out var language) && language.info.name == label.text)
                    return code;
            return "";
        }
    }
}

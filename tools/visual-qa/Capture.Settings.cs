using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private static readonly string[] SettingPages = { "video", "audio", "input", "network" };

    private string AuditSettings(string command, MainMenuManager menu)
    {
        Require(menu._mainMenuCondition == MainMenuCondition.MainMenu && !testPlayer,
            "Expected settings opened from the main menu");
        var manager = SettingsManager._current;
        var canvas = manager.transform.Find("Canvas_SettingsMenu");
        Require(canvas, "The stock settings canvas is missing");
        if (command == "settings-audit-open")
        {
            Field<Button>(menu, "_settingsButton").onClick.Invoke();
            return "settings opened";
        }
        Require(Field<MenuElement>(manager, "_settingsMenuElement").isEnabled, "The settings window is closed");

        if (command == "settings-audit-picker-open")
        {
            var type = AccessTools.TypeByName("Nessie.ATLYSS.EasySettings.Settings");
            var index = (int)AccessTools.Property(type, "ModTabIndex").GetValue(null);
            manager.Set_SettingMenuSelectionIndex(index);
            var picker = FindLanguagePicker(canvas);
            var language = LanguageManager.CurrentLanguage;
            foreach (var key in new[] { "SETTINGS_MOD_CELL_LOCALYSSATION_LANGUAGE", "SETTINGS_MOD_CELL_LOCALYSSATION_TRANSLATOR_MODE" })
                Require(language.TryGetString(key, out var caption)
                    && canvas.GetComponentsInChildren<Text>().Any(label => label.text == caption),
                    "Mods caption is untranslated: " + key);
            picker.Show();
            return "language dropdown opened";
        }
        if (command == "settings-audit-picker-close")
        {
            FindLanguagePicker(canvas).Hide();
            return "language dropdown closed";
        }
        if (command.StartsWith("settings-audit-picker-", StringComparison.Ordinal))
        {
            var picker = FindLanguagePicker(canvas);
            var list = picker.transform.Find("Dropdown List");
            Require(list, "Language options are not open");
            var scroll = list.GetComponent<ScrollRect>();
            var labels = list.GetComponentsInChildren<Text>().Where(x => x.name == "Item Label").ToArray();
            Require(labels.Length == picker.options.Count, "Not every language option is present");
            if (command.StartsWith("settings-audit-picker-option-", StringComparison.Ordinal))
            {
                var index = int.Parse(command.Split('-')[4]);
                var label = labels[index];
                Require(label.text == picker.options[index].text, "Language option changed order or identity");
                AssertVisibleOption(label, scroll.viewport);
                return label.text + " renders inside the viewport";
            }
            if (command.StartsWith("settings-audit-picker-position-", StringComparison.Ordinal))
            {
                var index = int.Parse(command.Split('-')[4]);
                FocusPickerOption(scroll, labels[index]);
                return labels[index].text + " positioned in the viewport";
            }
            if (command == "settings-audit-picker-focus")
            {
                var hindi = SceneLanguageName("hi-vnrevival");
                int index = Array.FindIndex(labels, x => x.text == hindi);
                Require(index >= 0, "Hindi entry is absent from the selection list");
                FocusPickerOption(scroll, labels[index]);
                return labels.Length + " language options, positioned at Hindi";
            }
            var nativeNames = new[] { "hi-vnrevival", "th-vnrevival", "he-vnrevival", "ar-vnrevival", "fa-vnrevival" };
            foreach (var code in nativeNames)
            {
                var label = labels.FirstOrDefault(x => x.text == SceneLanguageName(code));
                Require(label, "No picker entry for " + code);
                if (code == "hi-vnrevival")
                    AssertVisibleOption(label, scroll.viewport);
            }
            return SaveStoryFrame("settings-language-picker", labels.Length + " language entries; Hindi renders");
        }

        var args = command.Split('-');
        int tab = int.Parse(args[3]);
        int page = int.Parse(args[4]);
        var contentRoot = Field<RectTransform>(manager, "_" + SettingPages[tab] + "TabContent");
        var scroller = contentRoot.GetComponentInParent<ScrollRect>();
        Require(scroller, "Stock settings scroll view is missing");
        if (args[2] == "open")
        {
            if ((int)manager._currentSettingsMenuSelection != tab)
                manager.Set_SettingMenuSelectionIndex(tab);
            scroller.verticalNormalizedPosition = 1f - page / 2f;
            return "settings " + SettingPages[tab] + " page " + page;
        }

        Canvas.ForceUpdateCanvases();
        if (args[2] == "layout" || args[2] == "check")
        {
            if (tab == 0)
            {
                AssertDropdownOptions(Field<Dropdown>(manager, "_screenModeDropdown"), "SETTINGS_VIDEO_CELL_SCREEN_MODE", 3);
                AssertDropdownOptions(Field<Dropdown>(manager, "_textureFilterDropdown"), "SETTINGS_VIDEO_CELL_TEXTURE_FILTERING", 2);
            }
            if (tab == 2)
                AssertDropdownOptions(manager._inputAxisTypeDropdown, "SETTINGS_INPUT_CELL_AXIS_TYPE", 1);
            var text = contentRoot.GetComponentsInChildren<Text>().Where(label =>
                label.isActiveAndEnabled && !label.canvasRenderer.cull
                && label.canvasRenderer.GetInheritedAlpha() > .2f
                && !string.IsNullOrWhiteSpace(label.text)).ToArray();
            var findings = text.Where(label =>
                label.transform.parent.name.StartsWith("_cell_", StringComparison.Ordinal)
                || label.GetComponentInParent<Button>() || label.transform.parent.name.StartsWith("_header_", StringComparison.OrdinalIgnoreCase))
                .Select(InspectCreationCaption).Where(finding => finding != null).ToArray();
            var marker = text.Length + " active labels; " + (findings.Length == 0 ? "bounds-ok" : string.Join(" | ", findings));
            if (args[2] == "check")
                return marker;
            return SaveStoryFrame("settings-" + SettingPages[tab] + "-" + page, marker);
        }
        throw new InvalidOperationException("Unknown settings audit action");
    }

    private static void AssertDropdownOptions(Dropdown dropdown, string key, int count)
    {
        var language = LanguageManager.CurrentLanguage;
        for (int index = 0; index < count; index++)
            Require(language.TryGetString($"{key}_OPTION_{index + 1}", out var translated)
                && dropdown.options[index].text == translated,
                $"Options for {dropdown.name} are stale: option {index + 1} reads {dropdown.options[index].text}");
        Require(dropdown.captionText.text == dropdown.options[dropdown.value].text, $"Caption for {dropdown.name} is stale");
    }

    private static void FocusPickerOption(ScrollRect scroll, Text label)
    {
        var content = scroll.content;
        var center = label.rectTransform.TransformPoint(label.rectTransform.rect.center);
        float position = content.rect.yMax - content.InverseTransformPoint(center).y;
        scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01((position - scroll.viewport.rect.height / 2f)
            / Mathf.Max(1f, content.rect.height - scroll.viewport.rect.height));
    }

    private static void AssertVisibleOption(Text label, RectTransform viewport)
    {
        Canvas.ForceUpdateCanvases();
        var mesh = label.canvasRenderer.GetMesh();
        Require(mesh && mesh.vertexCount > 0, "Language name has no rendered glyphs: " + label.text);
        var min = viewport.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.min));
        var max = viewport.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.bounds.max));
        Require(viewport.rect.Contains(min) && viewport.rect.Contains(max),
            $"Language name falls outside the visible list: {label.text}, {min}, {max}, viewport {viewport.rect}");
    }

    private static string SceneLanguageName(string code)
    {
        Require(LanguageManager.GetLanguage(code, out var language), "Missing package locale " + code);
        return language.info.name;
    }

    private static Dropdown FindLanguagePicker(Transform canvas)
    {
        var hindi = SceneLanguageName("hi-vnrevival");
        return canvas.GetComponentsInChildren<Dropdown>(true).Single(x =>
            x.options.Count >= 30 && x.options.Any(option => option.text == hindi));
    }
}

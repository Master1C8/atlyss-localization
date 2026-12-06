using System;
using System.Collections.Generic;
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

        if (command.StartsWith("settings-audit-language ", StringComparison.Ordinal))
        {
            string code = command.Substring("settings-audit-language ".Length);
            var name = SceneLanguageName(code);
            var picker = FindLanguagePicker(canvas);
            int option = picker.options.FindIndex(item => item.text == name);
            Require(option >= 0, "Missing the stock dropdown option for " + code);
            if (picker.value != option)
                picker.value = option;
            else if (LanguageManager.CurrentLanguage.info.code != code)
                picker.onValueChanged.Invoke(option);
            Require(LanguageManager.CurrentLanguage.info.code == code && picker.captionText.text == name,
                "The stock language picker did not apply " + code);
            return code + " selected in the language picker";
        }
        if (command.StartsWith("settings-audit-strafe-", StringComparison.Ordinal))
        {
            var strafe = manager._inputStrafeMode;
            const string key = "SETTINGS_INPUT_CELL_KEYBINDING_STRAFE_MODE";
            if (command == "settings-audit-strafe-open")
            {
                var scroll = strafe.GetComponentInParent<ScrollRect>();
                Require((int)manager._currentSettingsMenuSelection == 2 && scroll && strafe.isActiveAndEnabled,
                    "Expected the keyboard strafe setting");
                AssertDropdownOptions(strafe, key, 2);
                FocusPickerOption(scroll, strafe.captionText);
                strafe.Show();
                return "opened the stock strafe options";
            }
            if (command == "settings-audit-strafe-close")
            {
                strafe.Hide();
                return "closed the stock strafe options";
            }
            var list = strafe.transform.Find("Dropdown List");
            Require(command == "settings-audit-strafe-frame" && list, "Expected the open strafe options");
            var options = list.GetComponentsInChildren<Text>().Where(item => item.name == "Item Label");
            Require(options.Select(item => item.text).SequenceEqual(new[] { SceneText(key + "_OPTION_1"), SceneText(key + "_OPTION_2") }),
                "Expected both localized strafe choices in stock order");
            return AuditSurface("settings-strafe-options", canvas, screenshotPrefix: "");
        }
        if (command.StartsWith("settings-audit-bind-", StringComparison.Ordinal))
        {
            var bindings = Field<KeyBindButton[]>(manager, "keyBindButtons");
            var binding = bindings[0];
            var waiting = AccessTools.Field(typeof(SettingsManager), "_waitingForKey");
            var current = AccessTools.Field(typeof(SettingsManager), "_currentKeyBindButton");
            if (command == "settings-audit-bind-open")
            {
                Require((int)manager._currentSettingsMenuSelection == 2 && !Input.anyKey
                    && bindings.All(item => item._button.interactable), "Expected the keyboard bindings in their idle state");
                var scroll = binding._button.GetComponentInParent<ScrollRect>();
                Require(scroll && binding._button.isActiveAndEnabled, "Expected the stock keyboard binding control");
                FocusPickerOption(scroll, binding._buttonLabel);
                binding._button.onClick.Invoke();
                Require(binding.waitForKeyPress && ReferenceEquals(current.GetValue(manager), binding),
                    "The stock binding picker did not start");
                return "opened the stock key capture";
            }
            Require(binding.waitForKeyPress && (bool)waiting.GetValue(manager), "The stock key capture is inactive");
            if (command == "settings-audit-bind-frame")
            {
                Require(binding._buttonLabel.text == SceneText("VNREVIVAL_LITERAL_100666207_223"),
                    "The key capture prompt is untranslated: " + binding._buttonLabel.text);
                return AuditSurface("settings-keybind-listening", canvas, screenshotPrefix: "");
            }
            Require(command == "settings-audit-bind-cancel", "Unknown binding audit action");
            binding.waitForKeyPress = false;
            current.SetValue(manager, null);
            waiting.SetValue(manager, false);
            foreach (var item in bindings)
                item._button.interactable = true;
            return "reset the waiting state without binding a key";
        }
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
            string hindiShape = null;
            foreach (var code in nativeNames)
            {
                var label = labels.FirstOrDefault(x => x.text == SceneLanguageName(code));
                Require(label, "No picker entry for " + code);
                if (code == "hi-vnrevival")
                {
                    AssertVisibleOption(label, scroll.viewport);
                    hindiShape = AssertHindiPickerShape(label);
                }
            }
            return AuditSurface("settings-language-picker", canvas, labels.Length + " language entries; " + hindiShape,
                screenshotPrefix: "");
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
                AssertResolutionCaptions(manager);
                AssertDropdownOptions(Field<Dropdown>(manager, "_screenModeDropdown"), "SETTINGS_VIDEO_CELL_SCREEN_MODE", 3);
                AssertDropdownOptions(Field<Dropdown>(manager, "_textureFilterDropdown"), "SETTINGS_VIDEO_CELL_TEXTURE_FILTERING", 2);
                AssertSettingCaption(contentRoot, "_cell_setCursor", "SETTINGS_VIDEO_CELL_CURSOR_GRAPHIC");
                if (LanguageManager.CurrentLanguage.info.code == "cs-vnrevival")
                    AssertSettingCaption(contentRoot, "_header_PostProcessing", "SETTINGS_VIDEO_HEADER_POST_PROCESSING");
                if (LanguageManager.CurrentLanguage.info.code == "fil-vnrevival")
                {
                    AssertSettingCaption(contentRoot, "_cell_verticalSync", "SETTINGS_VIDEO_CELL_VERTICAL_SYNC");
                    AssertSettingCaption(contentRoot, "_cell_useHardwareCursor", "SETTINGS_VIDEO_CELL_HARDWARE_CURSOR");
                }
            }
            if (tab == 2)
            {
                if (page == 0)
                    AssertCameraSensitivityGap(manager);
                AssertDropdownOptions(manager._inputAxisTypeDropdown, "SETTINGS_INPUT_CELL_AXIS_TYPE", 1);
                AssertDropdownOptions(manager._inputStrafeMode, "SETTINGS_INPUT_CELL_KEYBINDING_STRAFE_MODE", 2);
                AssertSettingCaption(canvas, "_gamepad_context_toggle", "VNREVIVAL_SETTINGS_GAMEPAD_TOGGLE", "Text (Legacy)");
                AssertSettingCaption(canvas, "_gamepad_context_horizontalSelect", "VNREVIVAL_SETTINGS_GAMEPAD_SELECT", "Text (Legacy)");
            }
            if (tab == 3)
                AssertSettingCaption(contentRoot, "_cell_displayHostTag", "SETTINGS_NETWORK_CELL_DISPLAY_HOST_TAG");
            var text = contentRoot.GetComponentsInChildren<Text>().Where(label =>
                label.isActiveAndEnabled && !label.canvasRenderer.cull
                && label.canvasRenderer.GetInheritedAlpha() > .2f
                && !string.IsNullOrWhiteSpace(label.text)).ToArray();
            foreach (var section in text.Where(label => label.name == "Text"
                && label.transform.parent.name.StartsWith("Header_", StringComparison.Ordinal)))
            {
                var heading = (RectTransform)section.transform.parent;
                var mesh = section.canvasRenderer.GetMesh();
                Require(mesh && mesh.vertexCount > 0, "The binding section heading did not render: " + section.text);
                float bottom = heading.InverseTransformPoint(section.rectTransform.TransformPoint(mesh.bounds.min)).y;
                float top = heading.InverseTransformPoint(section.rectTransform.TransformPoint(mesh.bounds.max)).y;
                Require(bottom >= heading.rect.yMin && top <= heading.rect.yMax,
                    "The binding section caption spills out of its heading: " + section.text);
            }
            var findings = text.Where(label =>
                label.transform.parent.name.StartsWith("_cell_", StringComparison.Ordinal)
                || label.GetComponentInParent<Button>() || label.transform.parent.name.StartsWith("_header_", StringComparison.OrdinalIgnoreCase))
                .Select(InspectCreationCaption).Where(finding => finding != null).ToArray();
            var marker = text.Length + " active labels; " + (findings.Length == 0 ? "bounds-ok" : string.Join(" | ", findings));
            if (args[2] == "check")
                return marker;
            return AuditSurface("settings-" + SettingPages[tab] + "-" + page, contentRoot, marker, screenshotPrefix: "");
        }
        throw new InvalidOperationException("Unknown settings audit action");
    }

    private static void AssertSettingCaption(Transform content, string row, string key, string name = "Text")
    {
        var label = content.Find(row + "/" + name)?.GetComponent<Text>();
        Require(label, $"Missing stock caption transform {row}/{name} for {key}");
        Require(label.text == SceneText(key), $"Unexpected caption for {key}: {label.text}");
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

    private static void AssertResolutionCaptions(SettingsManager manager)
    {
        var resolutions = Field<List<Resolution>>(manager, "_filteredResolutions");
        var dropdown = Field<Dropdown>(manager, "_fullScreenResolutionDropdown");
        var unit = SceneText("VNREVIVAL_LITERAL_100666219_261");
        Require(dropdown.options.Count == resolutions.Count, "Resolution options changed count");
        for (int index = 0; index < resolutions.Count; index++)
        {
            var mode = resolutions[index];
            var expected = FormattableString.Invariant($"{mode.width}x{mode.height} {mode.refreshRate}{unit}");
            Require(dropdown.options[index].text == expected,
                "The resolution option is stale: " + dropdown.options[index].text + " / " + expected);
        }
        Require(resolutions.Count == 0 || dropdown.captionText.text == dropdown.options[dropdown.value].text,
            "The selected resolution caption is stale");
    }

    private static void AssertCameraSensitivityGap(SettingsManager manager)
    {
        var value = Field<Text>(manager, "_cameraSensitivityText");
        Require(value && value.isActiveAndEnabled && !value.canvasRenderer.cull,
            "Expected the stock camera-sensitivity readout on the first input page");
        var row = (RectTransform)value.transform.parent;
        var caption = row.Find("Text")?.GetComponent<Text>();
        var ink = caption ? caption.canvasRenderer.GetMesh() : null;
        Require(ink && ink.vertexCount > 0, "Camera-sensitivity caption did not render");
        float captionRight = row.InverseTransformPoint(caption.rectTransform.TransformPoint(ink.bounds.max)).x;
        float valueLeft = row.InverseTransformPoint(value.rectTransform.TransformPoint(value.rectTransform.rect.min)).x;
        Require(captionRight + 2f <= valueLeft, $"Camera-sensitivity caption overlaps its readout: {caption.text}");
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

    private static string AssertHindiPickerShape(Text label)
    {
        Require(label.text == "हिन्दी" && label.mainTexture == Texture2D.whiteTexture,
            "Expected the stock Hindi label to use the vector renderer");
        var renderer = AccessTools.TypeByName("VNRevival.Atlyss.ComplexScriptText");
        var layout = AccessTools.DeclaredMethod(renderer, "Get", new[] { typeof(Text) }).Invoke(null, new object[] { label });
        Require(layout != null, "No complex-script layout was produced for the Hindi picker row");
        var line = Field<System.Collections.IEnumerable>(layout, "Lines").Cast<object>().Single();
        var glyphs = Field<System.Collections.IEnumerable>(line, "Clusters").Cast<object>()
            .SelectMany(cluster => Field<System.Collections.IEnumerable>(cluster, "Glyphs").Cast<object>())
            .Select(glyph => Field<uint>(glyph, "Index")).ToArray();
        // Reference IDs for हिन्दी from HarfBuzz using the packaged Noto Sans Devanagari face.
        uint[] expected = { 544, 88, 245, 73, 33 };
        Require(glyphs.SequenceEqual(expected), "Hindi picker glyph order or half-form is incorrect: " + string.Join(",", glyphs));
        return "Hindi vector glyphs " + string.Join(",", glyphs);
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

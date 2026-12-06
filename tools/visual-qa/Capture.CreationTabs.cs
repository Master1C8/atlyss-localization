using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private static readonly string[] CreationTabs = { "color", "head", "body", "trait" };

    private string AuditCreationTab(string command, MainMenuManager menu)
    {
        Require(menu._mainMenuCondition == MainMenuCondition.CharacterCreation && !testPlayer,
            "Expected unsaved character creation");
        var creator = Find<CharacterCreationManager>();
        var tabs = Field<MenuElement[]>(creator, "_customizationTabs");
        Require(tabs.Length == CreationTabs.Length, "Unexpected customization tab count");
        if (command == "tab-open-randomize")
        {
            Require(!Field<bool>(creator, "_confirmRandomizeApplied"), "Randomization confirmation is suppressed");
            creator.RandomizeAll();
            return "confirmation requested";
        }
        if (command == "tab-cancel-randomize")
        {
            Field<Button>(creator, "_confirmRandomize_returnButton").onClick.Invoke();
            Require(!Field<bool>(creator, "_isConfirmingRandomize"), "Confirmation failed to close");
            return "confirmation cancelled";
        }

        var action = command.Split('-');
        var popup = action[2] == "randomize";
        var index = popup ? -1 : int.Parse(action[2], CultureInfo.InvariantCulture);
        if (action[1] == "open")
        {
            creator.SelectCustomizationTab(index);
            return "selected " + CreationTabs[index];
        }

        Transform panel;
        if (popup)
        {
            var dialog = Field<MenuElement>(creator, "_confirmRandomizeDolly");
            Require(dialog.isEnabled, "The randomization confirmation is hidden");
            panel = dialog.transform;
        }
        else
        {
            Require(tabs[index].isEnabled && tabs.Count(tab => tab.isEnabled) == 1, "Wrong customization tab");
            panel = tabs[index].transform;
        }
        var labels = panel.GetComponentsInChildren<Text>().Where(label =>
            label.isActiveAndEnabled && label.canvasRenderer.GetInheritedAlpha() > .15f
            && !string.IsNullOrWhiteSpace(label.text) && IsCreationTabCaption(label.name)).ToArray();
        Require(labels.Length >= (popup ? 2 : 4), "Expected visible localized labels");
        foreach (var label in labels.Where(label => label.text.Any(character => "âãäêëçüöőűşğİıó".Contains(character))))
        {
            Require(label.font && label.font.name != "OLDSH___",
                "Creation caption still uses a stock font with incomplete glyphs: " + label.text);
        }

        var findings = labels.Select(InspectCreationCaption).Where(finding => finding != null).ToArray();
        var summary = labels.Length + " labels; " + (findings.Length == 0 ? "bounds-ok" : string.Join(" | ", findings));
        if (index == 0)
            summary += "; " + CheckAppearanceColorBounds((RectTransform)panel);
        if (index == 1 || index == 2)
            CheckAppearanceSelectors(panel);
        if (popup)
        {
            foreach (string field in new[] { "_confirmRandomize_confirmButton", "_confirmRandomize_returnButton" })
            {
                var button = Field<Button>(creator, field);
                CheckAppearanceCaptionInk(button.GetComponentInChildren<Text>(), (RectTransform)button.transform,
                    button.name, 3f);
            }
        }
        if (index == 3)
        {
            var reset = panel.GetComponentsInChildren<Button>().Single(button => button.name == "_button_resetAtbPoints");
            var caption = reset.GetComponentInChildren<Text>();
            Canvas.ForceUpdateCanvases();
            CheckAppearanceCaptionInk(caption, (RectTransform)reset.transform, "reset points");
        }
        var kind = popup ? "randomize" : CreationTabs[index];
        return action[1] == "frame"
            ? AuditSurface("creation-" + kind, panel, summary, screenshotPrefix: "")
            : summary;
    }

    private static void CheckAppearanceSelectors(Transform panel)
    {
        Canvas.ForceUpdateCanvases();
        foreach (var label in panel.GetComponentsInChildren<Text>().Where(text => IsAppearanceSelector(text.name)
            && text.isActiveAndEnabled && !string.IsNullOrWhiteSpace(text.text)))
        {
            var arrow = (RectTransform)label.transform.Find("_button_rightSelect");
            Require(arrow, "Expected the first stock arrow for " + label.name);
            var mesh = label.canvasRenderer.GetMesh();
            Require(mesh && mesh.vertexCount > 0, "The appearance selector caption did not render: " + label.name);
            float arrowStart = label.rectTransform.InverseTransformPoint(arrow.TransformPoint(arrow.rect.min)).x;
            Require(mesh.bounds.max.x <= arrowStart - 2f,
                $"The appearance selector caption touches its first arrow: {label.text}; ink {mesh.bounds.max.x:F2}; arrow {arrowStart:F2}; font {label.font.name}");
        }
    }

    private static void CheckAppearanceCaptionInk(Text caption, RectTransform field, string control, float inset = 0f)
    {
        var mesh = caption ? caption.canvasRenderer.GetMesh() : null;
        Require(mesh && mesh.vertexCount > 0, "No readable caption for " + control);
        var minimum = field.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.min));
        var maximum = field.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.max));
        Require(minimum.x >= field.rect.xMin + inset && maximum.x <= field.rect.xMax - inset
            && minimum.y >= field.rect.yMin + inset && maximum.y <= field.rect.yMax - inset,
            $"Caption exceeds the stock field for {control}: {caption.text}; "
            + $"ink {minimum} to {maximum}; field {field.rect}");
    }

    private static bool IsAppearanceSelector(string name) => name == "_characterButtonSelector_tail"
        || name.StartsWith("_characterButtons_", StringComparison.Ordinal);

    private static bool IsCreationTabCaption(string name) => name == "_customizer_header"
        || name == "_text_header_01" || name == "_text_header_02"
        || name == "_customizer_header_01" || name == "_customizer_header_02"
        || name == "_text_gearDye" || name == "_text_atbHeader" || name == "_tag"
        || name == "_text_strengthAttribute" || name == "_text_mindAttribute"
        || name == "_text_dexterityAttribute" || name == "_text_vitalityAttribute"
        || IsAppearanceSelector(name) || name == "Label"
        || name.StartsWith("Text (Legacy)", StringComparison.Ordinal);

    private static string InspectCreationCaption(Text label)
    {
        var mesh = label.canvasRenderer.GetMesh();
        if (!mesh || mesh.vertexCount == 0)
            return label.name + " has no rendered text";
        var box = label.rectTransform.rect;
        var ink = mesh.bounds;
        var overflow = Mathf.Max(box.xMin - ink.min.x, ink.max.x - box.xMax,
            box.yMin - ink.min.y, ink.max.y - box.yMax);
        var fontSize = label.cachedTextGenerator.fontSizeUsedForBestFit;
        if (fontSize <= 0 || !label.resizeTextForBestFit)
            fontSize = label.fontSize;
        return overflow > 5f || fontSize < 9
            ? string.Format(CultureInfo.InvariantCulture, "{0} ({1}): size {2}, overflow {3:0.0}",
                label.name, label.text, fontSize, overflow)
            : null;
    }
}

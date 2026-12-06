using System;
using System.Linq;
using Localyssation.LanguageModule;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private string AuditCharacterSelection(string command, MainMenuManager menu)
    {
        Require(testPlayer && menu._mainMenuCondition == MainMenuCondition.CharacterSelect
            && !Player._mainPlayer && !NetworkServer.active && !NetworkClient.active,
            "Expected character selection with the unsaved QA character");
        var profiles = ProfileDataManager._current;
        var picker = menu._characterSelectManager;
        var testSlot = Array.FindIndex(profiles._characterFiles, file => ReferenceEquals(file, testCharacterFile));
        Require(picker && testSlot >= 0 && testCharacterFile != null && !testCharacterFile._isEmptySlot,
            "The created in-memory profile is absent from the active character selection");
        int testPage = testSlot / 7;
        switch (command)
        {
            case "selection-audit-page":
                Require(!picker._deleteCharacterPrompt, "Close the prompt before paging");
                picker.SelectedSlotPage = testPage;
                Field<Button>(picker, "_nextSlotPageButton").onClick.Invoke();
                Require(picker.SelectedSlotPage == (testPage + 1) % 15, "Stock page navigation did not change page");
                return "next stock character page selected";
            case "selection-audit-page-frame":
                var page = Field<Text>(picker, "_pageTextCounter");
                Require(picker.SelectedSlotPage == (testPage + 1) % 15 && page.isActiveAndEnabled
                    && page.text == string.Format(SceneText("MAIN_MENU_PAGER"), picker.SelectedSlotPage + 1),
                    "The page counter does not match the selected character page");
                return AuditSurface("character-next-page", picker._characterSelectCanvasObject.transform);
            case "selection-audit-test-slot":
                picker.SelectedSlotPage = testPage;
                profiles.Set_FileIndex(testSlot);
                Require(ReferenceEquals(profiles._characterFile, testCharacterFile), "Expected the in-memory QA slot");
                return "selected the unsaved QA character";
            case "selection-audit-occupied-frame":
                Require(profiles.SelectedFileIndex == testSlot && !picker._deleteCharacterPrompt
                    && Field<Button>(picker, "_characterDeleteButton").IsInteractable(),
                    "The stock occupied slot actions are unavailable");
                var select = Field<Text>(picker, "_enterGameButtonText");
                Require(select.text == SceneText("CHARACTER_SELECT_BUTTON_SELECT_CHARACTER"),
                    "The occupied slot action did not use the active locale: " + select.text);
                var canvas = picker._characterSelectCanvasObject;
                var entry = Array.Find(canvas.GetComponentsInChildren<CharacterSelectListDataEntry>(),
                    value => value._dataID == testSlot && ReferenceEquals(value._characterFileData, testCharacterFile));
                Require(entry && Field<TMP_Text>(entry, "_characterNicknameText").text == testCharacterFile._nickName,
                    "The stock slot does not display the disposable character");
                CheckSelectedSlotNumber(canvas.transform);
                CheckOccupiedSlotDetails(entry);
                return AuditSurface("character-occupied-slot", canvas.transform);
            case "selection-audit-delete-open":
                Require(profiles.SelectedFileIndex == testSlot && !picker._deleteCharacterPrompt,
                    "Expected the selected unsaved QA character");
                picker.Init_DeleteCharacterPrompt(true);
                return "opened stock deletion confirmation for the QA character";
            case "selection-audit-delete-frame":
                var prompt = Field<MenuElement>(picker, "_deleteCharacterPromptElement");
                Require(profiles.SelectedFileIndex == testSlot && picker._deleteCharacterPrompt && prompt.isEnabled
                    && !Field<Button>(picker, "_characterDeleteConfirmButton").IsInteractable(),
                    "Expected the stock confirmation with deletion disabled");
                var placeholder = Field<InputField>(picker, "_characterDeleteConfirmInput").placeholder as Text;
                string[] translations =
                {
                    "VNREVIVAL_STATIC_DF05750AE50E05F43DF592D47A40BFBC52ECC15F6F55CFCCED9CD245DB05526F",
                    "VNREVIVAL_STATIC_5179D7A145B822F01CCD90B422D4A7D13B14F9D7A3B74443F515C86CF50CCCAE",
                    "VNREVIVAL_STATIC_F88D45CCD73D8D2F93DE7931AF0EBC2B980EC02B7554C0CD27B44153D82FF8E4",
                    "VNREVIVAL_STATIC_A2AAF4BA01CDC6E14BBFBF1FEF469539B7D7FABFD28DE1F6C0A654E69DE6FD82",
                };
                Require(placeholder && Array.Exists(translations, key => SceneText(key) == placeholder.text),
                    "Character deletion placeholder did not follow the active locale: " + placeholder?.text);
                Canvas.ForceUpdateCanvases();
                var backdrop = prompt.transform.Find("_backdrop_deleteCharacter") as RectTransform;
                Require(backdrop, "Expected the stock character deletion backdrop");
                var instruction = backdrop.Find("_text_characterDeletePrompt")?.GetComponent<Text>();
                var language = LanguageManager.CurrentLanguage;
                const string rootSceneInstruction =
                    "VNREVIVAL_UI_VARIANT_2E3BB14E47D3EA0908DE9843DE57A63A78F27DD865654C405E9FE41A13D0D9F1";
                string expectedInstruction = language.TryGetString(rootSceneInstruction, out var localized)
                    ? localized : SceneText("CHARACTER_SELECT_CHARACTER_DELETE_PROMPT_TEXT");
                Require(instruction && instruction.text == expectedInstruction,
                    "Expected the localized instruction above the empty input");
                AssertModalCaptionBounds(instruction, backdrop);
                var inputBox = (RectTransform)placeholder.transform.parent;
                var instructionInk = instruction.canvasRenderer.GetMesh().bounds;
                float instructionBottom = backdrop.InverseTransformPoint(instruction.rectTransform.TransformPoint(instructionInk.min)).y;
                float inputTop = backdrop.InverseTransformPoint(inputBox.TransformPoint(inputBox.rect.max)).y;
                Require(instructionBottom >= inputTop + 2f, "Deletion instructions overlap the name field");
                foreach (var field in new[] { "_button_confirmDeleteCharacter", "_button_deletePrompt_return" })
                {
                    var button = backdrop.Find(field) as RectTransform;
                    Require(button, "Missing character deletion control " + field);
                    AssertModalCaptionBounds(button.GetComponentInChildren<Text>(), button);
                }
                return AuditSurface("character-delete-confirmation", prompt.transform,
                    "localized empty input, instruction and button captions within their fields");
            case "selection-audit-delete-close":
                picker.Init_DeleteCharacterPrompt(false);
                Require(!picker._deleteCharacterPrompt && profiles.SelectedFileIndex == testSlot
                    && !profiles._characterFile._isEmptySlot, "The QA profile did not survive cancellation");
                return "closed the confirmation without deletion";
            default:
                throw new ArgumentException("Unknown character-selection audit action");
        }
    }

    private static void CheckSelectedSlotNumber(Transform picker)
    {
        Canvas.ForceUpdateCanvases();
        var slot = picker.GetComponentsInChildren<CharacterSelectListDataEntry>().Single(entry =>
            entry._dataID == ProfileDataManager._current.SelectedFileIndex);
        var highlight = Field<Image>(slot, "_selectedImage");
        Require(highlight && highlight.gameObject.activeInHierarchy, "Expected the selected stock slot border");
        var caption = slot._fileNumberText;
        var mesh = caption.canvasRenderer.GetMesh();
        Require(mesh && mesh.vertexCount > 0, "No visible number for the selected slot");
        var frame = highlight.rectTransform;
        var box = frame.rect;
        var inkLeft = frame.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.min)).x;
        var inkRight = frame.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.max)).x;
        float margin = box.width * .10f;
        Require(inkLeft >= box.xMin + margin && inkRight <= box.xMax - margin,
            $"Slot number encroaches on its stock corner ornaments: {inkLeft:F1}, {inkRight:F1} / {box}");
    }

    private static void CheckOccupiedSlotDetails(CharacterSelectListDataEntry slot)
    {
        var details = Field<TMP_Text>(slot, "_characterInfoText");
        var emblem = Field<Image>(slot, "_classEmblemIcon");
        Require(details && emblem && !string.IsNullOrWhiteSpace(details.text),
            "Expected the occupied slot level and class descriptor");
        var icon = emblem.rectTransform;
        var labelBox = details.rectTransform;
        float right = labelBox.InverseTransformPoint(icon.TransformPoint(icon.rect.min)).x;
        var overlay = details.GetComponentInChildren<Text>();
        if (overlay && overlay.isActiveAndEnabled)
        {
            Require(overlay.text == details.text, "The shaped slot descriptor differs from the authored stock caption");
            var ink = overlay.canvasRenderer.GetMesh();
            Require(ink && ink.vertexCount > 0
                && labelBox.InverseTransformPoint(overlay.rectTransform.TransformPoint(ink.bounds.max)).x < right - 1f,
                "The shaped slot descriptor reaches the class emblem");
        }
        else
        {
            details.ForceMeshUpdate();
            Require(!details.isTextTruncated && details.textInfo.characterInfo.Take(details.textInfo.characterCount)
                .Where(glyph => glyph.isVisible).All(glyph => glyph.topRight.x < right - 1f),
                "The slot descriptor is clipped or reaches the class emblem");
        }
    }

    private static void AssertModalCaptionBounds(Text label, RectTransform frame)
    {
        var painted = label ? label.canvasRenderer.GetMesh() : null;
        Require(painted && painted.vertexCount > 0, "No readable caption for " + frame.name);
        var ink = painted.bounds;
        var minimum = frame.InverseTransformPoint(label.rectTransform.TransformPoint(ink.min));
        var maximum = frame.InverseTransformPoint(label.rectTransform.TransformPoint(ink.max));
        Require(minimum.x >= frame.rect.xMin && maximum.x <= frame.rect.xMax
            && minimum.y >= frame.rect.yMin && maximum.y <= frame.rect.yMax,
            "Character deletion caption exceeds its visible field: " + label.text);
    }
}

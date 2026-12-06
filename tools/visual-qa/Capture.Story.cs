using System;
using System.Globalization;
using System.IO;
using System.Linq;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private DialogTrigger sceneActor;
    private ScriptableQuest sceneQuest;
    private SkillListDataEntry sceneSkill;

    private void RecordStoryText(string screen, Text slot = null, params Text[] captions)
    {
        var chat = Player._mainPlayer._chatBehaviour?._chatAssets;
        if (!chat)
            return;
        var locale = LanguageManager.CurrentLanguage.info.code;
        var feed = chat._gameLogicText;
        var overlay = feed.transform.Find("VNRevival Game Feed")?.GetComponent<Text>();
        File.WriteAllLines(Path.Combine(root, locale + "-" + screen + "-text.txt"), new[]
        {
            $"Chat alpha={chat._chatboxTextGroup.alpha}: {chat._chatText.text}",
            $"Game logic alpha={chat._gameLogicGroup.alpha} font={feed.font.name} size={feed.fontSize}: {feed.text}",
            $"Trigger alpha={chat._triggerMessageText.canvasRenderer.GetInheritedAlpha()}: {chat._triggerMessageText.text}",
            overlay ? $"Localized feed active={overlay.isActiveAndEnabled} size={overlay.cachedTextGenerator.fontSizeUsedForBestFit}: "
                + overlay.text : string.Empty,
            slot ? $"Quest slot bounds={slot.rectTransform.rect.size} font={slot.font.name} size={slot.fontSize} "
                + $"fit={slot.cachedTextGenerator.fontSizeUsedForBestFit}: {slot.text}" : string.Empty,
        }.Concat(captions.Where(label => label && label.isActiveAndEnabled)
            .Select(label => label.name + ": " + label.text)));
    }

    private void PositionSkillTooltip()
    {
        sceneSkill.Init_SkillToolTipInfo();
        var skillTip = ToolTipManager._current._skillToolTip;
        var origin = Cursor.visible ? Input.mousePosition : new Vector3(Screen.width / 2f, Screen.height / 2f);
        skillTip.Set_TooltipAnchorPos(new Vector3(Screen.width * 0.23f, Screen.height * 0.48f) - origin);
        skillTip._toolTipMenuElement.isEnabled = true;
        skillTip._tooltipGroup.alpha = 1f;
    }

    private string AuditRecallTiming(SkillToolTip tooltip)
    {
        Require(tooltip._scriptSkill && tooltip._scriptSkill._skillName == "Recall",
            "Expected the original Recall timing values");
        var parameters = tooltip._scriptSkill._skillRankParams;
        var cast = Field<Text>(tooltip, "_castTime");
        var cooldown = Field<Text>(tooltip, "_coolDown");
        foreach (var (caption, expected) in new[]
        {
            (cast, string.Format(SceneText("FORMAT_SKILL_TOOLTIP_CAST_TIME"), parameters._baseCastTime)),
            (cooldown, string.Format(SceneText("FORMAT_SKILL_TOOLTIP_COOLDOWN"), parameters._baseCooldown)),
        })
        {
            var row = (RectTransform)caption.transform.parent;
            var mesh = caption.canvasRenderer.GetMesh();
            Require(caption.isActiveAndEnabled && caption.text == expected && mesh && mesh.vertexCount > 0,
                "Expected the stock skill timing and authored label: " + expected + " / " + caption.text);
            var low = row.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.min));
            var high = row.InverseTransformPoint(caption.rectTransform.TransformPoint(mesh.bounds.max));
            Require(low.x >= row.rect.xMin && high.x <= row.rect.xMax
                && low.y >= row.rect.yMin && high.y <= row.rect.yMax,
                $"Skill timing ink crosses {row.name}: {caption.text} at {low}–{high} vs {row.rect}");
        }
        var locale = LanguageManager.CurrentLanguage.info.code;
        var skills = TabMenu._current._skillsCell;
        var grid = skills.GetComponentsInChildren<TMP_Text>()
            .Where(label => label.isActiveAndEnabled && !string.IsNullOrWhiteSpace(label.text))
            .ToArray();
        if (locale == "nl-vnrevival")
        {
            string onePoint = string.Format(SceneText("SKILL_POINT_COST_FORMAT"), 1);
            Require(grid.Any(label => label.text == onePoint), "Missing the authored one-point cost in the stock skill grid");
        }
        File.WriteAllLines(Path.Combine(root, locale + "-skill-grid-text.txt"),
            grid.Select(label => label.name + ": " + label.text));
        return AuditSurface("skill-recall", tooltip.transform, "authored cast and cooldown captions in separate rows");
    }

    private static string SceneText(string key)
    {
        var language = LanguageManager.CurrentLanguage;
        if (language == null || !language.TryGetString(key, out var value) || string.IsNullOrEmpty(value))
            throw new InvalidOperationException("Missing localized scene marker " + key);
        return value;
    }

    private static bool HasActiveText(string value) =>
        UnityEngine.Object.FindObjectsOfType<Text>().Any(field => field.isActiveAndEnabled && field.text == value);

    private static string ActiveSceneText(params string[] keys)
    {
        var language = LanguageManager.CurrentLanguage;
        foreach (var key in keys)
            if (language != null && language.TryGetString(key, out var value) && !string.IsNullOrEmpty(value)
                && HasActiveText(value))
                return value;
        throw new InvalidOperationException("The localized scene caption is not visible: " + keys[0]);
    }

    private string SaveStoryFrame(string suffix, string marker)
    {
        var code = LanguageManager.CurrentLanguage?.info.code;
        Require(code != null && code.EndsWith("-vnrevival", StringComparison.Ordinal), "Expected active patch locale");
        var locale = code.Substring(0, code.Length - "-vnrevival".Length);
        Require(locale.All(character => char.IsLetterOrDigit(character) || character == '-'), "Invalid locale");
        var name = locale + "-" + suffix + ".png";
        var dest = Path.Combine(root, name);
        Require(!File.Exists(dest), "Capture already exists");
        ScreenCapture.CaptureScreenshot(dest, storyCaptureScale);
        return code + " " + name + " marker=" + marker;
    }

    private static string DialogProgress()
    {
        var dialog = DialogManager._current;
        Require(dialog && dialog._isDialogEnabled, "Angela's dialogue is not active");
        var field = Field<Text>(dialog, "_dialogTextField");
        if (string.IsNullOrWhiteSpace(field.text) || field.text != Field<string>(dialog, "_dialogReference"))
            return "typing";
        return field.text == SceneText("DIALOGDATA_ANGELA_INTRODUCTION_BRANCH_0_DIALOG_2_INPUT")
            ? "target" : "complete";
    }

    private string RunStory(string command, MainMenuManager menu)
    {
        switch (command)
        {
            case "scene-menu":
                Require(menu._mainMenuCondition == MainMenuCondition.MainMenu
                    && !Field<MenuElement>(SettingsManager._current, "_settingsMenuElement").isEnabled, "Expected stock main menu");
                var menuMarker = ActiveSceneText("MAIN_MENU_BUTTON_SINGLEPLAY",
                    "VNREVIVAL_UI_VARIANT_684D7392ECA01B09CDD1AB5DE6C5AE230601ECBB0B48E80A5124C1D57B2D31A1",
                    "VNREVIVAL_UI_VARIANT_BB06E33477A492E8D302D3CD568CDB9260F32A713212863AD13223B1113CF5A2",
                    "VNREVIVAL_UI_VARIANT_936A07F2753D57F4C53F11D0B8D5E4D6540FD9105162A6109896555FCB031E5A");
                return SaveStoryFrame("03-main-menu", menuMarker);
            case "scene-open-audio":
                Require(menu._mainMenuCondition == MainMenuCondition.MainMenu, "Expected main-menu settings");
                Field<Button>(menu, "_settingsButton").onClick.Invoke();
                SettingsManager._current.Set_SettingMenuSelectionIndex(1);
                return "stock audio settings selected";
            case "scene-close-audio":
                Require(menu._mainMenuCondition == MainMenuCondition.MainMenu, "Expected main-menu settings");
                SettingsManager._current.Close_SettingsMenu();
                return "settings closed";
            case "scene-audio":
                var settings = SettingsManager._current;
                var audioMarker = SceneText("SETTINGS_AUDIO_HEADER_AUDIO_SETTINGS");
                Require(Field<MenuElement>(settings, "_settingsMenuElement").isEnabled
                    && Field<MenuElement>(settings, "_audioTabElement").isEnabled && HasActiveText(audioMarker),
                    "Localized audio settings are not open");
                foreach (var buttonName in new[] { "_videoSettingsButton", "_audioSettingsButton",
                    "_inputSettingsButton", "_networkSettingsButton" })
                {
                    var caption = Field<Button>(settings, buttonName).GetComponentInChildren<Text>();
                    Require(caption && caption.cachedTextGenerator.lineCount == 1
                        && caption.preferredWidth <= caption.rectTransform.rect.width,
                        "Settings tab label does not fit on one line: " + buttonName);
                }
                return SaveStoryFrame("04-audio-settings", audioMarker + "; all tab captions fit");
            case "scene-open-skills":
                Require(testPlayer, "Expected disposable test player");
                ClearTooltip();
                OpenTab(2);
                return "stock skills menu opened";
            case "scene-select-skill":
                var recall = TabMenu._current._skillsCell.GetComponentsInChildren<SkillListDataEntry>()
                    .FirstOrDefault(entry => entry._scriptSkill && entry._scriptSkill._skillName == "Recall");
                Require(recall && TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 2,
                    "Expected Recall in the open skills list");
                sceneSkill = recall;
                PositionSkillTooltip();
                return "Recall selected";
            case "scene-skills":
            case "scene-skills-audit":
                Require(sceneSkill && TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 2,
                    "Select Recall in the stock skills list before capturing its tooltip");
                PositionSkillTooltip();
                Canvas.ForceUpdateCanvases();
                var skills = SceneText("TAB_MENU_CELL_SKILLS_HEADER");
                var headingLayout = HeadingClearance(TabMenu._current._skillsCell.transform,
                    "_headerIcon", "_headerIcon/_text_skillsHeader");
                var name = SceneText("SKILL_RECALL_NAME");
                var tip = ToolTipManager._current._skillToolTip;
                var summary = SceneText("SKILL_RECALL_DESCRIPTION").Split('$')[0].TrimEnd();
                Require(TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 2
                    && HasActiveText(skills) && tip._toolTipMenuElement.isEnabled
                    && tip._tooltipGroup.alpha > 0.9f && tip._toolTipName.text.Contains(name)
                    && tip._toolTipDescription.text.Contains(summary),
                    $"Expected localized Recall; header={HasActiveText(skills)}, tooltip={tip._toolTipMenuElement.isEnabled}, "
                    + $"alpha={tip._tooltipGroup.alpha}, name={tip._toolTipName.text}, text={tip._toolTipDescription.text}");
                if (command == "scene-skills-audit")
                    return AuditRecallTiming(tip);
                return SaveStoryFrame("02-skill-recall", skills + "; " + name + "; " + headingLayout);
            case "scene-skills-list":
                sceneSkill = null;
                ClearTooltip();
                var listHeader = SceneText("TAB_MENU_CELL_SKILLS_HEADER");
                var entries = TabMenu._current._skillsCell.GetComponentsInChildren<SkillListDataEntry>()
                    .Count(entry => entry._scriptSkill);
                Require(TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 2
                    && HasActiveText(listHeader) && entries >= 3 && !frameItem,
                    "Expected the populated localized skills list without the previous item tooltip");
                if (LanguageManager.CurrentLanguage.TryGetString("SKILL_RANK_SOULBOUND", out var soulbound))
                {
                    var recallRank = TabMenu._current._skillsCell.transform
                        .Find("_skillContentGroups/Content_generalSkills/_skillsCell_skillListObject_recall/_text_skillRank")
                        ?.GetComponent<TMP_Text>();
                    Require(recallRank && recallRank.text == soulbound && (recallRank.isActiveAndEnabled
                        || recallRank.GetComponentInChildren<Text>()?.isActiveAndEnabled == true),
                        "Recall subtitle is stale or hidden");
                }
                return SaveStoryFrame("02-skills", listHeader + "; " + entries + " skill entries");
            case "scene-character-selection":
                Require(menu._mainMenuCondition == MainMenuCondition.CharacterSelect
                    && ProfileDataManager._current._characterFile._isEmptySlot, "Expected an empty character selection");
                var select = Find<CharacterSelectManager>();
                var enter = Field<Text>(select, "_enterGameButtonText");
                Require(enter.isActiveAndEnabled && enter.text == SceneText("CHARACTER_SELECT_BUTTON_CREATE_CHARACTER"),
                    "Create button is missing the active translation");
                var empty = SceneText("CHARACTER_SELECT_DATA_ENTRY_EMPTY_SLOT");
                var slots = select._characterSelectCanvasObject.GetComponentsInChildren<CharacterSelectListDataEntry>()
                    .Where(slot => slot._characterFileData._isEmptySlot).ToArray();
                Require(slots.Length != 0 && slots.All(slot => Field<TMP_Text>(slot, "_characterNicknameText").text == empty),
                    "Empty slot caption is stale");
                var numberFormat = SceneText("VNREVIVAL_LITERAL_100666108_30");
                Require(slots.All(slot => slot._fileNumberText.text
                    == string.Format(CultureInfo.InvariantCulture, numberFormat, slot._dataID + 1)),
                    "File number is stale after changing languages");
                var page = Field<Text>(select, "_pageTextCounter");
                Require(page.isActiveAndEnabled && page.fontSize >= 7,
                    "Page counter is hidden or below the readable minimum");
                var selectionCanvas = select._characterSelectCanvasObject.transform;
                CheckSelectedSlotNumber(selectionCanvas);
                var visibleCaptions = selectionCanvas.GetComponentsInChildren<Text>().Where(label =>
                    label.isActiveAndEnabled && !string.IsNullOrWhiteSpace(label.text)).ToArray();
                var expectedCaptions = new System.Collections.Generic.List<string>
                {
                    "Page\t" + page.text,
                    "Create\t" + enter.text,
                    "Empty slot\t" + empty
                };
                foreach (var key in new[] { "HEADER", "HEADER_GAME_MODE_SINGLEPLAYER", "BUTTON_RETURN", "BUTTON_DELETE_CHARACTER" })
                {
                    var expected = SceneText("CHARACTER_SELECT_" + key);
                    Require(visibleCaptions.Any(label => label.text == expected),
                        "The character-selection caption does not match " + key + ": " + expected);
                    expectedCaptions.Add(key + "\t" + expected);
                }
                expectedCaptions.AddRange(slots.Take(7).Select(slot => "Slot number\t" + slot._fileNumberText.text));
                string selectionLocale = LanguageManager.CurrentLanguage.info.code;
                File.WriteAllLines(Path.Combine(root, selectionLocale + "-character-selection-expected.tsv"), expectedCaptions);
                return AuditSurface("character-selection", selectionCanvas, "localized headings, actions and empty slots",
                    screenshotPrefix: "");
            case "scene-character":
                Require(!testPlayer && menu._mainMenuCondition == MainMenuCondition.CharacterCreation,
                    "Expected localized character creation with color controls");
                var creationMarker = ActiveSceneText("CHARACTER_CREATION_HEADER",
                    "VNREVIVAL_UI_VARIANT_39AE3FC16A1FF21D5360B6AB8C7341152F27F830D55C63C2E8883AB3C84216CE",
                    "VNREVIVAL_UI_VARIANT_3860365C152DE688E213C5D2614714F11EA6F30736CF9B7F7D66BBC61EC9604B",
                    "VNREVIVAL_UI_VARIANT_F20A8B885EC9AF68666DC8BB960CE6A9286F19C2E7BD0080FFCCF5990098DB3C",
                    "VNREVIVAL_UI_VARIANT_CA0CD236FED6A1D1AD7A4D92BC355C8F024C9D62053C7C098E7DF9FE97F927AF");
                ActiveSceneText("CHARACTER_CREATION_CUSTOMIZER_COLOR_SATURATION",
                    "VNREVIVAL_UI_VARIANT_ED56182B0A26F5B9BB3585F3C8E3D9A8DA66CC4D6B0E823688FA7694DB527CF5",
                    "VNREVIVAL_UI_VARIANT_D2EFDD906EA906454F1FCC9CFA394245467CCF7DC5BAB73F0D612D582A4FA367",
                    "VNREVIVAL_UI_VARIANT_CEF729E8978E3DB3172673F6715CC6A28828A932738A52CDE13B343F9A6C4B1C",
                    "VNREVIVAL_UI_VARIANT_8F9981E1C9584ABEF875ABE73CB467239C566A4C109F8E3A8C7BFF64ACFA8394");
                var wordmark = UnityEngine.Object.FindObjectsOfType<Image>().SingleOrDefault(image =>
                    image.name == "_ico01_01" && image.transform.parent?.name == "_button_randomize"
                    && image.sprite && image.sprite.name == "_ico_allFilter");
                var localizedControl = wordmark?.transform.parent.Find("VNRevival All Filter")?.GetComponent<Text>();
                Require(wordmark && !wordmark.enabled && localizedControl && localizedControl.isActiveAndEnabled
                    && localizedControl.text == SceneText("VNREVIVAL_FILTER_ALL"), "Randomize-all label is stale");
                var sliderMetrics = UnityEngine.Object.FindObjectsOfType<Text>()
                    .Where(label => label.isActiveAndEnabled && label.name.StartsWith("Text (Legacy)", StringComparison.Ordinal)
                        && label.transform.parent.name.StartsWith("_characterSlider_", StringComparison.Ordinal))
                    .Select(label => new { Label = label, Row = label.rectTransform.parent as RectTransform })
                    .Select(item => new { item.Label, item.Row, Slider = item.Row.GetComponentInChildren<Slider>() })
                    .Where(item => item.Slider && item.Slider.IsActive())
                    .Select(item =>
                    {
                        var track = (RectTransform)item.Slider.transform;
                        var label = item.Label.rectTransform;
                        var captionCenter = item.Row.InverseTransformPoint(label.TransformPoint(label.rect.center));
                        var trackCenter = item.Row.InverseTransformPoint(track.TransformPoint(track.rect.center));
                        return string.Format(CultureInfo.InvariantCulture, "{0}\t{1:F2}\t{2:F2}\t{3:F2}\t{4}\t{5}\t{6}\t{7:F2}",
                            item.Row.name, track.rect.width, label.rect.width, captionCenter.y - trackCenter.y,
                            item.Label.fontSize, item.Slider.IsInteractable(), item.Label.text,
                            item.Label.preferredWidth);
                    }).ToArray();
                var creationLocale = LanguageManager.CurrentLanguage.info.code;
                File.WriteAllLines(Path.Combine(root, creationLocale + "-creation-sliders.tsv"), sliderMetrics);
                return SaveStoryFrame("05-character-creation", creationMarker + "; randomized control caption matches");
            case "scene-open-dialogue":
                Require(testPlayer && Player._mainPlayer && !Player._mainPlayer._bufferingStatus, "Expected test player");
                sceneSkill = null;
                ClearTooltip();
                if (TabMenu._current._isOpen)
                    TabMenu._current.Close_TabMenu();
                sceneActor = UnityEngine.Object.FindObjectsOfType<DialogTrigger>().FirstOrDefault(trigger =>
                    trigger._scriptDialogData && trigger._scriptDialogData.name.IndexOf("angela", StringComparison.OrdinalIgnoreCase) >= 0);
                Require(sceneActor, "Angela's stock dialogue trigger was not found");
                DialogManager._current._dialogIntroductionTags.Remove(sceneActor._scriptDialogData._nameTag);
                sceneActor.BeginDialog(sceneActor._scriptDialogData);
                return sceneActor._scriptDialogData.name;
            case "scene-dialog-progress":
                Require(sceneActor, "Expected Angela's trigger");
                return DialogProgress();
            case "scene-reveal-dialogue":
                Require(sceneActor && DialogManager._current._isDialogEnabled, "Expected Angela's active dialogue");
                AccessTools.Field(typeof(DialogManager), "_skipPresses").SetValue(DialogManager._current, 2);
                return "requested stock dialogue reveal";
            case "scene-reset":
                if (menu._mainMenuCondition == MainMenuCondition.MainMenu)
                    SettingsManager._current.Close_SettingsMenu();
                if (testPlayer && DialogManager._current._isDialogEnabled)
                    DialogManager._current.End_Dialog();
                if (testPlayer && TabMenu._current._isOpen)
                    TabMenu._current.Close_TabMenu();
                return "stock overlays dismissed";
            case "scene-next-dialogue":
                Require(sceneActor && DialogProgress() == "complete", "Wait for the current line to finish before advancing");
                AccessTools.DeclaredMethod(typeof(DialogManager), "Display_NextSentence").Invoke(DialogManager._current, null);
                return "advanced stock dialogue";
            case "scene-dialogue":
                Require(sceneActor && DialogProgress() == "target", "Expected Angela's complete translated introduction");
                RecordStoryText("dialogue");
                return SaveStoryFrame("06-angela-dialogue", SceneText("DIALOGDATA_ANGELA_INTRODUCTION_BRANCH_0_DIALOG_2_INPUT"));
            case "scene-open-journal":
                Require(testPlayer && sceneActor && Player._mainPlayer && !Player._mainPlayer._bufferingStatus, "Expected test player and Angela");
                sceneQuest = sceneActor._scriptDialogData._scriptableQuests.FirstOrDefault(
                    value => value && value._questName == "A Warm Welcome");
                Require(sceneQuest && sceneQuest._questName == "A Warm Welcome", "Expected Angela's stock introduction quest");
                if (DialogManager._current._isDialogEnabled)
                    DialogManager._current.End_Dialog();
                var questing = Player._mainPlayer._pQuest;
                if (!questing.Check_HasQuest(sceneQuest))
                {
                    Require(!questing.Check_IfCannotAcceptQuest(sceneQuest), "The fixture quest cannot be accepted");
                    questing.Accept_Quest(sceneQuest);
                }
                OpenTab(4);
                return sceneQuest._questName;
            case "scene-select-quest":
                Require(sceneQuest && TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 4,
                    "Expected open quest journal");
                TabMenu._current._questCell.Clear_DisplayQuestData();
                QuestTrackerManager._current.Update_ProgressElements();
                TabMenu._current._questCell.Apply_QuestInfo(sceneQuest);
                return sceneQuest._questName;
            case "scene-journal":
                Require(sceneQuest && TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 4,
                    "Expected open quest journal");
                var questCell = TabMenu._current._questCell;
                var title = SceneText("QUEST_A_WARM_WELCOME_NAME");
                Require(Field<Text>(questCell, "_questHeaderText").text.Contains(title)
                    && !string.IsNullOrWhiteSpace(Field<Text>(questCell, "_questSummaryText").text),
                    "Localized quest detail is not visible");
                var details = Field<Text>(questCell, "_questErrandsText").text;
                foreach (var trigger in sceneQuest._questObjective._questTriggerRequirements)
                {
                    var key = "QUEST_TRIGGER_" + KeyUtil.Normalize(trigger._questTriggerTag);
                    var objective = (SceneText(key + "_PREFIX") + " " + SceneText(key + "_SUFFIX")).Trim();
                    Require(objective.Length > 2 && details.Contains(objective), "Journal objective not visible: " + objective);
                }
                var capacity = Field<Text>(questCell, "_questLogCounterText");
                var completed = Field<Text>(questCell, "_finishedQuestCounterText");
                var progress = Player._mainPlayer._pQuest;
                Require(capacity && capacity.isActiveAndEnabled && !capacity.canvasRenderer.cull
                    && capacity.text == string.Format(SceneText("FORMAT_QUEST_MENU_CELL_QUEST_LOG_COUNTER"),
                        progress._questProgressData.Count, progress._questLogLimit),
                    "Quest capacity counter is missing or stale");
                Require(completed && completed.isActiveAndEnabled && !completed.canvasRenderer.cull
                    && completed.text == string.Format(SceneText("FORMAT_QUEST_MENU_CELL_FINISHED_QUEST_COUNTER"), 0),
                    "Completed quest counter is missing or stale");
                var heading = questCell.transform.Find("_text_questsHeader").GetComponent<Text>();
                var emblem = (RectTransform)questCell.transform.Find("_icon");
                Require(heading.rectTransform.offsetMin.x >= emblem.offsetMax.x + 5f
                    && heading.cachedTextGenerator.lineCount == 1, "Quest heading intersects the emblem");
                var activeSlot = Field<QuestMenuCellSlot[]>(questCell, "_questMenuCellSlots")
                    .FirstOrDefault(slot => Field<ScriptableQuest>(slot, "_scriptQuest") == sceneQuest);
                var slotLabel = activeSlot ? Field<Text>(activeSlot, "_slotTag") : null;
                Require(slotLabel && slotLabel.isActiveAndEnabled && slotLabel.text.Contains(title),
                    "Localized quest title is missing from its journal slot");
                RecordStoryText("journal", slotLabel, Field<Text>(questCell, "_questHeaderText"),
                    Field<Text>(questCell, "_questSummaryText"), Field<Text>(questCell, "_questErrandsText"),
                    capacity, completed);
                return SaveStoryFrame("07-quest-journal", title + "; heading clears emblem; localized objectives="
                    + sceneQuest._questObjective._questTriggerRequirements.Length);
            default:
                throw new ArgumentException("Unknown scene command " + command);
        }
    }
}

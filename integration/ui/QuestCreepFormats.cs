using System;
using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class QuestCreepFormats
    {
        private static FieldInfo currentPlayer, playerQuesting, progressList, progressTag, killCounts;
        private static FieldInfo trackerQuest, trackerIndex, trackerLabel, questName, objective, itemRequirements;
        private static FieldInfo itemAsset, itemName, requiredItems, itemCounts, triggerPrefix, triggerSuffix;
        private static FieldInfo creepRequirements, creepAsset, creepName, requiredKills, manager, settings, hide;
        private static FieldInfo triggerRequirements, requiredTriggers, triggerCounts;
        private static FieldInfo trackerTitle, questComplete, returnMessage;
        private static MethodInfo locateQuest, originalCreepLabel;
        private static readonly Regex StockProgressNote = new Regex(@"\A(.+): \(([0-9]+) / ([0-9]+)\)\z",
            RegexOptions.CultureInvariant);

        internal static void Register(Harmony harmony)
        {
            var questing = AccessTools.TypeByName("PlayerQuesting");
            var tracker = AccessTools.TypeByName("QuestTrackElement");
            var player = AccessTools.TypeByName("Player");
            var progress = AccessTools.TypeByName("QuestProgressStruct");
            var gameManager = AccessTools.TypeByName("GameManager");
            var settingsManager = AccessTools.TypeByName("SettingsManager");
            currentPlayer = AccessTools.Field(player, "_mainPlayer");
            playerQuesting = AccessTools.Field(player, "_pQuest");
            progressList = AccessTools.Field(questing, "_questProgressData");
            progressTag = AccessTools.Field(progress, "_questTag");
            killCounts = AccessTools.Field(progress, "_creepKillProgressValues");
            questComplete = AccessTools.Field(progress, "_questComplete");
            trackerQuest = AccessTools.Field(tracker, "_scriptQuest");
            trackerIndex = AccessTools.Field(tracker, "_questIndex");
            trackerLabel = AccessTools.Field(tracker, "_trackElementText");
            trackerTitle = AccessTools.Field(tracker, "_trackQuestNameText");
            questName = AccessTools.Field(trackerQuest.FieldType, "_questName");
            returnMessage = AccessTools.Field(trackerQuest.FieldType, "_questCompleteReturnMessage");
            objective = AccessTools.Field(trackerQuest.FieldType, "_questObjective");
            itemRequirements = AccessTools.Field(objective.FieldType, "_questItemRequirements");
            var itemRequirement = itemRequirements.FieldType.GetElementType();
            itemAsset = AccessTools.Field(itemRequirement, "_questItem");
            itemName = AccessTools.Field(itemAsset.FieldType, "_itemName");
            requiredItems = AccessTools.Field(itemRequirement, "_itemsNeeded");
            itemCounts = AccessTools.Field(progress, "_itemProgressValues");
            creepRequirements = AccessTools.Field(objective.FieldType, "_questCreepRequirements");
            var requirement = creepRequirements.FieldType.GetElementType();
            creepAsset = AccessTools.Field(requirement, "_questCreep");
            creepName = AccessTools.Field(creepAsset.FieldType, "_creepName");
            requiredKills = AccessTools.Field(requirement, "_creepsKilled");
            triggerRequirements = AccessTools.Field(objective.FieldType, "_questTriggerRequirements");
            var triggerRequirement = triggerRequirements.FieldType.GetElementType();
            requiredTriggers = AccessTools.Field(triggerRequirement, "_triggerEmitsNeeded");
            triggerPrefix = AccessTools.Field(triggerRequirement, "_prefix");
            triggerSuffix = AccessTools.Field(triggerRequirement, "_suffix");
            triggerCounts = AccessTools.Field(progress, "_triggerProgressValues");
            manager = AccessTools.Field(gameManager, "_current");
            locateQuest = AccessTools.DeclaredMethod(gameManager, "Locate_Quest", new[] { typeof(string) });
            settings = AccessTools.Field(settingsManager, "_current");
            hide = AccessTools.Field(settingsManager, "_hideQuestTracker");
            var replacer = typeof(KeyUtil).Assembly.GetType("Localyssation.Patches.ReplaceText.RTReplacer");
            originalCreepLabel = AccessTools.DeclaredMethod(replacer, "GetCreepKillRequirementText",
                new[] { creepAsset.FieldType, typeof(int), typeof(int) });
            harmony.Patch(AccessTools.DeclaredMethod(tracker, "Update_QuestTrackElement"),
                postfix: new HarmonyMethod(typeof(QuestCreepFormats), nameof(DisplayTracker))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            harmony.Patch(AccessTools.DeclaredMethod(questing, "Apply_QuestProgressNote", new[] { typeof(string), typeof(int) }),
                prefix: new HarmonyMethod(typeof(QuestCreepFormats), nameof(DisplayNote)));
        }

        private static bool IsLive(object value) =>
            value is UnityEngine.Object unityObject ? unityObject != null : value != null;

        private static object Progress(object questing, int index) =>
            IsLive(questing) && progressList.GetValue(questing) is IList list && index >= 0 && index < list.Count
                ? list[index] : null;

        private static bool TryRequirements(object quest, object progress, out object goals, out Array creeps, out int[] kills)
        {
            goals = null;
            creeps = null;
            kills = null;
            if (!IsLive(quest) || progress == null || !Equals(progressTag.GetValue(progress), questName.GetValue(quest)))
                return false;
            goals = objective.GetValue(quest);
            if (goals == null)
                return false;
            creeps = creepRequirements.GetValue(goals) as Array;
            kills = killCounts.GetValue(progress) as int[];
            return creeps != null && kills != null && creeps.Length == kills.Length;
        }

        private static void DisplayTracker(object __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            var player = currentPlayer.GetValue(null);
            var currentSettings = settings.GetValue(null);
            if (language == null || !IsLive(player) || !IsLive(currentSettings)
                || hide.GetValue(currentSettings) is Toggle toggle && toggle.isOn
                || !(trackerLabel.GetValue(__instance) is Text label) || !label)
                return;
            var quest = trackerQuest.GetValue(__instance);
            var progress = Progress(playerQuesting.GetValue(player), (int)trackerIndex.GetValue(__instance));
            if (!TryRequirements(quest, progress, out var goals, out var creeps, out var kills)
                || !(itemRequirements.GetValue(goals) is Array items))
                return;
            var lines = label.text.Split('\n');
            if (lines.Length < items.Length + creeps.Length)
                return;
            if (StaticTextPlugin.UsesPackLocale(language))
                RebindItemLines(language, progress, items, lines);
            for (var i = 0; i < creeps.Length; i++)
            {
                var requirement = creeps.GetValue(i);
                var asset = creepAsset.GetValue(requirement);
                if (!IsLive(asset))
                    continue;
                var name = (string)creepName.GetValue(asset);
                int required = (int)requiredKills.GetValue(requirement);
                var key = required > 1 ? "VNREVIVAL_CREEP_COUNTER_1" : "VNREVIVAL_CREEP_COUNTER_2";
                if (!TryRender(language, name, kills[i], required, key, out var translated))
                    continue;
                var color = kills[i] < required ? "<color=white>" : "<color=lime>";
                var stock = color + name + (required > 1 ? "s" : "") + $" slain:  ({kills[i]} / {required})</color>";
                string upstream = null;
                if (originalCreepLabel != null)
                {
                    var caption = originalCreepLabel.Invoke(null, new object[] { asset, required, label.fontSize });
                    var format = Localyssation.Localyssation.GetString("FORMAT_QUEST_PROGRESS", fontSize: label.fontSize);
                    var renderedProgress = Render(format, (string)caption, kills[i], required);
                    if (renderedProgress != null)
                        upstream = color + renderedProgress + "</color>";
                }
                int line = items.Length + i;
                if (lines[line] == stock || lines[line] == upstream)
                    lines[line] = color + translated + "</color>";
            }
            RebindTriggerLines(language, goals, progress, items.Length + creeps.Length, lines);
            var text = string.Join("\n", lines);
            if (StaticTextPlugin.UsesPackLocale(language))
                text = RebindTrackerText(language, __instance, quest, progress, text);
            if (label.text != text)
                label.text = text;
        }

        private static string ItemName(object requirement) =>
            itemAsset.GetValue(requirement) is object item && IsLive(item) ? itemName.GetValue(item) as string : null;

        private static void RebindItemLines(Language language, object progress, Array items, string[] lines)
        {
            if (itemCounts.GetValue(progress) is not int[] counts || counts.Length != items.Length
                || !language.TryGetString("FORMAT_QUEST_PROGRESS", out var format))
                return;
            for (int i = 0; i < items.Length; i++)
            {
                var requirement = items.GetValue(i);
                var name = ItemName(requirement);
                int required = (int)requiredItems.GetValue(requirement);
                var color = counts[i] < required ? "<color=white>" : "<color=lime>";
                if (string.IsNullOrEmpty(name) || lines[i] != color + name + $": ({counts[i]} / {required})</color>"
                    || !language.TryGetString("ITEM_" + KeyUtil.Normalize(name) + "_NAME", out var localized))
                    continue;
                var translated = Render(format, localized, counts[i], required);
                if (translated != null)
                    lines[i] = color + translated + "</color>";
            }
        }

        private static string RebindTrackerText(Language language, object tracker, object quest, object progress, string text)
        {
            var name = (string)questName.GetValue(quest);
            if (string.IsNullOrEmpty(name))
                return text;

            var key = "QUEST_" + KeyUtil.Normalize(name);
            if (trackerTitle.GetValue(tracker) is Text title && title
                && language.TryGetString(key + "_NAME", out var localizedTitle))
            {
                if (title.text == name)
                    title.text = localizedTitle;
                else if (title.text == "<color=cyan>" + name + "</color>")
                    title.text = "<color=cyan>" + localizedTitle + "</color>";
            }

            if (!(bool)questComplete.GetValue(progress) || returnMessage.GetValue(quest) is not string stock
                || stock.Length == 0 || !language.TryGetString(key + "_COMPLETE_RETURN_MESSAGE_TRACK", out var localizedReturn))
                return text;
            return QuestDetailsText.ReplaceReturnSuffix(text, stock, localizedReturn);
        }

        private static void RebindTriggerLines(Language language, object goals, object progress, int first, string[] lines)
        {
            if (!(triggerRequirements.GetValue(goals) is Array triggers)
                || !(triggerCounts.GetValue(progress) is int[] counts) || counts.Length != triggers.Length
                || lines.Length < first + triggers.Length
                || !language.TryGetString("FORMAT_QUEST_PROGRESS", out var format))
                return;
            for (int i = 0; i < triggers.Length; i++)
            {
                var trigger = triggers.GetValue(i);
                if (trigger == null)
                    continue;
                var key = QuestTriggerLabels.KeyFor(trigger, language);
                if (!language.TryGetString(key + "_PREFIX", out var prefix)
                    || !language.TryGetString(key + "_SUFFIX", out var suffix))
                    continue;
                int required = (int)requiredTriggers.GetValue(trigger);
                var translated = Render(format, (prefix + " " + suffix).Trim(), counts[i], required);
                if (translated != null)
                    lines[first + i] = (counts[i] < required ? "<color=white>" : "<color=lime>")
                        + translated + "</color>";
            }
        }

        private static void DisplayNote(object __instance, ref string __0, int __1)
        {
            var language = LanguageManager.CurrentLanguage;
            var progress = Progress(__instance, __1);
            var gameManager = manager.GetValue(null);
            if (language == null || !language.ContainsKey("VNREVIVAL_CREEP_COUNTER_3")
                || progress == null || !IsLive(gameManager) || !(progressTag.GetValue(progress) is string tag))
                return;
            var quest = locateQuest.Invoke(gameManager, new object[] { tag });
            if (!TryRequirements(quest, progress, out var goals, out var creeps, out var kills))
                return;
            if (StaticTextPlugin.UsesPackLocale(language) && TryProgressNote(language, goals, __0, out var translatedNote))
            {
                __0 = translatedNote;
                return;
            }
            string selected = null;
            var progressFormat = Localyssation.Localyssation.GetString("FORMAT_QUEST_PROGRESS");
            for (var i = 0; i < creeps.Length; i++)
            {
                var requirement = creeps.GetValue(i);
                var asset = creepAsset.GetValue(requirement);
                if (!IsLive(asset))
                    continue;
                var name = (string)creepName.GetValue(asset);
                int required = (int)requiredKills.GetValue(requirement);
                int next = Math.Min(kills[i] + 1, required);
                var displayName = Localyssation.Localyssation.GetString("CREEP_" + KeyUtil.Normalize(name) + "_NAME");
                if (__0 != $"{name} slain: ({next} / {required})"
                    && __0 != Render(progressFormat, displayName, next, required))
                    continue;
                if (selected != null)
                    return;
                if (TryRender(language, name, next, required, "VNREVIVAL_CREEP_COUNTER_3", out var translated))
                    selected = translated;
            }
            if (selected != null)
                __0 = selected;
        }

        private static bool TryProgressNote(Language language, object goals, string stock, out string translated)
        {
            translated = null;
            if (string.IsNullOrEmpty(stock) || !language.TryGetString("FORMAT_QUEST_PROGRESS", out var format))
                return false;
            var match = StockProgressNote.Match(stock);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, out int count)
                || !int.TryParse(match.Groups[3].Value, out int required))
                return false;
            var label = match.Groups[1].Value;
            string localized = null;
            if (itemRequirements.GetValue(goals) is Array items)
                foreach (var item in items)
                    if (label == ItemName(item) && required == (int)requiredItems.GetValue(item)
                        && language.TryGetString("ITEM_" + KeyUtil.Normalize(label) + "_NAME", out var value))
                        localized = value;
            if (triggerRequirements.GetValue(goals) is Array triggers)
                foreach (var trigger in triggers)
                {
                    if (trigger == null || label != (string)triggerPrefix.GetValue(trigger) + " " + (string)triggerSuffix.GetValue(trigger)
                        || required != (int)requiredTriggers.GetValue(trigger))
                        continue;
                    var key = QuestTriggerLabels.KeyFor(trigger, language);
                    if (!language.TryGetString(key + "_PREFIX", out var prefix)
                        || !language.TryGetString(key + "_SUFFIX", out var suffix))
                        continue;
                    var value = (prefix + " " + suffix).Trim();
                    if (localized != null && localized != value)
                        return false;
                    localized = value;
                }
            translated = localized == null ? null : Render(format, localized, count, required);
            return translated != null;
        }

        private static bool TryRender(Language language, string name, int current, int required, string key, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(name) || !language.TryGetString(key, out var template)
                || !language.TryGetString("CREEP_" + KeyUtil.Normalize(name) + "_NAME", out var label))
                return false;
            result = Render(template, label, current, required);
            return result != null;
        }

        internal static string Render(string template, string label, int current, int required)
        {
            try
            {
                return string.Format(template, label, current, required);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}

using System;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class QuestDetailsText
    {
        private static FieldInfo header, summary, errands, currency, experience, questName, description, level, reward;
        private static readonly Regex ProgressCounter = new Regex(@"\([0-9]+ */ *[0-9]+\)", RegexOptions.CultureInvariant);
        private static readonly Regex StockExperience = new Regex(@"\AEXP ([0-9]+) / ([0-9]+) \(([^\r\n()]+)%\)\z",
            RegexOptions.CultureInvariant);
        private static readonly Regex StockQuestLog = new Regex(@"\AQuest Log \(([0-9]+) / ([0-9]+)\)\z", RegexOptions.CultureInvariant);
        private static readonly Regex StockCompleted = new Regex(@"\ACompleted Quests: ([0-9]+)\z", RegexOptions.CultureInvariant);
        private static readonly Regex StockRewardExperience = new Regex(@"\A([0-9]+) exp\z", RegexOptions.CultureInvariant);
        private static FieldInfo mainPlayer, playerQuesting, gameManager, statLogics, currencyName;
        private static MethodInfo isLocked;

        internal static void Register(Harmony harmony)
        {
            var menu = AccessTools.TypeByName("QuestMenuCell");
            var quest = AccessTools.TypeByName("ScriptableQuest");
            var player = AccessTools.TypeByName("Player");
            var game = AccessTools.TypeByName("GameManager");
            header = AccessTools.Field(menu, "_questHeaderText");
            summary = AccessTools.Field(menu, "_questSummaryText");
            errands = AccessTools.Field(menu, "_questErrandsText");
            currency = AccessTools.Field(menu, "_rewardsPanelText_currency");
            experience = AccessTools.Field(menu, "_rewardsPanelText_experience");
            questName = AccessTools.Field(quest, "_questName");
            description = AccessTools.Field(quest, "_questDescription");
            level = AccessTools.Field(quest, "_questLevel");
            reward = AccessTools.Field(quest, "_questCurrencyReward");
            mainPlayer = AccessTools.Field(player, "_mainPlayer");
            playerQuesting = AccessTools.Field(player, "_pQuest");
            gameManager = AccessTools.Field(game, "_current");
            statLogics = AccessTools.Field(game, "_statLogics");
            currencyName = AccessTools.Field(statLogics.FieldType, "_currencyName");
            isLocked = AccessTools.DeclaredMethod(playerQuesting.FieldType, "Check_IfCannotAcceptQuest", new[] { quest });
            harmony.Patch(AccessTools.DeclaredMethod(menu, "Apply_QuestInfo", new[] { quest }),
                postfix: new HarmonyMethod(typeof(QuestDetailsText), nameof(Display))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            harmony.Patch(AccessTools.DeclaredMethod(menu, "Handle_QuestProgressTracking"),
                postfix: new HarmonyMethod(typeof(QuestDetailsText), nameof(KeepProgressTogether))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            harmony.Patch(AccessTools.DeclaredMethod(menu, "Handle_CellUpdate"),
                postfix: new HarmonyMethod(typeof(QuestDetailsText), nameof(LocalizeQuestCounters))
                { after = new[] { "org.sallys-workshop.localyssation" } });
            var selector = AccessTools.TypeByName("QuestSelectionManager");
            harmony.Patch(AccessTools.DeclaredMethod(selector, "Handle_QuestSelector"),
                postfix: new HarmonyMethod(typeof(QuestDetailsText), nameof(LocalizeSelectorExperience))
                { after = new[] { "org.sallys-workshop.localyssation" } });
        }

        private static void LocalizeQuestCounters(Text ____questLogCounterText, Text ____finishedQuestCounterText)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language?.info.code != "ru-vnrevival")
                return;
            LocalizeCounter(language, ____questLogCounterText, StockQuestLog, "FORMAT_QUEST_MENU_CELL_QUEST_LOG_COUNTER");
            LocalizeCounter(language, ____finishedQuestCounterText, StockCompleted, "FORMAT_QUEST_MENU_CELL_FINISHED_QUEST_COUNTER");
        }

        private static void LocalizeCounter(Language language, Text label, Regex stock, string key)
        {
            if (!label || string.IsNullOrEmpty(label.text))
                return;
            var match = stock.Match(label.text);
            if (!match.Success || !language.TryGetString(key, out var format))
                return;
            label.text = match.Groups.Count == 2
                ? Format(label.text, format, match.Groups[1].Value)
                : Format(label.text, format, match.Groups[1].Value, match.Groups[2].Value);
        }

        private static void LocalizeSelectorExperience(Text ____text_experienceCounter)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language == null || !____text_experienceCounter)
                return;
            var stock = ____text_experienceCounter.text;
            if (stock == "MAX")
            {
                if (language.TryGetString("VNREVIVAL_LITERAL_100665537_262", out var maximum))
                    ____text_experienceCounter.text = maximum;
                return;
            }
            if (!stock.StartsWith("EXP ", StringComparison.Ordinal))
                return;
            var values = StockExperience.Match(stock);
            if (values.Success && language.TryGetString("VNREVIVAL_LITERAL_100665537_119", out var format))
                ____text_experienceCounter.text = string.Format(format,
                    values.Groups[1].Value, values.Groups[2].Value, values.Groups[3].Value);
        }

        private static void KeepProgressTogether(object __instance)
        {
            if (LanguageManager.CurrentLanguage?.info.code?.EndsWith("-vnrevival", StringComparison.Ordinal) != true
                || !(errands.GetValue(__instance) is Text label) || !label || string.IsNullOrEmpty(label.text))
                return;
            var formatted = ProgressCounter.Replace(label.text, counter => counter.Value.Replace(' ', '\u00a0'));
            if (formatted != label.text)
                label.text = formatted;
        }

        private static void Display(object __instance, object __0)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language == null || !(mainPlayer.GetValue(null) is UnityEngine.Object player) || !player
                || !(__0 is UnityEngine.Object quest) || !quest
                || !language.TryGetString("VNREVIVAL_QUEST_DETAILS_HEADER", out var titleFormat))
                return;

            var name = (string)questName.GetValue(quest);
            if (!string.IsNullOrEmpty(name)
                && language.TryGetString("QUEST_" + KeyUtil.Normalize(name) + "_NAME", out var title)
                && header.GetValue(__instance) is Text headerLabel && headerLabel)
                headerLabel.text = Format(headerLabel.text, titleFormat, title, level.GetValue(quest));

            if (!(playerQuesting.GetValue(player) is UnityEngine.Object progress) || !progress)
                return;
            if ((bool)isLocked.Invoke(progress, new object[] { quest }))
            {
                if (summary.GetValue(__instance) is Text label && label
                    && language.TryGetString("VNREVIVAL_QUEST_DETAILS_LOCKED", out var locked))
                    label.text = locked;
                return;
            }
            if (language.info.code == "ru-vnrevival")
            {
                if (!string.IsNullOrEmpty(name) && summary.GetValue(__instance) is Text label && label
                    && label.text == description.GetValue(quest) as string
                    && language.TryGetString("QUEST_" + KeyUtil.Normalize(name) + "_DESCRIPTION", out var translated))
                    label.text = translated;
                LocalizeCounter(language, experience.GetValue(__instance) as Text, StockRewardExperience,
                    "FORMAT_QUEST_MENU_CELL_REWARD_EXP");
            }
            if (!(reward.GetValue(quest) is int amount) || amount <= 0
                || !(currency.GetValue(__instance) is Text rewardLabel) || !rewardLabel
                || !(gameManager.GetValue(null) is UnityEngine.Object manager) || !manager
                || !language.TryGetString("VNREVIVAL_QUEST_DETAILS_CURRENCY", out var format))
                return;
            var unit = (string)currencyName.GetValue(statLogics.GetValue(manager));
            if (string.IsNullOrEmpty(unit))
                return;
            rewardLabel.text = Format(rewardLabel.text, format, amount, CurrencyDisplay.CountedName(language, unit, amount));
        }

        internal static string Format(string current, string template, params object[] arguments)
        {
            try
            {
                return string.Format(template, arguments);
            }
            catch (FormatException)
            {
                return current;
            }
        }
    }
}

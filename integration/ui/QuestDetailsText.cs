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
        private static FieldInfo header, summary, errands, currency, questName, level, reward;
        private static readonly Regex ProgressCounter = new Regex(@"\([0-9]+ */ *[0-9]+\)", RegexOptions.CultureInvariant);
        private static readonly Regex StockExperience = new Regex(@"\AEXP ([0-9]+) / ([0-9]+) \(([^\r\n()]+)%\)\z",
            RegexOptions.CultureInvariant);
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
            questName = AccessTools.Field(quest, "_questName");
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
            var selector = AccessTools.TypeByName("QuestSelectionManager");
            harmony.Patch(AccessTools.DeclaredMethod(selector, "Handle_QuestSelector"),
                postfix: new HarmonyMethod(typeof(QuestDetailsText), nameof(LocalizeSelectorExperience))
                { after = new[] { "org.sallys-workshop.localyssation" } });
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
            if (!(reward.GetValue(quest) is int amount) || amount <= 0
                || !(currency.GetValue(__instance) is Text rewardLabel) || !rewardLabel
                || !(gameManager.GetValue(null) is UnityEngine.Object manager) || !manager
                || !language.TryGetString("VNREVIVAL_QUEST_DETAILS_CURRENCY", out var format))
                return;
            var unit = (string)currencyName.GetValue(statLogics.GetValue(manager));
            if (string.IsNullOrEmpty(unit))
                return;
            if (!language.TryGetString("VNREVIVAL_CURRENCY_" + KeyUtil.Normalize(unit) + "_NAME", out var localized))
                localized = unit;
            rewardLabel.text = Format(rewardLabel.text, format, amount, localized);
        }

        internal static string Format(string current, string template, object first, object second)
        {
            try
            {
                return string.Format(template, first, second);
            }
            catch (FormatException)
            {
                return current;
            }
        }
    }
}

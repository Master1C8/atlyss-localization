using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class QuestAcceptanceText
    {
        private static FieldInfo questName, progress, questTag;
        [ThreadStatic] private static object accepting;
        [ThreadStatic] private static string indexedQuest;

        internal static void Register(Harmony harmony)
        {
            var quest = AccessTools.TypeByName("ScriptableQuest");
            var questing = AccessTools.TypeByName("PlayerQuesting");
            questName = AccessTools.Field(quest, "_questName");
            progress = AccessTools.Field(questing, "_questProgressData");
            questTag = AccessTools.Field(AccessTools.TypeByName("QuestProgressStruct"), "_questTag");
            harmony.Patch(AccessTools.DeclaredMethod(questing, "Accept_Quest", new[] { quest }),
                prefix: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(End)));
            foreach (var method in new[] { "Client_CompleteQuest", "Abandon_Quest" })
                harmony.Patch(AccessTools.DeclaredMethod(questing, method, new[] { typeof(int) }),
                    prefix: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(BeginIndexed)),
                    finalizer: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(EndIndexed)));
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("ChatBehaviour"), "Init_GameLogicMessage",
                new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(FixQuestNotice)));
            if (LocalyssationBuild.IsDesperaskiCompatibility)
                harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("ErrorPromptTextManager"),
                    "Init_ErrorPrompt", new[] { typeof(string) }),
                    prefix: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(LocalizeQuestError)));
        }

        private static void Begin(object __0, out object __state)
        {
            __state = accepting;
            accepting = __0;
        }

        private static void End(object __state) => accepting = __state;

        private static void BeginIndexed(object __instance, int __0, out string __state)
        {
            __state = indexedQuest;
            indexedQuest = LanguageManager.CurrentLanguage?.info.code == "ru-vnrevival"
                && progress.GetValue(__instance) is IList list && __0 >= 0 && __0 < list.Count
                && list[__0] is object row ? questTag.GetValue(row) as string : null;
        }

        private static void EndIndexed(string __state) => indexedQuest = __state;

        private static void LocalizeQuestError(ref string __0)
        {
            string key;
            switch (__0)
            {
                case "Quest Locked":
                    key = "VNREVIVAL_LITERAL_100665534_46";
                    break;
                case "Quest Incomplete":
                    key = "VNREVIVAL_LITERAL_100665534_211";
                    break;
                case "Inventory full to accept quest":
                    key = "VNREVIVAL_LITERAL_100667485_129";
                    break;
                default:
                    return;
            }
            if (LanguageManager.CurrentLanguage?.TryGetString(key, out var translated) == true)
                __0 = translated;
        }

        private static void FixQuestNotice(ref string __0)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language?.info.code == "ru-vnrevival" && indexedQuest != null)
            {
                string key = __0 == indexedQuest + " Completed!" ? "VNREVIVAL_QUEST_COMPLETION_NOTICE"
                    : __0 == "Abandoned Quest: " + indexedQuest + "." ? "VNREVIVAL_QUEST_ABANDON_NOTICE" : null;
                if (key != null && language.TryGetString(key, out var template)
                    && language.TryGetString("QUEST_" + KeyUtil.Normalize(indexedQuest) + "_NAME", out var localized))
                {
                    __0 = QuestDetailsText.Format(__0, template, localized);
                    return;
                }
            }
            if (accepting == null || language == null || !(questName.GetValue(accepting) is string stockName)
                || !language.TryGetString("QUEST_GAME_LOGIC_ACCEPT_QUEST_FORMAT", out var format))
                return;
            string titleKey = "QUEST_" + KeyUtil.Normalize(stockName) + "_NAME";
            var loaderTitle = Localyssation.Localyssation.GetString(titleKey);
            var loaderTemplate = Localyssation.Localyssation.GetString("QUEST_RETRIEVED_QUEST_OBJECTIVE_ITEM_FORMAT");
            // The pinned loader uses its item-retrieval template in the
            // post-acceptance call as well. Check its exact output in this call.
            if (__0 != string.Format(loaderTemplate, loaderTitle) && __0 != "Accepted Quest: " + stockName + ".")
                return;
            if (language.TryGetString(titleKey, out var title))
                __0 = string.Format(format, title);
        }
    }
}

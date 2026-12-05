using System;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class QuestAcceptanceText
    {
        private static FieldInfo questName;
        [ThreadStatic] private static object accepting;

        internal static void Register(Harmony harmony)
        {
            var quest = AccessTools.TypeByName("ScriptableQuest");
            questName = AccessTools.Field(quest, "_questName");
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("PlayerQuesting"), "Accept_Quest", new[] { quest }),
                prefix: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(End)));
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("ChatBehaviour"), "Init_GameLogicMessage",
                new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(QuestAcceptanceText), nameof(FixAcceptanceNotice)));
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

        private static void FixAcceptanceNotice(ref string __0)
        {
            var language = LanguageManager.CurrentLanguage;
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

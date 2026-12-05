using System;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class SkritDialogText
    {
        private const string Greeting = "DIALOGDATA_SKRIT_BRANCH_0_DIALOG_0_";
        private static FieldInfo scriptable, branches, dialogs, alternatives, currentDialog, choices, choiceCaption, nameLabel;

        internal static void Register(Harmony harmony, Type manager, Type branch, Type dialog, Type selection, string loader)
        {
            scriptable = AccessTools.Field(manager, "_scriptableDialog");
            branches = AccessTools.Field(scriptable.FieldType, "_dialogBranches");
            dialogs = AccessTools.Field(branch, "dialogs");
            alternatives = AccessTools.Field(dialog, "_altInputs");
            currentDialog = AccessTools.Field(manager, "_currentDialog");
            choices = AccessTools.Field(dialog, "_dialogSelections");
            choiceCaption = AccessTools.Field(selection, "_selectionCaption");
            nameLabel = AccessTools.Field(manager, "_characterNameText");
            harmony.Patch(AccessTools.DeclaredMethod(manager, "Display_NextSentence"),
                postfix: new HarmonyMethod(typeof(SkritDialogText), nameof(DisplayName)) { after = new[] { loader } });
        }

        private static UnityEngine.Object Asset(object manager) =>
            scriptable.GetValue(manager) is UnityEngine.Object asset && asset
                && string.Equals(asset.name, "dialogdata_skrit", StringComparison.OrdinalIgnoreCase) ? asset : null;

        private static object GreetingBranch(UnityEngine.Object asset) =>
            asset && branches.GetValue(asset) is Array list && list.Length > 0 ? list.GetValue(0) : null;

        private static object GreetingDialog(object branch) =>
            branch != null && dialogs.GetValue(branch) is Array list && list.Length == 1 ? list.GetValue(0) : null;

        internal static bool TrySentence(Language language, object manager, object branch, string original, out string text)
        {
            text = null;
            if (language?.info.code != "ru-vnrevival" || string.IsNullOrEmpty(original)
                || !ReferenceEquals(branch, GreetingBranch(Asset(manager))) || GreetingDialog(branch) is not object dialog
                || alternatives.GetValue(dialog) is not string[] pool)
                return false;
            int index = Array.IndexOf(pool, original);
            return index >= 0 && language.TryGetString(Greeting + "INPUT_ALT_" + index, out text);
        }

        internal static void ApplyChoice(Language language, object manager, int index, object selection, Text label)
        {
            if (!label || language?.info.code != "ru-vnrevival"
                || GreetingDialog(GreetingBranch(Asset(manager))) is not object dialog
                || !ReferenceEquals(currentDialog.GetValue(manager), dialog) || choices.GetValue(dialog) is not Array options
                || index < 0 || index >= options.Length || !ReferenceEquals(selection, options.GetValue(index))
                || selection == null || choiceCaption.GetValue(selection) is not string stock || label.text != stock)
                return;

            string key = stock switch
            {
                "Maybe later." when index == 0 => Greeting + "SELECTION_0",
                "Gambling?" when index == 1 => Greeting + "SELECTION_1",
                "Alright, let's do it." when index == 2 => Greeting + "SELECTION_2",
                "Homebrewery?" => "VNREVIVAL_HOMEBREWERY_SKRIT_SHOP",
                "Hgamblingery?" => "VNREVIVAL_HOMEBREWERY_SKRIT_SHOP_RARE",
                _ => null,
            };
            if (key != null && language.TryGetString(key, out var translated))
                label.text = translated;
        }

        private static void DisplayName(object __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language?.info.code == "ru-vnrevival" && Asset(__instance)
                && nameLabel.GetValue(__instance) is Text label && label && label.text == "Skrit"
                && language.TryGetString("DIALOGDATA_SKRIT_NAME_TAG", out var translated))
                label.text = translated;
        }
    }
}

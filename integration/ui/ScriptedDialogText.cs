using System;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class ScriptedDialogText
    {
        private static FieldInfo scriptable, branches, introductions, dialogs, input, alternatives;
        private static FieldInfo currentBranch, currentDialog, choices, choiceCaption, nameLabel, actorName;

        internal static void Register(Harmony harmony, Type manager, Type branch, Type dialog, Type selection, string loader)
        {
            scriptable = AccessTools.Field(manager, "_scriptableDialog");
            branches = AccessTools.Field(scriptable.FieldType, "_dialogBranches");
            introductions = AccessTools.Field(scriptable.FieldType, "_introductionBranches");
            actorName = AccessTools.Field(scriptable.FieldType, "_nameTag");
            dialogs = AccessTools.Field(branch, "dialogs");
            input = AccessTools.Field(dialog, "_dialogInput");
            alternatives = AccessTools.Field(dialog, "_altInputs");
            currentBranch = AccessTools.Field(manager, "_currentDialogBranch");
            currentDialog = AccessTools.Field(manager, "_currentDialog");
            choices = AccessTools.Field(dialog, "_dialogSelections");
            choiceCaption = AccessTools.Field(selection, "_selectionCaption");
            nameLabel = AccessTools.Field(manager, "_characterNameText");
            harmony.Patch(AccessTools.DeclaredMethod(manager, "Display_NextSentence"),
                postfix: new HarmonyMethod(typeof(ScriptedDialogText), nameof(DisplayName)) { after = new[] { loader } });
        }

        private static UnityEngine.Object Asset(object manager) =>
            scriptable.GetValue(manager) is UnityEngine.Object asset && asset && !string.IsNullOrEmpty(asset.name) ? asset : null;

        private static int BranchIndex(Array list, object branch)
        {
            if (list != null)
                for (int i = 0; i < list.Length; i++)
                {
                    var candidate = list.GetValue(i);
                    if (candidate != null && (ReferenceEquals(candidate, branch) || ReferenceEquals(dialogs.GetValue(candidate), branch)))
                        return i;
                }
            return -1;
        }

        private static string BranchKey(object manager, object branch)
        {
            var asset = Asset(manager);
            if (!asset || branch == null)
                return null;
            var key = KeyUtil.Normalize(asset.name);
            int index = BranchIndex(branches.GetValue(asset) as Array, branch);
            if (index >= 0)
                return key + "_BRANCH_" + index;
            index = BranchIndex(introductions.GetValue(asset) as Array, branch);
            return index >= 0 ? key + "_INTRODUCTION_BRANCH_" + index : null;
        }

        internal static bool TrySentence(Language language, object manager, object branch, string original, out string text)
        {
            text = null;
            if (!StaticTextPlugin.UsesPackLocale(language) || string.IsNullOrEmpty(original)
                || BranchKey(manager, branch) is not string key || dialogs.GetValue(branch) is not Array lines)
                return false;
            for (int i = 0; i < lines.Length; i++)
            {
                var dialog = lines.GetValue(i);
                if (dialog == null)
                    continue;
                var inputKey = key + "_DIALOG_" + i + "_INPUT";
                if (alternatives.GetValue(dialog) is string[] pool && pool.Length > 0)
                {
                    int index = Array.IndexOf(pool, original);
                    if (index < 0)
                        continue;
                    inputKey += "_ALT_" + index;
                }
                else if (!Equals(input.GetValue(dialog), original))
                    continue;
                if (!language.TryGetString(inputKey, out var translated) || (text != null && text != translated))
                    return false;
                text = translated;
            }
            return text != null;
        }

        internal static void ApplyChoice(Language language, object manager, int index, object selection, Text label)
        {
            if (!label || !StaticTextPlugin.UsesPackLocale(language)
                || currentBranch.GetValue(manager) is not Array lines || BranchKey(manager, lines) is not string branch
                || currentDialog.GetValue(manager) is not object dialog || choices.GetValue(dialog) is not Array options
                || index < 0 || index >= options.Length || !ReferenceEquals(selection, options.GetValue(index))
                || selection == null || choiceCaption.GetValue(selection) is not string stock || label.text != stock)
                return;

            int dialogIndex = Array.IndexOf(lines, dialog);
            if (dialogIndex < 0)
                return;
            string key = branch + "_DIALOG_" + dialogIndex + "_SELECTION_" + index;
            if (branch == "DIALOGDATA_SKRIT_BRANCH_0" && dialogIndex == 0)
                key = stock switch
                {
                    "Homebrewery?" => "VNREVIVAL_HOMEBREWERY_SKRIT_SHOP",
                    "Hgamblingery?" => "VNREVIVAL_HOMEBREWERY_SKRIT_SHOP_RARE",
                    _ => key,
                };
            if (language.TryGetString(key, out var translated))
                label.text = translated;
        }

        private static void DisplayName(object __instance)
        {
            var language = LanguageManager.CurrentLanguage;
            if (StaticTextPlugin.UsesPackLocale(language) && Asset(__instance) is UnityEngine.Object asset && asset
                && nameLabel.GetValue(__instance) is Text label && label && Equals(actorName.GetValue(asset), label.text)
                && language.TryGetString(KeyUtil.Normalize(asset.name) + "_NAME_TAG", out var translated))
                label.text = translated;
        }
    }
}

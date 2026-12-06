using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class PortalDialogText
    {
        [Serializable]
        internal sealed class Row
        {
            public string objectName = null;
            public string prompt = null;
            public string cancel = null;
        }

        private static Dictionary<string, Row> routes;
        private static FieldInfo activeTrigger, useLocal, localBranch, dialogs, input, alternatives, dialogUi;
        private static FieldInfo selections, caption, selectionIndex, buttons;

        internal static void Register(Harmony harmony, Row[] rows)
        {
            var manager = AccessTools.TypeByName("DialogManager");
            var trigger = AccessTools.TypeByName("DialogTrigger");
            var branch = AccessTools.TypeByName("DialogBranch");
            var selection = AccessTools.TypeByName("DialogSelection");
            activeTrigger = AccessTools.Field(manager, "_currentDialogTrigger");
            useLocal = AccessTools.Field(trigger, "_useLocalDialogBranch");
            localBranch = AccessTools.Field(trigger, "_localDialogBranch");
            dialogs = AccessTools.Field(branch, "dialogs");
            var dialog = dialogs.FieldType.GetElementType();
            input = AccessTools.Field(dialog, "_dialogInput");
            alternatives = AccessTools.Field(dialog, "_altInputs");
            dialogUi = AccessTools.Field(dialog, "_dialogUI");
            selections = AccessTools.Field(dialog, "_dialogSelections");
            caption = AccessTools.Field(selection, "_selectionCaption");
            selectionIndex = AccessTools.Field(selection, "_setDialogIndex");
            buttons = AccessTools.Field(manager, "_selectionButtons");
            routes = rows.ToDictionary(row => row.objectName, StringComparer.Ordinal);
            const string loader = "org.sallys-workshop.localyssation";
            ScriptedDialogText.Register(harmony, manager, branch, dialog, selection, loader);
            harmony.Patch(AccessTools.DeclaredMethod(manager, "Start_Dialog", new[] { branch, trigger }),
                transpiler: new HarmonyMethod(typeof(PortalDialogText), nameof(SentenceQueue)) { after = new[] { loader } });
            harmony.Patch(AccessTools.DeclaredMethod(manager, "Create_DialogSelectionButton",
                    new[] { typeof(int), selection }),
                postfix: new HarmonyMethod(typeof(PortalDialogText), nameof(SelectionButton)) { after = new[] { loader } });
        }

        internal static void Clear() => routes = null;

        private static IEnumerable<CodeInstruction> SentenceQueue(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var enqueue = AccessTools.Method(typeof(Queue<string>), "Enqueue", new[] { typeof(string) });
            var calls = code.Select((op, index) => (op, index)).Where(item => Equals(item.op.operand, enqueue)).ToArray();
            if (calls.Length != 1 || calls[0].op.labels.Count != 0)
                return code;
            var format = AccessTools.Method(typeof(PortalDialogText), nameof(Prompt));
            code.InsertRange(calls[0].index, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call, format),
            });
            return code;
        }

        private static bool Match(Component trigger, object branch, out Row row, out object selection)
        {
            row = null;
            selection = null;
            if (!trigger || branch == null || routes == null || !(bool)useLocal.GetValue(trigger)
                || !ReferenceEquals(branch, localBranch.GetValue(trigger)))
                return false;
            var name = trigger.gameObject.name;
            if (name.EndsWith("(Clone)", StringComparison.Ordinal))
                name = name.Substring(0, name.Length - "(Clone)".Length);
            if (!routes.TryGetValue(name, out row) || !(dialogs.GetValue(branch) is Array list) || list.Length != 1)
                return false;
            var dialog = list.GetValue(0);
            if (dialog == null || !Equals(input.GetValue(dialog), "Where to?")
                || (alternatives.GetValue(dialog) is Array alt && alt.Length != 0)
                || Convert.ToInt32(dialogUi.GetValue(dialog)) != 7
                || !(selections.GetValue(dialog) is Array choices) || choices.Length != 1)
                return false;
            selection = choices.GetValue(0);
            return selection != null && Equals(caption.GetValue(selection), "Cancel")
                && Equals(selectionIndex.GetValue(selection), -1);
        }

        private static string Prompt(string original, object manager, object branch, Component trigger)
        {
            var language = LanguageManager.CurrentLanguage;
            if (ScriptedDialogText.TrySentence(language, manager, branch, original, out var scripted))
                return scripted;
            return original == "Where to?" && language != null && Match(trigger, branch, out var row, out _)
                && language.TryGetString(row.prompt, out var text) ? text : original;
        }

        private static void SelectionButton(object __instance, int __0, object __1)
        {
            var language = LanguageManager.CurrentLanguage;
            if (StaticTextPlugin.UsesPackLocale(language) && buttons.GetValue(__instance) is IList visible
                && __0 >= 0 && __0 == visible.Count - 1 && visible[__0] is Button option && option)
                ScriptedDialogText.ApplyChoice(language, __instance, __0, __1, option.GetComponentInChildren<Text>());
            if (language == null || __0 != 0 || !(activeTrigger.GetValue(__instance) is Component trigger)
                || !trigger || !Match(trigger, localBranch.GetValue(trigger), out var row, out var choice)
                || !ReferenceEquals(__1, choice) || !language.TryGetString(row.cancel, out var text)
                || !(buttons.GetValue(__instance) is IList list) || list.Count != 1
                || !(list[0] is Button button) || !button)
                return;
            var label = button.GetComponentInChildren<Text>();
            if (label && label.text == "Cancel")
                label.text = text;
        }
    }
}

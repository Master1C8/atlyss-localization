using System;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using TMPro;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class ModifiedNames
    {
        private const string LoaderId = "org.sallys-workshop.localyssation";
        private static FieldInfo itemName;
        private static FieldInfo itemModifierId;
        private static FieldInfo modifierTag;
        private static FieldInfo gameManager;
        private static MethodInfo locateModifier;
        private static FieldInfo equipLabel;
        private static FieldInfo gamble;
        private static FieldInfo dropObject;
        private static FieldInfo dropAmount;
        private static FieldInfo dropData;
        private static FieldInfo dropItem;
        private static FieldInfo dropLabel;
        private static FieldInfo targetStatus;
        private static FieldInfo targetCreep;
        private static FieldInfo targetLabel;
        private static FieldInfo creepAsset;
        private static FieldInfo creepModifier;
        private static FieldInfo creepName;
        private static Type equipment;

        internal static void Register(Harmony harmony)
        {
            var manager = AccessTools.TypeByName("GameManager");
            var stats = AccessTools.TypeByName("ScriptableStatModifier");
            var itemData = AccessTools.TypeByName("ItemData");
            equipment = AccessTools.TypeByName("ScriptableEquipment");
            itemName = AccessTools.Field(equipment, "_itemName");
            itemModifierId = AccessTools.Field(itemData, "_modifierID");
            modifierTag = AccessTools.Field(stats, "_modifierTag");
            gameManager = AccessTools.Field(manager, "_current");
            locateModifier = AccessTools.DeclaredMethod(manager, "Locate_StatModifier", new[] { typeof(int) });

            var tooltip = AccessTools.TypeByName("EquipToolTip");
            equipLabel = AccessTools.Field(tooltip, "_toolTipName");
            gamble = AccessTools.Field(tooltip, "_isGambleItem");
            Patch(tooltip, "Apply_EquipStats", nameof(DisplayEquipment), new[] { equipment, itemData });

            var drop = AccessTools.TypeByName("ItemObjectVisual");
            dropObject = AccessTools.Field(drop, "_itemObject");
            dropAmount = AccessTools.Field(dropObject.FieldType, "_currencyDropAmount");
            dropData = AccessTools.Field(dropObject.FieldType, "_local_itemData");
            dropItem = AccessTools.Field(dropObject.FieldType, "_foundItem");
            dropLabel = AccessTools.Field(drop, "_itemNametagTextMesh");
            Patch(drop, "Apply_ItemObjectVisual", nameof(DisplayDrop), Type.EmptyTypes);

            var target = AccessTools.TypeByName("TargetInfoDisplayManager");
            targetStatus = AccessTools.Field(target, "_setStatusEntityTarget");
            targetCreep = AccessTools.Field(targetStatus.FieldType, "_isCreep");
            targetLabel = AccessTools.Field(target, "_targetNameField");
            creepAsset = AccessTools.Field(targetCreep.FieldType, "_scriptCreep");
            creepModifier = AccessTools.Field(targetCreep.FieldType, "_scriptStatModifier");
            creepName = AccessTools.Field(creepAsset.FieldType, "_creepName");
            Patch(target, "Handle_TargetInfoDisplay", nameof(DisplayCreep), Type.EmptyTypes);

            void Patch(Type owner, string name, string hook, Type[] parameters) =>
                harmony.Patch(AccessTools.DeclaredMethod(owner, name, parameters),
                    postfix: new HarmonyMethod(typeof(ModifiedNames), hook) { after = new[] { LoaderId } });
        }

        private static void DisplayEquipment(object __instance, object __0, object __1)
        {
            if (IsLive(__0) && __1 != null && !(bool)gamble.GetValue(__instance)
                && equipLabel.GetValue(__instance) is Text label && label)
                label.text = RenderGear(label.text, __0, __1, "VNREVIVAL_MODIFIED_EQUIPMENT");
        }

        private static void DisplayDrop(object __instance)
        {
            var item = dropObject.GetValue(__instance);
            if (!IsLive(item) || (int)dropAmount.GetValue(item) > 0)
                return;
            var asset = dropItem.GetValue(item);
            var data = dropData.GetValue(item);
            if (IsLive(asset) && equipment.IsInstanceOfType(asset) && data != null
                && dropLabel.GetValue(__instance) is TextMeshPro label && label)
                label.text = RenderGear(label.text, asset, data, "VNREVIVAL_MODIFIED_DROP");
        }

        private static string RenderGear(string stock, object asset, object data, string key)
        {
            if (!(itemModifierId.GetValue(data) is int id) || id <= 0)
                return stock;
            var manager = gameManager.GetValue(null);
            var modifier = IsLive(manager) ? locateModifier.Invoke(manager, new object[] { id }) : null;
            return WithTranslation(stock, (string)itemName.GetValue(asset), "ITEM", modifier, key);
        }

        private static void DisplayCreep(object __instance)
        {
            var status = targetStatus.GetValue(__instance);
            var creep = IsLive(status) ? targetCreep.GetValue(status) : null;
            if (!IsLive(creep))
                return;
            var asset = creepAsset.GetValue(creep);
            if (IsLive(asset) && targetLabel.GetValue(__instance) is Text label && label)
                label.text = WithTranslation(label.text, (string)creepName.GetValue(asset), "CREEP",
                    creepModifier.GetValue(creep), "VNREVIVAL_MODIFIED_CREEP");
        }

        private static bool IsLive(object value) =>
            value is UnityEngine.Object unityObject ? unityObject != null : value != null;

        private static string WithTranslation(string stock, string name, string kind, object modifier, string key)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language == null || string.IsNullOrEmpty(name) || !IsLive(modifier)
                || !language.TryGetString(key, out var template)
                || !(modifierTag.GetValue(modifier) is string tag) || tag.Length == 0
                || !language.TryGetString(kind + "_" + KeyUtil.Normalize(name) + "_NAME", out var localizedName)
                || !language.TryGetString("STAT_MODIFIER_" + KeyUtil.Normalize(tag) + "_TAG", out var localizedTag))
                return stock;
            return Render(stock, name, tag, localizedName, localizedTag, template);
        }

        internal static string Render(string stock, string name, string modifier, string localizedName,
            string localizedModifier, string template)
        {
            if (stock != modifier + " " + name && stock != localizedModifier + " " + localizedName)
                return stock;
            try
            {
                return string.Format(template, localizedName, localizedModifier);
            }
            catch (FormatException)
            {
                return stock;
            }
        }
    }
}

using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class SortButtonIcon
    {
        private static FieldInfo inventoryButton;
        private static FieldInfo storageButton;

        internal static void Register(Harmony harmony)
        {
            var inventory = AccessTools.TypeByName("ItemMenuCell");
            var storage = AccessTools.TypeByName("ItemStorageManager");
            inventoryButton = AccessTools.Field(inventory, "_itemCell_SortButton");
            storageButton = AccessTools.Field(storage, "_sortItemButton");
            harmony.Patch(AccessTools.DeclaredMethod(inventory, "Cell_OnAwake"),
                postfix: new HarmonyMethod(typeof(SortButtonIcon), nameof(Inventory)));
            harmony.Patch(AccessTools.DeclaredMethod(storage, "Awake"),
                postfix: new HarmonyMethod(typeof(SortButtonIcon), nameof(Storage)));
        }

        private static void Inventory(object __instance) =>
            UseStockIcon(inventoryButton.GetValue(__instance) as Button, "_sortIco", "_sortIco_01");

        private static void Storage(object __instance) =>
            UseStockIcon(storageButton.GetValue(__instance) as Button, "Image (2)", "Image (2)_01");

        private static void UseStockIcon(Button button, string iconName, string wordmarkName)
        {
            if (!button)
                return;
            var icon = button.transform.Find(iconName)?.GetComponent<Image>();
            var wordmark = button.transform.Find(wordmarkName)?.GetComponent<Image>();
            if (!icon || !wordmark || !icon.sprite || !wordmark.sprite
                || icon.sprite.name != "customizeIco_randomize" || wordmark.sprite.name != "_ico_sort"
                || button.targetGraphic == wordmark)
                return;
            wordmark.enabled = false;
            icon.rectTransform.anchoredPosition = Vector2.zero;
        }
    }
}

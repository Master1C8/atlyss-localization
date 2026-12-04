using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class HudClockText
    {
        private static FieldInfo clock;

        internal static void Register(Harmony harmony)
        {
            var ui = AccessTools.TypeByName("InGameUI");
            clock = AccessTools.Field(ui, "_worldTimeCounterText");
            harmony.Patch(AccessTools.DeclaredMethod(ui, "Handle_DayNightIconDisplay"),
                postfix: new HarmonyMethod(typeof(HudClockText), nameof(Display))
                { after = new[] { "org.sallys-workshop.localyssation" } });
        }

        private static void Display(object __instance)
        {
            if (!(LanguageManager.CurrentLanguage?.info.code?.EndsWith("-vnrevival", System.StringComparison.Ordinal) == true)
                || !(clock.GetValue(__instance) is Text label) || !label)
                return;
            var value = label.text;
            int space = value.IndexOf(' ');
            if (space < 1 || value.Length != space + 3
                || !int.TryParse(value.Substring(0, space), NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
                || hour < 0 || hour > 12)
                return;
            var period = value.Substring(space + 1);
            if (period == "AM" || period == "PM")
                label.text = (hour % 12 + (period == "PM" ? 12 : 0)).ToString("00", CultureInfo.InvariantCulture) + ":00";
        }
    }
}

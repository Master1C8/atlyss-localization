using System;
using System.Reflection;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using TMPro;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class RussianLocationNames
    {
        private static FieldInfo waypointMap, waypointCaption, dungeonCaption, regionTitle, mapName, remoteMapName;
        private static PropertyInfo playerMap;

        internal static void Register(Harmony harmony, Type hud, Type player)
        {
            var worldPortal = AccessTools.TypeByName("WorldPortalManager");
            var waypoint = AccessTools.Field(worldPortal, "_selectedWorldPortalEntry").FieldType;
            waypointMap = AccessTools.Field(waypoint, "_scriptMapData");
            waypointCaption = AccessTools.Field(waypointMap.FieldType, "_mapCaptionTitle");
            var dungeonPortal = AccessTools.TypeByName("DungeonPortalManager");
            var portalData = AccessTools.Field(dungeonPortal, "_scenePortal").FieldType;
            dungeonCaption = AccessTools.Field(portalData, "_portalCaptionTitle");
            regionTitle = AccessTools.Field(hud, "_reigonTitle");
            playerMap = AccessTools.Property(player, "Network_playerMapInstance");
            mapName = AccessTools.Field(playerMap.PropertyType, "_mapName");
            remoteMapName = AccessTools.Field(player, "_mapName");

            const string loader = "org.sallys-workshop.localyssation";
            harmony.Patch(AccessTools.DeclaredMethod(worldPortal, "Update"),
                postfix: new HarmonyMethod(typeof(RussianLocationNames), nameof(WorldPortal)) { after = new[] { loader } });
            harmony.Patch(AccessTools.DeclaredMethod(dungeonPortal, "Update"),
                postfix: new HarmonyMethod(typeof(RussianLocationNames), nameof(DungeonPortal)) { after = new[] { loader } });
            harmony.Patch(AccessTools.DeclaredMethod(hud, "PortalCaptionPrompt", new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(RussianLocationNames), nameof(PortalPrompt)) { after = new[] { loader } });
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("PartyUIDataEntry"), "Update"),
                postfix: new HarmonyMethod(typeof(RussianLocationNames), nameof(PartyLocation)) { after = new[] { loader } });
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("WhoListDataEntry"), "Handle_WhoDataEntry"),
                postfix: new HarmonyMethod(typeof(RussianLocationNames), nameof(PlayerListLocation)) { after = new[] { loader } });
        }

        private static void WorldPortal(bool ____isOpen, UnityEngine.Object ____selectedWorldPortalEntry, Text ____mapEntryHeaderText)
        {
            var language = LanguageManager.CurrentLanguage;
            if (____isOpen && language?.info.code == "ru-vnrevival" && ____selectedWorldPortalEntry && ____mapEntryHeaderText
                && waypointMap.GetValue(____selectedWorldPortalEntry) is UnityEngine.Object map && map)
                ApplyLabel(language, ____mapEntryHeaderText, waypointCaption.GetValue(map) as string);
        }

        private static void DungeonPortal(bool ____isOpen, object ____scenePortal, Text ____dungeonNameHeaderText)
        {
            var language = LanguageManager.CurrentLanguage;
            if (____isOpen && language?.info.code == "ru-vnrevival" && ____scenePortal != null && ____dungeonNameHeaderText)
                ApplyLabel(language, ____dungeonNameHeaderText, dungeonCaption.GetValue(____scenePortal) as string);
        }

        private static void PortalPrompt(ref string __0) =>
            __0 = Translate(LanguageManager.CurrentLanguage, __0, __0);

        private static void PartyLocation(UnityEngine.Object ____player, Text ____playerMapLocationText) =>
            ApplyPlayerLocation(____player, ____playerMapLocationText);

        private static void PlayerListLocation(UnityEngine.Object ____player, Text ____locationText) =>
            ApplyPlayerLocation(____player, ____locationText);

        private static void ApplyPlayerLocation(UnityEngine.Object player, Text label)
        {
            var language = LanguageManager.CurrentLanguage;
            if (language?.info.code == "ru-vnrevival" && player && label)
                ApplyLabel(language, label, remoteMapName.GetValue(player) as string);
        }

        private static void ApplyLabel(Language language, Text label, string stock)
        {
            var translated = Translate(language, label.text, stock);
            if (label.text != translated)
                label.text = translated;
        }

        internal static void ApplyHud(Language language, object hud, UnityEngine.Component player, TMP_Text label)
        {
            if (language?.info.code != "ru-vnrevival" || !player || !label)
                return;
            var current = label.text;
            var region = regionTitle.GetValue(hud) as string;
            if (!string.IsNullOrWhiteSpace(region))
            {
                var translated = Translate(language, current, region, true);
                if (current != translated)
                    label.text = translated;
            }
            else if (playerMap.GetValue(player) is UnityEngine.Object map && map)
            {
                var translated = Translate(language, current, mapName.GetValue(map) as string);
                if (current != translated)
                    label.text = translated;
            }
        }

        internal static string Translate(Language language, string current, string stock, bool region = false)
        {
            if (language?.info.code != "ru-vnrevival" || string.IsNullOrWhiteSpace(stock))
                return current;

            string leading = current == " - " + stock + " -" ? " - " : current == "- " + stock + " -" ? "- " : null;
            if (current != stock && leading == null)
                return current;
            var key = (region ? "MAP_REGION_TAG_" : "MAP_NAME_") + KeyUtil.Normalize(stock);
            if (!language.TryGetString(key, out var translated) || string.IsNullOrWhiteSpace(translated))
                return current;
            return leading == null ? translated : leading + translated + " -";
        }
    }
}

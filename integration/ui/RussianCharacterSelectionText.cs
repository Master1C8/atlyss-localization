using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Localyssation.LanguageModule;
using Localyssation.Util;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class RussianCharacterSelectionText
    {
        private static readonly Regex Page = new Regex(@"\APage \( ([0-9]+) / ([0-9]+) \)\z", RegexOptions.CultureInvariant);
        private static readonly Regex Slot = new Regex(@"\ALv-([0-9]+) (.+)\z", RegexOptions.CultureInvariant);

        internal static void ApplyMenu(Language language, Transform canvas, Text mode, Text page)
        {
            Apply(language, canvas.Find("_text_header/_text_header")?.GetComponent<Text>(),
                "Character Select", "CHARACTER_SELECT_HEADER");
            Apply(language, mode, "Join Game", "CHARACTER_SELECT_HEADER_GAME_MODE_JOIN_MULTIPLAYER");
            Apply(language, canvas.Find("_button_return/_text_button_return")?.GetComponent<Text>(),
                "Return", "CHARACTER_SELECT_BUTTON_RETURN");
            Apply(language, canvas.Find("_dolly_characterManagement/_backdrop/_button_deleteCharacter/Text")?.GetComponent<Text>(),
                "Delete Character", "CHARACTER_SELECT_BUTTON_DELETE_CHARACTER");

            if (page && page.text.StartsWith("Page ( ", StringComparison.Ordinal))
            {
                var match = Page.Match(page.text);
                if (match.Success && language.TryGetString("PAGER_FORMAT", out var format))
                    page.text = string.Format(CultureInfo.InvariantCulture, format, match.Groups[1].Value, match.Groups[2].Value);
            }
        }

        private static void Apply(Language language, Text label, string stock, string key)
        {
            if (label && label.text == stock && language.TryGetString(key, out var translated))
                label.text = translated;
        }

        internal static string LocalizeSlot(Language language, string text, string race)
        {
            var match = Slot.Match(text);
            if (!match.Success || string.IsNullOrEmpty(race)
                || !language.TryGetString("FORMAT_CHARACTER_SELECT_DATA_ENTRY_INFO", out var format))
                return text;

            var names = match.Groups[2].Value;
            if (!names.StartsWith(race + " ", StringComparison.Ordinal))
                return text;

            var role = names.Substring(race.Length + 1);
            if (role.Length == 0)
                return text;

            var roleKey = KeyUtil.Normalize(role) + "_NAME";
            var hasRole = language.TryGetString("PLAYER_CLASS_" + roleKey, out var translatedRole)
                || language.TryGetString("PLAYER_CLASS_TIER_" + roleKey, out translatedRole)
                || (role == "Novice" && language.TryGetString("PLAYER_CLASS_EMPTY_NAME", out translatedRole));
            var hasRace = language.TryGetString("RACE_" + KeyUtil.Normalize(race) + "_NAME", out var translatedRace);
            return string.Format(CultureInfo.InvariantCulture, format, match.Groups[1].Value,
                hasRace ? translatedRace : race, hasRole ? translatedRole : role);
        }
    }
}

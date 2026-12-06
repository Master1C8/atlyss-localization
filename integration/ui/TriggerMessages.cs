using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class TriggerMessages
    {
        [Serializable]
        internal sealed class ExactMessage
        {
            public string stock = null;
            public string key = null;
        }

        [Serializable]
        internal sealed class Format
        {
            public string prefix = null;
            public string suffix = null;
            public string key = null;
            public bool withNickname = false;
            public bool numeric = false;
            public string middle = null;
            public string namePrefix = null;
            public string nameSuffix = null;
            public string fallbackNamePrefix = null;
            public bool numberFirst = false;
            public bool opaqueSecond = false;
        }

        private static Dictionary<string, string> exact;
        private static Format[] formats;
        private static Format[] directFormats;
        private static Format[] logicFormats;
        private static Format[] localLogicFormats;
        private static Format[] emoteFormats;
        private static readonly Dictionary<string, string> NoExactMessages = new Dictionary<string, string>();
        private static readonly Regex StockPickup = new Regex(@"\APicked up ([^\r\n]+)\. \(\+([0-9]+)\)\z", RegexOptions.CultureInvariant);

        internal static void Register(Harmony harmony, ExactMessage[] rows, Format[] patterns,
            Format[] direct, Format[] gameLogic, Format[] localLogic, Format[] emotes)
        {
            exact = rows.ToDictionary(row => row.stock, row => row.key, StringComparer.Ordinal);
            formats = patterns;
            // This entry point is the stock system trigger display. The general
            // chat, host console and RPC serialization paths remain untouched.
            var owner = AccessTools.TypeByName("ChatBehaviour");
            var method = AccessTools.DeclaredMethod(owner, "Client_RecieveTriggerMessage", new[] { typeof(string) });
            if (method == null)
                throw new MissingMethodException("ChatBehaviour.Client_RecieveTriggerMessage(string)");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(TriggerMessages), nameof(Display)));
            directFormats = direct;
            logicFormats = gameLogic;
            localLogicFormats = localLogic;
            emoteFormats = emotes;
            if (direct != null && direct.Length > 0)
                RegisterReceiver("UserCode_Target_RecieveMessage__String", nameof(DisplayDirect));
            if (gameLogic != null && gameLogic.Length > 0)
                RegisterReceiver("UserCode_Target_GameLogicMessage__String", nameof(DisplayGameLogic));
            // The stock pickup fallback also serves packs without local format rules.
            RegisterReceiver("Init_GameLogicMessage", nameof(DisplayLocalLogic));
            if (emotes != null && emotes.Length > 0)
            {
                var channel = owner.GetNestedType("ChatChannel");
                var receive = AccessTools.DeclaredMethod(owner, "UserCode_Rpc_RecieveChatMessage__String__Boolean__ChatChannel",
                    new[] { typeof(string), typeof(bool), channel });
                harmony.Patch(receive, prefix: new HarmonyMethod(typeof(TriggerMessages), nameof(DisplayEmote))
                    { before = new[] { "org.sallys-workshop.localyssation" } });
            }

            void RegisterReceiver(string name, string hook)
            {
                var receive = AccessTools.DeclaredMethod(owner, name, new[] { typeof(string) });
                if (receive == null)
                    throw new MissingMethodException(typeof(TriggerMessages).Name, name);
                harmony.Patch(receive, prefix: new HarmonyMethod(typeof(TriggerMessages), hook));
            }
        }

        internal static void Clear()
        {
            exact = null;
            formats = null;
            directFormats = null;
            logicFormats = null;
            localLogicFormats = null;
            emoteFormats = null;
        }

        private static void Display(ref string __0) => RenderWithLanguage(ref __0, exact, formats);

        private static void DisplayDirect(ref string __0) => RenderWithLanguage(ref __0, NoExactMessages, directFormats);

        private static void DisplayGameLogic(ref string __0) => RenderWithLanguage(ref __0, NoExactMessages, logicFormats);

        private static void DisplayLocalLogic(ref string __0)
        {
            var stock = __0;
            RenderWithLanguage(ref __0, NoExactMessages, localLogicFormats);
            var language = LanguageManager.CurrentLanguage;
            if (stock == null || __0 != stock || !StaticTextPlugin.UsesPackLocale(language)
                || !language.TryGetString("VNREVIVAL_LITERAL_100667248_157", out var format))
                return;

            // The Homebrewery hook can supply the translated item name while the system message remains stock.
            var match = StockPickup.Match(stock);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                return;
            var name = match.Groups[1].Value;
            if (language.TryGetString("ITEM_" + KeyUtil.Normalize(name) + "_NAME", out var localized))
                name = localized;
            __0 = QuestDetailsText.Format(stock, format, name, amount);
        }

        private static void DisplayEmote(ref string __0, bool __1)
        {
            var language = LanguageManager.CurrentLanguage;
            if (__0 != null && language != null && emoteFormats != null)
                __0 = RenderEmote(__0, __1, emoteFormats,
                    key => language.TryGetString(key, out var translated) ? translated : null);
        }

        internal static string RenderEmote(string original, bool isEmote, Format[] formats, Func<string, string> translate)
        {
            if (!isEmote)
                return original;
            return Render(original, NoExactMessages, formats, key =>
            {
                var phrase = translate(key);
                return phrase == null ? null : "<color=yellow>{0} "
                    + phrase.Replace("{", "{{").Replace("}", "}}") + "</color>";
            });
        }

        private static void RenderWithLanguage(ref string value, IDictionary<string, string> messages, Format[] patterns)
        {
            var language = LanguageManager.CurrentLanguage;
            if (value != null && language != null && messages != null && patterns != null)
                value = Render(value, messages, patterns,
                    key => language.TryGetString(key, out var translated) ? translated : null);
        }

        internal static string Render(string original, IDictionary<string, string> exactMessages,
            IEnumerable<Format> patterns, Func<string, string> translate)
        {
            if (exactMessages.TryGetValue(original, out var key))
                return translate(key) ?? original;

            Format match = null;
            object[] values = null;
            foreach (var pattern in patterns)
            {
                if (!pattern.withNickname)
                {
                    if (original == pattern.prefix)
                        return translate(pattern.key) ?? original;
                    continue;
                }
                if (!original.StartsWith(pattern.prefix, StringComparison.Ordinal) ||
                    !original.EndsWith(pattern.suffix, StringComparison.Ordinal) ||
                    original.Length <= pattern.prefix.Length + pattern.suffix.Length)
                    continue;
                var argument = original.Substring(pattern.prefix.Length,
                    original.Length - pattern.prefix.Length - pattern.suffix.Length);
                var candidate = ResolveArguments(pattern, argument, translate);
                if (candidate != null)
                {
                    if (match != null)
                        return original;
                    match = pattern;
                    values = candidate;
                }
            }
            if (match == null)
                return original;
            var format = translate(match.key);
            if (format == null)
                return original;
            try
            {
                return string.Format(format, values);
            }
            catch (FormatException)
            {
                return original;
            }
        }

        private static object[] ResolveArguments(Format pattern, string argument, Func<string, string> translate)
        {
            if (string.IsNullOrEmpty(pattern.namePrefix))
                return !pattern.numeric || IsDigits(argument) ? new object[] { argument } : null;

            if (string.IsNullOrEmpty(pattern.middle))
            {
                var single = Name(argument);
                return single == null ? null : new object[] { single };
            }
            if (pattern.opaqueSecond)
            {
                object[] values = null;
                int splitAt = argument.IndexOf(pattern.middle, StringComparison.Ordinal);
                while (splitAt > 0 && splitAt + pattern.middle.Length < argument.Length)
                {
                    var alias = Name(argument.Substring(0, splitAt));
                    if (alias != null)
                    {
                        if (values != null)
                            return null;
                        values = new object[] { alias, argument.Substring(splitAt + pattern.middle.Length) };
                    }
                    splitAt = argument.IndexOf(pattern.middle, splitAt + pattern.middle.Length, StringComparison.Ordinal);
                }
                return values;
            }
            var split = pattern.numberFirst
                ? argument.IndexOf(pattern.middle, StringComparison.Ordinal)
                : argument.LastIndexOf(pattern.middle, StringComparison.Ordinal);
            if (split <= 0 || split + pattern.middle.Length >= argument.Length)
                return null;
            var first = argument.Substring(0, split);
            var second = argument.Substring(split + pattern.middle.Length);
            var number = pattern.numberFirst ? first : second;
            var label = Name(pattern.numberFirst ? second : first);
            if (!IsDigits(number) || label == null)
                return null;
            return pattern.numberFirst ? new object[] { number, label } : new object[] { label, number };

            string Name(string stock)
            {
                var identity = "_" + KeyUtil.Normalize(stock) + "_" + pattern.nameSuffix;
                return translate(pattern.namePrefix + identity)
                    ?? (string.IsNullOrEmpty(pattern.fallbackNamePrefix) ? null : translate(pattern.fallbackNamePrefix + identity));
            }
        }

        private static bool IsDigits(string value) =>
            value.Length != 0 && value.All(character => character >= '0' && character <= '9');
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class RightToLeftText
    {
        private static FieldInfo textField, fontDataField, alignmentField;
        private static Type itemTooltip;
        private static NativeVisualOrder order;
        private static readonly Regex LeftToRightToken = new Regex(@"\(@XX\)|\(x[0-9]+\)|\([0-9]+(?:[.,][0-9]+)?%\)|\([0-9]+[ \u00a0]*/[ \u00a0]*[0-9]+\)|[0-9]+[ \u00a0]*/[ \u00a0]*[0-9]+",
            RegexOptions.CultureInvariant);
        private static readonly Regex LevelRange = new Regex(
            @"\(LV[ \u00a0]+[0-9]+[ \u00a0]*[-–][ \u00a0]*[0-9]+\)|[0-9]+[ \u00a0]*[-–][ \u00a0]*[0-9]+",
            RegexOptions.CultureInvariant);
        private static readonly Regex DialogueLatinUtterance = new Regex(
            @"\b[A-Za-z]+(?:, [A-Za-z]+)+[!?]", RegexOptions.CultureInvariant);
        private static readonly Regex LatinChatChannel = new Regex(
            @"(?<!=)#[A-Za-z][A-Za-z0-9_]*", RegexOptions.CultureInvariant);
        private static readonly Regex GameFeedAmount = new Regex(
            @"\(\+[0-9]+\)", RegexOptions.CultureInvariant);
        private static readonly Regex HostConsolePeer = new Regex(
            @"^(\[[^\r\n]+\]) (.+) (\[[0-9.,]+ms\]) *$", RegexOptions.CultureInvariant);
        private static readonly ConditionalWeakTable<Text, RenderedLabel> Cache =
            new ConditionalWeakTable<Text, RenderedLabel>();
        private static readonly ConditionalWeakTable<Text, TextGenerator> DialogueLines =
            new ConditionalWeakTable<Text, TextGenerator>();

        internal static void Register(Harmony harmony, string directory, Action<string> warn)
        {
            var library = Path.Combine(directory, "libfribidi-0.dll");
            if (!File.Exists(library))
                return;
            order = NativeVisualOrder.Load(library);
            if (order == null)
            {
                warn("Could not load the right-to-left text renderer.");
                return;
            }
            textField = AccessTools.Field(typeof(Text), "m_Text");
            fontDataField = AccessTools.Field(typeof(Text), "m_FontData");
            alignmentField = fontDataField == null ? null : AccessTools.Field(fontDataField.FieldType, "m_Alignment");
            itemTooltip = AccessTools.TypeByName("ItemToolTip");
            var render = AccessTools.DeclaredMethod(typeof(Text), "OnPopulateMesh", new[] { typeof(VertexHelper) });
            if (textField == null || alignmentField == null || render == null || itemTooltip == null)
            {
                warn("The stock Unity text rendering contract did not match.");
                return;
            }
            harmony.Patch(render,
                prefix: new HarmonyMethod(typeof(RightToLeftText), nameof(BeforeRender)),
                finalizer: new HarmonyMethod(typeof(RightToLeftText), nameof(AfterRender)));
        }

        private static bool IsLocale(string code) =>
            code == "ar-vnrevival" || code == "fa-vnrevival" || code == "he-vnrevival";

        internal static string WorldCaption(string value, bool rich, string locale)
        {
            if (order == null || !IsLocale(locale) || !NativeVisualOrder.ContainsRightToLeft(value))
                return value;
            return order.Paragraphs(value, rich, _ => true) ?? value;
        }

        private static bool IsScoped(Text text)
        {
            if (text.GetComponentInParent(itemTooltip))
                return true;
            for (var parent = text.transform; parent != null; parent = parent.parent)
            {
                switch (parent.name)
                {
                    case "_cell_itemMenu":
                    case "_button_previousCell":
                    case "_button_nextCell":
                        return true;
                }
            }
            return GalleryTextSurfaces.Contains(text.transform);
        }

        private static void BeforeRender(Text __instance, ref RenderState __state)
        {
            var logical = __instance.text;
            var code = SettingsTextLayout.ScriptForPickerLabel(__instance) ?? LanguageManager.CurrentLanguage?.info.code;
            bool consoleHistory = __instance.name == "_text_consoleTextField"
                && __instance.transform.parent?.name == "Content";
            bool rightToLeft = (IsLocale(code) || consoleHistory) && NativeVisualOrder.ContainsRightToLeft(logical);
            bool eastAsianDialogue = __instance.name == "_dialogText" && __instance.transform.parent?.name == "_dolly_dialogBox"
                && (code == "zh-vnrevival" || code == "zh-TW-vnrevival" || code == "ja-vnrevival" || code == "ko-vnrevival");
            if ((!rightToLeft && !eastAsianDialogue) || !__instance.font || !IsScoped(__instance))
                return;
            var visual = rightToLeft
                ? Cache.GetValue(__instance, _ => new RenderedLabel()).Apply(__instance, logical, consoleHistory)
                : KeepDialoguePunctuationTogether(__instance, logical);
            if (visual == null)
                return;
            var fontData = fontDataField.GetValue(__instance);
            var alignment = __instance.alignment;
            __state = new RenderState { text = logical, fontData = fontData, alignment = alignment };
            textField.SetValue(__instance, visual);
            if (rightToLeft && (__instance.GetComponentInParent(itemTooltip) || GalleryTextSurfaces.IsTooltip(__instance.transform)
                    || GalleryTextSurfaces.IsParagraph(__instance.transform)
                    || ScreenTextLayout.IsCreationProse(__instance))
                && (int)alignment % 3 == 0)
                alignmentField.SetValue(fontData, (TextAnchor)((int)alignment + 2));
        }

        private static string KeepDialoguePunctuationTogether(Text label, string caption)
        {
            const string Closing = "、。，．！？：；）］｝〉》」』】〕〗〙〛….,!?)]}";
            if (string.IsNullOrEmpty(caption) || caption.IndexOf('<') >= 0
                || label.horizontalOverflow != HorizontalWrapMode.Wrap)
                return null;
            var measure = DialogueLines.GetValue(label, _ => new TextGenerator());
            if (!measure.Populate(caption, label.GetGenerationSettings(label.rectTransform.rect.size)))
                return null;
            StringBuilder display = null;
            var lines = measure.lines;
            for (int i = lines.Count - 1; i > 0; i--)
            {
                int start = lines[i].startCharIdx;
                if (start <= 0 || start >= caption.Length || Closing.IndexOf(caption[start]) < 0
                    || char.IsWhiteSpace(caption[start - 1]))
                    continue;
                int previous = lines[i - 1].startCharIdx;
                int split = start - 1;
                while (split > previous && Closing.IndexOf(caption[split]) >= 0)
                    split--;
                if (char.IsLowSurrogate(caption[split]))
                    split--;
                if (split <= previous || char.IsWhiteSpace(caption[split]))
                    continue;
                if (display == null)
                    display = new StringBuilder(caption);
                display.Insert(split, '\n');
            }
            // The dialog controller compares its original string while the typewriter runs.
            return display?.ToString();
        }

        private static Exception AfterRender(Text __instance, RenderState __state, Exception __exception)
        {
            if (__state != null)
            {
                textField.SetValue(__instance, __state.text);
                alignmentField.SetValue(__state.fontData, __state.alignment);
            }
            return __exception;
        }

        private sealed class RenderState
        {
            public string text;
            public object fontData;
            public TextAnchor alignment;
        }

        private sealed class RenderedLabel
        {
            private string input, output;
            private Font font;
            private int size;
            private float width, scale;
            private TextGenerator measure;

            internal string Apply(Text label, string value, bool consoleHistory)
            {
                float extent = label.rectTransform.rect.width;
                if (input == value && font == label.font && size == label.fontSize && extent == width
                    && scale == label.pixelsPerUnit)
                    return output;
                input = value;
                font = label.font;
                size = label.fontSize;
                width = extent;
                scale = label.pixelsPerUnit;
                if (measure == null)
                    measure = new TextGenerator();
                var settings = label.GetGenerationSettings(Vector2.zero);
                settings.resizeTextForBestFit = false;
                bool Fits(string visual) => label.horizontalOverflow != HorizontalWrapMode.Wrap || width <= 0f
                    || measure.GetPreferredWidth(visual, settings) / scale <= width;
                if (value.StartsWith("<< ", StringComparison.Ordinal))
                {
                    var caption = order.Paragraphs(value.Substring(3), label.supportRichText, Fits);
                    output = caption == null ? null : "<< " + caption;
                }
                else if (value.EndsWith(" >>", StringComparison.Ordinal))
                {
                    var caption = order.Paragraphs(value.Substring(0, value.Length - 3), label.supportRichText, Fits);
                    output = caption == null ? null : caption + " >>";
                }
                else
                {
                    var display = LeftToRightToken.Replace(value, match =>
                        "\u2066" + match.Value.Replace(' ', '\u00a0') + "\u2069");
                    if (label.name == "VNRevival Game Feed")
                        display = GameFeedAmount.Replace(display, match => "\u2066" + match.Value + "\u2069");
                    if (label.name.StartsWith("_buttonText_enterDungeon_", StringComparison.Ordinal)
                        || (label.name == "_statDisplayTag" && label.transform.parent?.name == "_tab_equipStats"))
                        display = LevelRange.Replace(display, match => "\u2066" + match.Value.Replace(' ', '\u00a0') + "\u2069");
                    if (label.name == "_dialogText" && label.transform.parent?.name == "_dolly_dialogBox")
                        display = DialogueLatinUtterance.Replace(display, match => "\u2066" + match.Value + "\u2069");
                    var version = Application.version;
                    if (label.name == "_gameVersionText" && label.transform.parent?.name == "_backdrop_escapeMenu"
                        && !string.IsNullOrEmpty(version) && display.EndsWith(" " + version, StringComparison.Ordinal))
                        display = display.Substring(0, display.Length - version.Length) + "\u2066" + version + "\u2069";
                    if (label.name == "VNRevival Chat Transcript")
                    {
                        display = LatinChatChannel.Replace(display, match => "\u2066" + match.Value + "\u2069");
                        if (!string.IsNullOrEmpty(version))
                            display = display.Replace(version, "\u2066" + version + "\u2069");
                    }
                    if (label.name == "Placeholder" && label.transform.parent?.name == "_chatbox_inputField")
                    {
                        const string shortcuts = "(>/g, /p, /z)";
                        display = LatinChatChannel.Replace(display, match => "\u2066" + match.Value + "\u2069");
                        if (display.EndsWith(shortcuts, StringComparison.Ordinal))
                            display = display.Substring(0, display.Length - shortcuts.Length)
                                + "\u2066" + shortcuts + "\u2069";
                    }
                    if (consoleHistory)
                        display = display.Replace("/help", "\u2066/help\u2069");
                    if (label.name == "Text" && label.transform.parent?.name.StartsWith("Button_peerListEntry",
                            StringComparison.Ordinal) == true)
                        display = HostConsolePeer.Replace(display, entry =>
                            entry.Groups[1].Value + " \u2068" + entry.Groups[2].Value + "\u2069 \u2066"
                            + entry.Groups[3].Value + "\u2069");
                    output = order.Paragraphs(display, label.supportRichText, Fits, consoleHistory,
                        showNonJoiners: GalleryTextSurfaces.IsTooltip(label.transform));
                }
                return output;
            }
        }
    }

    internal sealed class NativeVisualOrder
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte LogToVisual(uint[] input, int length, ref uint direction,
            [Out] uint[] output, IntPtr logicalToVisual, [Out] int[] visualToLogical, IntPtr levels);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint Direction(uint character);

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string filename);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        private static readonly Regex RichTag = new Regex(@"</?(?:color|b|i|size)(?:=[^<>]+)?>",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private readonly LogToVisual reorder;
        private readonly uint rtl, neutral;

        private NativeVisualOrder(LogToVisual reorder, uint rtl, uint neutral)
        {
            this.reorder = reorder;
            this.rtl = rtl;
            this.neutral = neutral;
        }

        internal static NativeVisualOrder Load(string path)
        {
            var module = LoadLibrary(path);
            if (module == IntPtr.Zero)
                return null;
            var visual = GetProcAddress(module, "fribidi_log2vis");
            var direction = GetProcAddress(module, "fribidi_get_bidi_type");
            if (visual == IntPtr.Zero || direction == IntPtr.Zero)
                return null;
            var bidiType = Marshal.GetDelegateForFunctionPointer<Direction>(direction);
            return new NativeVisualOrder(Marshal.GetDelegateForFunctionPointer<LogToVisual>(visual),
                bidiType(0x05D0), bidiType('!'));
        }

        internal static bool ContainsRightToLeft(string text) =>
            !string.IsNullOrEmpty(text) && text.Any(c => c >= '\u0590' && c <= '\u08ff');

        private readonly struct Glyph
        {
            internal readonly uint code;
            internal readonly string open;
            internal readonly string close;

            internal Glyph(uint code, string open, string close)
            {
                this.code = code;
                this.open = open;
                this.close = close;
            }
        }

        internal string Paragraphs(string text, bool rich, Func<string, bool> fits, bool detectDirection = false,
            bool showNonJoiners = false)
        {
            var glyphs = Parse(text, rich);
            if (glyphs == null)
                return null;
            var result = new List<string>();
            var line = new List<Glyph>();
            foreach (var glyph in glyphs)
            {
                if (glyph.code == '\r')
                    continue;
                if (glyph.code == '\n')
                {
                    result.Add(Visual(line, detectDirection, showNonJoiners));
                    line.Clear();
                    continue;
                }
                line.Add(glyph);
                if (line.Count < 2 || fits(Visual(line, detectDirection, showNonJoiners)))
                    continue;
                int breakAt = line.FindLastIndex(value => value.code <= char.MaxValue
                    && value.code != 0x00A0 && char.IsWhiteSpace((char)value.code));
                if (breakAt <= 0)
                    continue;
                result.Add(Visual(line.GetRange(0, breakAt), detectDirection, showNonJoiners));
                line.RemoveRange(0, breakAt + 1);
            }
            result.Add(Visual(line, detectDirection, showNonJoiners));
            return string.Join("\n", result);
        }

        private string Visual(List<Glyph> line, bool detectDirection, bool showNonJoiners)
        {
            if (line.Count == 0)
                return string.Empty;
            var input = line.Select(glyph => glyph.code).ToArray();
            var output = new uint[input.Length];
            var positions = new int[input.Length];
            uint direction = detectDirection ? neutral : rtl;
            if (reorder(input, input.Length, ref direction, output, IntPtr.Zero, positions, IntPtr.Zero) == 0)
                throw new InvalidOperationException("FriBidi could not shape the display line.");
            var text = new StringBuilder();
            string start = "", end = "";
            for (int i = 0; i < output.Length; i++)
            {
                uint code = output[i];
                if (code == 0xFEFF || (code == 0x200C && !showNonJoiners) || code == 0x200D || code == 0x200E || code == 0x200F
                    || code >= 0x202A && code <= 0x202E || code >= 0x2066 && code <= 0x2069)
                    continue;
                if (positions[i] < 0 || positions[i] >= line.Count)
                    throw new InvalidOperationException("FriBidi returned an invalid display position.");
                var style = line[positions[i]];
                if (start != style.open)
                {
                    text.Append(end).Append(style.open);
                    start = style.open;
                    end = style.close;
                }
                // FriBidi has already separated the letter forms. Give the boundary
                // a small nonbreaking gap so the font does not paint them together.
                text.Append(char.ConvertFromUtf32(code == 0x200C ? 0x202F : (int)code));
            }
            return text.Append(end).ToString();
        }

        private static List<Glyph> Parse(string text, bool rich)
        {
            var result = new List<Glyph>();
            var tags = new List<string>();
            var closes = new List<string>();
            string open = "", close = "";
            for (int index = 0; index < text.Length;)
            {
                if (rich && text[index] == '<')
                {
                    var match = RichTag.Match(text, index);
                    if (!match.Success || match.Index != index)
                        return null;
                    var tag = match.Value;
                    if (tag[1] == '/')
                    {
                        if (closes.Count == 0 || !string.Equals(closes[closes.Count - 1], tag, StringComparison.OrdinalIgnoreCase))
                            return null;
                        tags.RemoveAt(tags.Count - 1);
                        closes.RemoveAt(closes.Count - 1);
                    }
                    else
                    {
                        int value = tag.IndexOf('=');
                        tags.Add(tag);
                        closes.Add("</" + tag.Substring(1, (value >= 0 ? value : tag.Length - 1) - 1) + ">");
                    }
                    open = string.Concat(tags);
                    close = string.Concat(closes.AsEnumerable().Reverse());
                    index += tag.Length;
                    continue;
                }
                int code = char.ConvertToUtf32(text, index);
                result.Add(new Glyph((uint)code, open, close));
                index += code > char.MaxValue ? 2 : 1;
            }
            return result;
        }
    }
}

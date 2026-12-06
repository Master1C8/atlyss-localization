using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using Localyssation.LanguageModule;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class ComplexScriptText
    {
        private const float Em = 1024f;
        private static ComplexScriptFont thai;
        private static ComplexScriptFont hindi;
        private static Type tooltipType;
        private static Dictionary<string, string> thaiCreationBreaks;
        private static readonly ConditionalWeakTable<Text, CachedLayout> Cache =
            new ConditionalWeakTable<Text, CachedLayout>();
        private static readonly ConditionalWeakTable<Text, object> VectorMaterial =
            new ConditionalWeakTable<Text, object>();

        internal static void Register(Harmony harmony, string directory, Dictionary<string, string> lineBreaks,
            Action<string> warn)
        {
            var library = Path.Combine(directory, "atlyss-shaping.dll");
            if (!File.Exists(library))
                return;
            try
            {
                tooltipType = AccessTools.TypeByName("TooltipElement");
                thaiCreationBreaks = lineBreaks;
                var native = new ComplexScriptFont.Native(library);
                thai = ComplexScriptFont.Open(native, Path.Combine(directory, "NotoSansThaiLooped.ttf"));
                hindi = ComplexScriptFont.Open(native, Path.Combine(directory, "NotoSansDevanagari-Regular.ttf"));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Text), "OnPopulateMesh", new[] { typeof(VertexHelper) }),
                    prefix: new HarmonyMethod(typeof(ComplexScriptText), nameof(Populate)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Shadow), nameof(Shadow.ModifyMesh), new[] { typeof(VertexHelper) }),
                    prefix: new HarmonyMethod(typeof(ComplexScriptText), nameof(FitsShadowBudget)));
                harmony.Patch(AccessTools.PropertyGetter(typeof(Text), nameof(Text.mainTexture)),
                    postfix: new HarmonyMethod(typeof(ComplexScriptText), nameof(UseSolidMaterial)));
                harmony.Patch(AccessTools.PropertyGetter(typeof(Text), nameof(Text.preferredWidth)),
                    postfix: new HarmonyMethod(typeof(ComplexScriptText), nameof(MeasureWidth)));
                harmony.Patch(AccessTools.PropertyGetter(typeof(Text), nameof(Text.preferredHeight)),
                    postfix: new HarmonyMethod(typeof(ComplexScriptText), nameof(MeasureHeight)));
            }
            catch (Exception error)
            {
                thai = hindi = null;
                warn("Complex-script text renderer could not start: " + error.Message);
            }
        }

        private static Layout Get(Text label)
        {
            int language;
            switch (SettingsTextLayout.ScriptForPickerLabel(label) ?? LanguageManager.CurrentLanguage?.info.code)
            {
                case "th-vnrevival": language = 2; break;
                case "hi-vnrevival": language = 1; break;
                case "ro-vnrevival": language = 3; break;
                default: return null;
            }
            if (hindi == null || thai == null || string.IsNullOrEmpty(label.text)
                || !(language == 3
                    ? label.text.Any(IsRomanianCharacter) && !ScreenTextLayout.UsesStockRomanianFont(label)
                    : label.text.Any(IsComplexCharacter))
                || !IsScoped(label))
                return null;
            return Cache.GetValue(label, _ => new CachedLayout()).Get(label, language);
        }

        private static bool IsComplexCharacter(char character) =>
            (character >= '\u0900' && character <= '\u097f') || (character >= '\u0e00' && character <= '\u0e7f');

        private static bool IsRomanianCharacter(char character) =>
            character == '\u0102' || character == '\u0103' || (character >= '\u0218' && character <= '\u021b');

        private static bool IsScoped(Text label)
        {
            if (tooltipType != null && label.GetComponentInParent(tooltipType))
                return true;
            for (var parent = label.transform; parent != null; parent = parent.parent)
                if (parent.name == "_cell_itemMenu" || parent.name == "_button_previousCell"
                    || parent.name == "_button_nextCell")
                    return true;
            return GalleryTextSurfaces.Contains(label.transform);
        }

        internal static bool TryMeasure(Text label, int size, out float width, out float height)
        {
            width = height = 0f;
            if (Get(label) == null)
                return false;
            var code = SettingsTextLayout.ScriptForPickerLabel(label) ?? LanguageManager.CurrentLanguage?.info.code;
            int language = code == "hi-vnrevival" ? 1 : code == "th-vnrevival" ? 2 : 3;
            var measured = Build(DisplayText(label, language), size, label.lineSpacing, label.rectTransform.rect.width,
                label.horizontalOverflow == HorizontalWrapMode.Wrap, label.supportRichText, language);
            width = measured.UnwrappedWidth;
            height = measured.Height;
            return true;
        }

        private static string DisplayText(Text label, int language)
        {
            var value = label.text;
            if (language != 2 || thaiCreationBreaks == null)
                return value;
            if (ScreenTextLayout.IsCreationProse(label) && thaiCreationBreaks.TryGetValue(value, out var annotated))
                return annotated;
            if (GalleryTextSurfaces.IsTooltip(label.transform))
            {
                int end = value.IndexOf("\n\n", StringComparison.Ordinal);
                if (end > 0 && thaiCreationBreaks.TryGetValue(value.Substring(0, end), out annotated))
                    return annotated + value.Substring(end);
            }
            return value;
        }

        private static void UseSolidMaterial(Text __instance, ref Texture __result)
        {
            if (Get(__instance) != null)
                __result = Texture2D.whiteTexture;
        }

        private static void MeasureWidth(Text __instance, ref float __result)
        {
            var layout = Get(__instance);
            if (layout != null)
                __result = layout.UnwrappedWidth;
        }

        private static void MeasureHeight(Text __instance, ref float __result)
        {
            var layout = Get(__instance);
            if (layout != null)
                __result = layout.Height;
        }

        private static bool Populate(Text __instance, VertexHelper toFill)
        {
            var layout = Get(__instance);
            if (layout == null)
            {
                if (VectorMaterial.Remove(__instance))
                    __instance.canvasRenderer.SetTexture(__instance.mainTexture);
                return true;
            }
            // Legacy Text invalidates geometry and layout after a locale switch,
            // but keeps the last material texture until a separate invalidation.
            VectorMaterial.GetValue(__instance, _ => new object());
            __instance.canvasRenderer.SetTexture(Texture2D.whiteTexture);
            toFill.Clear();
            var rect = __instance.GetPixelAdjustedRect();
            int horizontal = (int)__instance.alignment % 3;
            int vertical = (int)__instance.alignment / 3;
            float top = rect.yMax - (rect.height - layout.Height) * vertical / 2f;
            var vertex = UIVertex.simpleVert;
            vertex.uv0 = new Vector4(0.5f, 0.5f, 0f, 0f);
            bool needsIndexedGeometry = UsesIndexedGeometry(__instance);
            foreach (var line in layout.Lines)
            {
                float left = rect.xMin + (rect.width - line.Width) * horizontal / 2f;
                float baseline = top - line.Height * 0.76f;
                foreach (var cluster in line.Clusters)
                {
                    var color = cluster.Style.Color ?? __instance.color;
                    if (cluster.Style.Color.HasValue)
                        color.a *= __instance.color.a;
                    vertex.color = color;
                    float scale = cluster.Size / Em;
                    foreach (var glyph in cluster.Glyphs)
                    {
                        void AddPoint(float x, float y)
                        {
                            if (cluster.Style.Italic)
                                x += y * 0.16f;
                            vertex.position = new Vector3(left + (x + glyph.X) * scale,
                                baseline + (y + glyph.Y) * scale);
                            toFill.AddVert(vertex);
                        }

                        int start = toFill.currentVertCount;
                        if (needsIndexedGeometry)
                        {
                            var outline = cluster.Font.Indexed(glyph.Index);
                            foreach (var point in outline.Points)
                                AddPoint(point.x, point.y);
                            var triangles = outline.Triangles;
                            for (int i = 0; i < triangles.Length; i += 3)
                                toFill.AddTriangle(start + triangles[i], start + triangles[i + 1], start + triangles[i + 2]);
                        }
                        else
                        {
                            var points = cluster.Font.Outline(glyph.Index);
                            for (int i = 0; i < points.Length; i += 2)
                                AddPoint(points[i], points[i + 1]);
                            for (int index = start; index < toFill.currentVertCount; index += 3)
                                toFill.AddTriangle(index, index + 1, index + 2);
                        }
                        left += glyph.Advance * scale;
                    }
                }
                top -= line.Height;
            }
            return false;
        }

        private static bool UsesIndexedGeometry(Text label)
        {
            string parentName = label.transform.parent?.name;
            return label.name == "VNRevival Game Feed"
                || (label.name == "_text_questSummary" && parentName == "_scrollContent_questInfo")
                || (label.name == "_text_netplayDisclaimerDescriptor" && parentName == "_dolly_netplayDisclaimer");
        }

        // Unity's Shadow emits two expanded triangle streams. Skip that pass
        // for large shaped paragraphs without invalidating the active rebuild.
        private static bool FitsShadowBudget(Shadow __instance, VertexHelper __0) =>
            __0.currentIndexCount < 32500
            || !__instance.TryGetComponent<Text>(out var label)
            || !VectorMaterial.TryGetValue(label, out _)
            || !UsesIndexedGeometry(label);

        private sealed class CachedLayout
        {
            private string text;
            private float width, spacing;
            private int fontSize, language;
            private bool rich, wrap;
            private Layout layout;

            internal Layout Get(Text label, int currentLanguage)
            {
                float extent = label.rectTransform.rect.width;
                bool wraps = label.horizontalOverflow == HorizontalWrapMode.Wrap;
                if (layout != null && language == currentLanguage && text == label.text && width == extent
                    && fontSize == label.fontSize && spacing == label.lineSpacing && rich == label.supportRichText
                    && wrap == wraps)
                    return layout;
                text = label.text;
                width = extent;
                fontSize = label.fontSize;
                spacing = label.lineSpacing;
                language = currentLanguage;
                rich = label.supportRichText;
                wrap = wraps;
                layout = Build(DisplayText(label, language), fontSize, spacing, extent, wrap, rich, language);
                return layout;
            }
        }

        private sealed class Layout
        {
            internal readonly List<Line> Lines = new List<Line>();
            internal float UnwrappedWidth;
            internal float Height => Lines.Sum(line => line.Height);
        }

        private sealed class Line
        {
            internal readonly List<Cluster> Clusters;
            internal readonly float Width, Height;

            internal Line(List<Cluster> clusters, int size, float spacing)
            {
                Clusters = clusters;
                Width = clusters.Sum(cluster => cluster.Width);
                Height = clusters.Select(cluster => cluster.Size).DefaultIfEmpty(size).Max()
                    * 1.26f * Mathf.Max(0.85f, spacing);
            }
        }

        private sealed class Cluster
        {
            internal ComplexScriptFont Font;
            internal ComplexScriptFont.Glyph[] Glyphs;
            internal Style Style;
            internal float Size;
            internal bool Space;
            internal float Width => Glyphs.Sum(glyph => glyph.Advance) * Size / Em;
        }

        private struct Style
        {
            internal Color? Color;
            internal float Size;
            internal bool Italic;
        }

        private sealed class Run
        {
            internal string Text;
            internal Style Style;
        }

        private static readonly Regex Markup = new Regex(@"<(?<close>/)?(?<tag>color|size|b|i)(?:=(?<value>[^>]+))?>",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static IEnumerable<Run> Parse(string text, float size, bool rich)
        {
            var style = new Style { Size = size };
            if (!rich)
            {
                yield return new Run { Text = text, Style = style };
                yield break;
            }
            var colors = new Stack<Color?>();
            var sizes = new Stack<float>();
            int italics = 0, start = 0;
            foreach (Match match in Markup.Matches(text))
            {
                if (match.Index > start)
                    yield return new Run { Text = text.Substring(start, match.Index - start), Style = style };
                bool close = match.Groups["close"].Success;
                string value = match.Groups["value"].Value.Trim('"', '\'');
                switch (match.Groups["tag"].Value.ToLowerInvariant())
                {
                    case "color":
                        if (close && colors.Count > 0)
                            style.Color = colors.Pop();
                        else if (!close && ColorUtility.TryParseHtmlString(value, out var color))
                        {
                            colors.Push(style.Color);
                            style.Color = color;
                        }
                        break;
                    case "size":
                        if (close && sizes.Count > 0)
                            style.Size = sizes.Pop();
                        else if (!close && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
                            out var requested) && requested > 0 && requested < 200)
                        {
                            sizes.Push(style.Size);
                            style.Size = requested;
                        }
                        break;
                    case "i":
                        italics = Math.Max(0, italics + (close ? -1 : 1));
                        style.Italic = italics > 0;
                        break;
                }
                start = match.Index + match.Length;
            }
            if (start < text.Length)
                yield return new Run { Text = text.Substring(start), Style = style };
        }

        private static Layout Build(string text, int size, float spacing, float width, bool wrap,
            bool rich, int language)
        {
            var result = new Layout();
            var paragraph = new List<Cluster>();
            foreach (var run in Parse(text.Replace("\r\n", "\n").Replace('\r', '\n'), size, rich))
            {
                var parts = run.Text.Split('\n');
                for (int i = 0; i < parts.Length; ++i)
                {
                    if (i > 0)
                    {
                        AddLines(result, paragraph, size, spacing, width, wrap);
                        paragraph.Clear();
                    }
                    paragraph.AddRange(ShapeRun(parts[i], run.Style, language));
                }
            }
            AddLines(result, paragraph, size, spacing, width, wrap);
            return result;
        }

        private static IEnumerable<Cluster> ShapeRun(string text, Style style, int language)
        {
            var primary = language == 1 ? hindi : thai;
            var fallback = language == 1 ? thai : hindi;
            int start = 0, cursor = 0;
            while (cursor < text.Length)
            {
                if (text[cursor] == '\u200b')
                {
                    yield return new Cluster { Font = primary, Style = style, Size = style.Size,
                        Space = true, Glyphs = Array.Empty<ComplexScriptFont.Glyph>() };
                    cursor++;
                    continue;
                }
                var font = FontFor(text, cursor, primary, fallback);
                start = cursor;
                do
                {
                    cursor += char.IsSurrogatePair(text, cursor) ? 2 : 1;
                } while (cursor < text.Length && text[cursor] != '\u200b'
                    && FontFor(text, cursor, primary, fallback) == font);
                var segment = text.Substring(start, cursor - start);
                foreach (var group in font.Shape(segment, language).GroupBy(glyph => glyph.Cluster))
                {
                    bool space = group.Key < segment.Length && segment[(int)group.Key] != '\u00a0'
                        && char.IsWhiteSpace(segment[(int)group.Key]);
                    yield return new Cluster {
                        Font = font, Style = style, Size = style.Size, Space = space, Glyphs = group.ToArray()
                    };
                }
            }
        }

        private static ComplexScriptFont FontFor(string text, int index, ComplexScriptFont primary,
            ComplexScriptFont fallback)
        {
            uint code = char.IsSurrogatePair(text, index) ? (uint)char.ConvertToUtf32(text, index) : text[index];
            return primary.Has(code) || !fallback.Has(code) ? primary : fallback;
        }

        private static void AddLines(Layout layout, List<Cluster> paragraph, int size, float spacing,
            float extent, bool wrap)
        {
            layout.UnwrappedWidth = Mathf.Max(layout.UnwrappedWidth, paragraph.Sum(cluster => cluster.Width));
            if (!wrap || extent <= 0 || paragraph.Count == 0)
            {
                layout.Lines.Add(new Line(new List<Cluster>(paragraph), size, spacing));
                return;
            }
            for (int start = 0; start < paragraph.Count;)
            {
                int end = start, lastSpace = -1;
                float used = 0;
                while (end < paragraph.Count && (end == start || used + paragraph[end].Width <= extent))
                {
                    if (paragraph[end].Space)
                        lastSpace = end;
                    used += paragraph[end++].Width;
                }
                int breakAt = end < paragraph.Count && lastSpace > start ? lastSpace : end;
                layout.Lines.Add(new Line(paragraph.GetRange(start, breakAt - start), size, spacing));
                start = breakAt;
                while (start < paragraph.Count && paragraph[start].Space)
                    ++start;
            }
        }
    }
}

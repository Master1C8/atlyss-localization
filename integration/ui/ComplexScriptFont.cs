using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace VNRevival.Atlyss
{
    internal sealed class ComplexScriptFont
    {
        private readonly Native native;
        private readonly IntPtr font;
        private readonly Dictionary<uint, float[]> outlines = new Dictionary<uint, float[]>();
        private readonly Dictionary<uint, IndexedOutline> indexedOutlines = new Dictionary<uint, IndexedOutline>();
        private readonly Dictionary<uint, bool> coverage = new Dictionary<uint, bool>();

        private ComplexScriptFont(Native native, IntPtr font)
        {
            this.native = native;
            this.font = font;
        }

        internal static ComplexScriptFont Open(Native native, string path)
        {
            var data = File.ReadAllBytes(path);
            var font = native.Open(data, (uint)data.Length);
            if (font == IntPtr.Zero)
                throw new InvalidDataException("Could not load shaping font " + Path.GetFileName(path));
            return new ComplexScriptFont(native, font);
        }

        internal bool Has(uint character)
        {
            if (!coverage.TryGetValue(character, out var supported))
                coverage.Add(character, supported = native.Has(font, character) != 0);
            return supported;
        }

        internal Glyph[] Shape(string text, int language)
        {
            // Indic decomposition can emit more glyphs than the UTF-16 length.
            var glyphs = new Glyph[text.Length * 3 + 8];
            int count = native.Shape(font, text, text.Length, language, glyphs, glyphs.Length);
            if (count > glyphs.Length)
            {
                glyphs = new Glyph[count];
                count = native.Shape(font, text, text.Length, language, glyphs, glyphs.Length);
            }
            Array.Resize(ref glyphs, count);
            return glyphs;
        }

        internal float[] Outline(uint glyph)
        {
            if (outlines.TryGetValue(glyph, out var vertices))
                return vertices;
            var outline = native.Outline(font, glyph);
            if (outline == IntPtr.Zero)
                throw new InvalidOperationException("Could not read a shaped glyph outline");
            try
            {
                var data = native.OutlineData(outline, out int count);
                vertices = new float[count];
                if (count != 0)
                    Marshal.Copy(data, vertices, 0, count);
                outlines.Add(glyph, vertices);
                return vertices;
            }
            finally
            {
                native.OutlineClose(outline);
            }
        }

        internal IndexedOutline Indexed(uint glyph)
        {
            if (indexedOutlines.TryGetValue(glyph, out var cached))
                return cached;
            var outline = Outline(glyph);
            var points = new List<(float x, float y)>();
            var pointIndices = new Dictionary<(float x, float y), int>();
            var triangles = new int[outline.Length / 2];
            for (int i = 0; i < triangles.Length; i++)
            {
                var point = (outline[i * 2], outline[i * 2 + 1]);
                if (!pointIndices.TryGetValue(point, out int index))
                {
                    index = points.Count;
                    points.Add(point);
                    pointIndices.Add(point, index);
                }
                triangles[i] = index;
            }
            var result = new IndexedOutline(points.ToArray(), triangles);
            indexedOutlines.Add(glyph, result);
            return result;
        }

        internal sealed class IndexedOutline
        {
            internal readonly (float x, float y)[] Points;
            internal readonly int[] Triangles;

            internal IndexedOutline((float x, float y)[] points, int[] triangles)
            {
                Points = points;
                Triangles = triangles;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Glyph
        {
            internal uint Index, Cluster;
            internal int Advance, X, Y;
        }

        internal sealed class Native
        {
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate IntPtr OpenFont(byte[] data, uint length);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate int HasGlyph(IntPtr font, uint character);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate int ShapeRun(IntPtr font, [MarshalAs(UnmanagedType.LPWStr)] string text,
                int length, int language, [Out] Glyph[] glyphs, int capacity);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate IntPtr GetOutline(IntPtr font, uint glyph);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate IntPtr ReadOutline(IntPtr outline, out int count);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate void CloseOutline(IntPtr outline);

            internal readonly OpenFont Open;
            internal readonly HasGlyph Has;
            internal readonly ShapeRun Shape;
            internal readonly GetOutline Outline;
            internal readonly ReadOutline OutlineData;
            internal readonly CloseOutline OutlineClose;

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr LoadLibraryW(string path);
            [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
            private static extern IntPtr GetProcAddress(IntPtr library, string name);

            internal Native(string path)
            {
                var library = LoadLibraryW(path);
                if (library == IntPtr.Zero)
                    throw new InvalidOperationException("Could not load HarfBuzz bridge, Windows error " +
                        Marshal.GetLastWin32Error());
                Open = Bind<OpenFont>(library, "vn_font_open");
                Has = Bind<HasGlyph>(library, "vn_font_has");
                Shape = Bind<ShapeRun>(library, "vn_shape");
                Outline = Bind<GetOutline>(library, "vn_outline");
                OutlineData = Bind<ReadOutline>(library, "vn_outline_data");
                OutlineClose = Bind<CloseOutline>(library, "vn_outline_close");
            }

            private static T Bind<T>(IntPtr library, string name) where T : Delegate
            {
                var address = GetProcAddress(library, name);
                if (address == IntPtr.Zero)
                    throw new MissingMethodException(name);
                return Marshal.GetDelegateForFunctionPointer<T>(address);
            }
        }
    }
}

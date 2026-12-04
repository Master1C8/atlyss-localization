using System;
using System.Collections.Generic;
using System.Linq;

namespace VNRevival.Atlyss
{
    internal static class StaticTextMatch
    {
        internal static string Locator(string kind, string scene, string path) =>
            kind + "\u001f" + scene + "\u001f" + path;

        internal static string Find(
            Dictionary<string, Dictionary<string, string>> bindings,
            string kind, string scene, IReadOnlyList<string> segments, string stock)
        {
            if (stock == null)
                return null;
            if (bindings.TryGetValue(Locator(kind, scene, string.Join("/", segments)), out var candidates)
                && candidates.TryGetValue(stock, out var key))
                return key;
            const string clone = "(Clone)";
            for (var root = segments.Count - 1; root >= 0; root--)
            {
                var part = segments[root];
                if (!part.EndsWith(clone, StringComparison.Ordinal))
                    continue;
                var suffix = part.Substring(0, part.Length - clone.Length) +
                    string.Concat(segments.Skip(root + 1).Select(child => "/" + child));
                if (bindings.TryGetValue(Locator(kind, "", suffix), out candidates) &&
                    candidates.TryGetValue(stock, out key))
                    return key;
            }
            return null;
        }

        internal static string StockForRetry(string current, string previousStock, string previousValue) =>
            previousStock != null && current == previousValue ? previousStock : current;
    }
}

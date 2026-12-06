using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private void RecordPaintedBounds(string locale, string scene, IEnumerable<Graphic> graphics)
    {
        var lines = new List<string> { "label\tparent\tleft\tbottom\tright\ttop\tviewport_left\tviewport_bottom\tviewport_right\tviewport_top" };
        foreach (var graphic in graphics)
        {
            var mesh = graphic.canvasRenderer.GetMesh();
            if (!mesh || mesh.vertexCount == 0 || !graphic.canvas)
                continue;
            var canvas = graphic.canvas.rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var bounds = mesh.bounds;
            var text = ScreenBounds(graphic.rectTransform, bounds.min, bounds.max, camera);
            var viewport = new Rect(0f, 0f, Screen.width, Screen.height);
            foreach (var mask in graphic.GetComponentsInParent<RectMask2D>())
            {
                if (!mask.isActiveAndEnabled || !(mask.transform is RectTransform box))
                    continue;
                var boundary = ScreenBounds(box, box.rect.min, box.rect.max, camera);
                viewport = Rect.MinMaxRect(Mathf.Max(viewport.xMin, boundary.xMin),
                    Mathf.Max(viewport.yMin, boundary.yMin), Mathf.Min(viewport.xMax, boundary.xMax),
                    Mathf.Min(viewport.yMax, boundary.yMax));
            }
            lines.Add(string.Format(CultureInfo.InvariantCulture,
                "{0}\t{1}\t{2:F1}\t{3:F1}\t{4:F1}\t{5:F1}\t{6:F1}\t{7:F1}\t{8:F1}\t{9:F1}",
                graphic.name, graphic.transform.parent.name, text.xMin, text.yMin, text.xMax, text.yMax,
                viewport.xMin, viewport.yMin, viewport.xMax, viewport.yMax));
        }
        File.WriteAllLines(Path.Combine(root, locale + "-" + scene + "-ink-bounds.tsv"), lines);
    }

    private static Rect ScreenBounds(RectTransform box, Vector2 min, Vector2 max, Camera camera)
    {
        Vector2 Project(float x, float y) => RectTransformUtility.WorldToScreenPoint(camera,
            box.TransformPoint(new Vector3(x, y)));
        var a = Project(min.x, min.y);
        var b = Project(min.x, max.y);
        var c = Project(max.x, max.y);
        var d = Project(max.x, min.y);
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x, c.x, d.x), Mathf.Min(a.y, b.y, c.y, d.y),
            Mathf.Max(a.x, b.x, c.x, d.x), Mathf.Max(a.y, b.y, c.y, d.y));
    }
}

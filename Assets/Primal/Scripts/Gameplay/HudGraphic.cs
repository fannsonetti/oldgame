using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>Center-screen dot: white core in a faint dark halo so it reads on bright sky.</summary>
    public sealed class DotGraphic : HudGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Ring(vh, new Color(0, 0, 0, .35f), .3f, .5f, 1);
            Ring(vh, new Color(1, 1, 1, .92f), 0, .3f, 1);
        }
    }

    /// <summary>A thin ring in <see cref="Graphic.color"/> around the crosshair: the bow's spread. Its size is the cone.</summary>
    public sealed class BloomGraphic : HudGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); float px = 1 / Mathf.Max(1, rectTransform.rect.width);
            Ring(vh, new Color(0, 0, 0, .35f * color.a), .5f - 3.5f * px, .5f, 1);
            Ring(vh, color, .5f - 2.5f * px, .5f - px, 1);
        }
    }

    public abstract class HudGraphic : MaskableGraphic
    {
        protected void Polygon(VertexHelper vh, Color tint, params Vector2[] points)
        {
            int start = vh.currentVertCount; var rect = rectTransform.rect; var size = rect.size;
            foreach (var p in points) vh.AddVert(new Vector3(rect.xMin + p.x * size.x, rect.yMin + p.y * size.y), tint, Vector2.zero);
            for (int i = 1; i < points.Length - 1; i++) vh.AddTriangle(start, start + i, start + i + 1);
        }
        protected void Ring(VertexHelper vh, Color tint, float inner, float outer, float value)
        {
            int segments = Mathf.Max(1, Mathf.CeilToInt(96 * value));
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.PI * .5f - i / (float)segments * value * Mathf.PI * 2, b = Mathf.PI * .5f - (i + 1) / (float)segments * value * Mathf.PI * 2;
                Vector2 ca = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), cb = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                Polygon(vh, tint, Vector2.one * .5f + ca * inner, Vector2.one * .5f + ca * outer, Vector2.one * .5f + cb * outer, Vector2.one * .5f + cb * inner);
            }
        }
    }
}

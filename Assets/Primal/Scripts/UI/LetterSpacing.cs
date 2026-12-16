using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    /// <summary>Spreads glyphs of single-line legacy Text (uGUI Text has no tracking).</summary>
    [RequireComponent(typeof(Text))]
    public class LetterSpacing : BaseMeshEffect
    {
        public float spacing = 4f;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            var verts = new List<UIVertex>();
            vh.GetUIVertexStream(verts);
            var text = GetComponent<Text>();
            int glyphs = verts.Count / 6;
            float total = (glyphs - 1) * spacing;
            float start = text.alignment == TextAnchor.UpperCenter || text.alignment == TextAnchor.MiddleCenter || text.alignment == TextAnchor.LowerCenter ? -total / 2
                        : text.alignment == TextAnchor.UpperRight || text.alignment == TextAnchor.MiddleRight || text.alignment == TextAnchor.LowerRight ? -total : 0;
            for (int i = 0; i < verts.Count; i++)
            {
                var v = verts[i];
                v.position.x += start + (i / 6) * spacing;
                verts[i] = v;
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
        }
    }
}

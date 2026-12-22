using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>A V cut into a trunk at height y (trunk frame), deepest toward <see cref="toward"/> (unit, xz), 0..1 of the radius.</summary>
    [System.Serializable] public struct TrunkCut { public float y, depth; public Vector2 toward; /** a stone axe's cut: a narrower, steeper and ragged V */ public bool stone; }

    /// <summary>
    /// A harvestable trunk's proportions in its own frame: base at the origin, up the axis. A standing trunk, its stump,
    /// the felled top and every piece cut from it are drawn by <see cref="Surface"/> from these numbers, so a mesh swapped
    /// for another always shows the same shape.
    /// </summary>
    public sealed class TrunkShape : MonoBehaviour
    {
        public const int Sides = 6;
        /// <summary>Ring spacing: cuts snap to it, so a cut always has vertices to carve.</summary>
        public const float Ring = .1f, NotchLow = .4f, NotchHigh = 2f, HalfWidth = .15f;
        public Vector3 basePos; public Quaternion rot = Quaternion.identity;
        public float r0, r1, height, crownStart, sway;
        /// <summary>The bark mesh's first vertices are the trunk; branches follow.</summary>
        public int trunkVerts;

        public float Radius(float y) => Radius(r0, r1, height, y);
        /// <summary>One width of the bark texture wraps this much trunk radius (a standard log's): thicker trunks repeat it round
        /// their girth instead of stretching it, so every trunk, log and stump keeps the same texels per metre.</summary>
        public const float BarkTileRadius = .11f;
        public static int BarkTiles(float r0) => Mathf.Max(1, Mathf.RoundToInt(r0 / BarkTileRadius));
        public static float Radius(float r0, float r1, float h, float y) => Mathf.Lerp(r0, r1, Mathf.Clamp01(y / h));

        /// <summary>A standing trunk is dense only where it can be notched.</summary>
        public static List<float> StandingRings(float h)
        {
            var rings = new List<float> { 0 };
            for (int k = 3; k * Ring <= Mathf.Min(NotchHigh + .1f, h - .2f) + .001f; k++) rings.Add(k * Ring);
            rings.Add(h); return rings;
        }

        /// <summary>Every ring between two heights, for pieces that can be cut anywhere.</summary>
        public static List<float> Rings(float from, float to)
        {
            var rings = new List<float> { from };
            for (int k = Mathf.FloorToInt(from / Ring + .001f) + 1; k * Ring < to - .02f; k++) if (k * Ring > from + .02f) rings.Add(k * Ring);
            rings.Add(to); return rings;
        }

        /// <summary>Pulls a trunk-frame point toward the axis by the cuts around it; returns how deep it was cut, 0..1.</summary>
        public static float Deform(ref Vector3 q, List<TrunkCut> cuts)
        {
            if (cuts == null || cuts.Count == 0) return 0;
            var flat = new Vector2(q.x, q.z); float length = flat.magnitude; if (length < 1e-5f) return 0;
            float keep = 1;
            foreach (var c in cuts)
            {
                float width = c.stone ? HalfWidth * .8f : HalfWidth, dy = Mathf.Abs(q.y - c.y); if (dy >= width) continue;
                float dot = Vector2.Dot(flat / length, c.toward);
                float facing = Mathf.Clamp01(c.stone ? dot * .9f + .35f : dot * .7f + .45f); // a wedge on the struck side, a shallow kerf round the back
                float depth = c.depth;
                // stone: each vertex bites its own amount (deterministic per point, so shared edges stay joined)
                if (c.stone) depth = Mathf.Min(.92f, depth * (.6f + .8f * Mathf.PerlinNoise(q.x * 37.1f + c.y * 7.3f + 11.3f, q.z * 37.1f + q.y * 29f)));
                keep = Mathf.Min(keep, 1 - depth * facing * (1 - dy / width));
            }
            q.x *= keep; q.z *= keep; return 1 - keep;
        }

        /// <summary>
        /// Bark (and, where cut deep or capped, pale wood) between the given rings. Colour and texture run continuously up
        /// the trunk, so the same stretch looks the same however it is divided. Vertex alpha is wind sway.
        /// </summary>
        public static void Surface(MeshBuilder bark, MeshBuilder wood, Vector3 basePos, Quaternion rot, float r0, float r1, float h, List<float> rings, List<TrunkCut> cuts, float sway, bool capLow, bool capHigh, MeshBuilder ends = null, bool notchEnds = false)
        {
            wood ??= bark; notchEnds &= ends != null;
            Vector3 P(int s, float y, out float cut)
            {
                float a = s * Mathf.PI * 2 / Sides, r = Radius(r0, r1, h, y);
                var q = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); cut = Deform(ref q, cuts);
                return basePos + rot * q;
            }
            Color C(float y) { float k = Mathf.Lerp(1, 1.15f, y / h); return new Color(k, k, k, sway * y / h); }
            var sap = new Color(1.25f, 1.12f, .95f, 0); int tiles = BarkTiles(r0);
            for (int i = 0; i + 1 < rings.Count; i++)
            {
                float y0 = rings[i], y1 = rings[i + 1]; Color c0 = C(y0), c1 = C(y1);
                for (int s = 0; s < Sides; s++)
                {
                    var p00 = P(s, y0, out float a); var p01 = P(s + 1, y0, out float b); var p10 = P(s, y1, out float c); var p11 = P(s + 1, y1, out float d);
                    float u0 = (float)s / Sides * tiles, u1 = (float)(s + 1) / Sides * tiles;
                    bool cut = Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d)) > .08f;
                    if (cut && notchEnds)
                    {
                        Vector2 E(Vector3 p, float y) => EndUv(Quaternion.Inverse(rot) * (p - basePos), 2 * Radius(r0, r1, h, y));
                        ends.Quad(p00, p10, p11, p01, E(p00, y0), E(p10, y1), E(p11, y1), E(p01, y0), sap, sap, sap, sap);
                    }
                    else (cut ? wood : bark).Quad(p00, p10, p11, p01, new Vector2(u0, y0), new Vector2(u0, y1), new Vector2(u1, y1), new Vector2(u1, y0), c0, c1, c1, c0);
                }
            }
            void Cap(float y, bool up)
            {
                var centre = basePos + rot * new Vector3(0, y, 0); var into = ends ?? wood; float across = 2 * Radius(r0, r1, h, y);
                for (int s = 0; s < Sides; s++)
                {
                    var a = P(s, y, out _); var b = P(s + 1, y, out _);
                    Vector2 Uv(Vector3 p) { var l = Quaternion.Inverse(rot) * (p - basePos); return ends != null ? EndUv(l, across) : new Vector2(l.x, l.z) * 2; }
                    if (up) into.Tri(centre, b, a, Uv(centre), Uv(b), Uv(a), sap, sap, sap); else into.Tri(centre, a, b, Uv(centre), Uv(a), Uv(b), sap, sap, sap);
                }
            }
            if (capLow) Cap(rings[0], false);
            if (capHigh) Cap(rings[rings.Count - 1], true);
        }

        /// <summary>A whole trunk section, or the slice of one when <paramref name="sweep"/> is under 360 degrees.</summary>
        public static void Section(MeshBuilder bark, MeshBuilder wood, float r0, float r1, float h, float y0, float y1, List<TrunkCut> cuts, float a0, float sweep, bool capLow, bool capHigh, MeshBuilder ends = null, bool notchEnds = false)
        {
            var rings = Rings(y0, y1);
            if (sweep >= 359.5f) Surface(bark, wood, Vector3.zero, Quaternion.identity, r0, r1, h, rings, cuts, 0, capLow, capHigh, ends, notchEnds);
            else Wedge(bark, wood, r0, r1, h, rings, cuts, a0, sweep, capLow, capHigh, ends, notchEnds);
        }

        /// <summary>Where a point of a cut end falls on an end-grain picture: the pith at its middle, the bark at its rim, so every end
        /// shows the whole picture. With <c>notchEnds</c> the faces of a notch take it too, laid straight down the trunk from where they
        /// stand across it, so a notch shows the rings as the cut top does (the split faces keep their split grain).</summary>
        public static Vector2 EndUv(Vector3 local, float across) => new Vector2(local.x / across + .5f, local.z / across + .5f);

        /// <summary>
        /// A lengthwise slice of a trunk, from angle <paramref name="a0"/> through <paramref name="sweep"/> degrees (0 is +x, turning
        /// toward +z). The bark and the end caps keep the whole trunk's own surface and texture coordinates, and the caps are fanned
        /// from the trunk's axis, so a quarter shows the pith at its inner corner. The flat faces where it was split are wood.
        /// </summary>
        public static void Wedge(MeshBuilder bark, MeshBuilder wood, float r0, float r1, float h, List<float> rings, List<TrunkCut> cuts, float a0, float sweep, bool capLow, bool capHigh, MeshBuilder ends = null, bool notchEnds = false)
        {
            wood ??= bark; notchEnds &= ends != null;
            int n = Mathf.Max(1, Mathf.CeilToInt(sweep / 60f - .001f));
            float Angle(int s) => (a0 + sweep * s / n) * Mathf.Deg2Rad;
            Vector3 Rim(int s, float y, out float cut)
            {
                float a = Angle(s), r = Radius(r0, r1, h, y);
                var q = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); cut = Deform(ref q, cuts); return q;
            }
            Color C(float y) { float k = Mathf.Lerp(1, 1.15f, y / h); return new Color(k, k, k, 0); }
            var sap = new Color(1.25f, 1.12f, .95f, 0); int tiles = BarkTiles(r0);
            for (int i = 0; i + 1 < rings.Count; i++)
            {
                float y0 = rings[i], y1 = rings[i + 1]; Color c0 = C(y0), c1 = C(y1);
                for (int s = 0; s < n; s++)
                {
                    var p00 = Rim(s, y0, out float a); var p01 = Rim(s + 1, y0, out float b); var p10 = Rim(s, y1, out float c); var p11 = Rim(s + 1, y1, out float d);
                    float u0 = Angle(s) * Mathf.Rad2Deg / 360 * tiles, u1 = Angle(s + 1) * Mathf.Rad2Deg / 360 * tiles;
                    bool cut = Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d)) > .08f;
                    if (cut && notchEnds) ends.Quad(p00, p10, p11, p01, EndUv(p00, 2 * Radius(r0, r1, h, y0)), EndUv(p10, 2 * Radius(r0, r1, h, y1)), EndUv(p11, 2 * Radius(r0, r1, h, y1)), EndUv(p01, 2 * Radius(r0, r1, h, y0)), sap, sap, sap, sap);
                    else (cut ? wood : bark).Quad(p00, p10, p11, p01, new Vector2(u0, y0), new Vector2(u0, y1), new Vector2(u1, y1), new Vector2(u1, y0), c0, c1, c1, c0);
                }
            }
            // the two faces the split opened: along the grain, from the axis out to the rim
            for (int side = 0; side < 2; side++)
            {
                int s = side == 0 ? 0 : n;
                for (int i = 0; i + 1 < rings.Count; i++)
                {
                    float y0 = rings[i], y1 = rings[i + 1];
                    var low = Rim(s, y0, out _); var high = Rim(s, y1, out _);
                    var axisLow = new Vector3(0, y0, 0); var axisHigh = new Vector3(0, y1, 0);
                    float span = Radius(r0, r1, h, (y0 + y1) * .5f);
                    var uAxis = new Vector2(0, y0); var uAxisHigh = new Vector2(0, y1); var uRimLow = new Vector2(span * 2, y0); var uRimHigh = new Vector2(span * 2, y1);
                    if (side == 0) wood.Quad(axisLow, axisHigh, high, low, uAxis, uAxisHigh, uRimHigh, uRimLow, sap, sap, sap, sap);
                    else wood.Quad(low, high, axisHigh, axisLow, uRimLow, uRimHigh, uAxisHigh, uAxis, sap, sap, sap, sap);
                }
            }
            void Cap(float y, bool up)
            {
                var centre = new Vector3(0, y, 0); var into = ends ?? wood; float across = 2 * Radius(r0, r1, h, y);
                Vector2 Uv(Vector3 p) => ends != null ? EndUv(p, across) : new Vector2(p.x, p.z) * 2;
                for (int s = 0; s < n; s++)
                {
                    var a = Rim(s, y, out _); var b = Rim(s + 1, y, out _);
                    if (up) into.Tri(centre, b, a, Uv(centre), Uv(b), Uv(a), sap, sap, sap); else into.Tri(centre, a, b, Uv(centre), Uv(a), Uv(b), sap, sap, sap);
                }
            }
            if (capLow) Cap(rings[0], false);
            if (capHigh) Cap(rings[rings.Count - 1], true);
        }
    }
}

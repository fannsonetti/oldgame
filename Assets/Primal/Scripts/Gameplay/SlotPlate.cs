using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>One palette for every gameplay surface: hotbar, inventory, survival dials.</summary>
    public static class HudStyle
    {
        public static readonly Color
            Bone = new Color(.86f, .76f, .60f),                  // warm ivory-brown for silhouettes and glyphs
            Rule = new Color(.94f, .90f, .82f, .1f),             // hairline borders and dividers
            Accent = new Color(.90f, .58f, .26f),                // amber: selection, valid drop
            Invalid = new Color(.74f, .25f, .17f),
            Faint = new Color(.94f, .90f, .82f, .6f),            // ivory secondary text
            Track = new Color(1, .9f, .75f, .12f);
        // on paper: charcoal ink, and a gold deep enough to read on the hide
        public static readonly Color
            Ink = new Color(.12f, .075f, .045f),
            InkFaint = new Color(.12f, .075f, .045f, .84f),
            InkRule = new Color(.12f, .075f, .045f, .3f),
            Gold = new Color(.40f, .25f, .04f),
            InkHurt = new Color(.52f, .11f, .05f);
    }

    /// <summary>Flat quads and hairline frames shared by the gameplay graphics.</summary>
    public static class Draw
    {
        public static void Quad(VertexHelper vh, Rect q, Color c)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(q.xMin, q.yMin), c, Vector2.zero); vh.AddVert(new Vector3(q.xMin, q.yMax), c, Vector2.zero);
            vh.AddVert(new Vector3(q.xMax, q.yMax), c, Vector2.zero); vh.AddVert(new Vector3(q.xMax, q.yMin), c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
        public static void Frame(VertexHelper vh, Rect r, float w, Color c)
        {
            Quad(vh, new Rect(r.xMin, r.yMin, r.width, w), c); Quad(vh, new Rect(r.xMin, r.yMax - w, r.width, w), c);
            Quad(vh, new Rect(r.xMin, r.yMin + w, w, r.height - 2 * w), c); Quad(vh, new Rect(r.xMax - w, r.yMin + w, w, r.height - 2 * w), c);
        }
    }

    /// <summary>
    /// The map's hide (MapPanel.Paint) for the UI. Every surface is painted per pixel at the map's own pixel size and finished
    /// as the map is: mottled, torn by noise at the border and darkening to ink over a dozen pixels, dithered to 24 levels and
    /// point-sampled.
    /// </summary>
    public static class Paper
    {
        /// <summary>UI units per paper pixel: the map's 512 pixels across its 940 units.</summary>
        public const float Texel = 940f / 512;
        public static readonly Color Hide = new Color(.65f, .58f, .42f), Ink = new Color(.19f, .12f, .07f), Light = new Color(.84f, .78f, .64f); // the tone of the map's bare hide round its coast
        static readonly int[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        /// <summary>
        /// The map's finish on pixel (x, y) of a w × h sheet: mottling, then a torn edge that darkens to <paramref name="ink"/>
        /// over <paramref name="burn"/> pixels. Alpha 0 past the tear. (sx, sy) move the tear's noise, so no two sheets match.
        /// </summary>
        public static Color Finish(Color c, int x, int y, int w, int h, float blot, float grain, Color ink, float tear = 16, float burn = 12, float sx = 0, float sy = 0)
        {
            c *= .9f + blot * .16f + grain * .08f;
            float edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y)) - Mathf.PerlinNoise((x + sx) / 22f + 7, (y + sy) / 22f + 3) * tear - grain * tear * .25f;
            if (edge < burn) c = Color.Lerp(ink, c, Mathf.Clamp01(edge / burn));
            return Quantize(c, x, y, edge < 0 ? 0 : 1);
        }

        /// <summary>The map's 4 × 4 Bayer dither down to 24 levels a channel.</summary>
        public static Color Quantize(Color c, int x, int y, float a)
        {
            float dither = (Bayer[(y & 3) * 4 + (x & 3)] / 16f - .5f) / 24;
            return new Color(Mathf.Round((c.r + dither) * 24) / 24, Mathf.Round((c.g + dither) * 24) / 24, Mathf.Round((c.b + dither) * 24) / 24, a);
        }

        static Texture2D Make(string name, int w, int h, Color32[] pixels)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            t.SetPixels32(pixels); t.Apply(false, true); return t;
        }

        /// <summary>A loose sheet of hide, w × h paper pixels, with the map's mottling and burnt, torn edge.</summary>
        public static Texture2D Sheet(int w, int h, int seed, float tear, float burn)
        {
            float sx = seed * 37 % 251, sy = seed * 91 % 241;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float blot = Mathf.PerlinNoise((x + sx) / 60f, (y + sy) / 60f), grain = Mathf.PerlinNoise((x + sx) / 4f + 31, (y + sy) / 4f + 17);
                var c = Color.Lerp(Hide, Hide * .88f, Mathf.PerlinNoise((x + sx) / 110f + 3, (y + sy) / 110f + 9)); // the broad unevenness of the map's land wash
                pixels[y * w + x] = Finish(c, x, y, w, h, blot, grain, Ink, tear, burn, sx, sy);
            }
            return Make("Paper sheet", w, h, pixels);
        }

        /// <summary>Blueprint stock and its white drafting ink.</summary>
        public static readonly Color Blue = new Color(.16f, .31f, .50f), BlueFade = new Color(.33f, .46f, .60f), BlueEdge = new Color(.06f, .10f, .18f),
            Chalk = new Color(.88f, .94f, 1f), ChalkFaint = new Color(.88f, .94f, 1f, .72f), ChalkRule = new Color(.88f, .94f, 1f, .32f), ChalkShort = new Color(1f, .66f, .50f);

        /// <summary>A weathered blueprint: the sheet's finish over blue stock, sun-faded in patches, ruled with a faint drafting grid.</summary>
        public static Texture2D Blueprint(int w, int h, int seed, float tear, float burn)
        {
            float sx = seed * 37 % 251, sy = seed * 91 % 241;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float blot = Mathf.PerlinNoise((x + sx) / 60f, (y + sy) / 60f), grain = Mathf.PerlinNoise((x + sx) / 4f + 31, (y + sy) / 4f + 17);
                var c = Color.Lerp(Blue, BlueFade, Mathf.Clamp01(Mathf.PerlinNoise((x + sx) / 90f + 5, (y + sy) / 90f + 1) * 1.6f - .7f)); // faded where it sat in the sun
                if ((x - 16) % 12 == 0 || (y - 16) % 12 == 0) c = Color.Lerp(c, Chalk, .07f + .05f * grain);
                pixels[y * w + x] = Finish(c, x, y, w, h, blot, grain, BlueEdge, tear, burn, sx, sy);
            }
            return Make("Blueprint sheet", w, h, pixels);
        }

        static readonly System.Collections.Generic.Dictionary<int, Texture2D> slots = new System.Collections.Generic.Dictionary<int, Texture2D>();

        /// <summary>
        /// A slot pressed into the hide, size × size paper pixels: a shade darker than the sheet, its top and left walls in
        /// shadow and its bottom and right lips catching the light (the map's sun is in the north-west too), inside a faint,
        /// slightly worn line. On a sheet it is a wash over the sheet's own grain; with <paramref name="own"/> it brings its
        /// own translucent hide, for slots that sit over the world. One extra column of white serves the slot's marks.
        /// </summary>
        public static Texture2D Slot(int size, bool own, int variant)
        {
            int key = size * 16 + variant * 2 + (own ? 1 : 0);
            if (slots.TryGetValue(key, out var made) && made) return made;
            int w = size + 1; float sx = variant * 53 + 11, sy = variant * 29 + 5;
            var pixels = new Color32[w * size];
            for (int y = 0; y < size; y++)
            {
                pixels[y * w + size] = Color.white;
                for (int x = 0; x < size; x++)
                {
                    float wear = Mathf.PerlinNoise((x + sx) / 5f, (y + sy) / 5f) * 1.6f; // the line is eaten a pixel here and there
                    float left = x - wear, right = size - 1 - x - wear, bottom = y - wear, top = size - 1 - y - wear;
                    float d = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
                    if (d < 0) { pixels[y * w + x] = Color.clear; continue; }
                    float shade = .1f + .3f * Mathf.Clamp01(1 - top / 4) + .2f * Mathf.Clamp01(1 - left / 4) + (d < 1 ? .25f : 0);
                    float lit = .35f * Mathf.Clamp01(1 - bottom / 2.5f) + .25f * Mathf.Clamp01(1 - right / 2.5f);
                    Color c; float a;
                    if (own)
                    {
                        float blot = Mathf.PerlinNoise((x + sx) / 60f, (y + sy) / 60f), grain = Mathf.PerlinNoise((x + sx) / 4f + 31, (y + sy) / 4f + 17);
                        c = Color.Lerp(Color.Lerp(Hide * (.9f + blot * .16f + grain * .08f), Ink, shade * .8f), Light, lit * .6f);
                        a = .7f + shade * .25f;
                    }
                    else if (lit > shade) { c = Light; a = (lit - shade * .5f) * .55f; }
                    else { c = Ink; a = shade * .7f; }
                    pixels[y * w + x] = Quantize(c, x, y, a);
                }
            }
            return slots[key] = Make("Paper slot", w, size, pixels);
        }

        public static int Seed(string name) { int h = 17; foreach (char ch in name) h = h * 31 + ch; return Mathf.Abs(h % 1000); }
    }

    /// <summary>
    /// A slot recessed into the hide (or, on the hotbar, on its own small translucent scrap of it). The selected hotbar slot
    /// and valid drop targets take a muted gold edge and a faint gold wash, refused drops a red edge.
    /// </summary>
    public sealed class SlotPlate : MaskableGraphic
    {
        public const float Size = 68, Stride = 75, Lift = 4; // 7 units apart: about 7 pixels at 1080p
        public static float Width(int slots) => Stride * (slots - 1) + Size;
        public enum Mark { None, Hover, Candidate, Target, Refused }
        public static readonly Color Gold = new Color(.72f, .56f, .28f);
        float emphasis; Mark mark;
        /// <summary>Bring a scrap of hide (slots that do not sit on a sheet).</summary>
        public bool scrap;

        public float Emphasis
        {
            get => emphasis;
            set { if (Mathf.Approximately(value, emphasis)) return; emphasis = value; SetVerticesDirty(); }
        }
        public Mark State { get => mark; set { if (value == mark) return; mark = value; SetVerticesDirty(); } }

        int Pixels => Mathf.Max(4, Mathf.RoundToInt(rectTransform.rect.width / Paper.Texel));
        public override Texture mainTexture => Paper.Slot(Pixels, scrap, Paper.Seed(name) % 4);
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); SetMaterialDirty(); }

        static Color A(Color c, float a) { c.a = a; return c; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect; var t = color; int px = Pixels;
            float u = px / (px + 1f); var white = new Vector2((px + .5f) / (px + 1), .5f);
            void Quad(Rect q, Color c, bool textured)
            {
                int i = vh.currentVertCount;
                vh.AddVert(new Vector3(q.xMin, q.yMin), c, textured ? new Vector2(0, 0) : white); vh.AddVert(new Vector3(q.xMin, q.yMax), c, textured ? new Vector2(0, 1) : white);
                vh.AddVert(new Vector3(q.xMax, q.yMax), c, textured ? new Vector2(u, 1) : white); vh.AddVert(new Vector3(q.xMax, q.yMin), c, textured ? new Vector2(u, 0) : white);
                vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
            }
            Quad(r, t, true);
            float m = mark == Mark.Target ? 1 : emphasis;
            if (m > 0) Quad(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), A(Gold, .18f * m) * t, false);
            Color edge;
            switch (mark)
            {
                case Mark.Hover: edge = scrap ? A(HudStyle.Bone, .6f) : A(Paper.Ink, .45f); break;
                case Mark.Candidate: edge = A(Gold, .6f); break;
                case Mark.Target: edge = Gold; break;
                case Mark.Refused: edge = HudStyle.Invalid; break;
                default: edge = A(Gold, .95f * m); break;
            }
            if (edge.a < .01f) return;
            var e = edge * t; var f = new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2); const float w = 2;
            Quad(new Rect(f.xMin, f.yMin, f.width, w), e, false); Quad(new Rect(f.xMin, f.yMax - w, f.width, w), e, false);
            Quad(new Rect(f.xMin, f.yMin + w, w, f.height - 2 * w), e, false); Quad(new Rect(f.xMax - w, f.yMin + w, w, f.height - 2 * w), e, false);
        }
    }

    /// <summary>A loose sheet of the map's hide behind a section of the inventory or a tooltip, painted to fit it.</summary>
    public sealed class PanelGraphic : MaskableGraphic
    {
        /// <summary>In paper pixels: how deep the edge tears, how far in it darkens, and how far the sheet reaches past the content.</summary>
        public float tear = 16, burn = 12, outset = 16;
        public bool blueprint;
        Texture2D sheet;

        public override Texture mainTexture
        {
            get
            {
                var size = rectTransform.rect.size / Paper.Texel + Vector2.one * 2 * outset;
                int w = Mathf.Max(8, Mathf.CeilToInt(size.x)), h = Mathf.Max(8, Mathf.CeilToInt(size.y));
                if (!sheet || sheet.width != w || sheet.height != h) { if (sheet) Destroy(sheet); sheet = blueprint ? Paper.Blueprint(w, h, Paper.Seed(name), tear, burn) : Paper.Sheet(w, h, Paper.Seed(name), tear, burn); }
                return sheet;
            }
        }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); SetMaterialDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var tex = mainTexture; var r = rectTransform.rect;
            var size = new Vector2(tex.width, tex.height) * Paper.Texel; var q = new Rect(r.center - size / 2, size); // whole map-sized pixels round the content
            vh.AddVert(new Vector3(q.xMin, q.yMin), color, new Vector2(0, 0)); vh.AddVert(new Vector3(q.xMin, q.yMax), color, new Vector2(0, 1));
            vh.AddVert(new Vector3(q.xMax, q.yMax), color, new Vector2(1, 1)); vh.AddVert(new Vector3(q.xMax, q.yMin), color, new Vector2(1, 0));
            vh.AddTriangle(0, 1, 2); vh.AddTriangle(0, 2, 3);
        }

        protected override void OnDestroy() { base.OnDestroy(); if (sheet) Destroy(sheet); }
    }
}

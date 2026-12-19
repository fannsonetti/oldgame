using UnityEngine;
using UnityEngine.UI;
namespace Primal.Gameplay
{
    /// <summary>
    /// Survival dial: charcoal disc, thin depletion ring (muted ochre hunger, desaturated blue thirst) and a plain ivory haunch or
    /// droplet. The warmth dial's ring is the comfort left, cooling to blue or warming to rust with <see cref="temper"/>, around a
    /// thermometer filled to the felt temperature; the wetness dial's ring is the water on the survivor, around falling drops.
    /// </summary>
    public sealed class SurvivalGraphic : HudGraphic
    {
        public bool water, stamina, warmth, wet, breath;
        public float value = 1;
        /// <summary>Warmth dial: -1 freezing .. 0 comfortable .. 1 overheating; <see cref="level"/> fills the thermometer 0..1.</summary>
        public float temper, level = .5f;
        static readonly Color Rust = new Color(.80f, .40f, .22f);
        public static readonly Color Ochre = new Color(.78f, .58f, .25f), Blue = new Color(.40f, .57f, .71f);
        static readonly Color Bone = new Color(.94f, .90f, .80f);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float v = Mathf.Clamp01(value);
            var tint = stamina ? Bone : water || wet || breath ? Blue : warmth ? Color.Lerp(Bone, temper < 0 ? Blue : Rust, Mathf.Abs(temper)) : Ochre;
            bool low = warmth ? Mathf.Abs(temper) >= 1 : !stamina && !wet && v < PlayerSurvival.Low;
            float pulse = low ? .5f + .5f * Mathf.Sin(Time.unscaledTime * 5) : 0;
            // thin progress ring on a charcoal disc; the ring warms to red and the icon pulses when low
            Ring(vh, new Color(.045f, .043f, .04f, .78f), 0, .5f, 1);
            Ring(vh, HudStyle.Track, .41f, .455f, 1);
            if (v > .001f) Ring(vh, Color.Lerp(tint, HudStyle.Invalid, pulse), .41f, .455f, v);
            var icon = Color.Lerp(Bone, HudStyle.Invalid, pulse * .6f);
            if (stamina) Bolt(vh, icon); else if (water) Drop(vh, icon); else if (warmth) Thermometer(vh, icon, Mathf.Clamp01(level), tint); else if (wet) Drops(vh, icon); else if (breath) Bubbles(vh, icon); else Haunch(vh, icon);
        }

        // Upright thermometer: a hollow stem over a round bulb, the column inside it risen to the felt temperature.
        void Thermometer(VertexHelper vh, Color c, float fill, Color column)
        {
            var bulb = new Vector2(.5f, .33f);
            Ellipse(vh, c, bulb, new Vector2(.1f, 0), new Vector2(0, .1f));
            Polygon(vh, c, new Vector2(.45f, .36f), new Vector2(.55f, .36f), new Vector2(.55f, .74f), new Vector2(.45f, .74f));
            Ellipse(vh, c, new Vector2(.5f, .74f), new Vector2(.05f, 0), new Vector2(0, .05f));
            var dark = new Color(.045f, .043f, .04f, 1);
            Polygon(vh, dark, new Vector2(.475f, .38f), new Vector2(.525f, .38f), new Vector2(.525f, .74f), new Vector2(.475f, .74f));
            Ellipse(vh, column, bulb, new Vector2(.065f, 0), new Vector2(0, .065f));
            float top = Mathf.Lerp(.38f, .74f, fill);
            Polygon(vh, column, new Vector2(.475f, .36f), new Vector2(.525f, .36f), new Vector2(.525f, top), new Vector2(.475f, top));
        }

        // Bubbles on their way up.
        void Bubbles(VertexHelper vh, Color c)
        {
            void Bubble(float x, float y, float r) { Ellipse(vh, c, new Vector2(x, y), new Vector2(r, 0), new Vector2(0, r)); Ellipse(vh, new Color(.045f, .043f, .04f, 1), new Vector2(x, y), new Vector2(r * .68f, 0), new Vector2(0, r * .68f)); }
            Bubble(.43f, .40f, .135f); Bubble(.60f, .58f, .085f); Bubble(.47f, .71f, .055f);
        }

        // Three small falling drops.
        void Drops(VertexHelper vh, Color c)
        {
            SmallDrop(vh, c, new Vector2(.38f, .58f), .075f); SmallDrop(vh, c, new Vector2(.62f, .6f), .075f); SmallDrop(vh, c, new Vector2(.5f, .36f), .085f);
        }

        void SmallDrop(VertexHelper vh, Color c, Vector2 center, float r)
        {
            const int n = 14; var rim = new Vector2[n + 1]; rim[0] = center + new Vector2(0, r * 2);
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(145, 395, i / (n - 1f)) * Mathf.Deg2Rad;
                rim[i + 1] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }
            for (int i = 0; i < rim.Length; i++) Polygon(vh, c, center, rim[i], rim[(i + 1) % rim.Length]);
        }

        // Zigzag bolt.
        void Bolt(VertexHelper vh, Color c)
        {
            Polygon(vh, c, new Vector2(.60f, .78f), new Vector2(.35f, .47f), new Vector2(.54f, .47f));
            Polygon(vh, c, new Vector2(.46f, .53f), new Vector2(.65f, .53f), new Vector2(.40f, .22f));
        }

        // Pointed teardrop.
        void Drop(VertexHelper vh, Color c)
        {
            const int n = 26; var center = new Vector2(.5f, .43f); const float r = .165f;
            var tip = new Vector2(.5f, .76f);
            var rim = new Vector2[n + 1]; rim[0] = tip;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(145, 395, i / (n - 1f)) * Mathf.Deg2Rad;
                rim[i + 1] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }
            for (int i = 0; i < rim.Length; i++) Polygon(vh, c, center, rim[i], rim[(i + 1) % rim.Length]);
        }

        // Roast haunch: a fat tilted cut of meat with the bone and its two knuckles sticking out below.
        void Haunch(VertexHelper vh, Color c)
        {
            var axis = new Vector2(.707f, .707f); var side = new Vector2(-axis.y, axis.x);
            var meat = new Vector2(.555f, .56f);
            Ellipse(vh, c, meat, axis * .19f, side * .15f);
            var neck = meat - axis * .13f; var end = meat - axis * .34f;
            Polygon(vh, c, neck + side * .085f, end + side * .034f, end - side * .034f, neck - side * .085f);
            Ellipse(vh, c, end + side * .045f, new Vector2(.047f, 0), new Vector2(0, .047f));
            Ellipse(vh, c, end - side * .045f, new Vector2(.047f, 0), new Vector2(0, .047f));
        }

        void Ellipse(VertexHelper vh, Color c, Vector2 center, Vector2 a, Vector2 b)
        {
            const int n = 18; var rim = new Vector2[n];
            for (int i = 0; i < n; i++) { float t = i * Mathf.PI * 2 / n; rim[i] = center + a * Mathf.Cos(t) + b * Mathf.Sin(t); }
            Polygon(vh, c, rim);
        }
    }
}

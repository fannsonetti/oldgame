using UnityEngine;

namespace Primal.WorldGen
{
    public enum PreviewMode { Natural, Elevation, Biomes, Temperature }

    /// <summary>Draws a <see cref="WorldPlan"/> one pixel per cell, for the Create World page and the checks. Safe on any thread.</summary>
    public static class PlanPainter
    {
        static readonly Color Deep = new Color(.07f, .15f, .22f), Shallow = new Color(.20f, .37f, .42f), Fresh = new Color(.27f, .47f, .56f), Arrival = new Color(.96f, .78f, .35f);
        static readonly Color[] Heights = { new Color(.30f, .43f, .26f), new Color(.55f, .56f, .32f), new Color(.60f, .45f, .28f), new Color(.55f, .50f, .47f), new Color(.95f, .95f, .95f) };
        static readonly Color[] Warmth = { new Color(.30f, .42f, .70f), new Color(.45f, .65f, .72f), new Color(.62f, .70f, .42f), new Color(.86f, .66f, .30f), new Color(.75f, .28f, .18f) };

        /// <summary>Rows from the south, as textures store them.</summary>
        public static Color32[] Paint(WorldPlan p, PreviewMode mode)
        {
            var pixels = new Color32[p.Cells];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c; bool sea = p.IsSea(i);
                if (sea) c = Color.Lerp(Shallow, Deep, Mathf.Clamp01(-(float)p.Metres(i) / 26));
                else if (mode == PreviewMode.Elevation) c = Ramp(Heights, (float)p.Metres(i) / 260);
                else if (mode == PreviewMode.Temperature) c = Ramp(Warmth, p.temperature[i] / 255f);
                else c = Biomes.All[p.region[i]].color;
                if (!sea && p.water[i] != WorldPlan.Dry && mode != PreviewMode.Temperature) c = Fresh;
                else if (!sea && mode != PreviewMode.Biomes)
                {
                    float east = (float)(p.Metres(p.Step(i, 1, 0)) - p.Metres(p.Step(i, -1, 0))), north = (float)(p.Metres(p.Step(i, 0, 1)) - p.Metres(p.Step(i, 0, -1)));
                    c *= 1 + Mathf.Clamp((east - north) * .022f, -.34f, .3f); // light from the north-west, as on the map
                }
                c.a = 1; pixels[i] = c;
            }
            // the arrival: a small cross that stays readable on a large world
            int arm = Mathf.Max(2, p.N / 80);
            for (int k = -arm; k <= arm; k++) if (k != 0) { pixels[p.Step(p.start, k, 0)] = Arrival; pixels[p.Step(p.start, 0, k)] = Arrival; }
            return pixels;
        }

        static Color Ramp(Color[] stops, float t)
        {
            t = Mathf.Clamp01(t) * (stops.Length - 1); int k = Mathf.Min((int)t, stops.Length - 2); return Color.Lerp(stops[k], stops[k + 1], t - k);
        }
    }
}

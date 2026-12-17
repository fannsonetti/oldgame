using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Draws sample planets, for a person to judge their shapes: the flat ground over one whole period, and the globe from three sides.</summary>
    public static class PlanetPictures
    {
        const int Pane = 300, Gap = 6;

        [MenuItem("PRIMAL/World/Draw Sample Planets")]
        public static void Draw()
        {
            var sizes = new[] { 4, 32, 64, 128 };
            for (int s = 0; s < sizes.Length; s++)
            {
                var settings = WorldSettings.Procedural(); settings.sizeKm2 = sizes[s];
                Sheet("planets-" + sizes[s].ToString(CultureInfo.InvariantCulture) + "km2", settings, new[] { 1, 2, 3, 4 });
            }
            Debug.Log("[Planet pictures] Drawn to Temp/PrimalValidation/Planet");
        }

        /// <summary>One row per seed. Returns the file.</summary>
        public static string Sheet(string name, WorldSettings settings, int[] seeds)
        {
            int width = 4 * Pane + 5 * Gap, height = seeds.Length * (Pane + Gap) + Gap; var pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(20, 20, 24, 255);
            for (int r = 0; r < seeds.Length; r++)
            {
                var plan = WorldGenerator.Build(seeds[r], settings); plan.Surface.Locate(1, 0, 0);
                int bottom = height - (r + 1) * (Pane + Gap);
                Parallel.For(0, Pane, y =>
                {
                    for (int x = 0; x < Pane; x++)
                    {
                        double u = (x + .5) / Pane, v = (y + .5) / Pane;
                        pixels[(bottom + y) * width + Gap + x] = Shade(plan, u * plan.Surface.Period, v * plan.Surface.Period, 1);
                        double gx = u * 2 - 1, gy = v * 2 - 1, d = 1 - gx * gx - gy * gy; if (d <= 0) continue; d = Math.Sqrt(d);
                        for (int view = 0; view < 3; view++)
                        {
                            // from latitude 0 longitude 0, from the other side, and from above the north pole
                            var p = view == 0 ? (d, gx, gy) : view == 1 ? (-d, -gx, gy) : (-gy, gx, d);
                            var at = plan.Surface.Locate(p.Item1, p.Item2, p.Item3);
                            pixels[(bottom + y) * width + Gap + (view + 1) * (Pane + Gap) + x] = Shade(plan, at.x, at.z, .35 + .65 * d);
                        }
                    }
                });
            }
            var image = new Texture2D(width, height, TextureFormat.RGB24, false); image.SetPixels32(pixels); image.Apply();
            Directory.CreateDirectory("Temp/PrimalValidation/Planet"); string file = "Temp/PrimalValidation/Planet/" + name + ".png";
            File.WriteAllBytes(file, image.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(image); return file;
        }

        static Color32 Shade(WorldPlan p, double x, double z, double light)
        {
            int i = p.Index(x, z); Color c; float l = (float)light;
            if (p.IsSea(i)) c = Color.Lerp(new Color(.16f, .42f, .55f), new Color(.04f, .12f, .28f), (float)(-p.Metres(i) / 40));
            else if (p.water[i] != WorldPlan.Dry) c = new Color(.25f, .55f, .85f);
            else
            {
                c = Biomes.All[p.region[i]].color;
                double slope = p.Metres(p.Step(i, 1, -1)) - p.Metres(p.Step(i, -1, 1)); if (p.Surface.Fold(x, z).turned) slope = -slope; l *= Mathf.Clamp(1 - (float)slope * .035f, .45f, 1.5f);
            }
            if (p.start == i) c = Color.red;
            return new Color(c.r * l, c.g * l, c.b * l, 1);
        }
    }
}

using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using UnityEngine;

namespace Primal.WorldGen
{
    /// <summary>
    /// Draws a planet's <see cref="WorldPlan"/> as a Mercator map or a globe. Every pixel is looked up in the cells that the ground is
    /// built from, so a picture cannot differ from the land. For maps and navigation only, never for distances. Safe on any thread.
    /// </summary>
    public static class PlanetMap
    {
        /// <summary>Degrees of latitude where the Mercator map ends; the poles themselves lie infinitely far beyond it and need a globe.</summary>
        public const double Limit = 80;
        const double Radians = Math.PI / 180;

        static double Stretch(double latitude) => Math.Log(Math.Tan(Math.PI / 4 + latitude / 2));
        static readonly double Top = Stretch(Limit * Radians);

        /// <summary>Height of a map that keeps Mercator's angles at a given width.</summary>
        public static int HeightFor(int width) => (int)Math.Round(width * Top / Math.PI);

        /// <summary>A direction from the planet's centre as a place on the map, 0..1 from its south-west corner; beyond 0..1 near the poles.</summary>
        public static (double u, double v) ToMap(double x, double y, double z) =>
            (Math.Atan2(y, x) / (2 * Math.PI) + .5, Stretch(Math.Asin(Math.Max(-.9999999, Math.Min(.9999999, z)))) / Top * .5 + .5);

        /// <summary>The direction under a place on the map.</summary>
        public static (double x, double y, double z) FromMap(double u, double v)
        {
            double lon = (u - .5) * 2 * Math.PI, lat = 2 * Math.Atan(Math.Exp((v * 2 - 1) * Top)) - Math.PI / 2, c = Math.Cos(lat); return (c * Math.Cos(lon), c * Math.Sin(lon), Math.Sin(lat));
        }

        // Places as shares of the period: the surface has the same shape at every size, so one table serves all planets.
        static readonly PlanetSurface shape = Shape();
        static PlanetSurface Shape() { var s = new PlanetSurface(16); s.Locate(1, 0, 0); return s; }
        static readonly ConcurrentDictionary<long, (float x, float z)[]> maps = new ConcurrentDictionary<long, (float, float)[]>();

        static (float x, float z) Share(double x, double y, double z) { var at = shape.Locate(x, y, z); return ((float)(at.x / shape.Period), (float)(at.z / shape.Period)); }

        /// <summary>The whole planet between the limits, longitude 0 in the middle. Rows from the south, as textures store them.</summary>
        public static Color32[] Mercator(WorldPlan p, PreviewMode mode, int width, int height) => Mercator(p, mode, width, height, out _);

        /// <summary>As above, and the plan cell under every pixel (the map's own lookup, so a mask kept per cell lines up with it).</summary>
        public static Color32[] Mercator(WorldPlan p, PreviewMode mode, int width, int height, out int[] cells)
        {
            var places = maps.GetOrAdd((long)width << 32 | (uint)height, _ =>
            {
                var made = new (float, float)[width * height];
                Parallel.For(0, height, y => { for (int x = 0; x < width; x++) { var d = FromMap((x + .5) / width, (y + .5) / height); made[y * width + x] = Share(d.x, d.y, d.z); } });
                return made;
            });
            return Draw(p, mode, places, width, height, true, y => { double z = FromMap(0, (y + .5) / height).z; return 2 * Math.PI * p.Globe / width * Math.Sqrt(1 - z * z); }, null, out cells);
        }

        /// <summary>The planet from outside, with a latitude and longitude in degrees facing the viewer and north up. Clear around it.</summary>
        public static Color32[] Globe(WorldPlan p, PreviewMode mode, int size, double latitude, double longitude) => Globe(p, mode, size, latitude, longitude, out _);

        /// <summary>As above, and the plan cell under every pixel; -1 outside the disc.</summary>
        public static Color32[] Globe(WorldPlan p, PreviewMode mode, int size, double latitude, double longitude, out int[] cells)
        {
            var places = new (float, float)[size * size]; var light = new float[size * size];
            double lat = latitude * Radians, lon = longitude * Radians, cl = Math.Cos(lat), sl = Math.Sin(lat), co = Math.Cos(lon), so = Math.Sin(lon);
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    double gx = (x + .5) / size * 2 - 1, gy = (y + .5) / size * 2 - 1, d = 1 - gx * gx - gy * gy; int k = y * size + x; if (d <= 0) { light[k] = -1; continue; } d = Math.Sqrt(d);
                    places[k] = Share(-so * gx - sl * co * gy + cl * co * d, co * gx - sl * so * gy + cl * so * d, cl * gy + sl * d); light[k] = (float)(.4 + .6 * Math.Sqrt(d));
                }
            });
            return Draw(p, mode, places, size, size, false, _ => 2 * p.Globe / size, light, out cells);
        }

        static Color32[] Draw(WorldPlan p, PreviewMode mode, (float x, float z)[] places, int width, int height, bool wraps, Func<int, double> metresPerPixel, float[] light, out int[] cellsOut)
        {
            var cells = cellsOut = new int[places.Length]; double period = p.Surface.Period; var pixels = new Color32[places.Length];
            Parallel.For(0, height, y => { for (int k = y * width; k < (y + 1) * width; k++) cells[k] = light != null && light[k] < 0 ? -1 : p.Index(places[k].x * period, places[k].z * period); });
            Parallel.For(0, height, y =>
            {
                double metres = metresPerPixel(y);
                for (int x = 0; x < width; x++)
                {
                    int k = y * width + x, i = cells[k]; if (i < 0) continue; var c = PlanPainter.Colour(p, i, mode); float l = light != null ? light[k] : 1;
                    if (mode != PreviewMode.Biomes && (!p.IsSea(i) || mode == PreviewMode.Elevation))
                    {
                        double At(int ax, int ay) { ax = wraps ? (ax + width) % width : Math.Min(Math.Max(ax, 0), width - 1); int j = cells[Math.Min(Math.Max(ay, 0), height - 1) * width + ax]; return j < 0 ? p.Metres(i) : p.Metres(j); }
                        double rise = (At(x + 1, y) - At(x - 1, y) - At(x, y + 1) + At(x, y - 1)) / (2 * Math.Max(metres, WorldPlan.Cell)); l *= Mathf.Clamp(1 + (float)rise * .7f, .66f, 1.3f); // light from the north-west
                    }
                    pixels[k] = new Color(c.r * l, c.g * l, c.b * l, 1);
                }
            });
            return pixels;
        }
    }
}

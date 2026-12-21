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

        // The globe above finds each pixel's place by search, which is too slow to redraw while someone turns the planet. This one looks
        // places up in a table of the whole sphere by longitude and latitude, made once (the surface has the same shape at every size).
        const int TurnW = 1024, TurnH = 512;
        static (float x, float z)[] turnTable; static readonly object turnLock = new object();

        /// <summary>Makes the table behind <see cref="GlobeTurning"/>. Takes a few seconds the first time; safe on any thread and to call again.</summary>
        public static void Warm() => Turning();

        static (float x, float z)[] Turning()
        {
            lock (turnLock)
            {
                if (turnTable != null) return turnTable;
                var made = new (float, float)[TurnW * TurnH];
                Parallel.For(0, TurnH, y =>
                {
                    double lat = ((y + .5) / TurnH - .5) * Math.PI, c = Math.Cos(lat), s = Math.Sin(lat);
                    for (int x = 0; x < TurnW; x++) { double lon = ((x + .5) / TurnW - .5) * 2 * Math.PI; made[y * TurnW + x] = Share(c * Math.Cos(lon), c * Math.Sin(lon), s); }
                });
                return turnTable = made;
            }
        }

        /// <summary>The planet from outside as <see cref="Globe"/> draws it, quick enough to redraw as it is turned; places are those of a 1024 × 512 grid of the sphere.</summary>
        public static Color32[] GlobeTurning(WorldPlan p, PreviewMode mode, int size, double latitude, double longitude)
        {
            var table = Turning(); var places = new (float, float)[size * size]; var light = new float[size * size];
            double lat = latitude * Radians, lon = longitude * Radians, cl = Math.Cos(lat), sl = Math.Sin(lat), co = Math.Cos(lon), so = Math.Sin(lon);
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    double gx = (x + .5) / size * 2 - 1, gy = (y + .5) / size * 2 - 1, d = 1 - gx * gx - gy * gy; int k = y * size + x; if (d <= 0) { light[k] = -1; continue; } d = Math.Sqrt(d);
                    double dx = -so * gx - sl * co * gy + cl * co * d, dy = co * gx - sl * so * gy + cl * so * d, dz = cl * gy + sl * d;
                    int column = Math.Min(TurnW - 1, (int)((Math.Atan2(dy, dx) / (2 * Math.PI) + .5) * TurnW)), row = Math.Min(TurnH - 1, (int)((Math.Asin(Math.Max(-1, Math.Min(1, dz))) / Math.PI + .5) * TurnH));
                    places[k] = table[row * TurnW + column]; light[k] = (float)(.4 + .6 * Math.Sqrt(d));
                }
            });
            return Draw(p, mode, places, size, size, false, _ => 2 * p.Globe / size, light, out _);
        }

        static Color32[] Draw(WorldPlan p, PreviewMode mode, (float x, float z)[] places, int width, int height, bool wraps, Func<int, double> metresPerPixel, float[] light, out int[] cellsOut)
        {
            var cells = cellsOut = new int[places.Length]; double period = p.Surface.Period; var pixels = new Color32[places.Length];
            Parallel.For(0, height, y => { for (int k = y * width; k < (y + 1) * width; k++) cells[k] = light != null && light[k] < 0 ? -1 : p.Index(places[k].x * period, places[k].z * period); });
            if (mode == PreviewMode.Natural && p.Settings.Overworld) { Natural(p, places, cells, pixels, width, height, wraps, metresPerPixel, light); return pixels; }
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

        /// <summary>The planet by longitude (columns, from 180 degrees west) and latitude (rows, from the south pole) for a picture that is lit elsewhere: natural
        /// colours, and in alpha the height, over 128 on land and on ice, in steps of 2.3 m. Overworld planets only.</summary>
        public static Color32[] Sphere(WorldPlan p, int width)
        {
            int rows = width / 2; (float, float)[] Places()
            {
                var made = new (float, float)[width * rows];
                Parallel.For(0, rows, y => { double lat = Math.PI * ((y + .5) / rows - .5), c = Math.Cos(lat), s = Math.Sin(lat); for (int x = 0; x < width; x++) { double lon = 2 * Math.PI * ((x + .5) / width - .5); made[y * width + x] = Share(c * Math.Cos(lon), c * Math.Sin(lon), s); } });
                return made;
            }
            var places = width > 512 ? Places() : maps.GetOrAdd(-width, _ => Places()); // the large one is drawn once for a landing: not worth keeping
            var pixels = new Color32[places.Length]; Natural(p, places, null, pixels, width, rows, true, _ => Math.PI * p.Globe / rows, null); return pixels;
        }

        /// <summary>
        /// Overworld planets from above. A pixel is the mean of the cells it covers, or a blend of the nearest ones where it is finer than a cell, so a small
        /// picture neither flickers nor shows the grid. Land and sea are averaged apart, which keeps coasts sharp; rivers are laid over the mean, which keeps
        /// them in one piece. Without <paramref name="cells"/> it makes a <see cref="Sphere"/>.
        /// </summary>
        static void Natural(WorldPlan p, (float x, float z)[] places, int[] cells, Color32[] pixels, int width, int height, bool wraps, Func<int, double> metresPerPixel, float[] light)
        {
            var paint = Palette.Cells(p); double period = p.Surface.Period; var tops = new float[places.Length];
            Parallel.For(0, height, y =>
            {
                double reach = Math.Min(3, Math.Max(1, metresPerPixel(y) * .8 / WorldPlan.Cell)); // a metre on the globe is about .8 of a metre walked
                for (int k = y * width; k < (y + 1) * width; k++)
                {
                    if (light != null && light[k] < 0) continue;
                    double gx = places[k].x * period / WorldPlan.Cell - .5, gz = places[k].z * period / WorldPlan.Cell - .5; var land = default(Vector4); var sea = land; float landTop = 0, seaTop = 0, ice = 0, stream = 0; int river = -1;
                    for (int j = (int)Math.Ceiling(gz - reach); j <= gz + reach; j++)
                        for (int i = (int)Math.Ceiling(gx - reach); i <= gx + reach; i++)
                        {
                            float w = (float)((1 - Math.Abs(i - gx) / reach) * (1 - Math.Abs(j - gz) / reach)); if (w <= 0) continue;
                            int c = p.At(i, j); var q = paint[c]; var part = new Vector4(q.r * w, q.g * w, q.b * w, w);
                            if (p.IsSea(c)) { sea += part; seaTop += w * (float)p.Metres(c); ice += w * (Palette.Closed(p, c) ? 1 : 0); continue; }
                            land += part; landTop += w * (float)p.Metres(c); float s = Palette.Stream(p, c) * Math.Min(1, 1.6f * w); if (s > stream) { stream = s; river = c; }
                        }
                    bool dry = land.w >= .42f * (land.w + sea.w); var sum = dry ? land : sea; Color colour = new Color(sum.x, sum.y, sum.z) / (255 * sum.w); float top = (dry ? landTop : seaTop) / sum.w;
                    if (dry && river >= 0) colour = Color.Lerp(colour, Palette.Fluid(p, river), stream);
                    tops[k] = dry ? top : 0; colour.a = 1;
                    if (cells == null) { int level = (int)Math.Round(128 + top * .44); colour.a = (dry ? Math.Min(255, Math.Max(130, level)) : ice > .5f * sea.w ? 130 : Math.Min(126, Math.Max(0, level))) / 255f; }
                    pixels[k] = colour;
                }
            });
            if (cells == null) return;
            Parallel.For(0, height, y =>
            {
                double metres = metresPerPixel(y);
                for (int x = 0; x < width; x++)
                {
                    int k = y * width + x; if (cells[k] < 0) continue;
                    float At(int ax, int ay) { ax = wraps ? (ax + width) % width : Math.Min(Math.Max(ax, 0), width - 1); int j = Math.Min(Math.Max(ay, 0), height - 1) * width + ax; return cells[j] < 0 ? tops[k] : tops[j]; }
                    double rise = tops[k] <= 0 ? 0 : (At(x + 1, y) - At(x - 1, y) - At(x, y + 1) + At(x, y - 1)) / (2 * Math.Max(metres, WorldPlan.Cell)); // light from the north-west
                    float l = (light != null ? light[k] : 1) * Mathf.Clamp(1 + (float)rise * .7f, .66f, 1.25f); Color c = pixels[k]; pixels[k] = new Color(c.r * l, c.g * l, c.b * l, 1);
                }
            });
        }
    }
}

using System; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.IO; using System.Linq; using System.Threading.Tasks;
using Primal; using Primal.Planet; using Primal.WorldGen; using UnityEngine;

/// <summary>Checks and draws planets without Unity. See README.md for the commands.</summary>
static partial class Program
{
    static readonly Dictionary<string, string> opt = new Dictionary<string, string>();
    static string Get(string k, string d) => opt.TryGetValue(k, out var v) ? v : d;
    static int Int(string k, int d) => opt.TryGetValue(k, out var v) ? int.Parse(v, CultureInfo.InvariantCulture) : d;
    static double Num(string k, double d) => opt.TryGetValue(k, out var v) ? double.Parse(v, CultureInfo.InvariantCulture) : d;

    static int Main(string[] a)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        foreach (var s in a.Skip(1)) { int e = s.IndexOf('='); if (e > 0) opt[s.Substring(0, e)] = s.Substring(e + 1); }
        switch (a.Length > 0 ? a[0] : "") { case "baseline": return Baseline(); case "map": return Map(false); case "globe": return Map(true); case "view": return View(); case "check": return Check(); case "stats": return Stats(); case "find": return Find(); case "plants": return Plants(); case "ground": return GroundAt(); }
        Console.WriteLine(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "README.md"))); return 1;
    }

    static WorldSettings Settings()
    {
        var s = WorldSettings.ProceduralPlanet(); s.environmentRevision = Int("rev", 2); s.sizeKm2 = Int("size", 16); s.sea = Int("sea", s.sea); s.continentScale = Int("scale", s.continentScale); s.continentSize = Int("mass", s.continentSize);
        s.fragmentation = Int("frag", s.fragmentation); s.roughness = Int("rough", s.roughness); s.mountains = Int("mountains", s.mountains); s.temperatureOffset = Int("temp", s.temperatureOffset);
        s.moistureOffset = Int("moist", s.moistureOffset); s.rivers = Int("rivers", s.rivers); s.islands = Int("islands", s.islands); s.vegetation = Int("veg", s.vegetation); return s;
    }
    static int[] Seeds() => Get("seeds", "1,2").Split(',').Select(int.Parse).ToArray();
    static string Out(string name) => Path.Combine(Get("out", "out"), name + ".png");

    // ------------------------------------------------------------------ pictures
    static readonly Color32[] Codes = { new Color32(70, 120, 170, 255), new Color32(150, 190, 110, 255), new Color32(210, 190, 90, 255), new Color32(190, 130, 70, 255), new Color32(130, 90, 70, 255), new Color32(90, 60, 60, 255), new Color32(200, 110, 160, 255),
        new Color32(230, 70, 60, 255), new Color32(60, 170, 90, 255), new Color32(120, 60, 160, 255), new Color32(100, 220, 200, 255), new Color32(60, 90, 220, 255), new Color32(250, 250, 250, 255), new Color32(20, 20, 20, 255) };
    static Color32 Grey(byte v) => new Color32(v, v, v, 255);

    static Color32 Field(WorldPlan p, int i, string f)
    {
        bool sea = p.IsSea(i); var blue = new Color32(40, 70, 110, 255);
        switch (f)
        {
            case "rock": return sea ? blue : Codes[p.rock[i] + 1]; case "landform": return Codes[p.landform[i]]; case "cover": return p.cover[i] == 0 ? sea ? blue : Codes[1] : Codes[p.cover[i] + 1];
            case "coast": return sea ? blue : p.coast[i] == 0 ? Grey(90) : Codes[p.coast[i] + 1]; case "wetness": return sea ? blue : Grey(p.wetness[i]); case "canopy": return sea ? blue : Grey(p.canopy[i]);
            case "moisture": return sea ? blue : Grey(p.moisture[i]); case "rain": return sea ? blue : Grey(p.rain[i]); case "ice": return p.ice == null ? blue : Grey(p.ice[i]);
            case "water": return sea ? blue : p.IsLake(i) ? new Color32(90, 220, 255, 255) : p.river[i] != 0 ? new Color32(60, (byte)(255 - 4 * p.river[i]), 255, 255) : Grey((byte)Math.Min(200, 60 + p.Metres(i) * .6));
        }
        throw new ArgumentException("Unknown field " + f);
    }

    static int Map(bool globe)
    {
        var s = Settings(); int width = Int("width", 900);
        foreach (int seed in Seeds())
        {
            var p = WorldGenerator.Build(seed, s);
            foreach (string mode in Get("modes", "Natural,Biomes").Split(','))
            {
                bool plain = Enum.TryParse(mode, out PreviewMode m); int high = globe ? Int("px", 420) : PlanetMap.HeightFor(width), across = globe ? high : width;
                var views = globe ? new[] { (15.0, 0.0), (15, 120), (15, 240), (90, 0), (-90, 0) } : new[] { (0.0, 0.0) }; var sheet = new Color32[across * views.Length * high];
                for (int v = 0; v < views.Length; v++)
                {
                    int[] cells; var px = globe ? PlanetMap.Globe(p, plain ? m : PreviewMode.Biomes, high, views[v].Item1, views[v].Item2, out cells) : PlanetMap.Mercator(p, plain ? m : PreviewMode.Biomes, width, high, out cells);
                    for (int k = 0; k < px.Length; k++) sheet[k / across * across * views.Length + v * across + k % across] = plain || cells[k] < 0 ? px[k] : Field(p, cells[k], mode);
                }
                string file = Out($"{(globe ? "globe" : "map")}-{mode}-s{seed}-{s.sizeKm2}km2{Get("tag", "")}"); Png.Save(file, sheet, across * views.Length, high); Console.WriteLine(file);
            }
        }
        return 0;
    }

    /// <summary>A person's view over the real ground: heights, paint and water of PlanetGround by ray marching. No plants.</summary>
    static int View()
    {
        var s = Settings(); int w = Int("width", 640), h = Int("height", 360); double range = Num("range", 700), eye = Num("eye", 1.7), pitch = Num("pitch", -3) * Math.PI / 180, fov = Num("fov", 70) * Math.PI / 180;
        foreach (int seed in Seeds())
        {
            var p = WorldGenerator.Build(seed, s); var g = new PlanetGround(p); int cell = Int("cell", p.start); var c = p.Centre(cell); double cx = Num("x", c.x), cz = Num("z", c.z), y0 = Top(g, cx, cz, out _, out _) + eye;
            int looks = Int("looks", 3); var sheet = new Color32[w * looks * h];
            for (int look = 0; look < looks; look++)
            {
                double yaw = (Num("yaw", 0) + look * 360.0 / looks) * Math.PI / 180; int l = look;
                Parallel.For(0, w, x =>
                {
                    double ax = Math.Atan(((x + .5) / w * 2 - 1) * Math.Tan(fov / 2)), dx = Math.Sin(yaw + ax), dz = Math.Cos(yaw + ax), stretch = 1 / Math.Cos(ax), focal = w / 2 / Math.Tan(fov / 2); int filled = 0;
                    var sky = new Color(.62f, .72f, .80f); double last = 0;
                    for (double d = .8; d < range && filled < h; d += Math.Max(.35, d * .012))
                    {
                        double px = cx + dx * d, pz = cz + dz * d, t = Top(g, px, pz, out double bed, out double water); int row = (int)(h / 2.0 + focal * Math.Tan(Math.Atan2((t - y0) * stretch, d) - pitch)); if (row <= filled) { last = t; continue; }
                        Color col; if (t > bed + .02) col = g.Frozen(px, pz, water) > 0 ? new Color(.80f, .88f, .92f) : Color.Lerp(new Color(.30f, .50f, .54f), new Color(.10f, .24f, .36f), (float)((t - bed) / 6));
                        else { col = Biomes.All[g.Paint(px, pz, bed, water)].color; double n = Top(g, px + 1, pz, out _, out _) - Top(g, px - 1, pz, out _, out _), e = Top(g, px, pz + 1, out _, out _) - Top(g, px, pz - 1, out _, out _), steep = Math.Sqrt(n * n + e * e) / 2; if (steep > .8) col = Color.Lerp(col, Biomes.All[Biomes.Cliff].color, (float)Math.Min(1, (steep - .8) * 4)); col *= (float)Math.Clamp(1 - (n - e) * .22, .45, 1.4); }
                        col = Color.Lerp(col, sky, (float)(1 - Math.Exp(-d / range * 1.4))); col.a = 1; for (; filled < Math.Min(row, h); filled++) sheet[filled * w * looks + l * w + x] = col; last = t;
                    }
                    for (; filled < h; filled++) sheet[filled * w * looks + l * w + x] = Color.Lerp(sky, new Color(.36f, .52f, .72f), filled / (float)h);
                });
            }
            string file = Out($"view-s{seed}-c{cell}{Get("tag", "")}"); Png.Save(file, sheet, w * looks, h); Console.WriteLine($"{file}  at {cx:0},{cz:0} height {y0 - eye:0.0} biome {(p.IsSea(cell) ? "sea" : Biomes.All[p.region[cell]].name)}");
        }
        return 0;
    }
    static double Top(PlanetGround g, double x, double z, out double bed, out double water) { bed = g.Height(x, z, out water); return Math.Max(bed, double.IsNaN(water) ? 0 : water); }

    /// <summary>Cells to look at: region=, landform=, cover=, coast=, rock= (numbers), river=1, lake=1, high=metres.</summary>
    static int Find()
    {
        var s = Settings(); foreach (int seed in Seeds())
        {
            var p = WorldGenerator.Build(seed, s); int left = Int("count", 8);
            bool Is(string k, byte[] f, int i) => !opt.ContainsKey(k) || f != null && f[i] == Int(k, 0);
            for (int k = 0; k < p.Cells && left > 0; k++)
            {
                int i = (int)(k * 7919L % p.Cells); if (!Is("region", p.region, i) || !Is("landform", p.landform, i) || !Is("cover", p.cover, i) || !Is("coast", p.coast, i) || !Is("rock", p.rock, i) || opt.ContainsKey("river") && p.river[i] == 0 || opt.ContainsKey("lake") && (p.IsSea(i) || !p.IsLake(i)) || p.Metres(i) < Num("high", -999)) continue;
                int yaw = -1; if (opt.ContainsKey("next")) { int x = i % p.N, z = i / p.N; if (x < 2 || z < 2 || x > p.N - 3 || z > p.Cells / p.N - 3 || p.IsSea(i) || p.Slope(i) > 14) continue; for (int d = 0; d < 4 && yaw < 0; d++) { int j = i + (d == 0 ? p.N : d == 1 ? 1 : d == 2 ? -p.N : -1); if (!p.IsSea(j) && p.region[j] == Int("next", 0) && p.region[2 * j - i] == p.region[j]) yaw = d * 90; } if (yaw < 0) continue; }
                left--; Console.WriteLine($"seed {seed} cell {i}: {p.Metres(i):0.0} m, latitude {Math.Asin(p.dirZ[i]) * 57.3:0}, slope {p.Slope(i):0}, {(p.IsSea(i) ? "sea" : Biomes.All[p.region[i]].name)}{(yaw < 0 ? "" : ", yaw " + yaw)}");
            }
        }
        return 0;
    }

    // ------------------------------------------------------------------ numbers
    static int Stats()
    {
        var s = Settings(); foreach (int seed in Seeds())
        {
            var clock = Stopwatch.StartNew(); var p = WorldGenerator.Build(seed, s); var ms = clock.ElapsedMilliseconds; int land = 0, fresh = 0, stream = 0; var region = new int[256]; var steep = new int[4]; double top = 0;
            for (int i = 0; i < p.Cells; i++) { if (p.IsSea(i)) continue; land++; region[p.region[i]]++; if (p.IsLake(i)) fresh++; if (p.river[i] != 0) stream++; double q = p.Slope(i); steep[q < 6 ? 0 : q < 15 ? 1 : q < 30 ? 2 : 3]++; top = Math.Max(top, p.Metres(i)); }
            GridTools.Groups(p, i => !p.IsSea(i), out var masses); masses.Sort(); masses.Reverse();
            Console.WriteLine($"seed {seed} {s.sizeKm2} km2 in {ms} ms: land {100.0 * land / p.Cells:0}%, landmasses {masses.Count} (largest {string.Join("/", masses.Take(4).Select(m => (100.0 * m / Math.Max(1, land)).ToString("0")))}% of land), lakes {100.0 * fresh / land:0.0}%, streams {stream * .016 / (land * .000256):0.0} km/km2, highest {top:0} m, slope <6 {100 * steep[0] / land}% <15 {100 * steep[1] / land}% <30 {100 * steep[2] / land}% more {100 * steep[3] / land}%");
            Console.WriteLine("   " + string.Join(", ", Enumerable.Range(0, Biomes.Count).Where(k => region[k] > 0).OrderByDescending(k => region[k]).Select(k => $"{Biomes.All[k].name} {100.0 * region[k] / land:0.0}%")));
        }
        return 0;
    }

    /// <summary>Rules that every planet must keep. Stage owners add theirs in Checks*.cs.</summary>
    static int Check()
    {
        int bad = 0, all = 0; void Say(bool ok, string what) { all++; if (!ok) bad++; if (!ok || Get("all", "0") == "1") Console.WriteLine((ok ? "PASS " : "FAIL ") + what); }
        var s = Settings(); foreach (int seed in Seeds())
        {
            string at = $"seed {seed} {s.sizeKm2} km2: "; var p = WorldGenerator.Build(seed, s); Say(WorldGenerator.Build(seed, s).Checksum == p.Checksum, at + "the same twice");
            int loops = 0, uphill = 0, dry = 0, inland = 0;
            for (int i = 0; i < p.Cells; i++)
            {
                if (p.IsSea(i)) continue; int d = p.down[i]; if (d < 0) { inland++; continue; }
                if (p.water[i] == WorldPlan.Dry) continue; if (!p.IsSea(d)) { if (p.water[d] == WorldPlan.Dry) dry++; else if (p.water[d] > p.water[i]) uphill++; }
                int steps = 0; for (int j = i; j >= 0 && !p.IsSea(j); j = p.down[j]) if (++steps > p.Cells) { loops++; break; }
                if (loops > 0) break;
            }
            Say(loops == 0, at + "water never runs in a circle"); Say(uphill == 0, at + $"water never runs uphill ({uphill} cells)"); Say(dry == 0, at + $"streams never stop on dry land ({dry} cells)"); Say(inland == 0, at + $"every land cell drains ({inland} do not)");
            Say(!p.IsSea(p.start) && p.water[p.start] == WorldPlan.Dry && p.region[p.start] == Biomes.Grassland, at + "players arrive on dry grassland");
            var g = new PlanetGround(p); int n = g.TilesAround, torn = 0, odd = 0; const int last = PlanetGround.Samples - 1;
            foreach (var (x, z, dx, dz) in new[] { (1, 0, 0, -1), (n / 2 + 2, 0, 0, -1), (3, n / 2 - 1, 0, 1), (n - 1, 2, 1, 0), (0, n / 4, -1, 0), (4, 3, 1, 0), (4, 3, 0, 1) })
            {
                var a = g.Build(x, z).Placed(false); var key = g.Key(x + dx, z + dz); var b = g.Build(key.x, key.z).Placed(key.turned);
                for (int k = 0; k <= last; k++) { float h = dx == 1 ? a[k, last] : dx == -1 ? a[k, 0] : dz == 1 ? a[last, k] : a[0, k], t = dx == 1 ? b[k, 0] : dx == -1 ? b[k, last] : dz == 1 ? b[0, k] : b[last, k]; if (h != t) torn++; if (float.IsNaN(h)) odd++; }
            }
            Say(torn == 0 && odd == 0, at + $"tiles meet exactly, across folds too ({torn} samples do not)");
            if (p.rock != null) foreach (var m in typeof(Program).Assembly.GetTypes().Where(t => t.Name.StartsWith("Checks"))) m.GetMethod("Run").Invoke(null, new object[] { p, g, (Action<bool, string>)((ok, what) => Say(ok, at + what)) });
        }
        Console.WriteLine($"{all} checks; failures: {bad}"); return bad == 0 ? 0 : 1;
    }
}

using System; using System.Collections.Generic; using System.Linq;
using Primal.Planet; using Primal.WorldGen;

/// <summary>What water must keep to on overworld planets, on the plan and on the ground as the game draws it.</summary>
static class ChecksHydrology
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        if (!p.Settings.Overworld) return;
        int uphill = 0, stopped = 0, narrow = 0, uneven = 0, low = 0, buried = 0, sea = 0, crossed = 0, streams = 0, lakes = 0;
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) { if (p.river[i] != 0 || p.water[i] != WorldPlan.Dry) sea++; continue; }
            if (p.water[i] == WorldPlan.Dry) { if (p.river[i] != 0) buried++; continue; }
            if (p.water[i] <= p.height[i]) buried++; int d = p.down[i]; if (p.river[i] != 0) streams++; else lakes++;
            if (d < 0) stopped++; else if (!p.IsSea(d)) { if (p.water[d] == WorldPlan.Dry) stopped++; else if (p.water[d] > p.water[i]) uphill++; if (p.river[i] != 0 && p.river[d] != 0 && p.river[d] < p.river[i]) narrow++; }
            for (int k = 0; k < 9; k++) { int j = p.Step(i, k % 3 - 1, k / 3 - 1); if (p.IsSea(j)) continue; if (p.water[j] == WorldPlan.Dry) { if (p.height[j] <= p.water[i]) low++; } else if (p.IsLake(i) && p.IsLake(j) && p.water[i] != p.water[j]) uneven++; }
            if (p.river[i] != 0) for (int s = -1; s <= 1; s += 2)
            {
                int o = p.Step(i, s, 1), a = p.Step(i, s, 0), b = p.Step(i, 0, 1); if (p.IsSea(o) || p.IsSea(a) || p.IsSea(b) || p.river[o] == 0 || p.river[a] == 0 || p.river[b] == 0) continue;
                if ((p.down[i] == o || p.down[o] == i) && (p.down[a] == b || p.down[b] == a)) crossed++;
            }
        }
        say(uphill == 0, $"no stream runs uphill ({uphill} cells)"); say(stopped == 0, $"every stream reaches the sea or a lake ({stopped} stop)"); say(narrow == 0, $"streams only widen downstream ({narrow} narrow)");
        say(uneven == 0, $"each lake has one level ({uneven})"); say(low == 0, $"plan banks stand above their water ({low} do not)"); say(buried == 0 && sea == 0, $"beds lie under their water ({buried}) and none is laid in the sea ({sea})"); say(crossed == 0, $"no two streams cross ({crossed})");
        say(p.Settings.rivers == 0 || p.landform.Count(f => f != 0) < 4000 || streams > 0, "there are streams");
        int springs = 0, joins = 0; for (int i = 0; i < p.Cells; i++) { if (p.IsSea(i) || p.river[i] == 0) continue; int into = 0; for (int k = 0; k < 9; k++) { int j = p.Step(i, k % 3 - 1, k / 3 - 1); if (j != i && !p.IsSea(j) && p.river[j] != 0 && p.down[j] == i) into++; } if (into == 0) springs++; else joins += into - 1; }
        say(springs < 60 || joins * 5 >= springs, $"rivers have tributaries ({joins} joins for {springs} springs)");

        // The ground: tiles with the most water, as PlanetRegion makes its water mesh from them.
        int n = g.TilesAround; var most = new Dictionary<int, int>(); for (int i = 0; i < p.Cells; i++) if (!p.IsSea(i) && p.water[i] != WorldPlan.Dry) { int t = i / p.N / 8 * n + i % p.N / 8; most[t] = most.TryGetValue(t, out int c) ? c + 1 : 1; }
        var tiles = most.OrderByDescending(t => t.Value).ThenBy(t => t.Key).Select(t => t.Key).ToList(); tiles = tiles.Take(12).Concat(tiles.Where((t, k) => k % Math.Max(1, tiles.Count / 12) == 0)).Distinct().ToList();
        int wet = 0, hole = 0, spill = 0, air = 0, step = 0, torn = 0, jump = 0; float leap = 0; double highest = 0, wall = 0; (double x, double z) steepest = default; const int side = PlanetGround.WaterSamples, wideN = PlanetGround.Samples; var seen = new int[4]; void Note(int kind, double x, double z, double h, double w) { if (seen[kind]++ % 23 != 0 || Environment.GetEnvironmentVariable("HYDRO") != "2") return; int c = p.Index(x, z), d = p.down[c]; Console.WriteLine($"      {"nm^s"[kind]} {x},{z} ground {h:0.00} water {w:0.00}; plan height {p.Metres(c):0.00} water {p.water[c] / 32.0:0.00} wide {p.river[c]} down {(d < 0 ? "-" : p.IsSea(d) ? "sea" : p.IsLake(d) ? "lake" : (p.water[d] / 32.0).ToString("0.00"))}"); }
        foreach (int key in tiles)
        {
            int tx = key % n, tz = key / n; var t = g.Build(tx, tz); double x0 = tx * 128.0, z0 = tz * 128.0;
            for (int j = 0; j < 128; j++)
                for (int i = 0; i < 128; i++)
                {
                    double h = g.Height(x0 + i, z0 + j, out double water, out var run); bool under = h < water; int c = j / 4 * side + i / 4; float a = t.Water[c], b = t.Water[c + 1], e = t.Water[c + side], f = t.Water[c + side + 1], u = i % 4 / 4f, v = j % 4 / 4f; bool shown = t.Open(i / 4, j / 4);
                    double sheet = shown ? (a + (b - a) * u) * (1 - v) + (e + (f - e) * u) * v : double.NaN;
                    if (under && h > .4) { wet++;
                        // ground lower than this is left to the sea's own sheet and waves
                        if (!shown) { hole++; Note(0, x0 + i, z0 + j, h, water); } else if (sheet < h && water > h + .1) { hole++; Note(1, x0 + i, z0 + j, h, water); } }
                    else if (shown && !double.IsNaN(sheet) && sheet > h + .3 && h > .1 && !under) { air++; highest = Math.Max(highest, sheet - h); Note(2, x0 + i, z0 + j, h, sheet); }
                    double h2 = g.Height(x0 + i + 1, z0 + j, out double w2, out var run2); if (Math.Abs(h2 - h) > wall) { wall = Math.Abs(h2 - h); steepest = (x0 + i, z0 + j); } if (under && h2 < w2) { float by = Math.Abs(run.speed - run2.speed); leap = Math.Max(leap, by); if (by > .3f) jump++; }
                    if (under && h > .4) { if (double.IsNaN(w2) && h2 > 0) { spill++; Note(3, x0 + i, z0 + j, h, water); } else if (Math.Abs(w2 - water) > .8 && Math.Max(run.speed, run2.speed) < .85) { step++; Note(3, x0 + i, z0 + j, h, water); } }
                }
            var right = g.Key(tx + 1, tz); var r = g.Build(right.x, right.z); for (int k = 0; k < side; k++) { float a = t.Water[k * side + side - 1], b = right.turned ? r.Water[(side - 1 - k) * side + side - 1] : r.Water[k * side]; if (a != b && !(float.IsNaN(a) && float.IsNaN(b))) torn++; }
        }
        if (Environment.GetEnvironmentVariable("HYDRO") != null) Console.WriteLine($"   {streams} stream and {lakes} lake cells; {tiles.Count} tiles, {wet} wet metres, holes {hole}, air {air} (to {highest:0.00} m), spill {spill}, steps {step}, speed changes by {leap:0.00}, steepest metre {wall:0.0} at {steepest}");
        say(torn == 0, $"water meets across tiles ({torn} samples do not)"); say(spill * 5000 <= wet, $"water stands inside its banks ({spill} of {wet} metres do not)"); say(step == 0, $"water has no steps ({step} of {wet} metres)");
        say(jump == 0, $"the speed of water changes gradually ({jump} metres jump, by up to {leap:0.00})"); // the bed is painted by it; a fall calms by at most .27 a metre
        // the mesh has a point every 4 m, so it cuts the corners of falls a little
        say(hole * 100 <= wet, $"the water's mesh covers the water ({hole} of {wet} metres do not)"); say(air * 200 <= wet, $"no water stands over dry ground ({air} metres, up to {highest:0.00} m)");
    }
}

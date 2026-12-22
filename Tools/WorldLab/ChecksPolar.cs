using System; using System.Collections.Generic; using UnityEngine; using Primal.Planet; using Primal.WorldGen;

/// <summary>Frozen surfaces: the plan, the water's ice and the ground at one metre tell the same story.</summary>
static class ChecksPolar
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int melted = 0, wrong = 0, sea = 0, seaOff = 0, fresh = 0, freshOff = 0, land = 0, landOff = 0, warm = 0; double far = 0;
        for (int i = 0; i < p.Cells; i++)
        {
            var c = (Surface)p.cover[i]; bool water = p.water[i] != WorldPlan.Dry, atSea = c == Surface.SeaIce || c == Surface.IceShelf;
            if (p.IsSea(i) ? !atSea && c != Surface.Ground : atSea || (c == Surface.FrozenWater) != (water && p.temperature[i] <= 52)) wrong++;
            if (p.IsSea(i) != p.lift[i] < 0) wrong++;
            if (!p.IsSea(i) && c != Surface.Ground && p.temperature[i] > 110) { warm++; var a = p.Centre(i); var b = p.Centre(p.start); far = Math.Max(far, p.Distance(a.x, a.z, b.x, b.z)); }
            if (i % 7 != 0) continue; var (x, z) = p.Centre(i); double h = g.Height(x, z, out double level);
            if (p.IsSea(i)) { if (h < 0) { sea++; if (g.Frozen(x, z, double.NaN) > 0 != atSea) { seaOff++; if (atSea) melted++; } } }
            else if (water && h < level) { fresh++; if (g.Frozen(x, z, level) > 0 != (c == Surface.FrozenWater)) freshOff++; }
            else if (!water && h >= 0) { land++; var s = g.FrozenGround(x, z, h, out float amount); if (amount < 0 || amount > 1 || (amount == 0) != (s == Surface.Ground)) wrong++; if (s != c) landOff++; }
        }
        say(wrong == 0, $"cover fits land, sea and water ({wrong} cells do not)"); say(warm == 0, $"nothing is frozen where it is mild ({warm} cells, up to {far:0} m from the start)");
        // borders wander on purpose, so a few cells near them may differ
        say(seaOff <= sea * .06, $"sea ice lies where the plan says ({seaOff} of {sea} differ, {melted} of them open)"); say(freshOff <= Math.Max(3, fresh * .1), $"fresh ice lies where the plan says ({freshOff} of {fresh} differ)");
        say(landOff <= land * .1, $"frozen ground lies where the plan says ({landOff} of {land} differ)");
        Sheets(p, g, say); Caps(p, say);
    }

    /// <summary>No cap is a plain disc: its edge is much longer than a circle's round the same area, and open ground or rock shows within the ice.</summary>
    static void Caps(WorldPlan p, Action<bool, string> say)
    {
        foreach (int side in new[] { -1, 1 })
        {
            bool Icy(int i) => p.cover[i] >= (byte)Surface.Snow && p.cover[i] <= (byte)Surface.FrozenWater; int all = 0, edge = 0, cold = 0, bare = 0;
            for (int i = 0; i < p.Cells; i++)
            {
                if (p.dirZ[i] * side < .6) continue; if (!p.IsSea(i) && p.temperature[i] < 20) { cold++; if (!Icy(i)) bare++; }
                if (!Icy(i)) continue; all++; if (!Icy(p.Step(i, 1, 0))) edge++; if (!Icy(p.Step(i, -1, 0))) edge++; if (!Icy(p.Step(i, 0, 1))) edge++; if (!Icy(p.Step(i, 0, -1))) edge++;
            }
            if (all < 1000) continue; double round = edge / (4 * Math.Sqrt(4 * all / Math.PI)); // a disc on a grid has 4 diameters of edge
            say(round > 2.4, $"the {(side < 0 ? "south" : "north")} cap is no disc (edge {round:0.0} times a circle's, {100.0 * bare / Math.Max(1, cold):0}% of its coldest land bare)");
        }
    }

    /// <summary>The ice of tiles with frozen lakes, streams and shelves: no edge hangs over lower ground, and neighbours meet.</summary>
    static void Sheets(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        const int T = PlanetSurface.Tile; var tiles = new SortedDictionary<int, int>(); int per = T / WorldPlan.Cell, n = g.TilesAround; var done = new int[3];
        for (int i = 0; i < p.Cells; i++) { int t = i / p.N / per * n + i % p.N / per, kind = p.cover[i] == (byte)Surface.IceShelf ? 2 : p.cover[i] != (byte)Surface.FrozenWater ? 3 : p.IsLake(i) ? 0 : 1; if (kind < 3) tiles[t] = tiles.TryGetValue(t, out int was) ? Math.Min(was, kind) : kind; }
        int hung = 0, edges = 0, meet = 0, torn = 0, odd = 0, sheets = 0, holes = 0; double worst = 0; string where = "";
        // the same sheet lying half-turned holds the same places
        void Half(PlanetGround.IceSheet a, PlanetGround.IceSheet b)
        {
            if (b == null || a.Points.Count != b.Points.Count || a.Lips.Count != b.Lips.Count) { odd++; return; }
            double x = 0, z = 0, y = 0, up = 0; for (int k = 0; k < a.Points.Count; k++) { x += a.Points[k].x + b.Points[k].x - T; z += a.Points[k].z + b.Points[k].z - T; y += a.Points[k].y - b.Points[k].y; up += a.Normals[k].x + b.Normals[k].x; }
            if (Math.Abs(x) + Math.Abs(z) + Math.Abs(y) + Math.Abs(up) > .001 * a.Points.Count + .1) odd++;
        }
        foreach (var t in tiles)
        {
            if (done[t.Value]++ >= 25) continue; int tx = t.Key % n, tz = t.Key / n; var tile = g.Build(tx, tz);
            foreach (bool pack in new[] { false, true })
            {
                var s = g.Ice(tile, tx, tz, false, pack); if (s == null) continue; sheets++; Half(s, g.Ice(tile, tx, tz, true, pack)); if (s.Normals.Count != s.Points.Count || s.Shelf.Count != s.Points.Count) odd++;
                foreach (var v in s.Normals) if (!(Math.Abs(v.magnitude - 1) < .01f)) odd++;
                var walls = new HashSet<int>(); foreach (int l in s.Lips) for (int k = 0; k < 4; k++) walls.Add(l + k);
                var squares = new HashSet<int>(); var once = new Dictionary<(Vector3, Vector3), int>(); Vector3 Mm(Vector3 v) => new Vector3((float)Math.Round(v.x, 3), (float)Math.Round(v.y, 3), (float)Math.Round(v.z, 3)); void Edge(Vector3 a, Vector3 b) { a = Mm(a); b = Mm(b); if (a == b) return; var key = a.x < b.x || a.x == b.x && a.z < b.z ? (a, b) : (b, a); once.TryGetValue(key, out int c); once[key] = c + 1; }
                for (int k = 0; k < s.Faces.Count; k += 3)
                {
                    if (walls.Contains(s.Faces[k])) continue; Vector3 a = s.Points[s.Faces[k]], b = s.Points[s.Faces[k + 1]], c = s.Points[s.Faces[k + 2]]; Edge(a, b); Edge(b, c); Edge(c, a);
                    var m = (a + b + c) / 3; squares.Add((int)(m.z / 4) * 64 + (int)(m.x / 4));
                }
                if (!pack) for (int j = 0; j < 32; j++) for (int i = 0; i < 32; i++) { int k = j * PlanetGround.WaterSamples + i; if (tile.Open(i, j) && Math.Min(Math.Min(tile.Ice[k], tile.Ice[k + 1]), Math.Min(tile.Ice[k + 33], tile.Ice[k + 34])) > 0 && !squares.Contains(j * 64 + i)) holes++; }
                foreach (var e in once)
                {
                    if (e.Value != 1) continue; var (a, b) = e.Key; if (a.x == b.x && (a.x == 0 || a.x == T) || a.z == b.z && (a.z == 0 || a.z == T)) continue;
                    bool lip = false; float footA = 0, footB = 0; foreach (int l in s.Lips) { Vector3 c = Mm(s.Points[l]), d = Mm(s.Points[l + 1]); if (c == a && d == b) (lip, footA, footB) = (true, s.Points[l + 2].y, s.Points[l + 3].y); else if (c == b && d == a) (lip, footA, footB) = (true, s.Points[l + 3].y, s.Points[l + 2].y); }
                    edges++;
                    foreach (var top in new[] { a, b, (a + b) / 2 })
                    {
                        var v = top; if (lip) v.y = top == a ? footA : top == b ? footB : (footA + footB) / 2; // the edge has a side, so that is what must reach down
                        double x = tx * (double)T + v.x, z = tz * (double)T + v.z, on = g.Height(x, z, out double w); on = Math.Max(on, double.IsNaN(w) ? pack || on < 0 ? 0 : on : w);
                        if (v.y - on > worst) { worst = v.y - on; where = $"{x:0},{z:0}" + (pack ? " at sea" : ""); } if (v.y - on > PlanetGround.Hang + .02) { hung++; break; }
                    }
                }
                if (!pack || tx + 1 >= n) continue; var other = g.Ice(g.Build(tx + 1, tz), tx + 1, tz, false, true); if (other == null) continue; var there = new Dictionary<float, (float, Vector3)>(); var theirs = new HashSet<int>(); foreach (int l in other.Lips) for (int k = 0; k < 4; k++) theirs.Add(l + k);
                for (int k = 0; k < other.Points.Count; k++) if (other.Points[k].x == 0 && !theirs.Contains(k)) there[other.Points[k].z] = (other.Points[k].y, other.Normals[k]);
                for (int k = 0; k < s.Points.Count; k++) if (s.Points[k].x == T && !walls.Contains(k) && s.Points[k].z % 4 == 0 && there.TryGetValue(s.Points[k].z, out var o)) { meet++; if (Math.Abs(o.Item1 - s.Points[k].y) > .001 || (o.Item2 - s.Normals[k]).magnitude > .01) torn++; }
            }
        }
        say(hung == 0, $"no ice hangs over its bank ({hung} of {edges} edges of {sheets} sheets, worst {worst:0.00} m at {where})"); say(holes == 0, $"frozen creeks are covered whole ({holes} squares are not)");
        say(torn == 0 && odd == 0, $"ice meets across tiles ({torn} of {meet} points do not, {odd} odd normals)");
    }
}

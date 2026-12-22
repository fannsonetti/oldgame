using System; using Primal; using Primal.Planet; using Primal.WorldGen; using UnityEngine;

/// <summary>Every picture of an overworld planet shows the same place in the same colour, on the map, on the menu's globe and on the ground.</summary>
static class ChecksVisual
{
    const int Places = 500;

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        if (!p.Settings.Overworld) return;
        int stream = GenNoise.Stream(p.Seed, 1500), wide = 1024, high = PlanetMap.HeightFor(wide), rows = wide / 2, side = 700; const double pi = Math.PI;
        var map = PlanetMap.Mercator(p, PreviewMode.Natural, wide, high, out var mapCells); var sphere = PlanetMap.Sphere(p, wide);
        var north = PlanetMap.Globe(p, PreviewMode.Natural, side, 90, 0, out var northCells); var south = PlanetMap.Globe(p, PreviewMode.Natural, side, -90, 0, out var southCells);
        double equator = 2 * pi * p.Globe / wide; int misplaced = 0, tint = 0, tinted = 0, sphereOff = 0, groundOff = 0, falseSand = 0, falseWhite = 0, borders = 0; int broken = 0; double sum = 0, share = 0, found = 0;

        for (int n = 0; n < Places; n++)
        {
            int cell = (int)(GenNoise.Unit(stream, n, 1) * p.Cells); var at = p.Centre(cell); var d = p.Surface.Direction(at.x, at.z);
            // the map and the polar pages, by the same sums that place the player's marker
            var (u, v) = PlanetMap.ToMap(d.x, d.y, d.z); int pixel; int[] cells; Color32[] page; double metres;
            if (v > 0 && v < 1) { pixel = Math.Min(high - 1, (int)(v * high)) * wide + (int)(u * wide) % wide; cells = mapCells; page = map; metres = equator * Math.Sqrt(1 - d.z * d.z); }
            else { bool up = d.z > 0; pixel = (int)(((up ? -d.x : d.x) + 1) / 2 * side) * side + (int)((d.y + 1) / 2 * side); cells = up ? northCells : southCells; page = up ? north : south; metres = 2 * p.Globe / side; }
            var shown = p.Centre(cells[pixel]); double scale = p.Surface.GroundScale(at.x, at.z);
            if (p.Surface.Distance(at.x, at.z, shown.x, shown.z) > (metres * Math.Max(1, scale) + WorldPlan.Cell) * 1.1) misplaced++;

            int column = Math.Min(wide - 1, (int)((Math.Atan2(d.y, d.x) / (2 * pi) + .5) * wide)), row = Math.Min(rows - 1, (int)((Math.Asin(d.z) / pi + .5) * rows)); Color globe = sphere[row * wide + column];
            // the ground: its mean over what a pixel blends, two cells across
            var ground = Color.clear; int count = 0, land = 0, under = 0, sand = 0, white = 0; bool sandy = false, frozen = false;
            for (int b = -3; b <= 3; b++)
                for (int a = -3; a <= 3; a++)
                {
                    double x = at.x + a * 4, z = at.z + b * 4; var f = p.Surface.Fold(x, z); x = f.x; z = f.z; double bed = g.Height(x, z, out double water);
                    double ex = g.Height(x + 2, z, out _) - g.Height(x - 2, z, out _), ez = g.Height(x, z + 2, out _) - g.Height(x, z - 2, out _); var c = Palette.Place(g, x, z, bed, water, Math.Sqrt(ex * ex + ez * ez) / 4);
                    // snow over sandstone reaches .22 more red than blue at this brightness, sand of any kind .27
                    ground += c; count++; if (bed >= 0) land++; else if (g.Frozen(x, z, water) > 0) under++; if (c.r > .7f && c.r - c.b > .23f) sand++; if (c.b > .84f) white++;
                    int here = p.Index(x, z); for (int k = 0; k < 9; k++) { int j = p.Step(here, k % 3 - 1, k / 3 - 1); sandy |= p.coast[j] == (byte)Coast.Sand || p.region[j] == Biomes.Sand || p.region[j] == Biomes.Desert || p.region[j] == Biomes.Savanna || p.region[j] == Biomes.SaltFlat || p.rock[j] == (byte)Rock.Limestone; frozen |= p.cover[j] != 0 || p.region[j] == Biomes.Snow || p.ice[j] != 0 || p.coast[j] == (byte)Coast.Ice; }
                }
            ground /= count; if (sand > 0 && !sandy) falseSand++; if (white > 0 && !frozen) falseWhite++;
            if (land > 0 && land < count || Edge(p, cell)) { borders++; continue; } // half a pixel decides there what is seen
            float ice = Palette.Iced(p, cell); if (p.cover[cell] == (byte)Surface.SeaIce || ice > .02f && ice < 1) { broken++; share += ice; found += under / (double)count; continue; } // floes and leads are finer than a cell: only their share can be compared
            var plan = Color.clear; for (int k = 0; k < 9; k++) plan += Palette.Cell(p, p.Step(cell, k % 3 - 1, k / 3 - 1)) * ((k % 3 == 1 ? .6f : .2f) * (k / 3 == 1 ? .6f : .2f)); // the same stretch in cells
            double off = Far(ground, plan); sum += off; if (off > .09) groundOff++; if (Far(globe, ground) > .11) sphereOff++;
            // the map carries relief, which changes how light a colour is but not which colour it is
            if (cells[pixel] == cell) { tinted++; if (Hue(page[pixel], ground) > .075) tint++; }
        }
        int inner = Places - borders - broken;
        say(misplaced == 0, $"maps show every place where it is ({misplaced} of {Places} do not)");
        say(groundOff <= inner * .06, $"cells have the colour of their ground ({groundOff} of {inner} differ, mean difference {sum / Math.Max(1, inner):0.000})");
        say(sphereOff <= inner * .08, $"the menu's globe has the colour of the ground ({sphereOff} of {inner} differ)");
        say(tint <= tinted * .08, $"the map has the colour of the ground ({tint} of {tinted} differ)");
        say(broken < 25 || Math.Abs(share - found) < broken * .12, $"the edge of the pack has as much ice as the ground ({share / Math.Max(1, broken):0.00} against {found / Math.Max(1, broken):0.00} at {broken})");
        say(falseSand == 0, $"no sand where the plan has none ({falseSand})"); say(falseWhite == 0, $"no white where the plan has no snow or ice ({falseWhite})");

        double seam = 0; for (int k = 1; k < 10; k++) { var w = PlanetMap.FromMap(0, k / 10.0); var e = PlanetMap.FromMap(1, k / 10.0); seam = Math.Max(seam, Math.Abs(w.x - e.x) + Math.Abs(w.y - e.y) + Math.Abs(w.z - e.z)); }
        int torn = 0; for (int y = 0; y < high; y++) { var w = p.Centre(mapCells[y * wide]); var e = p.Centre(mapCells[y * wide + wide - 1]); if (p.Surface.Distance(w.x, w.z, e.x, e.z) > equator * 2.4 + WorldPlan.Cell * 2) torn++; }
        say(seam < 1e-9 && torn == 0, $"the map meets itself at 180 degrees ({torn} rows do not)");
    }

    static bool Edge(WorldPlan p, int i) { for (int k = 0; k < 25; k++) { int j = p.Step(i, k % 5 - 2, k / 5 - 2); if (p.IsSea(j) != p.IsSea(i) || p.IsLake(j) != p.IsLake(i)) return true; } return false; }
    static double Far(Color a, Color b) => (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)) / 3;
    static double Hue(Color a, Color b) { float s = Math.Max(.01f, a.r + a.g + a.b), t = Math.Max(.01f, b.r + b.g + b.b); return Math.Abs(a.r / s - b.r / t) + Math.Abs(a.g / s - b.g / t) + Math.Abs(a.b / s - b.b / t); }
}

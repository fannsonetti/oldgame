using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Primal.Planet;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Primal.EditorTools
{
    /// <summary>The fine ground against the plan it comes from, and flat local frames against the planet. Needs no scene.</summary>
    public static class PlanetGroundChecks
    {
        static int checks, failures; static StringBuilder report;
        static void Check(bool ok, string what) { checks++; if (!ok) failures++; report.AppendLine((ok ? "PASS " : "FAIL ") + what); }

        [MenuItem("PRIMAL/World/Check Planet Ground")]
        public static void Run()
        {
            checks = failures = 0; report = new StringBuilder();
            try { Tiles(); Ground(); Frames(); } catch (Exception e) { Check(false, "Finished without an exception: " + e); }
            report.AppendLine($"{checks} checks; failures: {failures}");
            Directory.CreateDirectory("Temp/PrimalValidation/Planet"); File.WriteAllText("Temp/PrimalValidation/Planet/ground.txt", report.ToString());
            if (failures == 0) Debug.Log("[Planet ground] " + checks + " checks; failures: 0"); else Debug.LogError("[Planet ground]\n" + report);
        }

        static WorldPlan Plan(int seed, int km2) { var s = WorldSettings.Planet(); s.sizeKm2 = km2; return WorldGenerator.Build(seed, s); }

        static void Tiles()
        {
            foreach (int km2 in new[] { 4, 128 })
            {
                var plan = Plan(3, km2); var ground = new PlanetGround(plan); int wide = ground.TilesAround, rows = wide / 2, edges = 0, torn = 0, same = 0, other = 0;
                // Every way to leave the stored half: over its south and north sides, and east round the planet.
                var pairs = new (int x, int z, int dx, int dz)[] { (1, 0, 0, -1), (wide / 2 + 2, 0, 0, -1), (3, rows - 1, 0, 1), (wide - 2, rows - 1, 0, 1), (wide - 1, 2, 1, 0), (0, rows / 2, -1, 0), (4, 3, 1, 0), (4, 3, 0, 1) };
                foreach (var q in pairs)
                {
                    var a = ground.Build(q.x, q.z).Placed(false); var key = ground.Key(q.x + q.dx, q.z + q.dz); var b = ground.Build(key.x, key.z).Placed(key.turned); const int n = PlanetGround.Samples - 1;
                    for (int k = 0; k <= n; k++)
                    {
                        float here = q.dx == 1 ? a[k, n] : q.dx == -1 ? a[k, 0] : q.dz == 1 ? a[n, k] : a[0, k], there = q.dx == 1 ? b[k, 0] : q.dx == -1 ? b[k, n] : q.dz == 1 ? b[0, k] : b[n, k];
                        edges++; if (here != there) torn++;
                    }
                }
                Check(torn == 0, $"{km2} km2: neighbouring tiles share their edges exactly, across folds too ({torn} of {edges} samples differ)");
                for (int k = 0; k < 200; k++)
                {
                    double x = (int)(GenNoise.Unit(1, k, 0) * wide * 128), z = (int)(GenNoise.Unit(1, k, 1) * rows * 128), t = wide * 128; double w;
                    if (ground.Height(x, z, out w) == ground.Height(t * 2 - x, -z, out w) && ground.Height(x, z, out w) == ground.Height(x - t, z + t, out w)) same++; else other++;
                }
                Check(other == 0, $"{km2} km2: every copy of a place has the same ground ({other} of {same + other} differ)");
            }
            var p = Plan(3, 4); var g = new PlanetGround(p); var first = g.Build(5, 4).Heights; var again = Task.Run(() => { g.Build(9, 2); return new PlanetGround(p).Build(5, 4).Heights; }).Result; bool equal = true;
            for (int i = 0; i < first.Length; i++) equal &= first[i] == again[i];
            Check(equal, "A tile is the same whatever was built before it, and on any thread");
        }

        static void Ground()
        {
            var plan = Plan(2, 16); var ground = new PlanetGround(plan); int wrong = 0, cells = 0, buried = 0, river = 0, spill = 0, wet = 0, far = 0; double steep = 0;
            for (int i = 0; i < plan.Cells; i += 3)
            {
                var (x, z) = plan.Centre(i); double h = ground.Height(x, z, out double water); cells++;
                if (plan.IsSea(i) != h < 0) wrong++;
                if (plan.river[i] != 0) { river++; if (double.IsNaN(water) || h >= water) buried++; }
                else if (plan.water[i] == WorldPlan.Dry && !plan.IsSea(i)) { if (Math.Abs(h - plan.Metres(i)) > 6) far++; }
            }
            Check(wrong * 200 < cells, $"Land and sea on the ground match the map ({wrong} of {cells} cells do not)");
            if (!plan.Settings.Overworld) Check(buried == 0 && river > 50, $"Rivers hold water ({buried} of {river} river cells are dry)");
            Check(far * 100 < cells, $"The ground follows the map ({far} of {cells} cells are more than 6 m off)");
            for (int k = 0; k < 60000; k++)
            {
                double x = GenNoise.Unit(8, k, 0) * plan.Surface.Period, z = GenNoise.Unit(8, k, 1) * plan.Surface.Half, h = ground.Height(x, z, out double water), h2 = ground.Height(x + 1, z, out double water2);
                steep = Math.Max(steep, Math.Abs(h2 - h));
                // Where fresh water ends, the ground must already stand above it.
                if (!double.IsNaN(water) && h < water - .02 && h > 0) { wet++; if (double.IsNaN(water2) && h2 > 0) spill++; }
            }
            Check(steep < 4, $"The ground has no walls or tears (steepest metre {steep:0.00} m)"); Check(spill == 0 && wet > 100, $"Fresh water stays inside its banks ({spill} of {wet} places do not)");
            var clock = Stopwatch.StartNew(); for (int k = 0; k < 20; k++) ground.Build(k % ground.TilesAround, k % (ground.TilesAround / 2)); double ms = clock.Elapsed.TotalMilliseconds / 20;
            Check(ms < 60, $"One tile takes {ms:0.0} ms of one background thread");
        }

        static void Frames()
        {
            var surface = new PlanetSurface(4); int t = surface.Period; double place = 0, heading = 0, move = 0; bool near = true;
            for (int k = 0; k < 3000; k++)
            {
                var frame = new PlanetFrame(surface, new Vector3(4096 * (k % 3), 0, 0)); frame.Centre((GenNoise.Unit(2, k, 0) - .5) * 4 * t, (GenNoise.Unit(2, k, 1) - .5) * 4 * t);
                var local = frame.Bay + new Vector3((float)(GenNoise.Unit(3, k, 0) - .5) * 1500, 12, (float)(GenNoise.Unit(3, k, 1) - .5) * 1500); float yaw = k % 360;
                var at = frame.Canonical(local, yaw); var back = frame.Local(at, local, out float yawBack);
                place = Math.Max(place, (back - local).magnitude); heading = Math.Max(heading, Mathf.Abs(Mathf.DeltaAngle(yaw, yawBack)));
                near &= at.x >= 0 && at.x < t && at.z >= 0 && at.z <= surface.Half;
                // Moving the origin must move everything by the same whole number of tiles and change no canonical position.
                var by = frame.Recentre(local); var after = frame.Canonical(local + by, yaw); move = Math.Max(move, surface.Distance(at.x, at.z, after.x, after.z) + Mathf.Abs(Mathf.DeltaAngle(at.yaw, after.yaw)));
                near &= (local + by - frame.Bay).magnitude < 100 && by.x % 128 == 0 && by.z % 128 == 0;
            }
            Check(place < .001, $"Local to planet and back returns the same place (worst {place * 1000:0.00} mm)"); Check(heading < .001, "and the same heading");
            Check(move < .001, $"Moving the origin changes nothing on the planet (worst {move * 1000:0.00} mm)"); Check(near, "Planet positions are canonical, and a moved origin is close by");
            var f = new PlanetFrame(surface, Vector3.zero); f.Centre(t / 4.0, t / 4.0); var v = new Vector3(1, 2, 3); int flips = 0;
            for (int d = 0; d <= t; d += 8) { var c = f.Canonical(new Vector3(0, 0, d), 0); if (Mathf.Abs(Mathf.DeltaAngle(c.yaw, 180)) < 1) flips++; }
            Check(flips > 0 && flips * 8 > t * .45 && flips * 8 < t * .55, $"Walking straight over a pole, the canonical heading turns round while the local one stays ({flips * 8} of {t} m)");
            Check(f.ToLocal(f.ToCanonical(v, Vector3.zero), f.Canonical(Vector3.zero, 0), Vector3.zero) == v, "Velocities convert both ways");
        }
    }
}

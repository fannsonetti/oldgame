using System;
using System.IO;
using System.Text;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>The flat looping plane against the sphere it stands for. Needs no scene.</summary>
    public static class PlanetSurfaceChecks
    {
        static int checks, failures; static StringBuilder report;
        static void Check(bool ok, string what) { checks++; if (!ok) failures++; report.AppendLine((ok ? "PASS " : "FAIL ") + what); }

        static double Gap((double x, double y, double z) a, (double x, double y, double z) b) =>
            Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));

        [MenuItem("PRIMAL/World/Check Planet Surface")]
        public static void Run()
        {
            checks = failures = 0; report = new StringBuilder();
            try { Sizes(); Folding(); Sphere(); Travel(); Images(); }
            catch (Exception e) { Check(false, "Finished without an exception: " + e); }
            report.AppendLine($"{checks} checks; failures: {failures}");
            Directory.CreateDirectory("Temp/PrimalValidation/Planet"); File.WriteAllText("Temp/PrimalValidation/Planet/surface.txt", report.ToString());
            if (failures == 0) Debug.Log("[Planet surface] " + checks + " checks; failures: 0"); else Debug.LogError("[Planet surface]\n" + report);
        }

        static void Sizes()
        {
            foreach (int km2 in new[] { 4, 16, 32, 64, 128 })
            {
                var p = new PlanetSurface(km2); double area = (double)p.Period * p.Period / 2e6;
                Check(p.Period % 256 == 0 && Math.Abs(area / km2 - 1) < .025, $"{km2} km2: period {p.Period} m gives {area:0.00} km2");
                Check(Math.Abs(4 * Math.PI * p.Radius * p.Radius / 1e6 - area) < 1e-6, $"{km2} km2: a globe of {p.Radius:0} m has the same area");
            }
        }

        static void Folding()
        {
            var p = new PlanetSurface(16); int t = p.Period; bool inside = true, again = true, same = true; double worst = 0;
            for (int k = 0; k < 4000; k++)
            {
                double x = (GenNoise.Unit(1, k, 0) - .5) * 6 * t, z = (GenNoise.Unit(1, k, 1) - .5) * 6 * t; var f = p.Fold(x, z);
                inside &= f.x >= 0 && f.x < t && f.z >= 0 && f.z <= p.Half;
                var g = p.Fold(f.x, f.z); again &= g.x == f.x && g.z == f.z && !g.turned;
                var slid = p.Fold(x + 2 * t, z - t); var turn = p.Fold(-x + t, -z + 3 * t);
                worst = Math.Max(worst, Math.Max(Gap(p.Direction(x, z), p.Direction(x + 2 * t, z - t)), Gap(p.Direction(x, z), p.Direction(-x + t, -z + 3 * t))));
                same &= slid.turned == f.turned && turn.turned != f.turned;
            }
            Check(inside, "Every place folds into one half period"); Check(again, "Folding twice changes nothing"); Check(same, "A slide keeps the heading and a half turn reverses it");
            Check(worst < 1e-9, $"Places that fold together are one place on the globe (worst {worst:0.0e0})");
        }

        static void Sphere()
        {
            var p = new PlanetSurface(16); int t = p.Period; double q = t / 4.0;
            Check(Gap(p.Direction(q, q), (1, 0, 0)) < 1e-12, "The front centre is latitude 0, longitude 0");
            Check(Gap(p.Direction(q, 2 * q), (0, 0, 1)) < 1e-12, "The north pole is ordinary ground a quarter period north of it");
            Check(Gap(p.Direction(q, 0), (0, 0, -1)) < 1e-12, "The south pole is a quarter period south of it");
            Check(Gap(p.Direction(2 * q, q), (0, 1, 0)) < 1e-12, "Longitude 90 E is a quarter period east of it");
            double unit = 0, round = 0, angle = 0, scale = 0, low = 9, high = 0, sum = 0; int cells = 0, near = 0;
            for (int iz = 0; iz < 100; iz++)
                for (int ix = 0; ix < 200; ix++)
                {
                    double x = (ix + .5) * t / 200, z = (iz + .5) * t / 200; var d = p.Direction(x, z); unit = Math.Max(unit, Math.Abs(Gap(d, (0, 0, 0)) - 1));
                    var back = p.Locate(d.x, d.y, d.z); round = Math.Max(round, p.Distance(x, z, back.x, back.z));
                    const double h = .25; var a = p.Direction(x - h, z); var b = p.Direction(x + h, z); var c = p.Direction(x, z - h); var e = p.Direction(x, z + h);
                    double ex = Gap(a, b), ez = Gap(c, e), dot = ((b.x - a.x) * (e.x - c.x) + (b.y - a.y) * (e.y - c.y) + (b.z - a.z) * (e.z - c.z)) / (ex * ez);
                    angle = Math.Max(angle, Math.Max(Math.Abs(dot), Math.Abs(ex / ez - 1)));
                    double k = p.GroundScale(x, z); scale = Math.Max(scale, Math.Abs(k * ex * p.Radius / (2 * h) - 1)); low = Math.Min(low, k); high = Math.Max(high, k); sum += 1 / (k * k); cells++;
                    if (k > 2 / 3.0 && k < 1.5) near++;
                }
            Check(unit < 1e-12, "Directions are unit vectors"); Check(round < .01, $"Locate undoes Direction (worst {round:0.0e0} m)");
            Check(angle < .003, $"Angles and shapes are kept (worst {angle:0.0000})"); Check(scale < .003, $"GroundScale is the true scale (worst {scale:0.0000})");
            Check(Math.Abs(sum / cells - 1) < .01, $"Areas add up ({sum / cells:0.0000})");
            Check(low > .67, $"No ground is squeezed below two thirds (least {low:0.000}, most {high:0.0}; {near * 100.0 / cells:0.0} % of the ground within 1.5x)");
            double pole = p.GroundScale(q, 2 * q); Check(Math.Abs(pole - .956) < .01, $"Ground at the pole has ordinary scale ({pole:0.000})");
        }

        static void Travel()
        {
            foreach (int km2 in new[] { 4, 128 })
            {
                var p = new PlanetSurface(km2); int t = p.Period; double q = t / 4.0, step = 1, east = 0, north = 0, top = -2, bottom = 2, level = 0; var start = p.Direction(q, q); var a = start; var b = start;
                for (int s = 1; s <= t; s++)
                {
                    var c = p.Direction(q + s * step, q); var d = p.Direction(q, q + s * step);
                    east = Math.Max(east, Gap(a, c)); north = Math.Max(north, Gap(b, d)); level = Math.Max(level, Math.Abs(c.z)); top = Math.Max(top, d.z); bottom = Math.Min(bottom, d.z); a = c; b = d;
                }
                Check(Gap(a, start) < 1e-9 && level < 1e-12, $"{km2} km2: {t} m due east along the equator comes back to the start");
                Check(Gap(b, start) < 1e-9 && top > .9999999 && bottom < -.9999999, $"{km2} km2: {t} m due north crosses both poles and comes back to the start");
                Check(east * p.Radius < 1.6 && north * p.Radius < 1.6, $"{km2} km2: no metre walked jumps on the globe (most {Math.Max(east, north) * p.Radius:0.00} m)");
            }
        }

        static void Images()
        {
            var p = new PlanetSurface(4); int t = p.Period; double worst = 0, far = 0; bool agrees = true;
            for (int k = 0; k < 4000; k++)
            {
                double x = GenNoise.Unit(5, k, 0) * t, z = GenNoise.Unit(5, k, 1) * p.Half, ax = (GenNoise.Unit(6, k, 0) - .5) * 4 * t, az = (GenNoise.Unit(6, k, 1) - .5) * 4 * t;
                var n = p.Nearest(ax, az, x, z); double d = Math.Sqrt((n.x - ax) * (n.x - ax) + (n.z - az) * (n.z - az)), best = 1e9;
                for (int i = -3; i <= 3; i++) for (int j = -3; j <= 3; j++) foreach (int s in new[] { 1, -1 })
                        best = Math.Min(best, Math.Sqrt(Math.Pow(s * x + i * t - ax, 2) + Math.Pow(s * z + j * t - az, 2)));
                worst = Math.Max(worst, Math.Abs(d - best)); far = Math.Max(far, d);
                agrees &= Gap(p.Direction(n.x, n.z), p.Direction(x, z)) < 1e-9 && Math.Abs(p.Distance(ax, az, x, z) - d) < 1e-9;
            }
            Check(worst < 1e-9, $"Nearest finds the closest copy of a place (worst {worst:0.0e0} m off)"); Check(agrees, "That copy is the same place");
            Check(far <= t * .7072, $"Nothing is further than two opposite fold points are ({far:0} m of {t * .7071:0})");
        }
    }
}

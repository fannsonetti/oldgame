using System; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.IO; using System.Linq; using System.Threading.Tasks;
using Primal; using Primal.Planet; using Primal.WorldGen; using UnityEngine;

static partial class Program
{
    // ------------------------------------------------------------------ worlds made before the overhaul
    static int Baseline()
    {
        var file = Get("file", "baseline.txt"); var lines = new List<string>(); var jobs = new List<(string name, int seed, WorldSettings s)>();
        foreach (int km in new[] { 4, 16, 64 }) foreach (int seed in new[] { 1, 7, -912 })
        {
            var planet = WorldSettings.Planet(); planet.sizeKm2 = km; planet.generator = 1; var square = WorldSettings.Procedural(); square.sizeKm2 = km; square.generator = 1;
            var r0 = WorldSettings.ProceduralPlanet(); r0.sizeKm2 = km; r0.environmentRevision = 0; var r1 = r0.Copy(); r1.environmentRevision = 1;
            jobs.Add(("planet", seed, planet)); jobs.Add(("square", seed, square)); jobs.Add(("rev0", seed, r0)); jobs.Add(("rev1", seed, r1));
        }
        foreach (var j in jobs)
        {
            var p = WorldGenerator.Build(j.seed, j.s); ulong h = 1469598103934665603;
            if (p.Surface != null) { var g = new PlanetGround(p); int n = g.TilesAround; for (int k = 0; k < 6; k++) { var t = g.Build((k * 7 + 1) % n, (k * 5 + 2) % (n / 2)); foreach (float f in t.Heights) h = (h ^ (uint)BitConverter.SingleToInt32Bits(f)) * 1099511628211; foreach (var c in t.Control) foreach (var v in c) h = (h ^ (uint)(v.r | v.g << 8 | v.b << 16 | v.a << 24)) * 1099511628211; foreach (float f in t.Ice) h = (h ^ (uint)BitConverter.SingleToInt32Bits(f)) * 1099511628211; } }
            lines.Add($"{j.name} {j.s.sizeKm2}km2 seed {j.seed}: {p.Checksum:x16} {h:x16}");
        }
        if (Get("write", "0") == "1") { File.WriteAllLines(file, lines); Console.WriteLine("Wrote " + lines.Count + " lines to " + file); return 0; }
        var old = File.ReadAllLines(file); int bad = 0; for (int k = 0; k < Math.Max(old.Length, lines.Count); k++) if (k >= old.Length || k >= lines.Count || old[k] != lines[k]) { bad++; Console.WriteLine("CHANGED " + (k < lines.Count ? lines[k] : "missing")); }
        Console.WriteLine($"{(bad == 0 ? "PASS" : "FAIL")} old worlds: {lines.Count - bad} of {lines.Count} unchanged"); return bad == 0 ? 0 : 1;
    }
}

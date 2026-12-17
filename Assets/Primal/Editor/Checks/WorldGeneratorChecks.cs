using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Checks of the procedural world generator that need no scene. Results: Temp/PrimalValidation/WorldGen/results.txt.</summary>
    public static class WorldGeneratorChecks
    {
        public const string Folder = "Temp/PrimalValidation/WorldGen";
        static readonly List<string> results = new List<string>();

        static void Check(bool ok, string label) => results.Add((ok ? "PASS " : "FAIL ") + label);

        [MenuItem("PRIMAL/World/Check World Generator")]
        public static void Run()
        {
            results.Clear();
            foreach (var group in new Action[] { Settings, Noise })
            {
                try { group(); }
                catch (Exception e) { Check(false, group.Method.Name + " threw " + e); }
            }
            Directory.CreateDirectory(Folder); File.WriteAllLines(Folder + "/results.txt", results);
            int failures = results.Count(r => r.StartsWith("FAIL"));
            string summary = $"[World generator checks] {results.Count} checks; failures: {failures}";
            if (failures == 0) Debug.Log(summary);
            else Debug.LogError(summary + "\n" + string.Join("\n", results.Where(r => r.StartsWith("FAIL"))));
        }

        static void Settings()
        {
            var old = JsonUtility.FromJson<SaveData>("{\"id\":\"x\",\"seed\":\"7\",\"version\":6}");
            Check(old.world != null && old.world.mode == WorldMode.Preset, "A save without settings is the preset map");
            var s = WorldSettings.Procedural(); s.sizeKm2 = 37; s.sea = 61;
            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { world = s }));
            Check(back.world.Same(s), "Settings survive saving");
            Check(!WorldSettings.Procedural().Same(s), "Different settings are told apart");
            Check(WorldSettings.Procedural().Side == 4032, "16 km2 is 4032 m");
            var wild = new WorldSettings { mode = WorldMode.Procedural, sizeKm2 = 900, sea = -5, vegetation = 0 }.Clamped();
            Check(wild.sizeKm2 == 64 && wild.sea == 15 && wild.vegetation == 25 && wild.Side == 8000, "Out-of-range settings are clamped");
            Check(SaveSystem.SeedToInt("-12") == -12 && SaveSystem.SeedToInt("0") == 0, "Numeric seeds are used as they are");
            Check(SaveSystem.SeedToInt("ab") == (23 * 31 + 'a') * 31 + 'b', "Word seeds keep their formula");
            Check(SaveSystem.SeedToInt("99999999999") != SaveSystem.SeedToInt("99999999998"), "Seeds too long for a number still differ");
            var made = SaveSystem.Create("Seed check (temporary)", " 42 ", 1);
            try { Check(made.seed == "42" && made.world.mode == WorldMode.Preset, "Seeds are trimmed, and worlds are preset unless asked"); }
            finally { SaveSystem.Delete(made); }
        }

        static void Noise()
        {
            Check(GenNoise.Hash(1, 2, 3) == 41063746u, "The hash has not changed: " + GenNoise.Hash(1, 2, 3) + "u");
            Check(GenNoise.Stream(9, 1) != GenNoise.Stream(9, 2) && GenNoise.Stream(9, 1) != GenNoise.Stream(8, 1), "Streams are separate");
            double sum = 0, least = 9, most = -9, leastRidge = 9, mostRidge = -9; int count = 0;
            for (int x = 0; x < 400; x++)
                for (int z = 0; z < 250; z++)
                {
                    double v = GenNoise.Fbm(5, x * .37, z * .37, 5), r = GenNoise.Ridged(5, x * .37, z * .37, 4);
                    sum += v; count++; least = Math.Min(least, v); most = Math.Max(most, v);
                    leastRidge = Math.Min(leastRidge, r); mostRidge = Math.Max(mostRidge, r);
                }
            Check(least >= -1 && most <= 1 && most > .4 && least < -.4, $"Layered noise stays in -1..1 and uses it ({least:0.00}..{most:0.00})");
            Check(Math.Abs(sum / count) < .05, $"Layered noise is centred ({sum / count:0.000})");
            Check(leastRidge >= 0 && mostRidge <= 1 && mostRidge > .8, $"Ridged noise stays in 0..1 and has crests ({leastRidge:0.00}..{mostRidge:0.00})");
            double jump = 0;
            foreach (double x in new[] { -1, -.5, 0, .25, 1, 7 })
                for (int i = 0; i < 50; i++)
                    jump = Math.Max(jump, Math.Abs(GenNoise.Gradient(3, x + 5e-7, i * .23 - 4) - GenNoise.Gradient(3, x - 5e-7, i * .23 - 4)));
            Check(jump < 1e-4, $"Noise has no seams ({jump:e1})");
            bool unit = true; for (int i = -500; i < 500; i++) { double u = GenNoise.Unit(4, i, -i * 3); unit &= u >= 0 && u < 1; }
            Check(unit, "Unit values are 0..1");
        }

    }
}

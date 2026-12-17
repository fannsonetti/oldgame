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
            foreach (var group in new Action[] { Settings })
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
    }
}

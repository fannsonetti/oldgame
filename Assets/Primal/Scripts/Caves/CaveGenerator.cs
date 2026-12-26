using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    public sealed class CaveGenerationResult
    {
        public bool Ok;
        public int Seed;
        public int CaveIndex;
        public int Attempts;
        public CaveSizeSettings Size;
        public CavePlan Plan;
        public CaveLayout Layout;
        public CaveValidationReport Report;
        /// <summary>Why each failed attempt failed.</summary>
        public readonly List<string> Failures = new List<string>();
    }

    /// <summary>
    /// Entry point: plan, build, set heights, validate. The same world seed, cave number and size always give the same cave. Every
    /// attempt draws from its own random stream.
    /// </summary>
    public static class CaveGenerator
    {
        public const int DefaultAttempts = 200;
        const int CaveSalt = 0x0CA7E, HeightSalt = 0x5107E000;

        static readonly CaveLoopFitter Fitter = new CaveLoopFitter(CaveModuleLibrary.Default);

        /// <param name="caveIndex">Tells the caves of one world apart.</param>
        public static CaveGenerationResult Generate(int worldSeed, CaveSizeSettings size, int caveIndex = 0, int maxAttempts = DefaultAttempts)
        {
            var library = CaveModuleLibrary.Default;
            var result = new CaveGenerationResult { Seed = worldSeed, CaveIndex = caveIndex, Size = size };

            while (result.Attempts < maxAttempts)
            {
                var rng = new CaveRandom(CaveRandom.Derive(worldSeed, result.Attempts++, CaveSalt + caveIndex));
                var plan = CaveTopologyPlanner.Plan(rng, size);
                if (plan == null) { result.Failures.Add("no plan"); continue; }

                var assembler = new CaveAssembler(library, Fitter, rng, plan, size);
                var layout = assembler.Run();
                if (layout == null) { result.Failures.Add(assembler.Failure); continue; }

                // Its own stream, so a change to the heights leaves the plan view as it was.
                CaveHeights.Apply(layout, new CaveRandom(CaveRandom.Derive(worldSeed, result.Attempts - 1, HeightSalt + caveIndex)), size.MaxSlope);

                var report = CaveValidator.Validate(layout, plan, size);
                if (!report.Ok) { result.Failures.Add("invalid: " + report.Errors[0]); continue; }

                result.Ok = true;
                result.Plan = plan;
                result.Layout = layout;
                result.Report = report;
                return result;
            }
            return result;
        }

        /// <summary>A hash of everything that was placed, to the millimetre. Equal caves have equal fingerprints.</summary>
        public static ulong Fingerprint(CaveLayout layout)
        {
            ulong hash = 14695981039346656037UL;
            void Mix(long value) { unchecked { hash = (hash ^ (ulong)value) * 1099511628211UL; } }
            foreach (var m in layout.Modules)
            {
                foreach (char c in m.Def.Id) Mix(c);
                foreach (var p in m.Outline) { Mix((long)Math.Round(p.X * 1000.0)); Mix((long)Math.Round(p.Y * 1000.0)); }
                foreach (double y in m.Floor) Mix((long)Math.Round(y * 1000.0));
            }
            foreach (var l in layout.Links) { Mix(l.ModuleA); Mix(l.SocketA); Mix(l.ModuleB); Mix(l.SocketB); }
            return hash;
        }
    }
}

using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Every predefined cave module. Rooms come from <see cref="CaveRoomShapes"/>, passages are listed here. All of them
    /// share three socket widths, so any two openings of the same width can join at any rotation. A passage works in
    /// both directions.
    /// </summary>
    public sealed class CaveModuleLibrary
    {
        public static readonly CaveModuleLibrary Default = new CaveModuleLibrary();

        public readonly List<CaveModuleDef> All = new List<CaveModuleDef>();
        public readonly List<CaveModuleDef> Passages = new List<CaveModuleDef>();
        public readonly List<CaveModuleDef> Chambers = new List<CaveModuleDef>();
        public readonly List<CaveModuleDef> Junctions = new List<CaveModuleDef>();
        public readonly List<CaveModuleDef> DeadEnds = new List<CaveModuleDef>();

        CaveModuleLibrary()
        {
            const CaveWidth N = CaveWidth.Narrow, M = CaveWidth.Medium, W = CaveWidth.Wide;

            // Steps are (length, turn before it). Positive turns go right.
            Passage("passage_med_straight", M, M, 3.0, 1.0, new[] { (2.6, 0.0), (3.4, 4.0) }, 0.2);
            Passage("passage_med_sway", M, M, 3.0, 2.0, new[] { (2.0, 0.0), (2.2, 16.0), (2.4, -19.0) }, 0.15, -0.1);
            Passage("passage_med_bend30_r", M, M, 3.0, 2.0, new[] { (2.3, 0.0), (2.6, 17.0), (2.1, 13.0) }, 0.1, 0.2);
            Passage("passage_med_bend30_l", M, M, 2.8, 2.0, new[] { (2.6, 0.0), (2.2, -12.0), (2.5, -18.0) }, 0.2, 0.05);
            Passage("passage_med_bend50_r", M, M, 3.2, 1.5, new[] { (2.2, 0.0), (2.0, 21.0), (2.4, 29.0) }, 0.1, 0.15);
            Passage("passage_med_bend50_l", M, M, 3.0, 1.5, new[] { (2.4, 0.0), (2.1, -27.0), (2.2, -23.0) }, 0.05, 0.2);
            Passage("passage_med_sweep70_r", M, M, 3.0, 1.0, new[] { (2.2, 0.0), (2.0, 24.0), (2.1, 22.0), (2.3, 24.0) }, 0.1, 0.2, 0.05);
            Passage("passage_med_sweep70_l", M, M, 3.2, 1.0, new[] { (2.1, 0.0), (2.2, -20.0), (2.0, -26.0), (2.2, -24.0) }, 0.15, 0.05, 0.2);
            Passage("passage_med_jog", M, M, 2.8, 1.5, new[] { (2.0, 0.0), (2.3, 33.0), (2.6, -28.0) }, 0.05, 0.15);
            Passage("passage_narrow_straight", N, N, 2.5, 1.0, new[] { (2.4, 0.0), (2.8, -6.0) }, -0.1);
            Passage("passage_narrow_diag_r", N, N, 2.5, 1.0, new[] { (2.2, 0.0), (2.0, 22.0), (2.1, 15.0) }, 0.05, 0.1);
            Passage("passage_narrow_diag_l", N, N, 2.6, 1.0, new[] { (2.0, 0.0), (2.3, -18.0), (2.0, -21.0) }, 0.1, 0.0);
            Passage("passage_wide_straight", W, W, 3.6, 1.0, new[] { (3.1, 0.0), (3.3, -7.0) }, 0.25);
            Passage("passage_wide_bend", W, W, 3.8, 1.0, new[] { (2.8, 0.0), (2.6, 18.0), (2.9, 16.0) }, 0.2, 0.1);
            Passage("taper_med_narrow", M, N, 2.8, 0.6, new[] { (2.5, 0.0), (2.7, 9.0) }, 0.1);
            Passage("taper_med_narrow_bend", M, N, 2.8, 0.6, new[] { (2.2, 0.0), (2.2, -19.0), (2.0, -14.0) }, 0.1, 0.0);
            Passage("taper_med_wide", M, W, 3.4, 0.6, new[] { (2.7, 0.0), (3.0, -8.0) }, 0.15);
            Passage("taper_med_wide_bend", M, W, 3.4, 0.6, new[] { (2.4, 0.0), (2.4, 20.0), (2.6, 12.0) }, 0.1, 0.15);

            foreach (var room in CaveRoomShapes.All()) Add(room);
        }

        void Passage(string id, CaveWidth from, CaveWidth to, double height, double weight,
            (double Length, double Turn)[] steps, params double[] wobble)
        {
            Add(new CaveCorridor(id, from, to, height, weight, steps, wobble).Build());
        }

        void Add(CaveModuleDef def)
        {
            var problems = CaveOutline.Problems(def);
            problems.AddRange(CaveOres.Problems(def));
            if (problems.Count > 0) throw new InvalidOperationException("Cave module " + def.Id + " is invalid: " + string.Join("; ", problems));
            All.Add(def);
            Kind(def.Kind).Add(def);
        }

        public List<CaveModuleDef> Kind(CaveModuleKind kind)
        {
            switch (kind)
            {
                case CaveModuleKind.Passage: return Passages;
                case CaveModuleKind.Chamber: return Chambers;
                case CaveModuleKind.Junction: return Junctions;
                default: return DeadEnds;
            }
        }
    }
}

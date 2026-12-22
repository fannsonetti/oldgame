using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>
    /// The order in which an overworld planet (<see cref="WorldSettings.Overworld"/>) is made. Each stage reads what earlier ones wrote and
    /// writes only its own fields, listed in docs/superpowers/specs/2026-12-21-overworld-contracts.md. Older worlds never come here.
    /// </summary>
    static class OverworldStages
    {
        public static void Run(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            p.rock = new byte[p.Cells]; p.landform = new byte[p.Cells]; p.cover = new byte[p.Cells]; p.coast = new byte[p.Cells]; p.wetness = new byte[p.Cells]; p.canopy = new byte[p.Cells];
            ContinentStage.Run(p, cancel);        // lift, shore
            TerrainStage.Run(p, cancel);          // height, rock, landform
            ClimateFieldStage.Run(p, cancel);     // temperature, rain
            PolarStage.Shape(p, cancel);          // height of ice sheets
            HydrologyStage.Run(p, cancel);        // down, flow, water, river, wetness; carves height
            ClimateFieldStage.Dampen(p, cancel);  // moisture
            GeologyStage.Run(p, cancel);          // rock, by climate
            PolarStage.Cover(p, cancel);          // cover, ice
            EcologyStage.Run(p, rules, cancel);   // region, coast, start
            MarineStage.Run(p, cancel);           // marine
            EcologyStage.Grow(p, cancel);         // canopy
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    using Kind = Primal.WorldGen.PlantKind;

    /// <summary>Bedrock that breaks through an overworld planet's ground: <see cref="Primal.Planet.OutcropField"/>'s rocks as ordinary boulders, sunk into the ground.</summary>
    public sealed partial class WorldScatter
    {
        /// <summary>Numbers kept for a chunk's outcrops (it has at most 40), in the ids of a map's zones, which planets do not have.</summary>
        const int OutcropSlots = 64;

        void AddOutcrops(Cell c, int chunk, List<Item> items)
        {
            for (int n = 0; n < outcrops.Count && n < OutcropSlots; n++)
            {
                var r = outcrops[n]; Spot(c, (float)((r.x - c.cx) / Chunk), (float)((r.z - c.cz) / Chunk), out float x, out float z, out _, out _);
                items.Add(new Item { id = ZoneIdBase + chunk * OutcropSlots + n, kind = Kind.Rock, variant = r.slot, scale = r.size, yaw = Turn(c, r.yaw), at = new Vector3(x, Height(x, z) - r.sink, z) });
            }
        }
    }
}

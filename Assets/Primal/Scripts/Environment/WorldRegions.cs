using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Which biome region each part of the world belongs to, as geography rather than paint: a 1024 x 1024 grid over the terrain
    /// baked from the world blueprint (PrimalWorldGenerator.BakeRegions, Resources/World/Regions.bytes). A riverbed or cliff
    /// inside the grassland is still grassland here. The map's fog of war counts exploration per region, and the Early Access
    /// frontier encloses the developed ones.
    /// </summary>
    public static class WorldRegions
    {
        public const int Res = 1024;
        /// <summary>Region ids are Primal.Biomes layer indices, plus these. The alpine plateau uses Biomes.Snow, the volcanic island Biomes.Volcanic.</summary>
        public const byte Sea = 255, Archipelago = 254;

        /// <summary>Regions the Early Access build has finished. The frontier wall encloses them; add a biome here once it is developed.</summary>
        public static readonly HashSet<int> Developed = new HashSet<int> { Biomes.Grassland };

        static byte[] map;
        /// <summary>The baked grid, row-major from the terrain's south-west corner; null if it has not been baked.</summary>
        public static byte[] Map
        {
            get
            {
                if (map == null) { var asset = Resources.Load<TextAsset>("World/Regions"); if (asset && asset.bytes.Length == Res * Res) map = asset.bytes; }
                return map;
            }
        }

        /// <summary>Grid cell under a world position, clamped to the terrain.</summary>
        public static int Cell(Terrain terrain, Vector3 world)
        {
            var size = terrain.terrainData.size; var local = world - terrain.transform.position;
            int i = Mathf.Clamp((int)(local.x / size.x * Res), 0, Res - 1), j = Mathf.Clamp((int)(local.z / size.z * Res), 0, Res - 1);
            return j * Res + i;
        }

        public static byte At(Terrain terrain, Vector3 world) => Map != null ? Map[Cell(terrain, world)] : Sea;

        public static bool IsDeveloped(int region) => Developed.Contains(region);

        public static string Name(int region) =>
            region == Sea ? "Sea" : region == Archipelago ? "Archipelago" : region == Biomes.Snow ? "Alpine Plateau" : region == Biomes.Volcanic ? "Volcanic Island"
            : region < Biomes.Count ? Biomes.All[region].name : "Unknown";
    }
}

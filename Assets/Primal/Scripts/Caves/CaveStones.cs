using UnityEngine;

namespace Primal.Caves
{
    /// <summary>What a cave is made of: the host rocks of the ore deposits. Ores by stone are listed in the cave design note.</summary>
    public enum CaveStone { GreyStone, Sandstone, Basalt, Limestone, CoalShale, Tuff }

    /// <summary>
    /// The materials of each stone, for the two parts of a <see cref="CaveRock"/> mesh: its sides, and its floors and roofs.
    /// The mesh is the same for every stone, so a cave changes stone by changing its materials.
    /// </summary>
    public static class CaveStones
    {
        /// <summary>The stone of caves whose mouth lies in a biome (an index into <see cref="Biomes.All"/>). Dry land, limestone and volcanic land
        /// have the stone of the boulders that lie on them. Every stone has a biome that planets do have.</summary>
        public static CaveStone In(int biome)
        {
            switch (biome)
            {
                case Biomes.Desert: case Biomes.Badlands: case Biomes.Savanna: case Biomes.DrySoil: case Biomes.Sand: case Biomes.SaltFlat: return CaveStone.Sandstone;
                case Biomes.Limestone: case Biomes.Woodland: return CaveStone.Limestone;
                case Biomes.Volcanic: case Biomes.Tundra: return CaveStone.Basalt;
                case Biomes.Swamp: return CaveStone.CoalShale;
                case Biomes.Ash: case Biomes.Rainforest: return CaveStone.Tuff;
                default: return CaveStone.GreyStone; // grassland, taiga, snow and mountains
            }
        }

        static readonly string[] names = { "Grey Stone Cave", "Sandstone Cave", "Basalt Cave", "Limestone Cave", "Coal Shale Cave", "Tuff Cave" };
        /// <summary>What a cave of a stone is called: "Sandstone Cave".</summary>
        public static string CaveName(CaveStone stone) => names[(int)stone];

        public static Material[] Of(CaveStone stone)
        {
            var sides = Resources.Load<Material>("Caves/" + stone);
            // Stones with layers have a second material, because layers only show from the side.
            var level = Resources.Load<Material>("Caves/" + stone + "Level");
            return new[] { sides, level != null ? level : sides };
        }
    }
}

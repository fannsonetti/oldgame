using UnityEngine;

namespace Primal
{
    /// <summary>
    /// The Blender-modelled trees, stumps, rocks and cacti (Resources/Vegetation/Environment/Prefabs, see Modeling/World/Environment/ENVIRONMENT_MODELS.md)
    /// as the scatter's variant slots, and which species grows in which biome. A scatter kind's variant number is an index into
    /// <see cref="Slots"/>; the authored scatter prefabs (World/ScatterPrefabs/Kind_N) and WorldScatter's prototypes use the same order.
    /// </summary>
    public static class EnvironmentModels
    {
        public static readonly string[] Pine = { "Spruce_01", "Spruce_01", "Spruce_01", "Pine_01", "Pine_01", "Pine_01", "MountainPine_A", "MountainPine_B" };
        public static readonly string[] Broadleaf = { "Oak_01", "Oak_01", "Beech_01", "Birch_01", "Birch_01", "Birch_01", "Willow_A", "Willow_B", "Palm_A", "Palm_B" };
        public static readonly string[] Tall = { "Cypress_A", "Cypress_B", "Emergent_A", "Emergent_B", "Emergent_C" };
        public static readonly string[] Acacia = { "Acacia_A", "Acacia_B", "Acacia_C", "Baobab_A", "Baobab_B" };
        public static readonly string[] Dead = { "DeadTree_A", "DeadTree_B", "DeadTree_C", "CharredTree_A", "CharredTree_B" };
        // everyday stumps first, then common, occasional, rare (Stump_Portable is a seat, not scatter)
        public static readonly string[] Stump = { "Stump_E", "Stump_F", "Stump_G", "Stump_H", "Stump_A", "Stump_K", "Stump_I", "Stump_J", "Stump_B", "Stump_C", "Stump_D" };
        public static readonly string[] Rock = { "Boulder_A", "Boulder_B", "Boulder_C", "Boulder_D", "Boulder_E", "Boulder_Large_A", "Boulder_Large_B", "Boulder_Large_C",
            "Sandstone_A", "Sandstone_B", "Limestone_A", "Limestone_B", "Basalt_A", "Basalt_B" };
        public static readonly string[] Cactus = { "Saguaro_A", "Saguaro_B", "Saguaro_C", "Saguaro_D", "BarrelCactus_A", "BarrelCactus_B", "PricklyPear_A", "PricklyPear_B", "OrganPipe_A" };

        // the sea floor of overworld planets: Resources/NewWorldArt, see MarineTexture
        public static readonly string[] Kelp = { "Kelp_Short", "Kelp_Medium", "Kelp_Tall", "Kelp_Giant" };
        public static readonly string[] Seagrass = { "Seagrass_ShortSparse", "Seagrass_ShortDense", "Seagrass_TallNarrow", "Seagrass_TallBroad" };
        public static readonly string[] Seaweed = { "Seaweed_Bladderwrack", "Seaweed_Ribbon", "Seaweed_Branching", "RedAlgae_Branching", "RedAlgae_Leafy", "RedAlgae_Bushy" };
        public static readonly string[] Coral = { "Coral_Boulder", "Coral_Brain", "Coral_Compact", "Coral_Domes", "Coral_Spreading", "Coral_Staghorn", "Plate_Chalice", "Plate_Table", "Plate_Tiers", "Fan_Colony", "Fan_Spire", "Fan_Wide" };
        public static readonly string[] Sponge = { "Sponge_Antler", "Sponge_Barrel", "Sponge_Crust", "Sponge_Tubes" };
        public static readonly string[] Anemone = { "Anemone_Cushion", "Anemone_Stream", "Anemone_Tuft" };

        /// <summary>Model names for a scatter kind (the Kind enum's name), or null where the kind has no modelled replacement.</summary>
        public static string[] Slots(string kind)
        {
            switch (kind)
            {
                case "Pine": return Pine; case "Broadleaf": return Broadleaf; case "Tall": return Tall; case "Acacia": return Acacia; case "Dead": return Dead;
                case "Stump": return Stump; case "Rock": return Rock; case "Cactus": return Cactus;
                case "Kelp": return Kelp; case "Seagrass": return Seagrass; case "Seaweed": return Seaweed; case "Coral": return Coral; case "Sponge": return Sponge; case "Anemone": return Anemone; default: return null;
            }
        }

        public static GameObject Load(string model) => Resources.Load<GameObject>("Vegetation/Environment/Prefabs/" + model);

        /// <summary>Folder and atlas of a sea floor model, which come as bare meshes.</summary>
        static bool Frond(string model) => model.StartsWith("Kelp") || model.StartsWith("Sea") || model.StartsWith("Red");
        public static GameObject LoadMarine(string model) => Resources.Load<GameObject>("NewWorldArt/" + (Frond(model) ? "Marine" : "Reef") + "/FBX/" + model);
        public static string MarineTexture(string model) => Frond(model) ? "NewWorldArt/Marine/Marine_Fronds" : model.StartsWith("Anemone") ? "NewWorldArt/Reef/Reef_Polyps" : model.StartsWith("Fan") ? "NewWorldArt/Reef/Reef_Fans" : "NewWorldArt/Reef/Reef_Colonies";

        // slot ranges of the tables above. The modelled species stand at life size, one model filling all of a species' slots;
        // the oaks' third slot is a beech, which grows wherever oaks do
        const int Spruce = 0, Scots = 3, Mountain = 6, Oak = 0, Birch = 3, Willow = 6, Palm = 8, Cypress = 0, Emergent = 2, Baobab = 3, Charred = 3,
            Granite = 0, Large = 5, Sandstone = 8, Limestone = 10, Basalt = 12;

        /// <summary>The slot a tree, stump, rock or cactus of this kind takes where the terrain's dominant layer is <paramref name="biome"/>.
        /// <paramref name="roll"/> is any non-negative integer (the same item always rolls the same); <paramref name="scale"/> keeps the full-size boulders to stones that are already big.</summary>
        public static int Pick(string kind, int biome, float scale, int roll)
        {
            int g = roll % 100, v = roll / 100;
            switch (kind)
            {
                case "Pine":
                    switch (biome)
                    {
                        case Biomes.Taiga: case Biomes.Snow: return g < 85 ? Spruce + v % 3 : Mountain + v % 2;
                        case Biomes.Tundra: case Biomes.AlpineMeadow: return g < 70 ? Mountain + v % 2 : Spruce + v % 3;
                        case Biomes.MountainRock: case Biomes.Cliff: return g < 45 ? Mountain + v % 2 : g < 75 ? Spruce + v % 3 : Scots + v % 3;
                        case Biomes.Woodland: return g < 55 ? Scots + v % 3 : Spruce + v % 3;
                        case Biomes.Limestone: return g < 80 ? Scots + v % 3 : Mountain + v % 2;
                        default: return g < 80 ? Scots + v % 3 : Spruce + v % 3;
                    }
                case "Broadleaf":
                    switch (biome)
                    {
                        case Biomes.Sand: case Biomes.Desert: return Palm + v % 2;
                        case Biomes.Swamp: case Biomes.Riverbed: return g < 85 ? Willow + v % 2 : Oak + v % 3;
                        case Biomes.Woodland: case Biomes.Taiga: case Biomes.Tundra: return g < 55 ? Birch + v % 3 : Oak + v % 3;
                        case Biomes.Grassland: return g < 78 ? Oak + v % 3 : Birch + v % 3;
                        default: return g < 70 ? Oak + v % 3 : Birch + v % 3;
                    }
                case "Tall": return biome == Biomes.Rainforest ? Emergent + v % 3 : biome == Biomes.Swamp ? Cypress + v % 2 : g < 80 ? Cypress + v % 2 : Emergent + v % 3;
                case "Acacia": return (biome == Biomes.Savanna || biome == Biomes.DrySoil) && g < 10 ? Baobab + v % 2 : v % 3;
                case "Dead": return biome == Biomes.Volcanic || biome == Biomes.Ash ? Charred + v % 2 : v % 3;
                case "Stump":
                    {
                        bool conifer = biome == Biomes.Taiga || biome == Biomes.Snow || biome == Biomes.Tundra || biome == Biomes.MountainRock || biome == Biomes.AlpineMeadow;
                        if (g < 3) return 9 + v % 2;                  // hollow and veteran
                        if (g < 12) return 6 + v % 3;                 // wind-broken, storm-snapped
                        if (g < 30) return 4 + v % 2;                 // felled with a hinge, weathered
                        return conifer ? 1 + v % 2 : v % 4;           // everyday: low oak, cut pine, hacked spruce, thin birch
                    }
                case "Rock":
                    switch (biome)
                    {
                        case Biomes.Desert: case Biomes.Badlands: case Biomes.DrySoil: case Biomes.Sand: case Biomes.Savanna: return Sandstone + v % 2;
                        case Biomes.Limestone: return Limestone + v % 2;
                        case Biomes.Volcanic: case Biomes.Ash: return Basalt + v % 2;
                        default: return scale >= .9f && scale <= 1.35f && g < 12 ? Large + v % 3 : v % 5;
                    }
                case "Cactus":
                    return biome == Biomes.Desert || biome == Biomes.Badlands ? (g < 55 ? v % 4 : g < 75 ? 4 + v % 2 : g < 95 ? 6 + v % 2 : 8) : (g < 70 ? 6 + v % 2 : 4 + v % 2);
                default: return 0;
            }
        }
    }
}

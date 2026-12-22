using System;
using System.Collections.Generic;

namespace Primal.WorldGen
{
    /// <summary>What the scatter can place. Append only, in the order of ScatterAuthoringItem.ResourceKind: authored scatter holds these numbers.</summary>
    public enum PlantKind : byte
    {
        Pine, Broadleaf, Dead, Bush, Berry, Rock, Stick, Flint, Acacia, Tall, Fern, Reed, Shrub, Cactus, Roots, Flower, Mushroom, TallGrass, Stump, Log, Bone, Cattail, Sedge, Lily, Herb,
        // the sea floor of overworld planets
        Kelp, Seagrass, Seaweed, Coral, Sponge, Anemone,
    }

    /// <summary>
    /// One line of a biome's table: a model or a family of models, and how many stand per 100 m² inside forest, along its edge and on open
    /// ground, at the usual vegetation setting (<see cref="Usual"/> percent). Everything after the densities may be left out.
    /// </summary>
    public sealed class Plant
    {
        /// <summary>The vegetation setting that densities are written for. Other settings multiply them; stones, sticks and flint stay.</summary>
        public const int Usual = 65;

        /// <summary>A name from <see cref="PlantModels"/>: one model ("Oak_01"), a family ("Oak"), several of one kind that share their places ("Oak+Beech"), or "Bedrock" for the boulders of the rock underfoot.</summary>
        public readonly string model;
        public readonly float interior, edge, open;
        /// <summary>Density beside fresh water, in place of the three above; negative where water makes no difference.</summary>
        public float bank = -1;
        /// <summary>Density in shallow, slow fresh water and in salt marsh. Nothing grows in water without it.</summary>
        public float shallows;
        /// <summary>Size range, and how much rarer the large ones are (1 even, 2.4 mostly small).</summary>
        public float min = .8f, max = 1.25f, skew = 1;
        /// <summary>Gathers the plant into patches this many metres wide, from 0 (evenly spread) to 1 (only in its patches). The number of plants stays about the same.</summary>
        public float span = 30, clump;
        /// <summary>Degrees of slope above which it cannot stand; 0 for the usual limit of its kind.</summary>
        public float steepest;
        /// <summary>For broad crowns: no two stand on neighbouring points of a chunk (see PlantPicker.Apart), so at most about one on 220 m². The density stays what the table says up to there.</summary>
        public bool apart;
        /// <summary>A last factor on the density, 0 or more, from the place itself. Must be a pure function of the <see cref="Spot"/>.</summary>
        public Func<Spot, float> where;

        internal readonly PlantKind kind; internal readonly byte[] slots; internal readonly bool bedrock;

        public Plant(string model, float interior, float edge, float open)
        {
            this.model = model; this.interior = interior; this.edge = edge; this.open = open;
            bedrock = model == "Bedrock"; PlantModels.Find(bedrock ? "Boulder" : model, out kind, out slots);
        }

        internal bool Tree => kind == PlantKind.Pine || kind == PlantKind.Broadleaf || kind == PlantKind.Dead || kind == PlantKind.Acacia || kind == PlantKind.Tall;
        /// <summary>Trees and stones stand in one grid, everything small in two others, so that undergrowth never takes a tree's place.</summary>
        internal bool Large => Tree || kind == PlantKind.Rock || kind == PlantKind.Stump || kind == PlantKind.Log || kind == PlantKind.Cactus || kind == PlantKind.Kelp || kind == PlantKind.Coral || kind == PlantKind.Sponge;
        /// <summary>Not a plant: the vegetation setting leaves it alone.</summary>
        internal bool Find => kind == PlantKind.Rock || kind == PlantKind.Stick || kind == PlantKind.Flint || kind == PlantKind.Bone;
        internal bool Marine => kind >= PlantKind.Kelp;
        internal float Limit => steepest > 0 ? steepest : Marine ? 50 : kind == PlantKind.Rock ? 30 : Tree ? 38 : 42;
    }

    /// <summary>Names of the models that the scatter has, as (kind, variant). The order within a kind is that of WorldScatter's prototypes.</summary>
    public static class PlantModels
    {
        static readonly (PlantKind kind, string[] names)[] all =
        {
            (PlantKind.Pine, EnvironmentModels.Pine), (PlantKind.Broadleaf, EnvironmentModels.Broadleaf), (PlantKind.Dead, EnvironmentModels.Dead), (PlantKind.Acacia, EnvironmentModels.Acacia), (PlantKind.Tall, EnvironmentModels.Tall),
            (PlantKind.Rock, EnvironmentModels.Rock), (PlantKind.Cactus, EnvironmentModels.Cactus), (PlantKind.Stump, EnvironmentModels.Stump),
            (PlantKind.Kelp, EnvironmentModels.Kelp), (PlantKind.Seagrass, EnvironmentModels.Seagrass), (PlantKind.Seaweed, EnvironmentModels.Seaweed), (PlantKind.Coral, EnvironmentModels.Coral), (PlantKind.Sponge, EnvironmentModels.Sponge), (PlantKind.Anemone, EnvironmentModels.Anemone),
            (PlantKind.Bush, new[] { "Bush_Mound", "Bush_Tall", "Bush_Wispy", "Bush_Dead" }), (PlantKind.Berry, new[] { "Berry_Red", "Berry_Blue", "Berry_Black", "Berry_White" }),
            (PlantKind.Fern, new[] { "Fern_Large", "Fern_Upright", "Fern_Small" }), (PlantKind.Reed, new[] { "Reed_Short", "Reed_Tall" }), (PlantKind.Shrub, new[] { "Shrub_Small", "Shrub_Large" }),
            (PlantKind.Roots, new[] { "Roots_Small", "Roots_Middle", "Roots_Large" }), (PlantKind.Flower, new[] { "Daisy", "Buttercup", "Foxglove", "Harebell" }), (PlantKind.TallGrass, new[] { "TallGrass_Low", "TallGrass_High" }),
            (PlantKind.Log, new[] { "Log_Short", "Log_Long" }), (PlantKind.Cattail, new[] { "Cattail_Short", "Cattail_Tall" }), (PlantKind.Sedge, new[] { "Sedge_Low", "Sedge_Tussock" }),
            (PlantKind.Lily, new[] { "Lily_Flower", "Lily_Pads" }), (PlantKind.Herb, new[] { "MedicinalHerb", "Plantain", "Comfrey" }),
            (PlantKind.Stick, new[] { "Stick" }), (PlantKind.Flint, new[] { "Flint" }), (PlantKind.Bone, new[] { "Bone" }), (PlantKind.Mushroom, new[] { "Mushroom" }),
        };

        /// <summary>Metres across the crown at scale 1, as wide as a disc of the same area; 0 for what gives no shade. The five life-size trees measured on their models, the others from environment_manifest.json.</summary>
        public static float Crown(PlantKind kind, int variant)
        {
            switch (kind)
            {
                case PlantKind.Pine: return variant < 3 ? 12.3f : variant < 6 ? 14.3f : 3.3f;
                case PlantKind.Broadleaf: return variant < 2 ? 24.7f : variant == 2 ? 15.8f : variant < 6 ? 8.5f : variant < 8 ? 5.7f : 4.8f;
                case PlantKind.Tall: return variant < 2 ? 4.1f : variant == 2 ? 6.5f : variant == 3 ? 7.8f : 8.4f;
                default: return 0;
            }
        }

        /// <summary>The kind and variants behind a name; a family is everything before the last underscore, and + joins several of one kind. An unknown name is a mistake in a table and throws.</summary>
        internal static void Find(string name, out PlantKind kind, out byte[] slots)
        {
            var found = new List<byte>(); var wanted = name.Split('+');
            foreach (var (k, names) in all)
            {
                for (int i = 0; i < names.Length; i++) { int cut = names[i].LastIndexOf('_'); string family = cut > 0 ? names[i].Substring(0, cut) : names[i]; if (Array.IndexOf(wanted, names[i]) >= 0 || Array.IndexOf(wanted, family) >= 0) found.Add((byte)i); }
                if (found.Count > 0) { kind = k; slots = found.ToArray(); return; }
            }
            throw new ArgumentException("No model or family of models is called " + name);
        }

        /// <summary>The boulders that lie on a bedrock.</summary>
        internal static byte Boulder(Rock rock, float size, double pick)
        {
            switch (rock)
            {
                case Rock.Sandstone: return (byte)(pick < .5 ? 8 : 9);
                case Rock.Limestone: return (byte)(pick < .5 ? 10 : 11);
                case Rock.Basalt: return (byte)(pick < .5 ? 12 : 13);
                default: return size >= .9f && size <= 1.35f && pick < .12 ? (byte)(5 + (int)(pick * 25)) : (byte)(pick * 4.999); // the three large boulders are modelled at full size
            }
        }
    }
}

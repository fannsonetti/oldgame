using System;
using UnityEngine;

namespace Primal.WorldGen
{
    /// <summary>One 16 m cell of land as the biomes see it when they share out the planet. All shares are 0..1.</summary>
    public sealed class LandCell
    {
        /// <summary>Climate, with a little noise already in it so that borders are not contour lines; and drainage wetness (1 waterlogged).</summary>
        public double temperature, moisture, wetness;
        /// <summary>Metres above the sea, degrees, metres to the sea, metres to fresh water (at most 400).</summary>
        public double metres, slope, shore, fresh;
        /// <summary>1 on slopes that face the equator and its sun, -1 on those that face away.</summary>
        public double sunny;
        /// <summary>Coherent noise of the biome being asked, about -1..1, some 600 m wide.</summary>
        public double wander;
        public Rock rock; public Landform landform; public Surface cover;
    }

    /// <summary>One place at one metre, as ground paint, plants and grass see it. Filled by PlanetGround.Look. All shares are 0..1.</summary>
    public sealed class Spot
    {
        /// <summary>Canonical position, and the same place on the globe in metres (for noise).</summary>
        public double x, z, px, py, pz;
        /// <summary>Metres above the sea, degrees of slope, metres of fresh water over the ground (0 on dry land) or of sea.</summary>
        public float metres, steep, depth;
        /// <summary>Climate and drainage as in <see cref="LandCell"/>, smoothed between cells.</summary>
        public float temperature, moisture, wetness;
        public Rock rock; public Landform landform; public Coast coast;
        /// <summary>Row of <see cref="MarineRules.All"/> at sea, else <see cref="WorldPlan.NoMarine"/>.</summary>
        public byte marine;
        /// <summary>The biome here: its number in <see cref="BiomeProfiles.All"/> and its paint. Near a border, the neighbour's paint and how far it blends in (0..0.5).</summary>
        public byte biome, paint, second; public float blend;
        /// <summary>How closed the trees are, and the same as three shares that add up to 1: forest interior, its edge, open ground.</summary>
        public float canopy, interior, edge, open;
        /// <summary>How well trees do here: 1 thriving, falling to 0 at the treeline. Trees shrink with it.</summary>
        public float stand;
        /// <summary>1 beside fresh water, 0 from about 38 m away.</summary>
        public float bank;
        /// <summary>Patches: thickets (19 m), stony ground (73 m, more on hard rock and slopes), worn soil, flower drifts (48 m), and two plain noises 0..1, 26 m and 130 m wide.</summary>
        public float scrub, stone, soil, bloom, patch, broad;
        /// <summary>0 to 1 as a value runs from one number to another, smoothly; for the functions in the tables.</summary>
        public static float Ramp(float from, float to, float v) => (float)GridTools.Smooth(from, to, v);

        /// <summary>Permanent snow and ice. Nothing grows from one half.</summary>
        public float frozen;
        /// <summary>Permafrost, which bears no trees, and frost-swept bedrock, which bears nothing.</summary>
        public float frost, swept;
    }

    /// <summary>One ground texture over a biome's own paint: which layer, how much of the ground at most, and where.</summary>
    public sealed class Skin
    {
        /// <summary>In place of a layer: the paint of the bedrock underfoot.</summary>
        public const int Bedrock = 255;
        /// <summary>An index into <see cref="Biomes.All"/>, or <see cref="Bedrock"/>.</summary>
        public readonly int layer; public readonly float share; public readonly Func<Spot, float> where;
        public Skin(int layer, float share, Func<Spot, float> where) { this.layer = layer; this.share = share; this.where = where; }
    }

    /// <summary>
    /// Everything that makes one biome: where it lies, its ground, its trees and its small things. One file each in Biomes/. Data, and small
    /// pure functions where a number does not do. See docs/superpowers/specs/2026-12-21-biome-profiles.md.
    /// </summary>
    public sealed class BiomeProfile
    {
        public string name;

        // ------------------------------------------------------------------ where it lies
        /// <summary>The paints that it may write into <see cref="WorldPlan.region"/>, the usual one first. No paint has two owners, so a cell's paint tells its biome.</summary>
        public byte[] paints;
        /// <summary>Climate that suits it, 0..1.</summary>
        public double tempMin, tempMax = 1, wetMin, wetMax = 1;
        /// <summary>Metres above the sea, and the steepest cell, in degrees.</summary>
        public double lowest, highest = 999, steepest = 90;
        /// <summary>Between biomes that suit a place equally well, the higher weight wins. About .8 to 1.1.</summary>
        public double weight = 1;
        /// <summary>How far <see cref="LandCell.wander"/> pushes the fit up and down.</summary>
        public double wander = .1;
        /// <summary>Added to the fit: landform, rock, drainage. Return -9 where the biome may not lie.</summary>
        public Func<LandCell, double> suits;
        /// <summary>Which of <see cref="paints"/> a cell takes; the first if null.</summary>
        public Func<LandCell, byte> paint;
        /// <summary>Joined cells below which a patch gives way to its surroundings.</summary>
        public int smallest = 20;

        internal double Fit(LandCell c)
        {
            double fit = weight + wander * c.wander - 4 * (Over(c.temperature, tempMin, tempMax) + Over(c.moisture, wetMin, wetMax)) - Over(c.metres, lowest, highest) / 40 - Math.Max(0, c.slope - steepest) / 15;
            return suits == null ? fit : fit + suits(c);
        }
        static double Over(double v, double min, double max) => v < min ? min - v : v > max ? v - max : 0;

        // ------------------------------------------------------------------ its trees, seen from afar (WorldPlan.canopy)
        /// <summary>How closed the forest is where it stands, 0..1; and the share of the biome that lies open.</summary>
        public double closed, clearing = 1;
        /// <summary>Metres across a grove or a clearing.</summary>
        public double grove = 130;
        /// <summary>How strongly trees follow fresh water into open land, 0..1.</summary>
        public double corridor;
        /// <summary>The treelines: from where trees thrive to where none stand. Temperature and moisture 0..1, and metres above the sea.</summary>
        public double warmEnough = .24, tooCold = .15, moistEnough = .22, tooDry = .08, lowEnough = 220, tooHigh = 300;

        /// <summary>1 where trees thrive, 0 past a treeline.</summary>
        internal double Stand(double temperature, double moisture, double metres) =>
            GridTools.Smooth(tooCold, warmEnough, temperature) * GridTools.Smooth(tooDry, moistEnough, moisture) * (1 - GridTools.Smooth(lowEnough, tooHigh, metres));

        // ------------------------------------------------------------------ its ground
        /// <summary>Textures over the biome's paint, in order: each takes its share of what the ones before it left. Bedrock on steep ground and snow come by themselves.</summary>
        public Skin[] skins = Array.Empty<Skin>();
        /// <summary>Degrees of slope from which bedrock begins to show, and at which nothing else does.</summary>
        public float cliffFrom = 33, cliffTo = 42;
        /// <summary>Grass tufts per m² inside forest, at its edge and in the open (at most .27 can be drawn), their height, and their colour (clear for the ground's own).</summary>
        public float grassInterior, grassEdge, grassOpen, grassHeight = 1;
        public Color grassTint;
        /// <summary>Share of the grass a place keeps, where a biome's own bare ground should show; null for all.</summary>
        public Func<Spot, float> grassWhere;

        // ------------------------------------------------------------------ what grows and lies on it
        public Plant[] plants = Array.Empty<Plant>();
    }

    /// <summary>What a kind of shore (<see cref="Coast"/>) changes about the biome beside it.</summary>
    public sealed class ShoreProfile
    {
        /// <summary>The ground on the shore; <see cref="Skin.Bedrock"/> for the rock underfoot. It reaches this many metres above the sea.</summary>
        public int layer; public float reach = 2;
        /// <summary>Factors on the biome's own trees and small plants.</summary>
        public float trees = 1, low = 1;
        /// <summary>What stands here beside the biome's own plants. <see cref="Plant.open"/> counts, whatever the trees do.</summary>
        public Plant[] plants = Array.Empty<Plant>();
    }

    /// <summary>What lies on the sea floor of a marine biome.</summary>
    public sealed class SeabedProfile
    {
        /// <summary>The ground there; <see cref="Skin.Bedrock"/> for the rock underfoot.</summary>
        public int layer = Biomes.Sand;
        /// <summary>Patches of other ground over it.</summary>
        public Skin[] skins = Array.Empty<Skin>();
        /// <summary><see cref="Plant.open"/> counts.</summary>
        public Plant[] plants = Array.Empty<Plant>();
    }

    /// <summary>All biomes of overworld planets. Append only: seed streams hold these numbers.</summary>
    public static class BiomeProfiles
    {
        public const int Meadow = 0, TemperateForest = 1, BorealForest = 2, Swamp = 3, Desert = 4, Badlands = 5, Savanna = 6, Rainforest = 7, Alpine = 8, Tundra = 9, Frozen = 10, Volcanic = 11, Coastal = 12;

        public static readonly BiomeProfile[] All =
        {
            MeadowBiome.Make(), TemperateForestBiome.Make(), BorealForestBiome.Make(), SwampBiome.Make(), DesertBiome.Make(), BadlandsBiome.Make(), SavannaBiome.Make(), RainforestBiome.Make(),
            AlpineBiome.Make(), TundraBiome.Make(), FrozenBiome.Make(), VolcanicBiome.Make(), CoastalBiome.Make(),
        };

        /// <summary>By <see cref="Coast"/>, and by row of <see cref="MarineRules.All"/>.</summary>
        public static readonly ShoreProfile[] Shores = CoastalBiome.Shores();
        public static readonly SeabedProfile[] Seabeds = CoastalBiome.Seabeds();

        static readonly byte[] owner = Owners();
        static byte[] Owners()
        {
            var o = new byte[256]; for (int i = 0; i < o.Length; i++) o[i] = 255;
            for (int k = 0; k < All.Length; k++) foreach (byte paint in All[k].paints) { if (o[paint] != 255) throw new ArgumentException($"{All[k].name} and {All[o[paint]].name} both own the paint {Biomes.All[paint].name}"); o[paint] = (byte)k; }
            for (int i = 0; i < o.Length; i++) if (o[i] == 255) o[i] = Coastal; // the sea, and paints that no cell takes
            return o;
        }

        /// <summary>The number of the biome that a cell's paint belongs to.</summary>
        public static byte Of(byte region) => owner[region];

        /// <summary>The first seed stream of a biome; it has twenty.</summary>
        public static int Stream(int biome) => 1600 + 20 * biome;

        /// <summary>The paint that shows a bedrock.</summary>
        public static byte Bare(Rock rock) =>
            rock == Rock.Granite ? (byte)Biomes.MountainRock : rock == Rock.Sandstone ? (byte)Biomes.Badlands : rock == Rock.Limestone ? (byte)Biomes.Limestone : rock == Rock.Basalt ? (byte)Biomes.Volcanic : (byte)Biomes.Cliff;
    }
}

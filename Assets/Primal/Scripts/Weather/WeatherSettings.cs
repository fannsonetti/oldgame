using System;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum WeatherKind { Clear, PartlyCloudy, Overcast, LightRain, HeavyRain, Thunderstorm, Fog, Snow }

    /// <summary>A value picked anew, within these bounds, every time a weather condition begins.</summary>
    [Serializable]
    public struct Span
    {
        public float min, max;
        public Span(float min, float max) { this.min = min; this.max = max; }
        public float Pick(System.Random random) => Mathf.Lerp(min, max, (float)random.NextDouble());
    }

    [Serializable]
    public struct WeatherOdds { public WeatherKind to; [Min(0)] public float weight; public WeatherOdds(WeatherKind to, float weight) { this.to = to; this.weight = weight; } }

    /// <summary>One weather condition's ranges. Every field is rolled within its range when the condition begins.</summary>
    [Serializable]
    public sealed class WeatherProfile
    {
        public WeatherKind kind;
        [Tooltip("Share of the sky clouds may fill, 0..1.")] public Span coverage;
        [Tooltip("How tall the columns grow, 0..1 of the tallest column.")] public Span thickness;
        [Tooltip("Cloud opacity, 0..1.")] public Span density;
        [Tooltip("Low deck base altitude, world metres.")] public Span altitude;
        [Tooltip("Ground wind, m/s; clouds move faster.")] public Span windSpeed;
        [Tooltip("Degrees the wind may turn from the prevailing direction.")] public Span windVeer;
        [Tooltip("Rain or snow, 0..1.")] public Span precipitation;
        [Tooltip("Atmospheric fog, 0..1.")] public Span fog;
        [Tooltip("Ambient light multiplier.")] public Span ambient;
        [Tooltip("Direct sunlight multiplier (cloud shadows dim it further, locally).")] public Span sunlight;
        [Tooltip("Degrees C added to the climate.")] public Span temperature;
        [Tooltip("Lightning strikes per minute.")] public Span lightning;
        [Tooltip("Minutes of world time the condition holds once it has arrived.")] public Span holdMinutes;
        [Tooltip("Minutes of world time the change into this condition takes.")] public Span transitionMinutes;
        [Tooltip("Atmospheric tone: tints fog and ambient light.")] public Color tint = Color.white;
        [Tooltip("Share of the precipitation that falls outside the storm cells (1 = even everywhere).")]
        [Range(0, 1)] public float spread = 1;
        [Tooltip("Rain or storm cells drifting across the island while this condition holds.")]
        [Range(0, 4)] public int cells;
        public WeatherOdds[] next = new WeatherOdds[0];
    }

    /// <summary>How a region bends the island's weather. Blended across region borders by sampling around a position.</summary>
    [Serializable]
    public struct BiomeClimate
    {
        [Tooltip("WorldRegions id: a Biomes layer index, 254 Archipelago or 255 Sea.")] public int region;
        public float temperature;     // degrees C added
        public float windExposure;    // multiplies ground wind
        public float humidity;        // added, 0..1
        public float fog;             // ground or sea fog added when the air is damp
        public BiomeClimate(int region, float temperature, float windExposure, float humidity, float fog)
        { this.region = region; this.temperature = temperature; this.windExposure = windExposure; this.humidity = humidity; this.fog = fog; }
    }

    /// <summary>
    /// Everything about the weather that can be tuned without touching code: the conditions, how they follow one another, the
    /// biomes' climate and the clouds' scale. Loaded from Resources/Weather/WeatherSettings; these field values are the defaults.
    /// </summary>
    [CreateAssetMenu(menuName = "Primal/Weather Settings")]
    public sealed class WeatherSettings : ScriptableObject
    {
        [Header("Shaders (kept here so builds include them)")]
        public Shader cloudMap;
        public Shader precipitation;
        public Shader cloudDeck;
        [Header("Clouds")]
        [Tooltip("Metres across one cloud column. Changing it changes every world's clouds.")] public float columnSize = 32;
        [Tooltip("Height of the tallest column, metres.")] public float tallestColumn = 900;
        [Tooltip("High layer above the low deck, metres.")] public float highLayerAbove = 1800;
        [Tooltip("Clouds move this many times faster than the ground wind.")] public float windAloft = 1.7f;
        [Range(0, 1)] public float shadowStrength = .72f;
        [Tooltip("Wind direction the island's weather mostly comes from, degrees (0 = north, 90 = east).")] public float prevailingWind = 250;
        [Header("Climate")]
        [Tooltip("Degrees C at a biome's temperature 0 and 1 (Biomes table).")] public Vector2 climateRange = new Vector2(-12, 34);
        [Tooltip("Degrees C the day swings above and below its mean.")] public float dayNightSwing = 4;
        [Tooltip("Degrees C lost per 1000 m above the sea.")] public float lapseRate = 6.5f;
        [Tooltip("Below this, precipitation falls as snow.")] public float snowBelow = 1.5f;
        [Tooltip("Metres around a position the biomes are blended over.")] public float blendRadius = 220;

        public WeatherProfile[] profiles =
        {
            P(WeatherKind.Clear, cover: (0, .12f), thick: (.05f, .3f), dense: (.5f, .8f), alt: (1150, 1650), wind: (1, 5), rain: (0, 0), fog: (0, .1f),
                ambient: (1, 1), sun: (1, 1), temp: (1, 3), hold: (10, 22), change: (3, 6), tint: new Color(1, 1, 1),
                next: new[] { O(WeatherKind.Clear, 3), O(WeatherKind.PartlyCloudy, 5), O(WeatherKind.Fog, .8f) }),
            P(WeatherKind.PartlyCloudy, cover: (.15f, .6f), thick: (.1f, .65f), dense: (.6f, .95f), alt: (950, 1450), wind: (2, 7), rain: (0, 0), fog: (0, .15f),
                ambient: (.95f, 1), sun: (.9f, 1), temp: (0, 2), hold: (8, 18), change: (3, 6), tint: new Color(1, 1, 1),
                next: new[] { O(WeatherKind.Clear, 3), O(WeatherKind.PartlyCloudy, 2), O(WeatherKind.Overcast, 3), O(WeatherKind.Fog, .6f), O(WeatherKind.LightRain, .4f) }),
            P(WeatherKind.Overcast, cover: (.62f, .95f), thick: (.2f, .8f), dense: (.75f, 1), alt: (700, 1100), wind: (3, 9), rain: (0, 0), fog: (.1f, .3f),
                ambient: (.85f, .95f), sun: (.45f, .7f), temp: (-2, 0), hold: (6, 16), change: (3, 6), tint: new Color(.97f, .99f, 1.02f),
                next: new[] { O(WeatherKind.PartlyCloudy, 3), O(WeatherKind.Overcast, 1.5f), O(WeatherKind.LightRain, 3), O(WeatherKind.Fog, 1), O(WeatherKind.Snow, .35f) }),
            P(WeatherKind.LightRain, cover: (.72f, .95f), thick: (.35f, .8f), dense: (.85f, 1), alt: (600, 900), wind: (3, 9), rain: (.2f, .45f), fog: (.2f, .4f),
                ambient: (.82f, .9f), sun: (.3f, .5f), temp: (-3, -1), hold: (5, 12), change: (2, 4), tint: new Color(.95f, .98f, 1.03f), spread: .65f, cells: 2,
                next: new[] { O(WeatherKind.Overcast, 3), O(WeatherKind.LightRain, 1), O(WeatherKind.HeavyRain, 2) }),
            P(WeatherKind.HeavyRain, cover: (.85f, 1), thick: (.55f, 1), dense: (.95f, 1), alt: (500, 750), wind: (6, 13), rain: (.6f, .9f), fog: (.35f, .6f),
                ambient: (.74f, .84f), sun: (.15f, .3f), temp: (-5, -2), hold: (4, 9), change: (2, 4), tint: new Color(.92f, .96f, 1.04f), spread: .5f, cells: 3,
                next: new[] { O(WeatherKind.LightRain, 3), O(WeatherKind.Thunderstorm, 1.5f), O(WeatherKind.Overcast, 1) }),
            P(WeatherKind.Thunderstorm, cover: (.9f, 1), thick: (.8f, 1), dense: (1, 1), alt: (450, 650), wind: (10, 18), rain: (.8f, 1), fog: (.35f, .55f),
                ambient: (.62f, .72f), sun: (.08f, .2f), temp: (-6, -3), hold: (3, 7), change: (2, 4), tint: new Color(.9f, .95f, 1.02f), spread: .35f, cells: 3,
                lightning: (2, 6), next: new[] { O(WeatherKind.HeavyRain, 3), O(WeatherKind.LightRain, 1) }),
            P(WeatherKind.Fog, cover: (.2f, .7f), thick: (.05f, .3f), dense: (.5f, .8f), alt: (600, 1000), wind: (0, 2), rain: (0, 0), fog: (.8f, 1),
                ambient: (.85f, .95f), sun: (.5f, .75f), temp: (-2, 0), hold: (4, 10), change: (3, 5), tint: new Color(1, 1, 1),
                next: new[] { O(WeatherKind.Clear, 2), O(WeatherKind.PartlyCloudy, 2), O(WeatherKind.Overcast, 1) }),
            P(WeatherKind.Snow, cover: (.8f, 1), thick: (.3f, .7f), dense: (.85f, 1), alt: (600, 900), wind: (2, 8), rain: (.3f, .8f), fog: (.3f, .55f),
                ambient: (.85f, .95f), sun: (.3f, .5f), temp: (-12, -9), hold: (5, 12), change: (3, 5), tint: new Color(.96f, .99f, 1.05f), spread: .7f, cells: 2,
                next: new[] { O(WeatherKind.Overcast, 3), O(WeatherKind.Snow, 1) }),
        };

        public BiomeClimate[] climates =
        {
            new BiomeClimate(Biomes.Grassland, 0, 1.1f, 0, .12f),
            new BiomeClimate(Biomes.Woodland, 0, .55f, .1f, .12f),
            new BiomeClimate(Biomes.Rainforest, 0, .5f, .2f, .15f),
            new BiomeClimate(Biomes.Swamp, 0, .7f, .3f, .4f),
            new BiomeClimate(Biomes.Taiga, -3, .55f, .05f, .08f),
            new BiomeClimate(Biomes.Tundra, -2, 1.3f, 0, .05f),
            new BiomeClimate(Biomes.Snow, -4, 1.5f, 0, .05f),
            new BiomeClimate(Biomes.AlpineMeadow, -1, 1.3f, 0, .08f),
            new BiomeClimate(Biomes.MountainRock, -1, 1.4f, 0, .05f),
            new BiomeClimate(Biomes.Sand, 0, 1.25f, .1f, .12f),
            new BiomeClimate(WorldRegions.Sea, 0, 1.35f, .15f, .22f),
            new BiomeClimate(WorldRegions.Archipelago, 0, 1.3f, .12f, .18f),
        };

        public WeatherProfile Profile(WeatherKind kind)
        {
            foreach (var p in profiles) if (p != null && p.kind == kind) return p;
            return profiles[0];
        }

        public BiomeClimate Climate(int region)
        {
            foreach (var c in climates) if (c.region == region) return c;
            return new BiomeClimate(region, 0, 1, 0, 0);
        }

        static WeatherSettings loaded;
        /// <summary>The project's tuned asset, or these defaults when there is none.</summary>
        public static WeatherSettings Load()
        {
            if (!loaded) loaded = Resources.Load<WeatherSettings>("Weather/WeatherSettings");
            if (!loaded) loaded = CreateInstance<WeatherSettings>();
            return loaded;
        }

        static WeatherOdds O(WeatherKind to, float weight) => new WeatherOdds(to, weight);
        static Span S((float, float) r) => new Span(r.Item1, r.Item2);
        static WeatherProfile P(WeatherKind kind, (float, float) cover, (float, float) thick, (float, float) dense, (float, float) alt, (float, float) wind,
            (float, float) rain, (float, float) fog, (float, float) ambient, (float, float) sun, (float, float) temp, (float, float) hold, (float, float) change,
            Color tint, WeatherOdds[] next, float spread = 1, int cells = 0, (float, float) lightning = default) => new WeatherProfile
        {
            kind = kind, coverage = S(cover), thickness = S(thick), density = S(dense), altitude = S(alt), windSpeed = S(wind), windVeer = new Span(-40, 40),
            precipitation = S(rain), fog = S(fog), ambient = S(ambient), sunlight = S(sun), temperature = S(temp), lightning = S(lightning),
            holdMinutes = S(hold), transitionMinutes = S(change), tint = tint, spread = spread, cells = cells, next = next,
        };
    }
}

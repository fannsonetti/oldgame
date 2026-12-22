using System;

namespace Primal.WorldGen
{
    /// <summary>Saved as a number. 1 has always been the looping planet prototype, so worlds made with it keep opening as one.</summary>
    public enum WorldMode { Preset = 0, Planet = 1, Procedural = 2 }

    /// <summary>
    /// What a world was made from, beside its seed. Saved in <see cref="SaveData.world"/>; a save without it is the handcrafted
    /// map. Every value is a whole number, so writing and reading a save can never change the land.
    /// </summary>
    [Serializable]
    public sealed class WorldSettings
    {
        public const int MinSize = 4, MaxSize = 64, MaxPlanet = 128, Chunk = 64, MinSea = 15, MaxSea = 80, MinVegetation = 25, MaxVegetation = 200;

        public WorldMode mode;
        /// <summary>The <see cref="WorldGenerator"/> version that made the world; 0 for the preset map.</summary>
        public int generator;
        /// <summary>Ground in km², sea included.</summary>
        public int sizeKm2;
        /// <summary>Percent. Sea is the share of the world under the sea; continents is how wide they are and fragmentation how broken up; vegetation may pass 100.</summary>
        public int sea, continents, fragmentation, roughness, mountains, temperature, humidity, vegetation, rivers, islands;

        /// <summary>Procedural planets only. Scale counts noise cells across the planet's diameter, in tenths. Size gathers land into wider masses.
        /// The offsets are °C and percentage points. Sea is a height on the elevation field, so the share of land differs between seeds; on an Overworld it asks for a share of land instead.</summary>
        public int continentScale, continentSize, temperatureOffset, moistureOffset;

        /// <summary>Percent of the usual tide, 0 to <see cref="Primal.Planet.Tides.Most"/>. Planets only. It moves the sea and never the land, so <see cref="Same"/> leaves it out.
        /// Saves made before there were tides do not hold it and keep the value here.</summary>
        public int tide = 100;
        // Generator 2 saves made before the habitat pass omit this revision and retain their original land and resource ids.
        public int environmentRevision;
        public bool Habitats => Hybrid && environmentRevision >= 1;
        /// <summary>True for worlds of the overworld overhaul: their land comes from <see cref="OverworldStages"/>. Earlier revisions keep the stages they were made with.</summary>
        public bool Overworld => Hybrid && environmentRevision >= OverworldRevision;
        public const int OverworldRevision = 2;
        /// <summary>The revision that new Procedural planets are made with.</summary>
        public const int NewestRevision = 2;

        /// <summary>True for Procedural worlds that are planets. Those made before are bounded squares and stay so.</summary>
        public bool Hybrid => mode == WorldMode.Procedural && generator >= WorldGenerator.Planetary;
        /// <summary>True when the land covers a whole planet.</summary>
        public bool Round => mode == WorldMode.Planet || Hybrid;
        /// <summary>True when this version of the game can still make the land: the preset map, every world of <see cref="WorldGenerator.Version"/>, and Procedural planets.</summary>
        public bool Makeable => mode == WorldMode.Preset || generator == WorldGenerator.Version || mode == WorldMode.Procedural && generator == WorldGenerator.Planetary;

        /// <summary>The settings a Procedural planet starts from.</summary>
        public static WorldSettings ProceduralPlanet() => new WorldSettings
        {
            mode = WorldMode.Procedural, generator = WorldGenerator.Planetary, environmentRevision = NewestRevision, sizeKm2 = 128, sea = 48, continentScale = 33, continentSize = 42, fragmentation = 88,
            roughness = 45, mountains = 70, temperatureOffset = -3, moistureOffset = 0, vegetation = 65, continents = 50, temperature = 50, humidity = 50, rivers = 50, islands = 35,
        };

        /// <summary>The settings the Create World page starts from.</summary>
        public static WorldSettings Procedural() => new WorldSettings
        {
            mode = WorldMode.Procedural, sizeKm2 = 16, sea = 45, continents = 50, fragmentation = 35, roughness = 40, mountains = 40,
            temperature = 50, humidity = 50, vegetation = 100, rivers = 50, islands = 35,
        };

        /// <summary>The looping planet prototype's settings.</summary>
        public static WorldSettings Planet() => new WorldSettings
        {
            mode = WorldMode.Planet, sizeKm2 = 16, sea = 50, continents = 50, fragmentation = 35, roughness = 30, mountains = 40,
            temperature = 50, humidity = 50, vegetation = 100, rivers = 50, islands = 35,
        };

        /// <summary>A square world's width in 64 m chunks, and in metres.</summary>
        public int Chunks => (int)Math.Floor(1000 * Math.Sqrt(sizeKm2) / Chunk + .5);
        public int Side => Chunks * Chunk;

        public WorldSettings Copy() => (WorldSettings)MemberwiseClone();

        /// <summary>A copy with every value in its range, for saves edited by hand.</summary>
        public WorldSettings Clamped()
        {
            var s = Copy(); s.tide = Limit(tide, 0, Primal.Planet.Tides.Most);
            s.sizeKm2 = Round && SecretSeeds.IsSecretArea(sizeKm2) ? sizeKm2 : Limit(sizeKm2, MinSize, Round ? MaxPlanet : MaxSize); s.sea = Limit(sea, MinSea, MaxSea); s.vegetation = Limit(vegetation, MinVegetation, MaxVegetation);
            s.continents = Limit(continents, 0, 100); s.fragmentation = Limit(fragmentation, 0, 100); s.roughness = Limit(roughness, 0, 100); s.mountains = Limit(mountains, 0, 100);
            s.temperature = Limit(temperature, 0, 100); s.humidity = Limit(humidity, 0, 100);
            s.rivers = Limit(rivers, 0, 100); s.islands = Limit(islands, 0, 100);
            if (Hybrid) { s.continentScale = Limit(continentScale, 10, 100); s.continentSize = Limit(continentSize, 0, 100); s.temperatureOffset = Limit(temperatureOffset, -30, 30); s.moistureOffset = Limit(moistureOffset, -50, 50); }
            return s;
        }

        static int Limit(int v, int min, int max) => v < min ? min : v > max ? max : v;

        public bool Same(WorldSettings o) => o != null && mode == o.mode && generator == o.generator && environmentRevision == o.environmentRevision && sizeKm2 == o.sizeKm2 && sea == o.sea
            && continents == o.continents && fragmentation == o.fragmentation && roughness == o.roughness && mountains == o.mountains && temperature == o.temperature
            && humidity == o.humidity && vegetation == o.vegetation && rivers == o.rivers && islands == o.islands
            && continentScale == o.continentScale && continentSize == o.continentSize && temperatureOffset == o.temperatureOffset && moistureOffset == o.moistureOffset;
    }
}

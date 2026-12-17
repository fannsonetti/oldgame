using System;

namespace Primal.WorldGen
{
    public enum WorldMode { Preset = 0, Procedural = 1 }

    /// <summary>
    /// What a world was made from, beside its seed. Saved in <see cref="SaveData.world"/>; a save without it is the handcrafted
    /// map. Every value is a whole number, so writing and reading a save can never change the land.
    /// </summary>
    [Serializable]
    public sealed class WorldSettings
    {
        public const int MinSize = 4, MaxSize = 64, MinSea = 15, MaxSea = 80, MinVegetation = 25, MaxVegetation = 200;
        /// <summary>Metres along one scatter chunk; world sides are whole chunks.</summary>
        public const int Chunk = 64;

        public WorldMode mode;
        /// <summary>The <see cref="WorldGenerator"/> version that made the world; 0 for the preset map.</summary>
        public int generator;
        /// <summary>World area in km².</summary>
        public int sizeKm2;
        /// <summary>Percent. Sea is the share of the world under the sea; vegetation may pass 100.</summary>
        public int sea, continents, roughness, mountains, temperature, humidity, vegetation, rivers, islands;

        /// <summary>The settings the Create World page starts from.</summary>
        public static WorldSettings Procedural() => new WorldSettings
        {
            mode = WorldMode.Procedural, sizeKm2 = 16, sea = 45, continents = 50, roughness = 40, mountains = 40,
            temperature = 50, humidity = 50, vegetation = 100, rivers = 50, islands = 35,
        };

        public WorldSettings Copy() => (WorldSettings)MemberwiseClone();

        /// <summary>A copy with every value in its range, for saves edited by hand.</summary>
        public WorldSettings Clamped()
        {
            var s = Copy();
            s.sizeKm2 = Limit(sizeKm2, MinSize, MaxSize); s.sea = Limit(sea, MinSea, MaxSea); s.vegetation = Limit(vegetation, MinVegetation, MaxVegetation);
            s.continents = Limit(continents, 0, 100); s.roughness = Limit(roughness, 0, 100); s.mountains = Limit(mountains, 0, 100);
            s.temperature = Limit(temperature, 0, 100); s.humidity = Limit(humidity, 0, 100);
            s.rivers = Limit(rivers, 0, 100); s.islands = Limit(islands, 0, 100);
            return s;
        }

        static int Limit(int v, int min, int max) => v < min ? min : v > max ? max : v;

        /// <summary>Scatter chunks along one side.</summary>
        public int Chunks => (int)Math.Floor(1000 * Math.Sqrt(sizeKm2) / Chunk + .5);
        /// <summary>Metres along one side.</summary>
        public int Side => Chunks * Chunk;

        public bool Same(WorldSettings o) => o != null && mode == o.mode && generator == o.generator && sizeKm2 == o.sizeKm2 && sea == o.sea
            && continents == o.continents && roughness == o.roughness && mountains == o.mountains && temperature == o.temperature
            && humidity == o.humidity && vegetation == o.vegetation && rivers == o.rivers && islands == o.islands;
    }
}

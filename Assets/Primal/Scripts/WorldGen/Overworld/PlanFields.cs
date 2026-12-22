namespace Primal.WorldGen
{
    // What the overworld's per-cell bytes mean. Append only: checksums and later stages hold these numbers.

    /// <summary>Bedrock. Decides landforms, cliffs, outcrops and which ground shows on bare slopes.</summary>
    public enum Rock : byte { Sediment, Sandstone, Limestone, Granite, Basalt, Slate }

    /// <summary>The shape of the land around a cell, whatever grows on it.</summary>
    public enum Landform : byte { Sea, Plain, Rolling, Foothill, Mountain, Ridge, Plateau, Escarpment, Valley, Ravine, Floodplain, Basin, Delta }

    /// <summary>What lies on the bedrock or the sea: ordinary ground, or one of the frozen surfaces.</summary>
    public enum Surface : byte { Ground, Snow, Glacier, IceSheet, IceShelf, SeaIce, FrozenWater, Permafrost, Bedrock }

    /// <summary>The kind of shore, on land cells near the sea. It overlays the biome there.</summary>
    public enum Coast : byte { None, Sand, Rocky, Cliff, Wetland, Ice }
}

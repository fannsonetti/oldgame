using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum CropKind : byte { None, Wheat, Carrot, Potato, Onion } // saved and sent as numbers: append only
    public enum CropStage { Seedling, Young, Mid, Grown, Flowering, Withered, Wild }

    /// <summary>
    /// What a crop needs and gives. Growth runs 0..1 to ripe, 1..2 while it stands ripe, and 2..3 in flower for the crops
    /// that bolt; past its last phase the plant withers.
    /// </summary>
    public sealed class Crop
    {
        public CropKind kind;
        /// <summary>What is put in the ground, and what comes out of it.</summary>
        public ItemId stock, produce;
        public Vector2Int yield, seeds, bolted, wildYield, wildSeeds;
        /// <summary>Metres kept free to the next plant of the same kind.</summary>
        public float spacing;
        /// <summary>World days to ripen, to stand ripe, and to stand in flower (0: it never flowers).</summary>
        public float ripen, keep, bloom;
        /// <summary>A sickle takes a whole stand of it at once.</summary>
        public bool reaped;
        public string Name => kind.ToString();
        public float LastGrowth => bloom > 0 ? 3 : 2;

        static Vector2Int R(int a, int b) => new Vector2Int(a, b);
        public static readonly Crop[] All =
        {
            null,
            new Crop { kind = CropKind.Wheat,  stock = ItemId.WheatSeeds,  produce = ItemId.Wheat,  yield = R(1, 2), seeds = R(1, 2), wildYield = R(1, 1), wildSeeds = R(1, 2), spacing = .30f, ripen = 2.5f, keep = 3, reaped = true },
            new Crop { kind = CropKind.Carrot, stock = ItemId.CarrotSeeds, produce = ItemId.Carrot, yield = R(1, 2), bolted = R(3, 5), wildYield = R(1, 1), wildSeeds = R(1, 2), spacing = .33f, ripen = 1.5f, keep = 2, bloom = 3 },
            new Crop { kind = CropKind.Potato, stock = ItemId.Potato,      produce = ItemId.Potato, yield = R(3, 5), wildYield = R(1, 2), spacing = .55f, ripen = 3, keep = 4 },
            new Crop { kind = CropKind.Onion,  stock = ItemId.OnionSeeds,  produce = ItemId.Onion,  yield = R(1, 2), bolted = R(3, 5), wildYield = R(1, 1), wildSeeds = R(1, 2), spacing = .28f, ripen = 2, keep = 2, bloom = 3 },
        };
        public static Crop Of(CropKind kind) => (int)kind < All.Length ? All[(int)kind] : null;
        /// <summary>The crop this item is planted as; null for anything that does not grow.</summary>
        public static Crop Planted(ItemId item) { foreach (var c in All) if (c != null && c.stock == item) return c; return null; }

        /// <summary>The chance one potato plant hides a green, bitter tuber.</summary>
        public const float PoisonChance = .08f;
    }

    /// <summary>One square of worked ground, <see cref="FarmWorld.Cell"/> metres across.</summary>
    [Serializable] public sealed class SoilRecord
    {
        public int x, z;
        public float moisture;
        /// <summary>On a planet, where this lies (see Planet.PlanetRecords); empty elsewhere.</summary>
        public Primal.Planet.Place place;
        [NonSerialized] public int sent = -1;
    }

    [Serializable] public sealed class CropRecord
    {
        public uint id; public CropKind kind; public float x, z, yaw;
        /// <summary>On a planet, where this lies (see Planet.PlanetRecords); empty elsewhere.</summary>
        public Primal.Planet.Place place;
        public float growth, thirst; // thirst: seconds spent in parched ground
        public bool dead;
        [NonSerialized] public int sent = -1;
        public Crop Def => Crop.Of(kind);
        public bool Ripe => !dead && growth >= 1;
        public bool Flowering => !dead && growth >= 2;
        public CropStage Stage => dead ? CropStage.Withered : growth >= 2 ? CropStage.Flowering : growth >= 1 ? CropStage.Grown
            : growth >= .66f ? CropStage.Mid : growth >= .33f ? CropStage.Young : CropStage.Seedling;
    }

    /// <summary>A wild plant that has been taken, and the farm time at which another has grown there.</summary>
    [Serializable] public sealed class WildTaken { public long key; public double until; }

    /// <summary>Everything farming keeps in the world file. Time here is time played, so nothing dries out while the world is closed.</summary>
    [Serializable] public sealed class FarmSave
    {
        public double time; public uint next = 1;
        public List<SoilRecord> soil = new List<SoilRecord>();
        public List<CropRecord> crops = new List<CropRecord>();
        public List<WildTaken> wild = new List<WildTaken>();
    }

    public enum FarmOpKind { Till, Restore, Plant, Water, Harvest, HarvestWild, Clear } // sent as numbers: append only

    /// <summary>One request about the fields. Whoever makes it (a hand today, a plough or a ditch later) goes through the same door.</summary>
    [Serializable] public sealed class FarmOp
    {
        public FarmOpKind kind; public CropKind crop; public uint id; public long wild; public Vector3 position;
        /// <summary>The tool in hand. The host uses the one it sees a guest hold.</summary>
        public ItemId tool;
    }
}

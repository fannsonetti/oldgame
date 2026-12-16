using System.Collections.Generic;

namespace Primal.Gameplay
{
    /// <summary>
    /// What each piece of the modelled Age I sets does: woven fibre and thatch (light, cool, early padding), carved wood
    /// (the first real protection, heavy and cold), hide, and fur (the warm set). Read by the durability, armour, burden
    /// and climate tables; the older garments keep their own entries there.
    /// </summary>
    public static class AgeIClothing
    {
        public readonly struct Piece
        {
            public readonly Anatomy.ArmorMaterial material; public readonly int covers, durability; public readonly float mass; public readonly ClothingClimate climate;
            public Piece(Anatomy.ArmorMaterial material, int covers, float mass, int durability, ClothingClimate climate)
            { this.material = material; this.covers = covers; this.mass = mass; this.durability = durability; this.climate = climate; }
        }

        static int Z(params Zone[] zones) { int m = 0; foreach (var z in zones) m |= 1 << (int)z; return m; }
        static readonly int Torso = Z(Zone.Heart, Zone.Lung, Zone.Liver, Zone.Gut, Zone.Spine);
        static readonly int Hips = Z(Zone.Pelvis, Zone.Thigh), Legs = Z(Zone.Pelvis, Zone.Thigh, Zone.Shin);
        static readonly int Shin = Z(Zone.Shin), Forearm = Z(Zone.Forearm), UpperArm = Z(Zone.UpperArm), Cranium = Z(Zone.Cranium);
        static ClothingClimate C(float warmth, float wind, float shed, float damp, float shade) => new ClothingClimate(warmth, wind, shed, damp, shade);

        const Anatomy.ArmorMaterial Thatch = Anatomy.ArmorMaterial.Thatch, Fibre = Anatomy.ArmorMaterial.Fibre, Leather = Anatomy.ArmorMaterial.Leather,
            Wood = Anatomy.ArmorMaterial.Wood, Fur = Anatomy.ArmorMaterial.Fur;

        static readonly Dictionary<ItemId, Piece> pieces = new Dictionary<ItemId, Piece>
        {
            //                                     material covers  kg   wear   warmth wind  shed  damp  shade
            { ItemId.FiberTop,      new Piece(Thatch,  Torso,   .6f,  50, C(.8f, .08f, .15f, .3f, .3f)) },
            { ItemId.FiberSkirt,    new Piece(Thatch,  Hips,    .5f,  45, C(.6f, .06f, .12f, .3f, .25f)) },
            { ItemId.FiberSandals,  new Piece(Fibre,   0,       .3f,  35, C(.2f, 0,    0,    .3f, .02f)) },
            { ItemId.HideArmWraps,  new Piece(Leather, Forearm, .3f,  60, C(.5f, .04f, .02f, .4f, .04f)) },
            { ItemId.HideCap,       new Piece(Leather, Cranium, .3f,  70, C(1,   .06f, .05f, .4f, .15f)) },
            { ItemId.WoodChest,     new Piece(Wood,    Torso | UpperArm, 5.5f, 140, C(1.5f, .2f, .2f, .3f, .38f)) },   // shoulder lames included
            { ItemId.WoodBracers,   new Piece(Wood,    Forearm, .8f,  90, C(.2f, .02f, .02f, .3f, .03f)) },
            { ItemId.WoodLegGuards, new Piece(Wood,    Legs,    3,   120, C(1,   .12f, .1f,  .3f, .2f)) },
            { ItemId.WoodHelmet,    new Piece(Wood,    Cranium, 1.2f, 110, C(.4f, .03f, .03f, .3f, .2f)) },
            { ItemId.FurJacket,     new Piece(Fur,     Torso | UpperArm, 3, 130, C(9, .4f, .35f, .55f, .35f)) },
            { ItemId.FurLeggings,   new Piece(Fur,     Legs,    2,   110, C(6,   .3f, .25f, .55f, .25f)) },
            { ItemId.FurBoots,      new Piece(Fur,     Shin,    1.5f, 90, C(3,   .12f, .1f,  .55f, .05f)) },
            { ItemId.FurMitts,      new Piece(Fur,     Forearm, .6f,  70, C(1.5f, .06f, .03f, .55f, .03f)) },
            { ItemId.FurCap,        new Piece(Fur,     Cranium, .5f,  70, C(2.5f, .08f, .05f, .55f, .15f)) },
        };

        public static bool TryGet(ItemId item, out Piece piece) => pieces.TryGetValue(item, out piece);
        public static IEnumerable<ItemId> All => pieces.Keys;
    }
}

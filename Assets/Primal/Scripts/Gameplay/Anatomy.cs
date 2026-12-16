using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Where on a body a blow lands. Saved and sent as numbers: append only.</summary>
    public enum Zone : byte { Cranium, Face, Throat, Heart, Lung, Liver, Gut, Spine, Pelvis, UpperArm, Forearm, Thigh, Shin }

    /// <summary>What a weapon meets, for how fast it wears.</summary>
    public enum StruckMaterial { Flesh, Hide, Wood, Stone }

    /// <summary>
    /// Anatomy, armour and weapon wear as plain data: which zone a blow lands in, how deep its vital structure lies,
    /// what each garment stops, and how each tool blunts and breaks. The rules that use them live in
    /// <see cref="Combat.Strike"/> (on the victim's machine) and <see cref="PlayerInteraction"/> (on the wielder's).
    /// </summary>
    public static class Anatomy
    {
        /// <summary>Metres a point or edge must reach in a zone to hit what lies under it (brain, heart, artery, spine...).</summary>
        public static float VitalDepth(Zone zone)
        {
            switch (zone)
            {
                case Zone.Cranium: return .012f;  // through the skull into the brain
                case Zone.Face: return .015f;     // jaw and teeth; a point carried on .11 reaches the skull base
                case Zone.Throat: return .02f;    // the great vessels of the neck
                case Zone.Heart: return .035f;    // behind breastbone and ribs
                case Zone.Lung: case Zone.Gut: return .025f;
                case Zone.Liver: return .035f;
                case Zone.Spine: return .05f;
                case Zone.Pelvis: case Zone.UpperArm: return .03f;
                case Zone.Thigh: return .04f;     // the thigh artery runs deep
                default: return .015f;            // forearm and shin bones lie under the skin
            }
        }
        public const float FaceToBrain = .11f;

        /// <summary>How hard a blunt blow tells there.</summary>
        public static float BluntScale(Zone zone) => zone == Zone.Cranium || zone == Zone.Throat || zone == Zone.Spine ? 1.2f : zone == Zone.Face ? .8f : 1;

        public static Zone DefaultZone(BodyPart part) => part == BodyPart.Head ? Zone.Face : part == BodyPart.Torso ? Zone.Gut : AnatomicalHealth.IsLimb(part) && part <= BodyPart.RightArm ? Zone.UpperArm : Zone.Thigh;

        /// <summary>A depth for callers that only know the damage (animal bites, old messages).</summary>
        public static float EstimateDepth(float damage) => MaxDepth * (1 - Mathf.Exp(-Mathf.Max(0, damage) / 25));
        public const float MaxDepth = .14f;

        /// <summary>How readily a weapon's point or edge goes in for its energy: a thin knife far more than a broad axe.</summary>
        public static float Point(ItemId item)
        {
            switch (item)
            {
                case ItemId.BoneKnife: case ItemId.FlintKnife: return 5;
                case ItemId.Spear: case ItemId.AntlerPick: return 2.5f;
                case ItemId.Harpoon: return 2;
                case ItemId.HandAxe: return 1.5f;
                case ItemId.SpikedClub: case ItemId.JawboneClub: return .8f;
                default: return 1; // arrows, stone axe
            }
        }

        // ---------- armour ----------
        public enum ArmorMaterial : byte { None, Fibre, Leather, Wool, Steel, Thatch, Wood, Fur }
        /// <summary>Fraction of a blow a fresh layer stops, by blow kind, and the depth it takes out of a point or edge.</summary>
        public struct ArmorProfile { public float blunt, cut, stab, thickness; public float Stops(BlowKind kind) => kind == BlowKind.Blunt ? blunt : kind == BlowKind.Cut ? cut : stab; }
        // tier 1 woven fibre: a little padding, little against edges. Tier 2 dressed leather: turns edges, slows points, does little against a club.
        static readonly ArmorProfile fibre = new ArmorProfile { blunt = .15f, cut = .10f, stab = .05f, thickness = .004f };
        static readonly ArmorProfile leather = new ArmorProfile { blunt = .10f, cut = .45f, stab = .30f, thickness = .012f };
        // woven wool: thick and springy, so better than leather under a club and worse at everything sharp
        static readonly ArmorProfile wool = new ArmorProfile { blunt = .28f, cut = .18f, stab = .08f, thickness = .006f };
        // Age V steel plate over a quilted gambeson: turns nearly every edge, point and arrow or sling stone, and the padding
        // takes much of a club's force; the 4 cm of plate and padding stop most points short of anything vital
        static readonly ArmorProfile steel = new ArmorProfile { blunt = .6f, cut = .9f, stab = .82f, thickness = .04f };
        // Age I sets. Thatch: thick plaited grass, a cushion that a blade still parts. Wood: carved plates over woven
        // backing, the first armour that turns edges and points, though a club still bruises through it. Fur: hide with a
        // deep pile, a little softer under a club than bare leather and a little worse against edges.
        static readonly ArmorProfile thatch = new ArmorProfile { blunt = .22f, cut = .16f, stab = .1f, thickness = .008f };
        static readonly ArmorProfile wood = new ArmorProfile { blunt = .3f, cut = .55f, stab = .5f, thickness = .02f };
        static readonly ArmorProfile fur = new ArmorProfile { blunt = .2f, cut = .38f, stab = .25f, thickness = .018f };
        public static ArmorProfile Profile(ArmorMaterial m) => m == ArmorMaterial.Steel ? steel : m == ArmorMaterial.Wool ? wool : m == ArmorMaterial.Leather ? leather
            : m == ArmorMaterial.Fibre ? fibre : m == ArmorMaterial.Thatch ? thatch : m == ArmorMaterial.Wood ? wood : m == ArmorMaterial.Fur ? fur : default;

        public static ArmorMaterial MaterialOf(ItemId item)
        {
            switch (item)
            {
                case ItemId.Headband: case ItemId.HandWraps: return ArmorMaterial.Fibre;
                case ItemId.WoolTunic: return ArmorMaterial.Wool;
                case ItemId.Loincloth: case ItemId.HideDress: case ItemId.HideVest: case ItemId.Leggings: case ItemId.HideBoots: return ArmorMaterial.Leather;
                case ItemId.HeavyAssaultHelmet: case ItemId.HeavyAssaultChestplate:
                case ItemId.HeavyAssaultGauntlets: case ItemId.HeavyAssaultLeggings: case ItemId.HeavyAssaultBoots: return ArmorMaterial.Steel;
                default: return AgeIClothing.TryGet(item, out var piece) ? piece.material : ArmorMaterial.None;
            }
        }

        const int TorsoZones = 1 << (int)Zone.Heart | 1 << (int)Zone.Lung | 1 << (int)Zone.Liver | 1 << (int)Zone.Gut | 1 << (int)Zone.Spine;
        /// <summary>Zones a garment covers, as a mask of 1 &lt;&lt; Zone.</summary>
        public static int Covers(ItemId item)
        {
            switch (item)
            {
                case ItemId.Headband: return 1 << (int)Zone.Cranium;
                case ItemId.HandWraps: return 1 << (int)Zone.Forearm;
                case ItemId.Loincloth: return 1 << (int)Zone.Pelvis;
                case ItemId.HideDress: return TorsoZones;
                case ItemId.HideVest: return TorsoZones; // a sleeveless wrap
                case ItemId.WoolTunic: return TorsoZones | 1 << (int)Zone.UpperArm;
                case ItemId.Leggings: return 1 << (int)Zone.Pelvis | 1 << (int)Zone.Thigh; // breeches, to above the knee
                case ItemId.HideBoots: return 1 << (int)Zone.Shin;
                case ItemId.HeavyAssaultHelmet: return 1 << (int)Zone.Cranium | 1 << (int)Zone.Face | 1 << (int)Zone.Throat; // closed helm, flared over the throat
                case ItemId.HeavyAssaultChestplate: return TorsoZones | 1 << (int)Zone.UpperArm; // shoulder and upper-arm plates are part of it
                case ItemId.HeavyAssaultGauntlets: return 1 << (int)Zone.Forearm;
                case ItemId.HeavyAssaultLeggings: return 1 << (int)Zone.Pelvis | 1 << (int)Zone.Thigh | 1 << (int)Zone.Shin;
                case ItemId.HeavyAssaultBoots: return 1 << (int)Zone.Shin;
                default: return AgeIClothing.TryGet(item, out var piece) ? piece.covers : 0;
            }
        }

        // ---------- burden ----------
        /// <summary>Kilograms of a worn piece that weigh on movement. A full hide outfit costs a few percent; steel, a quarter.</summary>
        public static float WornMass(ItemId item)
        {
            switch (item)
            {
                case ItemId.Headband: return .05f;
                case ItemId.HandWraps: return .1f;
                case ItemId.Loincloth: return .2f;
                case ItemId.HideBoots: return .8f;
                case ItemId.WoolTunic: return 1;
                case ItemId.HideDress: case ItemId.Leggings: return 1.2f;
                case ItemId.HideVest: return 1.5f;
                case ItemId.HeavyAssaultHelmet: return 4.5f;
                case ItemId.HeavyAssaultChestplate: return 17.5f;
                case ItemId.HeavyAssaultGauntlets: return 3;
                case ItemId.HeavyAssaultLeggings: return 7.5f;
                case ItemId.HeavyAssaultBoots: return 4.5f;
                default: return AgeIClothing.TryGet(item, out var piece) ? piece.mass : 0;
            }
        }
        public const float FullHeavySet = 37;
        /// <summary>0 unburdened .. 1 the whole heavy set worn.</summary>
        public static float Burden(Inventory worn)
        {
            if (!worn) return 0;
            float kg = 0;
            for (int slot = Inventory.Carry; slot < Inventory.Size; slot++) if (!worn.slots[slot].Empty) kg += WornMass(worn.slots[slot].item);
            return Mathf.Clamp01(kg / FullHeavySet);
        }
        /// <summary>Walking, running and crouching speed under the burden: the full set takes off 28%.</summary>
        public static float BurdenSpeed(float burden) => 1 - .28f * burden;
        /// <summary>Jump height under the burden: the full set takes off 45%.</summary>
        public static float BurdenJump(float burden) => 1 - .45f * burden;
        /// <summary>Stamina every effort costs under the burden: the full set costs 75% more, and recovery is 30% slower.</summary>
        public static float BurdenEffort(float burden) => 1 + .75f * burden;
        public static float BurdenRecovery(float burden) => 1 - .3f * burden;

        /// <summary>
        /// Worn layers over <paramref name="zone"/> take their share of the blow and wear for it. A point or edge that no
        /// longer gets through is turned into a weaker bruise. Runs on the victim's machine, which owns its inventory.
        /// </summary>
        public static void Absorb(Inventory worn, Zone zone, ref BlowKind kind, ref float damage, ref float depth)
        {
            if (!worn) return;
            for (int slot = Inventory.Carry; slot < Inventory.Size && damage > 0; slot++)
            {
                var s = worn.slots[slot];
                if (s.Empty || (Covers(s.item) & 1 << (int)zone) == 0) continue;
                var p = Profile(MaterialOf(s.item));
                float condition = Mathf.Lerp(.4f, 1, 1 - s.craftWear / (float)Mathf.Max(1, Items.CraftDurability(s.item)));
                float stopped = damage * p.Stops(kind) * condition;
                damage -= stopped;
                // edges shred, points punch through, clubs barely mark it
                worn.Condition(slot, s.craftWear + Roll(stopped * (kind == BlowKind.Cut ? .5f : kind == BlowKind.Stab ? .35f : .12f)), s.dull);
                if (kind != BlowKind.Blunt)
                {
                    depth = Mathf.Max(0, depth - p.thickness * condition);
                    if (depth < .008f) { kind = BlowKind.Blunt; damage *= .5f; } // turned: only the force goes through
                }
            }
        }

        // ---------- weapons ----------
        /// <summary>Wear points a fresh edge can take before it is fully blunt; 0: nothing to blunt.</summary>
        public static int EdgeLife(ItemId item)
        {
            switch (item)
            {
                case ItemId.HandAxe: case ItemId.FlintKnife: return 25;
                case ItemId.BoneKnife: case ItemId.Spear: case ItemId.Harpoon: return 30;
                case ItemId.StoneAxe: case ItemId.SpikedClub: case ItemId.JawboneClub: return 40;
                case ItemId.AntlerPick: return 50;
                default: return 0;
            }
        }
        /// <summary>1 keen .. 0 fully blunt.</summary>
        public static float Sharpness(ItemStack s) { int life = EdgeLife(s.item); return life > 0 ? 1 - Mathf.Clamp01(s.dull / (float)life) : 1; }

        /// <summary>How much harder a tool wears on hard things: knapped flint chips, ground stone and wood hold.</summary>
        public static float Brittleness(ItemId item)
        {
            switch (item)
            {
                case ItemId.HandAxe: case ItemId.FlintKnife: return 1.6f;
                case ItemId.SpikedClub: return 1.3f;
                case ItemId.BoneKnife: return 1.2f;
                case ItemId.Spear: case ItemId.Harpoon: case ItemId.JawboneClub: case ItemId.StoneAxe: return 1;
                case ItemId.AntlerPick: return .7f;
                default: return .8f; // wood, the maul's heavy stone
            }
        }

        /// <summary>How much of its work a fully blunt edge still does at harvesting and knife work, against 1 for a keen one.</summary>
        public static float BluntWork = .45f;
        /// <summary>Wear and edge lost per blow on rock, against 1 for wood. No tool here is made for it.</summary>
        public static float StoneWear = 10, StoneEdgeLoss = 12;
        /// <summary>Multiplier on wear and edge lost when a blade not made for felling is swung at wood.</summary>
        public static float WrongToolWear = 4;
        /// <summary>How much of its work a tool still does at this keenness; 1 for things with no edge.</summary>
        public static float WorkingEdge(ItemId item, float keen) => EdgeLife(item) > 0 ? Mathf.Lerp(BluntWork, 1, Mathf.Clamp01(keen)) : 1;
        public static float WorkingEdge(Inventory inventory, int slot) =>
            !inventory || slot < 0 || slot >= Inventory.Size || inventory.slots[slot].Empty ? 1 : WorkingEdge(inventory.slots[slot].item, Sharpness(inventory.slots[slot]));
        static float Misuse(ItemId item, StruckMaterial struck) =>
            struck == StruckMaterial.Wood && EdgeLife(item) > 0 && !ResourceField.CanBreakStone(item) ? WrongToolWear : 1;

        static float BaseWear(StruckMaterial m) => m == StruckMaterial.Stone ? StoneWear : m == StruckMaterial.Wood ? 1 : m == StruckMaterial.Hide ? .6f : .25f;
        static float Hardness(StruckMaterial m) => m == StruckMaterial.Stone ? 1 : m == StruckMaterial.Wood ? .4f : m == StruckMaterial.Hide ? .2f : 0;
        static float EdgeLoss(StruckMaterial m) => m == StruckMaterial.Stone ? StoneEdgeLoss : m == StruckMaterial.Wood ? 1 : m == StruckMaterial.Hide ? .8f : .3f;

        /// <summary>One blow's toll on the tool in <paramref name="slot"/>: condition always, edge too if it has one.</summary>
        public static void Wear(Inventory inventory, int slot, StruckMaterial struck)
        {
            if (!inventory || slot < 0 || slot >= Inventory.Size) return;
            var s = inventory.slots[slot];
            if (s.Empty || Items.CraftDurability(s.item) <= 0) return;
            float misuse = Misuse(s.item, struck);
            float wear = BaseWear(struck) * Mathf.Lerp(1, Brittleness(s.item), Hardness(struck)) * misuse;
            int dull = EdgeLife(s.item) > 0 ? Mathf.Min(EdgeLife(s.item), s.dull + Roll(EdgeLoss(struck) * Brittleness(s.item) * misuse)) : 0;
            inventory.Condition(slot, s.craftWear + Roll(wear), dull);
        }

        /// <summary>Condition a sharpening takes: knapping a fresh edge onto flint removes more than grinding bone or stone.</summary>
        public static int SharpenCost(ItemStack s) => Mathf.CeilToInt(s.dull * (s.item == ItemId.HandAxe || s.item == ItemId.FlintKnife || s.item == ItemId.SpikedClub || s.item == ItemId.Spear ? .5f : .25f));
        public static bool CanSharpen(ItemStack s) => !s.Empty && EdgeLife(s.item) > 0 && s.dull > 0 && s.craftWear + SharpenCost(s) < Items.CraftDurability(s.item);

        /// <summary>A fractional amount as a whole one, rounding up with the chance of the fraction.</summary>
        public static int Roll(float x) { x = Mathf.Max(0, x); int whole = (int)x; return whole + (Random.value < x - whole ? 1 : 0); }

        public static string Name(Zone zone)
        {
            switch (zone)
            {
                case Zone.Cranium: return "Skull pierced";
                case Zone.Face: return "Jaw broken";
                case Zone.Throat: return "Neck vessel cut";
                case Zone.Heart: return "Heart pierced";
                case Zone.Lung: return "Lung punctured";
                case Zone.Liver: return "Liver pierced";
                case Zone.Gut: return "Gut wound";
                case Zone.Spine: return "Spine struck";
                case Zone.Pelvis: return "Hip bone struck";
                case Zone.UpperArm: return "Arm artery cut";
                case Zone.Thigh: return "Thigh artery cut";
                default: return "Bone struck";
            }
        }
    }
}

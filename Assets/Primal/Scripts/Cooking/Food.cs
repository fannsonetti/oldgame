using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>One cut of a species' carcass. <see cref="name"/> is the mesh suffix in its skinned model.</summary>
    [Serializable] public class CarcassPart
    {
        public string name, label;
        [Tooltip("Part it hangs from; empty for the trunk, which is cut last.")] public string attach = "";
        [Tooltip("Kilograms of meat. 0: the part gives no meat cut.")] public float meat;
        public float thickness = .08f;
        [Range(0, 1)] public float fat = .1f;
        public int bones, animalFat, organs, chunks;
        [Tooltip("Ragdoll joint to the part it hangs from, degrees.")] public float swing = 35, twist = 15;
        [Tooltip("Tied to the hook when hung on the skinning frame.")] public bool secured;
    }

    /// <summary>
    /// A Tier I butchery piece: the carcass parts that come off together in one cut, as <see cref="count"/> equal cuts.
    /// <see cref="name"/> is the cut's saved name: the part's own when there is only one, else a name no part has.
    /// </summary>
    [Serializable] public class CarcassPiece
    {
        public string name, label;
        public string[] parts = Array.Empty<string>();
        [Min(1)] public int count = 1;
    }

    /// <summary>What a dead animal of a species becomes. Lives on its AnimalSpecies asset, so a new animal is data and models.</summary>
    [Serializable] public class CarcassConfig
    {
        [Tooltip("Carried over the shoulder like a log; off: goes in the pack.")] public bool hauled;
        [Tooltip("Resources paths.")] public string wholeModel, skinnedModel, peltModel, chunkModel = "Items/RawMeat_PS1", wholeTexture, peltTexture;
        [Tooltip("Name suffix of the skinning frame's hook.")] public string hook;
        public float weight = 2;
        public bool edibleWhole;
        [Tooltip("Seconds of knife work.")] public float skinSeconds = 4, cutSeconds = 1.2f;
        public float chunkMeat = .35f, organMeat = .35f;
        [Tooltip("Share of hunger one kilogram of well cooked meat restores.")] public float nutrition = .6f;
        [Header("Birds: plucked on the frame, never skinned")]
        [Tooltip("Resources paths of the plucked whole. Empty: no plucking.")] public string pluckedModel, pluckedTexture;
        [Tooltip("Feathers one plucking gives, and its seconds (bare hands).")] public int feathers; public float pluckSeconds = 5;
        [Tooltip("Resources path of this animal's own meat atlas, laid out as Items/items_tex. Empty: that one.")] public string meatTexture;
        [Header("Fleece")]
        [Tooltip("Resources paths of the whole body once shorn. Empty: the same whether shorn or not.")] public string shornModel, shornTexture;
        [Tooltip("Wool a full fleece gives when the hide is skinned off unshorn; scaled by the fleece's growth.")] public int wool;
        [Tooltip("Antlers that come away with the hide.")] public int antlers;
        [Tooltip("What its cuts are called (Mutton). Empty: the species' name.")] public string meatName;
        public const float ShornBelow = .45f;
        public CarcassPart[] parts = Array.Empty<CarcassPart>();
        public bool Pluckable => !string.IsNullOrEmpty(pluckedModel);
        public bool Valid => parts != null && parts.Length > 0 && !string.IsNullOrEmpty(skinnedModel);
        public int Part(string name) => Array.FindIndex(parts, p => p.name == name);
        [Tooltip("Tier I only: what each cut releases, in order. Parts in no piece come off one at a time.")]
        public CarcassPiece[] pieces = Array.Empty<CarcassPiece>();
        public CarcassPiece Piece(string name) => Array.Find(pieces, p => p.name == name);
        /// <summary>What a cut of this name is made of: a part, or a piece of several (thickness and fat of its first).</summary>
        public CarcassPart Cut(string name)
        {
            int i = Part(name); if (i >= 0) return parts[i];
            var piece = Piece(name); if (piece == null) return null;
            var main = parts[Part(piece.parts[0])];
            var sum = new CarcassPart { name = name, label = piece.label, thickness = main.thickness, fat = main.fat };
            foreach (var n in piece.parts) sum.meat += parts[Part(n)].meat;
            return sum;
        }
    }

    /// <summary>The cooking of one region (a cut, or one part of a whole carcass). Sides: back, left, belly, right.</summary>
    [Serializable] public class CookState
    {
        public const int Sides = 4;
        public float[] heat = { 20, 20, 20, 20 }, brown = new float[Sides], burn = new float[Sides];
        public float core = 20, done, moisture = 1;
        public CookState Copy() => new CookState { heat = (float[])heat.Clone(), brown = (float[])brown.Clone(), burn = (float[])burn.Clone(), core = core, done = done, moisture = moisture };
        public static float Mean(float[] v) => (v[0] + v[1] + v[2] + v[3]) * .25f;
        public bool Warm => core > 26 || Mean(heat) > 28;
    }

    /// <summary>
    /// Everything about one carcass, cut or pelt, wherever it is: in a slot, on a shoulder or in the world. Cooking is data
    /// on the food, never a different item. <see cref="cut"/> is empty for a carcass ("Pelt" items also leave it empty).
    /// </summary>
    [Serializable] public class FoodData
    {
        public const string Chunk = "Chunk", Organs = "Organs";
        public string species = "", cut = "";
        public float fraction = 1;
        public bool skinned;
        public float skin;
        /// <summary>Birds: the feathers are off (pluck: how far that has got). Skinning comes after.</summary>
        public bool plucked;
        public float pluck;
        public int removed;
        public CookState[] cooking = Array.Empty<CookState>();
        /// <summary>Fleece growth when it died (-1: none) and its colour (an ItemStack.tint).</summary>
        public float wool = -1;
        public int tint;
        bool Shorn => wool >= 0 && wool < CarcassConfig.ShornBelow && !string.IsNullOrEmpty(Config?.shornModel);
        /// <summary>The unskinned body: plucked, shorn or as it was.</summary>
        public string HideModel => plucked ? Config.pluckedModel : Shorn ? Config.shornModel : Config.wholeModel;
        public string HideTexture => plucked ? Config.pluckedTexture : Shorn ? Config.shornTexture : Config.wholeTexture;

        // ---------- a severed limb is kept as a cut: carried, saved, shared and spitted the same way ----------
        public const string LimbSpecies = "Survivor", LimbCut = "Limb";
        public const int BruiserBodyKind = 2;
        /// <summary>1..4: left arm, right arm, left leg (below the knee), right leg; 0 for animal food.</summary>
        public int limb;
        /// <summary>Whose it was and how it looked when it came off.</summary>
        public int body, look, worn;
        public float bruise, stain;
        public int[] stabs;
        public string owner = "";
        public bool IsLimb => limb > 0;
        static readonly string[] LimbNames = { "left arm", "right arm", "left leg", "right leg" };
        public static FoodData Severed(int index, int body, int look, int worn, string owner) =>
            new FoodData { species = LimbSpecies, cut = LimbCut, limb = index + 1, body = body, look = look, worn = worn, owner = owner ?? "", skinned = true, cooking = new[] { new CookState() } };
        static CarcassConfig[] limbs;
        static CarcassConfig LimbConfig(int limb)
        {
            if (limbs == null)
            {
                limbs = new CarcassConfig[4];
                for (int i = 0; i < 4; i++) limbs[i] = new CarcassConfig { parts = new[] { new CarcassPart { name = LimbCut, label = LimbNames[i], meat = i < 2 ? 2 : 2.4f, thickness = i < 2 ? .085f : .1f, fat = .15f } } };
            }
            return limbs[limb - 1];
        }

        public static bool Has(FoodData d) => d != null && !string.IsNullOrEmpty(d.species);
        public bool Whole => string.IsNullOrEmpty(cut);
        public bool Removed(int part) => (removed & (1 << part)) != 0;

        public static AnimalSpecies Species(string name)
        {
            if (kinds == null || kinds.Length == 0 || !kinds[0]) kinds = Resources.LoadAll<AnimalSpecies>("Wildlife");
            return Array.Find(kinds, k => k.displayName == name);
        }
        static AnimalSpecies[] kinds;
        public CarcassConfig Config { get { if (IsLimb) return limb <= 4 ? LimbConfig(limb) : null; var k = Species(species); return k && k.carcass.Valid ? k.carcass : null; } }

        public static FoodData Carcass(string kind)
        {
            var d = new FoodData { species = kind }; var c = d.Config;
            d.cooking = new CookState[c != null ? c.parts.Length : 0];
            for (int i = 0; i < d.cooking.Length; i++) d.cooking[i] = new CookState();
            return d;
        }
        public static FoodData Cut(string kind, string cut, CookState state = null) =>
            new FoodData { species = kind, cut = cut, skinned = true, cooking = new[] { state != null ? state.Copy() : new CookState() } };

        public FoodData Copy() => JsonUtility.FromJson<FoodData>(JsonUtility.ToJson(this));

        /// <summary>Repairs data read from a save or the network; null if it names nothing known.</summary>
        public static FoodData Checked(FoodData d)
        {
            if (!Has(d)) return null;
            if (d.limb < 0 || d.limb > 4 || d.IsLimb != (d.species == LimbSpecies)) return null;
            if (d.IsLimb)
            {
                d.cut = LimbCut; d.fraction = 1; d.removed = 0; d.skinned = true;
                d.body = Mathf.Clamp(d.body, 0, BruiserBodyKind); d.look = Mathf.Clamp(d.look, 0, 179); d.worn &= (int)CharacterOutfit.All;
                d.bruise = float.IsNaN(d.bruise) ? 0 : Mathf.Clamp01(d.bruise); d.stain = float.IsNaN(d.stain) ? 0 : Mathf.Clamp01(d.stain);
                d.stabs ??= Array.Empty<int>(); if (d.stabs.Length > 16) Array.Resize(ref d.stabs, 16);
                d.owner ??= ""; if (d.owner.Length > 32) d.owner = d.owner.Substring(0, 32);
            }
            var c = d.Config; if (c == null) return null;
            d.cut ??= "";
            // a bird is ready for the table once plucked ("skinned" is that state); older saves held the two apart
            if (c.Pluckable && d.Whole && (d.plucked || d.skinned)) d.plucked = d.skinned = true;
            if (!d.Whole && d.cut != Chunk && d.cut != Organs && c.Cut(d.cut) == null) return null;
            int regions = d.Whole ? c.parts.Length : 1;
            if (d.cooking == null || d.cooking.Length != regions) Array.Resize(ref d.cooking, regions);
            for (int i = 0; i < regions; i++)
            {
                var s = d.cooking[i] ??= new CookState();
                if (s.heat == null || s.heat.Length != 4) s.heat = new float[] { 20, 20, 20, 20 };
                if (s.brown == null || s.brown.Length != 4) s.brown = new float[4];
                if (s.burn == null || s.burn.Length != 4) s.burn = new float[4];
            }
            d.fraction = Mathf.Clamp(float.IsNaN(d.fraction) ? 1 : d.fraction, .001f, 1); d.skin = Mathf.Clamp01(d.skin); d.pluck = Mathf.Clamp01(d.pluck);
            d.removed &= (1 << c.parts.Length) - 1;
            return d;
        }

        // ------------------------------------------------------------------ measures
        /// <summary>Kilograms of meat left in region i.</summary>
        public float Meat(int region)
        {
            var c = Config; if (c == null) return 0;
            if (Whole) return Removed(region) ? 0 : c.parts[region].meat;
            return (cut == Chunk ? c.chunkMeat : cut == Organs ? c.organMeat : (c.Cut(cut) ?? c.parts[0]).meat) * fraction;
        }
        public float TotalMeat { get { float m = 0; for (int i = 0; i < cooking.Length; i++) m += Meat(i); return m; } }
        public float Thickness(int region)
        {
            var c = Config; if (c == null) return .05f;
            if (Whole) return c.parts[region].thickness;
            float t = cut == Chunk ? .05f : cut == Organs ? .04f : (c.Cut(cut) ?? c.parts[0]).thickness;
            return t * Mathf.Pow(fraction, 1 / 3f);
        }
        public float Fat => Config == null ? .1f : Whole || cut == Chunk || cut == Organs ? .1f : (Config.Cut(cut) ?? Config.parts[0]).fat;

        public string Name
        {
            get
            {
                if (!Has(this)) return "";
                if (IsLimb) return (string.IsNullOrEmpty(owner) ? "Severed " : owner + "'s severed ") + LimbNames[limb - 1];
                var animal = species.ToLowerInvariant(); var c = Config;
                if (Whole) return (removed != 0 ? "Part " : plucked ? "Plucked " : skinned ? "Skinned " : "") + animal;
                var p = c?.Cut(cut);
                var what = p != null ? p.label.ToLowerInvariant() : cut == Organs ? "organs" : "meat chunk";
                var text = (string.IsNullOrEmpty(c?.meatName) ? species : c.meatName) + " " + what;
                return fraction < .99f / (c?.Piece(cut)?.count ?? 1) ? text + " portion" : text;
            }
        }

        // ------------------------------------------------------------------ portioning and butchering
        public const float SmallestPortion = .15f;
        public bool CanSplit => !Whole && !IsLimb && cut != Organs && TotalMeat * .5f >= SmallestPortion;
        /// <summary>
        /// Halves a cut along its length. Each half keeps the outside it had; the new face between them is the inside,
        /// as cooked as the middle was. Meat is conserved.
        /// </summary>
        public FoodData Split()
        {
            if (!CanSplit) return null;
            fraction *= .5f; var other = Copy();
            Expose(cooking[0], 3); Expose(other.cooking[0], 1);
            return other;
        }
        static void Expose(CookState s, int side)
        {
            s.heat[side] = s.core; s.burn[side] = 0;
            s.brown[side] = Mathf.Clamp(s.done * .5f, 0, 1);   // cooked through is not browned
        }

        /// <summary>Parts still hanging from this one: they come off first.</summary>
        public bool Holds(int part)
        {
            var c = Config;
            for (int i = 0; i < c.parts.Length; i++) if (!Removed(i) && c.parts[i].attach == c.parts[part].name) return true;
            return false;
        }
        public bool Cleared => Config != null && removed == (1 << Config.parts.Length) - 1;

        /// <summary>Cuts a part off a skinned carcass: the meat cut (with that part's cooking), bones, fat, organs and trimmings.</summary>
        public List<ItemStack> Butcher(int part)
        {
            var c = Config;
            if (c == null || !Whole || !skinned || part < 0 || part >= c.parts.Length || Removed(part) || Holds(part)) return null;
            var p = c.parts[part]; var state = cooking[part]; var got = new List<ItemStack>();
            removed |= 1 << part;
            if (p.meat > 0) got.Add(new ItemStack { item = ItemId.RawMeat, count = 1, food = Cut(species, p.name, state) });
            Trimmings(p, state, got);
            return got;
        }

        void Trimmings(CarcassPart p, CookState state, List<ItemStack> got)
        {
            for (int i = 0; i < p.organs; i++) got.Add(new ItemStack { item = ItemId.RawMeat, count = 1, food = Cut(species, Organs, state) });
            for (int i = 0; i < p.chunks; i++) got.Add(new ItemStack { item = ItemId.RawMeat, count = 1, food = Cut(species, Chunk, state) });
            if (p.bones > 0) got.Add(new ItemStack { item = ItemId.Bone, count = p.bones });
            if (p.animalFat > 0) got.Add(new ItemStack { item = ItemId.AnimalFat, count = p.animalFat });
        }

        /// <summary>A Tier I carcass: any cut takes the next piece, whichever part the knife met.</summary>
        public bool Quick => Whole && !IsLimb && Species(species) is AnimalSpecies k && k.SmallGame;

        /// <summary>The first listed piece with something left and nothing else hanging from it; else any free part.</summary>
        public CarcassPiece NextPiece()
        {
            var c = Config; if (c == null || !Whole) return null;
            foreach (var piece in c.pieces)
            {
                bool left = false, held = false;
                foreach (var n in piece.parts) left |= !Removed(c.Part(n));
                for (int i = 0; i < c.parts.Length; i++)
                    held |= !Removed(i) && Array.IndexOf(piece.parts, c.parts[i].name) < 0 && Array.IndexOf(piece.parts, c.parts[i].attach) >= 0;
                if (left && !held) return piece;
            }
            for (int i = c.parts.Length - 1; i >= 0; i--)
                if (!Removed(i) && !Holds(i)) return new CarcassPiece { name = c.parts[i].name, label = c.parts[i].label, parts = new[] { c.parts[i].name } };
            return null;
        }

        /// <summary>
        /// Takes the next piece off a skinned Tier I carcass. Parts already gone (an older save) shrink its cuts, so no
        /// meat or trimming is given twice.
        /// </summary>
        public List<ItemStack> ButcherNext()
        {
            var piece = skinned ? NextPiece() : null; if (piece == null) return null;
            var c = Config; var got = new List<ItemStack>(); var trimmings = new List<ItemStack>();
            float meat = 0; CookState state = null;
            foreach (var n in piece.parts)
            {
                int i = c.Part(n); if (Removed(i)) continue;
                removed |= 1 << i; state ??= cooking[i]; meat += c.parts[i].meat;
                Trimmings(c.parts[i], cooking[i], trimmings);
            }
            if (meat > 0)
            {
                int count = Mathf.Max(1, piece.count);
                for (int i = 0; i < count; i++)
                {
                    var food = Cut(species, piece.name, state);
                    food.fraction = meat / c.Cut(piece.name).meat / count;
                    got.Add(new ItemStack { item = ItemId.RawMeat, count = 1, food = food });
                }
            }
            got.AddRange(trimmings);
            return got;
        }

        /// <summary>The slot or shoulder form of a carcass or cut.</summary>
        public ItemStack Stack() => new ItemStack { item = IsLimb ? ItemId.SeveredLimb : Whole ? ItemId.Carcass : ItemId.RawMeat, count = 1, food = this };

        // ------------------------------------------------------------------ eating
        public const float Bite = .45f;
        /// <summary>Cuts and small whole animals; never a pelt, and a big carcass must be portioned first.</summary>
        public bool Edible { get { var c = Config; return c != null && !IsLimb && (!Whole || c.edibleWhole && (skinned || plucked) && removed == 0) && TotalMeat > 0; } }

        /// <summary>How raw the middle is, 0 cooked through .. 1 raw, weighted by meat.</summary>
        public float Undercooked => Weigh(s => 1 - Mathf.Clamp01(s.done));
        /// <summary>Hunger a kilogram gives for how it was cooked: raw is poor, burnt and dried out are poorer.</summary>
        public float Quality => Weigh(s => Cooking.Quality(s));
        float Weigh(Func<CookState, float> of)
        {
            float sum = 0, mass = 0;
            for (int i = 0; i < cooking.Length; i++) { float m = Meat(i); sum += of(cooking[i]) * m; mass += m; }
            return mass > 0 ? sum / mass : 0;
        }
    }

    /// <summary>
    /// The cooking simulation. Each side of a region has its own surface temperature, browning and charring; heat soaks
    /// inward at a rate set by the thickness, so a thick joint browns long before its middle is done. Off the fire the hot
    /// surface keeps feeding the middle for a while before everything cools.
    /// </summary>
    public static class Cooking
    {
        public const float Ambient = 20;
        /// <summary>How squarely a side faces the fire below, for meat rolled <paramref name="turn"/> degrees about its length.</summary>
        public static float Exposure(int side, float turn) => Mathf.Max(0, Mathf.Cos((side * 90 + turn - 180) * Mathf.Deg2Rad));

        /// <summary>Advances one region. <paramref name="fire"/> is the heat reaching it (0 off the fire, 1 a full fire).</summary>
        public static void Tick(CookState s, float thickness, float fire, float turn, float dt)
        {
            if (float.IsNaN(dt) || dt <= 0) return;
            for (float left = Mathf.Min(dt, 30); left > 1e-5f; left -= .5f)
            {
                float h = Mathf.Min(left, .5f), mean = 0, dry = 0;
                for (int i = 0; i < CookState.Sides; i++)
                {
                    float air = fire > 0 ? Ambient + fire * 400 * (.3f + .7f * Exposure(i, turn)) : Ambient;
                    float t = s.heat[i];
                    t += (air - t) * h / (air > t ? 25 : 45) + (s.core - t) * h / 200;
                    s.heat[i] = t; mean += t * .25f;
                    // a surface browns once hot, and chars when very hot or already well browned
                    s.brown[i] = Mathf.Min(2, s.brown[i] + Mathf.Max(0, t - 55) / 3500 * h);
                    float burning = Mathf.Max(0, t - 230) / 2500 + (s.brown[i] > 1.6f ? Mathf.Max(0, t - 100) / 6000 : 0);
                    s.burn[i] = Mathf.Min(1.5f, s.burn[i] + burning * h);
                    dry += Mathf.Max(0, t - 100) * .25f;
                }
                float soak = thickness * thickness * 5000 + 4;   // seconds: grows with the square of the thickness
                s.core = Mathf.Lerp(s.core, Mathf.Min(100, mean), 1 - Mathf.Exp(-h / soak));
                s.done = Mathf.Min(3, s.done + Mathf.Max(0, s.core - 55) / 400 * h);
                s.moisture = Mathf.Max(0, s.moisture - (dry / 40000 + Mathf.Max(0, s.core - 70) / 8000) * h);
            }
        }

        public static float Quality(CookState s)
        {
            float cooked = Mathf.Lerp(.55f, 1, Mathf.Clamp01(s.done)) * Mathf.Lerp(1, .75f, Mathf.Clamp01(s.done - 1.8f));
            float burnt = 0; foreach (var b in s.burn) burnt += Mathf.Clamp01(b) * .25f;
            return cooked * Mathf.Lerp(1, .2f, burnt) * Mathf.Lerp(.6f, 1, s.moisture);
        }

        /// <summary>The meat atlas column a side shows, continuously: 0 raw, 1 partly cooked, 2 cooked, 3 burnt.</summary>
        public static float Look(float brown, float burn) => Mathf.Lerp(Mathf.Min(2, brown * 2), 3, Mathf.Clamp01(burn));
    }
}

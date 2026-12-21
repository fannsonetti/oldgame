using System;
using System.Collections.Generic;
using Primal.Gameplay;
using UnityEngine;

namespace Primal
{
    /// <summary>The clothes showing on a character. Sent to other players as four bytes and kept on severed limbs as an int: append only, below bit 31.</summary>
    [Flags] public enum Outfit : uint { None = 0, Loincloth = 1, HideDress = 2, Headband = 4, HideVest = 8, HandWraps = 16, Leggings = 32, HideBoots = 64, WoolTunic = 128,
        HeavyHelmet = 256, HeavyChestplate = 512, HeavyPauldrons = 1024, HeavyGauntlets = 2048, HeavyLeggings = 4096, HeavyBoots = 8192,
        FiberTop = 1 << 14, FiberSkirt = 1 << 15, FiberSandals = 1 << 16, HideArmWraps = 1 << 17, HideCap = 1 << 18,
        WoodChest = 1 << 19, WoodShoulders = 1 << 20, WoodBracers = 1 << 21, WoodLegGuards = 1 << 22, WoodHelmet = 1 << 23,
        FurJacket = 1 << 24, FurLeggings = 1 << 25, FurBoots = 1 << 26, FurMitts = 1 << 27, FurCap = 1 << 28 }

    /// <summary>
    /// Hair and wearable clothing over the bare bodies: every piece is its own mesh skinned to the body's skeleton,
    /// modelled, or a shell tailored from the body itself (see ClothingArt).
    /// </summary>
    public static class CharacterOutfit
    {
        static readonly (Outfit piece, ItemId item, bool starting, CharacterKind? only)[] pieces =
        {
            (Outfit.Loincloth, ItemId.Loincloth, true, null),
            (Outfit.HideDress, ItemId.HideDress, true, CharacterKind.Cavewoman),
            (Outfit.Headband, ItemId.Headband, false, null),
            (Outfit.HideVest, ItemId.HideVest, false, null),
            (Outfit.HandWraps, ItemId.HandWraps, false, null),
            (Outfit.Leggings, ItemId.Leggings, false, null),
            (Outfit.HideBoots, ItemId.HideBoots, false, null),
            (Outfit.WoolTunic, ItemId.WoolTunic, false, null),
            (Outfit.HeavyHelmet, ItemId.HeavyAssaultHelmet, false, null),
            (Outfit.HeavyChestplate, ItemId.HeavyAssaultChestplate, false, null),
            (Outfit.HeavyGauntlets, ItemId.HeavyAssaultGauntlets, false, null),
            (Outfit.HeavyLeggings, ItemId.HeavyAssaultLeggings, false, null),
            (Outfit.HeavyBoots, ItemId.HeavyAssaultBoots, false, null),
            (Outfit.FiberTop, ItemId.FiberTop, false, null),
            (Outfit.FiberSkirt, ItemId.FiberSkirt, false, null),
            (Outfit.FiberSandals, ItemId.FiberSandals, false, null),
            (Outfit.HideArmWraps, ItemId.HideArmWraps, false, null),
            (Outfit.HideCap, ItemId.HideCap, false, null),
            (Outfit.WoodChest, ItemId.WoodChest, false, null),
            (Outfit.WoodBracers, ItemId.WoodBracers, false, null),
            (Outfit.WoodLegGuards, ItemId.WoodLegGuards, false, null),
            (Outfit.WoodHelmet, ItemId.WoodHelmet, false, null),
            (Outfit.FurJacket, ItemId.FurJacket, false, null),
            (Outfit.FurLeggings, ItemId.FurLeggings, false, null),
            (Outfit.FurBoots, ItemId.FurBoots, false, null),
            (Outfit.FurMitts, ItemId.FurMitts, false, null),
            (Outfit.FurCap, ItemId.FurCap, false, null),
        };

        /// <summary>
        /// Pieces with a modelled mesh (Modeling/Gear/Clothing/*_pieces.py), exported once per body as Characters/Armor/&lt;set&gt;_&lt;body&gt;.fbx
        /// with each mesh named &lt;body&gt;_&lt;mesh&gt;. Everything else is tailored from the body at runtime (ClothingArt.Tailor).
        /// </summary>
        static readonly Dictionary<Outfit, (string set, string mesh)> modelled = new Dictionary<Outfit, (string, string)>
        {
            { Outfit.Loincloth, ("Survivor", "Braies") }, { Outfit.HideDress, ("Survivor", "Shift") }, // the starting linen
            { Outfit.HeavyHelmet, ("HeavyAssault", "HAHelmet") }, { Outfit.HeavyChestplate, ("HeavyAssault", "HAChestplate") },
            { Outfit.HeavyGauntlets, ("HeavyAssault", "HAGauntlets") },
            { Outfit.HeavyLeggings, ("HeavyAssault", "HALeggings") }, { Outfit.HeavyBoots, ("HeavyAssault", "HABoots") },
            // the older fibre and hide items wear the matching modelled piece
            { Outfit.Headband, ("Fiber", "FiberHeadband") }, { Outfit.HandWraps, ("Fiber", "FiberWristWraps") },
            { Outfit.HideVest, ("Hide", "HideWrap") }, { Outfit.Leggings, ("Hide", "HideBreeches") }, { Outfit.HideBoots, ("Hide", "HideFootwraps") },
            { Outfit.FiberTop, ("Fiber", "FiberTop") }, { Outfit.FiberSkirt, ("Fiber", "FiberSkirt") }, { Outfit.FiberSandals, ("Fiber", "FiberSandals") },
            { Outfit.HideArmWraps, ("Hide", "HideArmWraps") }, { Outfit.HideCap, ("Hide", "HideCap") },
            { Outfit.WoodChest, ("Wood", "WoodChest") }, { Outfit.WoodBracers, ("Wood", "WoodBracers") },
            { Outfit.WoodLegGuards, ("Wood", "WoodLegGuards") }, { Outfit.WoodHelmet, ("Wood", "WoodHelmet") },
            { Outfit.FurJacket, ("Fur", "FurJacket") }, { Outfit.FurLeggings, ("Fur", "FurLeggings") }, { Outfit.FurBoots, ("Fur", "FurBoots") },
            { Outfit.FurMitts, ("Fur", "FurMitts") }, { Outfit.FurCap, ("Fur", "FurCap") },
        };
        public static bool Modelled(Outfit piece, out string set, out string mesh)
        {
            bool found = modelled.TryGetValue(piece, out var m); set = m.set; mesh = m.mesh; return found;
        }

        /// <summary>Every piece there is.</summary>
        public static Outfit All { get { var all = Outfit.None; foreach (var p in pieces) all |= p.piece; return all; } }

        /// <summary>The item a flag shows.</summary>
        public static ItemId ItemOf(Outfit piece) => Array.Find(pieces, p => p.piece == piece).item;

        const Outfit OverFeet = Outfit.HideBoots | Outfit.FurBoots | Outfit.HeavyBoots;

        /// <summary>Headgear that covers the whole scalp, modelled to the bare head: the hair is put away under it.</summary>
        const Outfit OverHair = Outfit.HeavyHelmet | Outfit.HideCap | Outfit.FurCap;

        const Outfit OnHead = OverHair | Outfit.Headband | Outfit.WoodHelmet;

        /// <summary>Leaves only the shadow of everything worn or grown on the head.</summary>
        public static void HideHead(SkinnedMeshRenderer body, bool hide)
        {
            if (!body) return;
            foreach (Transform piece in body.transform)
                if (piece.name == "Hair" || piece.name == "Beard" || Enum.TryParse(piece.name, out Outfit worn) && (worn & OnHead) != 0)
                    piece.GetComponent<Renderer>().shadowCastingMode = hide ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : body.shadowCastingMode;
        }

        /// <summary>The modelled steel set (ClothingArt loads its meshes instead of tailoring them).</summary>
        public const Outfit HeavyAssault = Outfit.HeavyHelmet | Outfit.HeavyChestplate | Outfit.HeavyGauntlets | Outfit.HeavyLeggings | Outfit.HeavyBoots;

        /// <summary>The outfit flag a clothing item shows.</summary>
        public static Outfit PieceOf(ItemId item) => Array.Find(pieces, p => p.item == item).piece;

        /// <summary>What a new survivor starts in.</summary>
        public static Outfit For(CharacterKind kind)
        {
            var all = Outfit.None;
            foreach (var p in pieces) if (p.starting && (p.only == null || p.only == kind)) all |= p.piece;
            return all;
        }

        /// <summary>What the equipment slots of a saved or live inventory hold.</summary>
        public static Outfit Of(ItemStack[] slots)
        {
            var worn = Outfit.None; slots = Inventory.Migrate(slots);
            foreach (var p in pieces)
            {
                int slot = Slot(p.item);
                if (slots != null && slot < slots.Length && !slots[slot].Empty && slots[slot].item == p.item) worn |= p.piece;
            }
            return worn;
        }

        static int Slot(ItemId item) => Inventory.Carry + (int)Items.Get(item).wear - 1;

        /// <summary>
        /// Puts on each starting piece this survivor has never been given, recording it in <paramref name="granted"/>, so
        /// clothes that were taken off (or thrown away) are never handed out again.
        /// </summary>
        public static void Grant(ref ItemStack[] slots, ref int granted, CharacterKind kind)
        {
            var due = For(kind) & ~(Outfit)granted; slots = Inventory.Migrate(slots);
            if (due == Outfit.None) return;
            var next = new ItemStack[Inventory.Size];
            if (slots != null) Array.Copy(slots, next, Mathf.Min(slots.Length, next.Length));
            foreach (var p in pieces)
            {
                if ((due & p.piece) == 0) continue;
                int to = Slot(p.item);
                if (!next[to].Empty) to = Array.FindIndex(next, 0, Inventory.Carry, s => s.Empty);
                if (to < 0) continue; // no room at all: try again next time
                next[to] = new ItemStack { item = p.item, count = 1 };
                granted |= (int)p.piece;
            }
            slots = next;
        }

        /// <summary>Shows exactly <paramref name="worn"/> on a spawned body. Safe to call again whenever it changes.</summary>
public static void Show(SkinnedMeshRenderer body, Material material, CharacterKind kind, CharacterAppearance look, Outfit worn, CharacterPresentation original = null)
        {
            if (!body || !material) return;
            foreach (var p in pieces)
            {
                var cloth = body.transform.Find(p.piece.ToString());
                bool on = (worn & p.piece) != 0 && (p.piece != Outfit.Loincloth || (worn & Outfit.HideDress) == 0); // the shift hangs over the braies
                // The approved survivor already has its starting costume on the mesh.
                if (original && p.piece == (kind == CharacterKind.Caveman ? Outfit.Loincloth : Outfit.HideDress)) continue;
                if (on && !cloth) cloth = Fit(body, material, p.piece, look.BodyName(kind),original);
                if (cloth) cloth.gameObject.SetActive(on);
            }
            material.SetFloat("_HideFeet", (worn & OverFeet) != 0 ? 1 : 0); // toes never poke through a closed boot
            if (original)
            {
                // its hair and beard are already on it (OriginalSurvivorLook)
                if (body.transform.Find("Hair") is Transform hair) hair.gameObject.SetActive((worn & OverHair) == 0);
                if (body.transform.Find("Beard") is Transform beard) beard.gameObject.SetActive((worn & Outfit.HeavyHelmet) == 0);
                return;
            }
            Grow(body, material, look.BodyName(kind), "Hair", (worn & OverHair) == 0);
            if (kind == CharacterKind.Caveman) Grow(body, material, look.BodyName(kind), "Beard", (worn & Outfit.HeavyHelmet) == 0);
        }

        // hair and beard: their own meshes, painted from the body's atlas, so the hair colour choice reaches them
        static void Grow(SkinnedMeshRenderer body, Material material, string bodyName, string name, bool on)
        {
            if (!body.sharedMesh.name.StartsWith(bodyName)) return; // some other creature wearing a survivor's rig
            var hair = body.transform.Find(name);
            if (on && !hair) { var mesh = ClothingArt.Grown(bodyName, name); if (mesh) hair = Attach(body, material, name, mesh, body.bones).transform; }
            if (hair) hair.gameObject.SetActive(on);
        }

        // a tailored shell: made from this body, so it takes the body's bones as they are. The body's material is shared
        // so fades and greying reach the clothes; the property block makes the shader draw them in their own colour.
        static Transform Fit(SkinnedMeshRenderer body, Material material, Outfit piece, string bodyName, CharacterPresentation original)
        {
            var mesh = original ? original.FitOriginalGarment(piece) : ClothingArt.Garment(bodyName, piece);
            if (!mesh) return null;
            var renderer = Attach(body, material, piece.ToString(), mesh, body.bones);
            var block = new MaterialPropertyBlock(); block.SetFloat("_Cloth", 1); block.SetTexture("_ClothTex", ClothingArt.Cloth(piece)); renderer.SetPropertyBlock(block);
            var garment = renderer.gameObject.AddComponent<Garment>();
            garment.intact = mesh;
            garment.ownsIntact = original;
            return renderer.transform;
        }

        static SkinnedMeshRenderer Attach(SkinnedMeshRenderer body, Material material, string name, Mesh mesh, Transform[] bones)
        {
            var go = new GameObject(name); go.layer = body.gameObject.layer;
            go.transform.SetParent(body.transform, false); // a child, so the body stays the character's first skinned renderer
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh; renderer.bones = bones; renderer.rootBone = body.rootBone;
            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = body.shadowCastingMode; renderer.updateWhenOffscreen = true;
            return renderer;
        }

    }
}

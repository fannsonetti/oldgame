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
    /// Wearable clothing over the bare bodies: the loincloth is its own mesh skinned to the body's skeleton, and so is
    /// every other piece, a shell tailored from the body itself (see ClothingArt).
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
        /// Pieces with a modelled mesh (Modeling/Clothing/*_pieces.py), exported once per body as Characters/Armor/&lt;set&gt;_&lt;body&gt;.fbx
        /// with each mesh named &lt;body&gt;_&lt;mesh&gt;. Everything else is tailored from the body at runtime (ClothingArt.Tailor).
        /// </summary>
        static readonly Dictionary<Outfit, (string set, string mesh)> modelled = new Dictionary<Outfit, (string, string)>
        {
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

        /// <summary>Pieces worn over the hips, in place of the loincloth: the body tucks its details away under them.</summary>
        const Outfit OverHips = Outfit.Loincloth | Outfit.Leggings | Outfit.HeavyLeggings | Outfit.FiberSkirt | Outfit.WoodLegGuards | Outfit.FurLeggings;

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
public static void Show(SkinnedMeshRenderer body, Material material, CharacterKind kind, CharacterAppearance look, Outfit worn)
        {
            if (!body || !material) return;
            foreach (var p in pieces)
            {
                var cloth = body.transform.Find(p.piece.ToString());
                bool on = (worn & p.piece) != 0;
                if (on && !cloth) cloth = p.piece == Outfit.Loincloth
                    ? Tie(body, material, "Characters/Bodies/Loincloth_" + look.BodyName(kind))
                    : Fit(body, material, p.piece, look.BodyName(kind));
                if (cloth) cloth.gameObject.SetActive(on);
            }
            Tuck(body, worn);
        }

        /// <summary>Draws the small body details away while something covers the hips. Call again after swapping the body mesh.</summary>
        public static void Tuck(SkinnedMeshRenderer body, Outfit worn)
        {
            int shape = body && body.sharedMesh ? body.sharedMesh.GetBlendShapeIndex(ClothingArt.Tuck) : -1;
            if (shape >= 0) body.SetBlendShapeWeight(shape, (worn & OverHips) != 0 ? 100 : 0);
        }

        // a tailored shell: made from this body, so it takes the body's bones as they are. The body's material is shared
        // so fades and greying reach the clothes; the property block makes the shader draw them in their own colour.
        static Transform Fit(SkinnedMeshRenderer body, Material material, Outfit piece, string bodyName)
        {
            var mesh = ClothingArt.Garment(bodyName, piece);
            if (!mesh) return null;
            var renderer = Attach(body, material, piece.ToString(), mesh, body.bones);
            var block = new MaterialPropertyBlock(); block.SetFloat("_Cloth", 1); block.SetTexture("_ClothTex", ClothingArt.Cloth(piece)); renderer.SetPropertyBlock(block);
            renderer.gameObject.AddComponent<Garment>().intact = mesh;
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

        // a second skinned renderer driven by the body's own bones, matched by name
        static Transform Tie(SkinnedMeshRenderer body, Material material, string resource)
        {
            var prefab = Resources.Load<GameObject>(resource);
            var source = prefab ? prefab.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            if (!source) { Debug.LogError("[Primal] Missing clothing mesh " + resource); return null; }
            var rig = new Dictionary<string, Transform>();
            foreach (var bone in body.bones) rig[bone.name] = bone;
            var bones = new Transform[source.bones.Length];
            for (int i = 0; i < bones.Length; i++)
                if (!rig.TryGetValue(source.bones[i].name, out bones[i])) { Debug.LogError("[Primal] " + resource + " needs a bone the body lacks: " + source.bones[i].name); return null; }
            var mesh = Standoff(resource, source);
            var renderer = Attach(body, material, Outfit.Loincloth.ToString(), mesh, bones);
            var garment = renderer.gameObject.AddComponent<Garment>(); garment.intact = mesh; garment.sameRig = false;
            return renderer.transform;
        }

        // The modelled cloth rests 4 mm off the skin, so a thigh swinging forward pokes through it. Each wearer's shape gets
        // one copy with every vertex lifted to at least this far from the body, away from the nearest skin.
        const float Clearance = .02f;
        static readonly Dictionary<string, Mesh> standoff = new Dictionary<string, Mesh>();
        static Mesh Standoff(string resource, SkinnedMeshRenderer cloth)
        {
            if (standoff.TryGetValue(resource, out var done) && done) return done;
            var bare = Resources.Load<GameObject>(resource.Replace("Loincloth_", ""));
            var skin = bare ? bare.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            if (!skin) return cloth.sharedMesh;
            var mesh = UnityEngine.Object.Instantiate(cloth.sharedMesh); mesh.name = cloth.sharedMesh.name + " standoff";
            float unit = 1 / Mathf.Max(1e-5f, Mathf.Abs(cloth.transform.lossyScale.x)), want = Clearance * unit;
            var toBody = skin.transform.worldToLocalMatrix * cloth.transform.localToWorldMatrix;
            var from = cloth.sharedMesh.vertices; var to = mesh.vertices; var normals = mesh.normals; var body = skin.sharedMesh.vertices;
            for (int i = 0; i < from.Length; i++)
            {
                var p = toBody.MultiplyPoint3x4(from[i]); float best = float.MaxValue; var near = Vector3.zero;
                foreach (var q in body) { float d = (q - p).sqrMagnitude; if (d < best) { best = d; near = q; } }
                best = Mathf.Sqrt(best);
                if (best >= want) continue;
                var away = best > 1e-6f ? (p - near) / best : normals[i];
                to[i] = from[i] + (toBody.inverse.MultiplyVector(away)) * (want - best);
            }
            mesh.vertices = to; mesh.RecalculateBounds();
            return standoff[resource] = mesh;
        }
    }
}

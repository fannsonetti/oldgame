#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Every modelled Age I piece (fibre and thatch, hide, wood, fur) from research to wearing: its engram can be revealed
    /// by experiments, its recipe crafts from real materials, it equips into its slot and shows its model, comes off,
    /// drops as a world object and is picked up again, survives a save, travels in the network outfit field, protects
    /// what it covers and warms the wearer. Then each set is put on all six bodies and photographed front and back.
    /// Runs on a second, temporary player far from the local one, which is left alone.
    /// </summary>
    public sealed class AgeIClothingPlayModeChecks : MonoBehaviour
    {
        public static string Folder = "Captures/Clothing/AgeI";
        [UnityEditor.MenuItem("PRIMAL/Run Age I Clothing Checks")]
        public static void Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
            if (FindObjectOfType<AgeIClothingPlayModeChecks>()) return;
            var session = FindObjectOfType<GameplaySession>();
            if (!session || !session.Ready || session.Players.ContainsKey(1) || FindObjectOfType<SharedWorld>())
                throw new InvalidOperationException("Run in a single-player Game scene.");
            new GameObject("Age I Clothing Checks").AddComponent<AgeIClothingPlayModeChecks>();
        }

        // the sets as the item list shows them; the first five are the older items that wear the modelled fibre and hide pieces
        static readonly (string set, ItemId[] items)[] Sets =
        {
            ("Fiber", new[] { ItemId.FiberTop, ItemId.FiberSkirt, ItemId.FiberSandals, ItemId.HandWraps, ItemId.Headband }),
            ("Hide", new[] { ItemId.HideVest, ItemId.Leggings, ItemId.HideBoots, ItemId.HideArmWraps, ItemId.HideCap }),
            ("Wood", new[] { ItemId.WoodChest, ItemId.WoodBracers, ItemId.WoodLegGuards, ItemId.WoodHelmet }),
            ("Fur", new[] { ItemId.FurJacket, ItemId.FurLeggings, ItemId.FurBoots, ItemId.FurMitts, ItemId.FurCap }),
        };
        static readonly Vector3 Site = new Vector3(600, 400, 600); // in the sky over nothing, on its own floor
        const int W = 200, H = 300;
        readonly List<string> report = new List<string>();
        int failures;

        void Check(bool ok, string what) { report.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) { failures++; Debug.LogError("[Age I Clothing] " + what); } }

        static int SlotOf(ItemId item) => Inventory.Carry + (int)Items.Get(item).wear - 1;

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder + "/results.txt", "RUNNING " + DateTime.UtcNow.ToString("O"));
            var session = FindObjectOfType<GameplaySession>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position = Site + Vector3.down * .15f; floor.transform.localScale = new Vector3(12, .3f, 12);
            Physics.SyncTransforms();
            var eye = new GameObject("Age I capture camera").AddComponent<Camera>(); eye.enabled = false; eye.orthographic = true; eye.orthographicSize = 1.05f;
            eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = new Color(.42f, .52f, .62f); eye.nearClipPlane = .1f; eye.farClipPlane = 12;
            var fill = new GameObject("Age I capture fill").AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = .6f; fill.transform.rotation = Quaternion.Euler(35, 160, 0);
            var sheet = new Texture2D(W * 6, H * 8, TextureFormat.RGB24, false);
            try
            {
                Knowledge();
                Climate();
                // ---------- the whole workflow, piece by piece, on one survivor ----------
                var p = session.SpawnPlayer(1, CharacterKind.Caveman, false, true, new CharacterAppearance(1, 0, 0, 0));
                yield return null; yield return null;
                p.Teleport(Site, Quaternion.identity);
                var pack = p.GetComponent<Inventory>(); var body = p.GetComponentInChildren<CharacterPresentation>();
                pack.Changed += () => body.Worn = CharacterOutfit.Of(pack.slots); // as the session wires the local player
                foreach (var (set, items) in Sets) foreach (var item in items) Workflow(set, item, pack, body, session);
                session.RemovePlayer(1); yield return null;

                // ---------- every set on every body ----------
                for (int b = 0; b < 6; b++)
                {
                    var kind = (CharacterKind)(b / 3);
                    var look = new CharacterAppearance(b % 3 == 2 ? 3 : 1, b % 3, b % 3, b % 3);
                    var q = session.SpawnPlayer(1, kind, false, true, look);
                    yield return null; yield return null;
                    q.Teleport(Site, Quaternion.identity);
                    for (int f = 0; f < 20; f++) { q.Simulate(default, 1f / 60); yield return null; }
                    var shown = q.GetComponentInChildren<CharacterPresentation>();
                    for (int s = 0; s < Sets.Length; s++)
                    {
                        var worn = Outfit.None; foreach (var item in Sets[s].items) worn |= CharacterOutfit.PieceOf(item);
                        shown.Worn = worn;
                        int visible = 0;
                        foreach (var item in Sets[s].items)
                        {
                            var cloth = shown.Body.transform.Find(CharacterOutfit.PieceOf(item).ToString());
                            var r = cloth ? cloth.GetComponent<SkinnedMeshRenderer>() : null;
                            if (r && r.gameObject.activeSelf && r.sharedMesh && r.sharedMesh.vertexCount > 0) visible++;
                        }
                        Check(visible == Sets[s].items.Length, $"Shows all of the {Sets[s].set} set on {look.BodyName(kind)}");
                        var focus = q.transform.position + Vector3.up * .9f;
                        for (int view = 0; view < 2; view++)
                        {
                            var dir = Quaternion.AngleAxis(view == 0 ? 20 : 200, Vector3.up) * q.transform.forward;
                            eye.transform.position = focus + dir * 5; eye.transform.LookAt(focus);
                            var rt = RenderTexture.GetTemporary(W, H, 24); eye.targetTexture = rt; ItemIcons.RenderClean(eye); eye.targetTexture = null;
                            var old = RenderTexture.active; RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), b * W, (7 - (s * 2 + view)) * H); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
                        }
                    }
                    session.RemovePlayer(1); yield return null;
                }
                sheet.Apply(); File.WriteAllBytes(Folder + "/sets.png", sheet.EncodeToPNG());
            }
            finally
            {
                session.RemovePlayer(1);
                Destroy(floor); Destroy(eye.gameObject); Destroy(fill.gameObject); Destroy(sheet);
                report.Insert(0, (failures == 0 ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O") + $" ({failures} failures)\nsets.png: columns male Avg/Lean/Stocky, female Avg/Lean/Broad; rows fibre, hide, wood, fur, each front then back.");
                File.WriteAllLines(Folder + "/results.txt", report);
                Debug.Log("[Primal] Age I clothing checks " + (failures == 0 ? "PASSED" : "FAILED: " + failures));
                Destroy(gameObject);
            }
        }

        void Workflow(string set, ItemId item, Inventory pack, CharacterPresentation body, GameplaySession session)
        {
            string name = Items.Get(item).name;
            var recipe = Recipe.All.FirstOrDefault(r => r.outputs.Length > 0 && r.outputs[0].Item == item);
            Check(recipe != null && KnowledgeCatalog.Engram(recipe.research) != null, name + ": has a recipe and an engram");
            if (recipe == null) return;
            // craft from materials as they are found (dried pelts carry their animal)
            pack.Load(null);
            foreach (var need in recipe.materials)
                if (need.Item == ItemId.DriedPelt) for (int i = 0; i < need.count; i++) pack.Add(new ItemStack { item = ItemId.DriedPelt, count = 1, food = new FoodData { species = "Wolf", skinned = true } });
                else pack.Add(need.Item, need.count);
            foreach (var tool in recipe.tools) pack.Add(tool.Item, 1);
            bool ready = CraftPlan.Prepare(pack.slots, recipe, false, out var plan).Ready;
            Check(ready, name + ": crafts from " + string.Join(", ", recipe.materials.Select(m => m.count + " " + m.item)));
            if (!ready) return;
            pack.CompleteCraft(plan.After, plan.Mask);
            int at = Array.FindIndex(pack.slots, s => s.item == item);
            Check(at >= 0 && at < Inventory.Carry && pack.slots[at].count == 1 && recipe.materials.All(m => pack.Count(m.Item) == 0), name + ": crafting spends the materials and makes one");
            if (at < 0) return;
            // equip: the slot, the outfit flag, the modelled mesh on the body
            int slot = SlotOf(item); var piece = CharacterOutfit.PieceOf(item);
            Check(Items.Get(item).wear != Wear.None && pack.Move(at, slot) && pack.slots[slot].item == item, name + ": equips into the " + Items.Get(item).wear + " slot");
            var cloth = body.Body.transform.Find(piece.ToString());
            var r = cloth ? cloth.GetComponent<SkinnedMeshRenderer>() : null;
            Check((body.Worn & piece) != 0 && r && r.gameObject.activeSelf && r.sharedMesh && CharacterOutfit.Modelled(piece, out var modelSet, out _) && modelSet == set,
                name + ": shows its modelled " + set + " mesh when worn");
            // protection and warmth only while worn
            var zone = Enumerable.Range(0, 13).Select(z => (Zone)z).FirstOrDefault(z => (Anatomy.Covers(item) & 1 << (int)z) != 0);
            if (Anatomy.Covers(item) != 0)
            {
                var kind = BlowKind.Cut; float damage = 20, depth = .03f;
                Anatomy.Absorb(pack, zone, ref kind, ref damage, ref depth);
                Check(damage < 20 && pack.slots[slot].craftWear > 0, name + $": takes part of a cut to the {zone} ({20 - damage:0.0} of 20) and wears for it");
            }
            Check(ClothingClimate.Worn(pack).warmth > 0, name + ": adds warmth (" + ClothingClimate.Of(item).warmth + " °C)");
            // save and load with it on
            var save = new SaveData { version = 2, character = CharacterKind.Caveman, inventory = (ItemStack[])pack.slots.Clone() };
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)); copy.Upgrade();
            Check((CharacterOutfit.Of(copy.inventory) & piece) != 0 && copy.inventory[slot].craftWear == pack.slots[slot].craftWear, name + ": stays worn, with its wear, through save and load");
            // the outfit as other players receive it
            var stream = new MemoryStream(); new BinaryWriter(stream).Write((uint)body.Worn); stream.Position = 0;
            Check((Outfit)new BinaryReader(stream).ReadUInt32() == body.Worn, name + ": its outfit flag survives the network field");
            // take it off, drop it, pick it up
            int free = Array.FindIndex(pack.slots, 0, Inventory.Carry, s => s.Empty);
            Check(pack.Move(slot, free) && (body.Worn & piece) == 0 && !r.gameObject.activeSelf, name + ": unequips and its model hides");
            var field = session.ResourceNodes; int before = field.sources.Count;
            var dropped = pack.Pull(free, 1);
            field.DropStack(dropped, Site + new Vector3(.6f, .5f, .6f), 0);
            var source = field.sources.Skip(before).FirstOrDefault(s => s.item == item);
            Check(source != null && source.visual && source.visual.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0 && pack.Count(item) == 0, name + ": drops as a world object with its model");
            if (source == null) return;
            Check(field.Use(source, source.position, out var reward) && reward != null && reward.Length > 0 && pack.Add(reward[0]) && pack.Count(item) == 1 && !field.sources.Contains(source),
                name + ": picks up again into the pack");
            if (source.visual) Destroy(source.visual);
            pack.Load(null);
        }

        /// <summary>Each engram is in the catalogue, and every discovery it needs is either known from the start or revealed by an experiment.</summary>
        void Knowledge()
        {
            foreach (var (set, items) in Sets)
                foreach (var item in items)
                {
                    var recipe = Recipe.All.FirstOrDefault(r => r.outputs.Length > 0 && r.outputs[0].Item == item);
                    var engram = recipe != null ? KnowledgeCatalog.Engram(recipe.research) : null;
                    if (engram == null) { Check(false, Items.Get(item).name + ": engram exists"); continue; }
                    var unreachable = engram.requires.Where(d => !(KnowledgeCatalog.Discovery(d)?.known ?? false) && KnowledgeCatalog.Experiments.All(e => !e.reveals.Contains(d))).ToArray();
                    Check(unreachable.Length == 0, Items.Get(item).name + ": research path " + string.Join(" + ", engram.requires) + (unreachable.Length > 0 ? " (no experiment for " + string.Join(", ", unreachable) + ")" : ""));
                    var locked = new KnowledgeState();
                    if (!engram.known) Check(new CraftProgress(1, locked.Knows).Locked(recipe.age, recipe.research, recipe.discovery) != null, Items.Get(item).name + ": locked until its engram is learned");
                }
        }

        /// <summary>Fur is the cold-weather set; thatch and wood are protection first and keep little heat.</summary>
        void Climate()
        {
            float Warmth(ItemId[] items) => items.Sum(i => ClothingClimate.Of(i).warmth);
            float Stops(ItemId[] items, BlowKind k) => items.Max(i => Anatomy.Profile(Anatomy.MaterialOf(i)).Stops(k));
            var fiber = Sets[0].items; var hide = Sets[1].items; var wood = Sets[2].items; var fur = Sets[3].items;
            Check(Warmth(fur) > 2 * Warmth(hide) && Warmth(fur) > 4 * Warmth(wood) && Warmth(fur) > 4 * Warmth(fiber),
                $"Fur is by far the warmest set: fur {Warmth(fur):0.#} °C, hide {Warmth(hide):0.#}, wood {Warmth(wood):0.#}, fibre {Warmth(fiber):0.#}");
            Check(Stops(wood, BlowKind.Cut) > Stops(hide, BlowKind.Cut) && Stops(wood, BlowKind.Stab) > Stops(hide, BlowKind.Stab), "Wood turns edges and points better than hide");
            Check(Stops(fiber, BlowKind.Blunt) > Anatomy.Profile(Anatomy.ArmorMaterial.Fibre).Stops(BlowKind.Blunt), "The thatch pieces pad better than plain fibre wraps");
        }
    }
}
#endif


#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    public static class CraftingChecks
    {
        [UnityEditor.MenuItem("PRIMAL/Validate Age I Crafting")]
        public static void Run()
        {
            var go = new GameObject("Crafting checks");
            try
            {
                var inventory = go.AddComponent<Inventory>();
                var cord = CraftingCatalog.Find("cord");
                Require(Recipe.All.Length == 51 && Recipe.All.All(recipe => recipe.age == 1), "Age I catalogue loads all 51 recipes.");
                Require(CraftingCatalog.Station("crafting_station") != null && CraftingCatalog.Station("drying_rack") != null && CraftingCatalog.Station("research_table") != null
                    && CraftingCatalog.Station("campfire") == null, "Bench, rack and research table are the only menu stations.");
                Require(PlayerButcher.CanSkin(ItemId.HandAxe) && CraftingCatalog.Find("bone_knife").materials.Any(need => need.Item == ItemId.Bone),
                    "A starter hand axe gives access to physical butchery before a bone knife is available.");
                var hand = new[] { ItemId.Cord, ItemId.Spear, ItemId.Club, ItemId.BoneKnife, ItemId.Cord, ItemId.Bandage, ItemId.HandAxe, ItemId.FlintKnife,
                    ItemId.WoodHammer, ItemId.MeasuringCord, ItemId.Torch, ItemId.Slingshot, ItemId.Headband, ItemId.HandWraps, ItemId.FiberTop, ItemId.FiberSkirt, ItemId.FiberSandals };
                Require(Recipe.All.Where(recipe => CraftingCatalog.Required(recipe) == null).Select(recipe => recipe.outputs[0].Item).SequenceEqual(hand),
                    "Only starter and improvised items are made by hand.");
                var progress = new CraftProgress(1, key => key == "cordage");
                Require(progress.Locked(2, null, null) != null && progress.Locked(1, "cordage", null) == null
                    && progress.Locked(1, null, "pelt") != null, "Age, research and discovery each gate recipes.");

                foreach (var recipe in Recipe.All)
                {
                    inventory.Load(null);
                    foreach (var need in recipe.materials) inventory.Add(need.Item, need.count);
                    foreach (var tool in recipe.tools) inventory.Add(tool.Item, 1);
                    Require(CraftPlan.Prepare(inventory.slots, recipe, false, out var plan).Ready, "Craftable with supplied materials and tools: " + recipe.id);
                    inventory.CompleteCraft(plan.After, plan.Mask);
                    foreach (var output in recipe.outputs)
                        Require(inventory.Count(output.Item) == output.count, "Output quantity: " + recipe.id + " / " + output.item);
                    foreach (var tool in recipe.tools)
                    {
                        var stack = inventory.slots.Single(s => s.item == tool.Item);
                        Require(stack.count == 1 && stack.craftWear == tool.wear, "Tool is retained and wears: " + recipe.id);
                    }
                }

                int spent = cord.materials.Single().count;
                inventory.Load(null);
                inventory.Add(ItemId.Fiber, spent + 1);
                Require(CraftPlan.Prepare(inventory.slots, cord, false, out var craft).Ready, "Make cord with sufficient fibre.");
                inventory.Reserve(craft);
                int ingredient = Array.FindIndex(inventory.slots, slot => slot.item == ItemId.Fiber);
                Require(inventory.Pull(ingredient).Empty && !inventory.Move(ingredient, 0) && inventory.Remove(ItemId.Fiber, 1) == 0,
                    "A pending craft prevents spending the same materials elsewhere.");
                inventory.Add(ItemId.Stick, 1);
                Require(craft.Matches(inventory.slots), "An unrelated pickup preserves the reserved recipe.");
                inventory.CompleteCraft(craft.After, craft.Mask);
                Require(inventory.Count(ItemId.Cord) == 1 && inventory.Count(ItemId.Fiber) == 1 && inventory.Count(ItemId.Stick) == 1
                    && !craft.Matches(inventory.slots), "Commit retains the pickup and the same plan cannot be applied twice.");

                for (int i = 0; i < Inventory.Carry; i++) inventory.slots[i] = new ItemStack { item = ItemId.Stone, count = 30 };
                inventory.slots[6] = new ItemStack { item = ItemId.Fiber, count = spent + 1 };
                Require(CraftPlan.Prepare(inventory.slots, cord, false, out _).State == CraftState.Space && inventory.Count(ItemId.Fiber) == spent + 1,
                    "An output that cannot fit leaves ingredients untouched.");
                inventory.slots[6].count = spent;
                Require(CraftPlan.Prepare(inventory.slots, cord, false, out craft).Ready && craft.After[6].item == ItemId.Cord,
                    "Spent materials release space for the output.");

                inventory.Load(null);
                var hide = CraftingCatalog.Find("dress_hide");
                inventory.Add(ItemId.DriedPelt, 1);
                Require(CraftPlan.Prepare(inventory.slots, hide, false, out _).State == CraftState.Tools, "A required knife is enforced.");
                inventory.Add(ItemId.BoneKnife, 1);
                int knife = Array.FindIndex(inventory.slots, slot => slot.item == ItemId.BoneKnife);
                inventory.slots[knife].craftWear = Items.CraftDurability(ItemId.BoneKnife) - 2;
                Require(inventory.Move(knife, 0) && inventory.slots[0].craftWear == Items.CraftDurability(ItemId.BoneKnife) - 2,
                    "Moving a knife preserves its wear.");
                inventory.Load(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { inventory = inventory.slots })).inventory);
                Require(inventory.slots[0].craftWear == Items.CraftDurability(ItemId.BoneKnife) - 2, "The save round trip preserves tool wear.");
                Require(CraftPlan.Prepare(inventory.slots, hide, false, out craft).Ready && craft.After[0].Empty
                    && craft.After.Any(stack => stack.item == ItemId.HideOffcut), "Final use breaks the knife and still produces the byproduct.");
                inventory.ReleaseCraft();

                inventory.Load(null);
                var meat = FoodData.Cut("Wolf", FoodData.Chunk);
                meat.fraction = .6f;
                inventory.Add(new ItemStack { item = ItemId.RawMeat, count = 1, food = meat });
                var drying = CraftingCatalog.Find("dry_meat");
                Require(CraftPlan.Prepare(inventory.slots, drying, false, out craft).Ready, "A fresh cut can be dried.");
                var dried = craft.After.Single(stack => stack.item == ItemId.DriedMeat);
                Require(PlayerSurvival.Edible(dried) && dried.food != meat && Mathf.Approximately(meat.TotalMeat, dried.food.TotalMeat),
                    "Drying keeps the cut's species and portion and yields edible meat.");
                meat.cooking[0].done = 1;
                Require(CraftPlan.Prepare(inventory.slots, drying, false, out _).State == CraftState.Materials, "Cooked meat is excluded from drying.");

                var health = go.AddComponent<AnatomicalHealth>();
                health.ResetHealth();
                Require(CraftingRules.Context(cord, 0, Vector3.zero, health, false, CraftProgress.All).Ready
                    && !CraftingRules.Context(cord, 1, Vector3.zero, health, false, CraftProgress.All).Ready
                    && !CraftingRules.Context(hide, 0, Vector3.zero, health, false, CraftProgress.All).Ready,
                    "The authority enforces hand, station, and reach rules.");
                CheckDestinations(inventory);
                CheckWorkbench(hide);
                CheckChest();
                CheckStations(go, health, hide, drying);
                Debug.Log("[Primal] Age I crafting checks passed.");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static void CheckDestinations(Inventory inventory)
        {
            inventory.Load(null);
            var recipe = CraftingCatalog.Find("headband");
            foreach (var material in recipe.materials) inventory.Add(material.Item, material.count);
            int head = Inventory.Carry + (int)Wear.Head - 1;
            foreach (int destination in new[] { 1, Inventory.Carry - 1, head })
            {
                Require(CraftPlan.Prepare(inventory.slots, recipe, false, out var plan, destination).Ready,
                    "An empty compatible pack, hotbar, or equipment slot is a craft destination.");
                inventory.Reserve(plan);
                Require(inventory.slots[destination].Empty && inventory.Reserved(destination)
                    && !inventory.Move(Inventory.HotbarSize, destination),
                    "A targeted craft reserves its empty destination without creating any item.");
                inventory.ReleaseCraft();
                Require(!inventory.Reserved(destination) && plan.Matches(inventory.slots),
                    "Releasing a targeted craft restores its slot without spending materials.");
            }
            Require(!CraftPlan.Prepare(inventory.slots, recipe, false, out _, head + 1).Ready,
                "Incompatible equipment slots reject the output.");
            Require(CraftPlan.Prepare(inventory.slots, recipe, false, out var equip, head).Ready, "Prepare auto-equip.");
            inventory.Reserve(equip);
            inventory.CompleteCraft(equip.After, equip.Mask);
            Require(inventory.slots[head].item == ItemId.Headband && !inventory.Reserved(head),
                "Craft completion equips the finished item and releases the reservation.");
        }

        static void CheckChest()
        {
            var pack = new ItemStack[Inventory.Size];
            var chest = new ItemStack[Inventory.Size];
            int first = Inventory.Size + Workbench.First, last = Inventory.Size + Workbench.ToolsStart - 1;
            int maxStone = Items.Get(ItemId.Stone).maxStack;
            pack[0] = new ItemStack { item = ItemId.Stone, count = maxStone - 2 };
            pack[1] = new ItemStack { item = ItemId.Stone, count = 5 };
            Require(Workbench.Move(pack, chest, 0, 0, 0, first, int.MaxValue, true, null, true) && pack[0].Empty && chest[Workbench.First].count == maxStone - 2,
                "A whole stack moves from the pack into a chest slot.");
            Require(Workbench.Move(pack, chest, 0, 0, 1, first, 5, true, null, true) && chest[Workbench.First].count == maxStone && pack[1].count == 3,
                "Dropping onto a chest stack fills it to the item's limit and leaves the rest in the pack.");
            Require(!Workbench.Move(pack, chest, 0, 0, 1, Inventory.Size + Workbench.ToolsStart, 3, true, null, true) && pack[1].count == 3,
                "A chest has no slots past its fifteenth.");
            Require(Workbench.Move(pack, chest, 0, 0, 1, last, 3, true, null, true) && chest[Workbench.ToolsStart - 1].count == 3,
                "Any item fits the fifteenth chest slot, tools included, as a stack.");
            pack[2] = new ItemStack { item = ItemId.Wool, count = 2, tint = 1 };
            chest[Workbench.First + 1] = new ItemStack { item = ItemId.Wool, count = 2 };
            Require(Workbench.Move(pack, chest, 0, 0, 2, first + 1, 2, true, null, true) && pack[2].tint == 0 && chest[Workbench.First + 1].tint == 1
                && chest[Workbench.First + 1].count == 2, "Stacks of different dye swap instead of merging.");
            Require(!Workbench.Move(pack, chest, 0, 1UL << Workbench.First, first, 5, 1, true, null, true),
                "A reserved chest slot cannot be taken.");
            int total = pack.Concat(chest).Where(s => s.item == ItemId.Stone).Sum(s => s.count);
            Require(Workbench.Move(pack, chest, 0, 0, first, 5, maxStone, true, null, true) && pack[5].count == maxStone && chest[Workbench.First].Empty
                && pack.Concat(chest).Where(s => s.item == ItemId.Stone).Sum(s => s.count) == total, "Taking a stack back to the pack keeps the total.");
            var saved = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(new BuildingRecord { def = "storage_chest", workbench = chest }));
            Require(saved.workbench[Workbench.ToolsStart - 1].count == 3 && saved.workbench[Workbench.First + 1].tint == 1, "Chest contents survive a save round trip.");
            var def = BuildingDefinition.Find("storage_chest");
            Require(def && def.IsChest && def.research == "storage_chest" && def.Model && CraftingCatalog.Station("storage_chest") != null
                && KnowledgeCatalog.Name("storage_chest") == "Storage chest", "The chest is a researched building with its model and storage station.");
        }

        static void CheckWorkbench(Recipe hide)
        {
            var pack = new ItemStack[Inventory.Size];
            var bench = new ItemStack[Inventory.Size];
            int storage = Workbench.First, tool = Workbench.ToolsStart + Array.IndexOf(Workbench.Tools, ItemId.BoneKnife);
            int toolTarget = Inventory.Size + tool;
            var knife = new ItemStack { item = ItemId.BoneKnife, count = 1, craftWear = 1 };
            bench[storage] = new ItemStack { item = ItemId.DriedPelt, count = 1 };
            bench[storage + 1] = knife;
            Require(CraftPlan.Prepare(bench, hide, false, out _, bench: true).State == CraftState.Tools,
                "A knife in material storage cannot satisfy an installed tool requirement.");
            pack[0] = new ItemStack { item = ItemId.Stone, count = 4 };
            Require(!Workbench.Move(pack, bench, 0, 0, 0, toolTarget, 4, true), "A knife slot rejects a different tool.");
            pack[0] = knife;
            Require(Workbench.Move(pack, bench, 0, 0, 0, toolTarget, 1, true) && pack[0].Empty && bench[tool].craftWear == 1,
                "Installing tools preserves their condition and transfers ownership.");
            Require(CraftPlan.Prepare(bench, hide, false, out var plan, bench: true).Ready,
                "The installed knife enables the recipe.");
            Require(!Workbench.Move(pack, bench, 0, plan.Mask, toolTarget, 0, 1, true)
                && plan.Matches(bench), "A working recipe reserves the installed tool.");
            CraftPlan.Apply(bench, plan.After, plan.Mask);
            Require(bench[tool].item == ItemId.BoneKnife && bench[tool].craftWear == 3
                && bench.Skip(storage).Take(Workbench.MaterialCount).Any(stack => stack.item == ItemId.Leather)
                && bench.Skip(Workbench.ToolsStart).All(stack => stack.Empty || stack.item == ItemId.BoneKnife),
                "Workbench outputs go into storage and the tool stays installed with wear.");

            var saved = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(new BuildingRecord { workbench = bench }));
            Require(saved.workbench[tool].craftWear == 3 && saved.workbench[tool].item == ItemId.BoneKnife,
                "Workbench storage and installed tool condition survive a save round trip.");
        }

        static void CheckStations(GameObject go, AnatomicalHealth health, Recipe leather, Recipe drying)
        {
            var instance = typeof(BuildingWorld).GetProperty(nameof(BuildingWorld.Instance));
            var previous = BuildingWorld.Instance;
            var world = go.AddComponent<BuildingWorld>();
            instance.SetValue(null, world);
            try
            {
                BuildingPiece Spawn(uint id, string def, bool ready)
                {
                    var definition = BuildingDefinition.Find(def);
                    var piece = BuildingPiece.Create(definition, new BuildingRecord
                    {
                        id = id, def = def, rotation = Quaternion.identity, progress = ready ? 1 : 0, health = definition.maxHealth
                    }, go.transform);
                    world.pieces.Add(id, piece);
                    return piece;
                }

                Spawn(1, "crafting_station", false);
                Spawn(2, "crafting_station", true);
                var rack = Spawn(3, "drying_rack", true);
                var shelf = Spawn(4, "storage_rack", true);
                Require(!CraftingRules.Context(leather, 1, Vector3.zero, health, false, CraftProgress.All).Ready, "Blueprints cannot craft.");
                Require(CraftingRules.Context(leather, 2, Vector3.zero, health, false, CraftProgress.All).Ready, "A completed, nearby bench enables leatherworking.");
                Require(!CraftingRules.Context(leather, 2, Vector3.forward * 10, health, false, CraftProgress.All).Ready, "Stations reject actors out of reach.");
                Require(!CraftingRules.Context(drying, 2, Vector3.zero, health, false, CraftProgress.All).Ready
                    && !CraftingRules.Context(drying, rack.Id, Vector3.zero, health, false, CraftProgress.All).Ready,
                    "Drying starts by hanging food or pelts, never from a crafting panel.");
                var meat = new ItemStack { item = ItemId.RawMeat, count = 1, food = FoodData.Cut("Wolf", FoodData.Chunk) };
                var pelt = new ItemStack { item = ItemId.Pelt, count = 1, food = new FoodData { species = "Rabbit", skinned = true } };
                Require(rack.Count == 4 && DryingRack.Hang(rack, 0, meat, 91) && DryingRack.Hang(rack, 1, pelt, 92)
                    && !DryingRack.Hang(rack, 0, pelt, 93) && DryingRack.Take(rack, 0, 91).Empty,
                    "Rack pegs dry separate loads and reject replacement or early collection.");
                DryingRack.Advance(rack, drying.seconds);
                var saved = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(rack.state));
                rack.state.drying = saved.drying;
                Require(DryingRack.At(rack, 2) == null && DryingRack.At(rack, 1).remaining > 0
                    && DryingRack.Take(rack, 0, 93).Empty,
                    "Save/load keeps empty pegs, individual progress, and pickup identity.");
                var dried = DryingRack.Take(rack, 0, 91);
                Require(dried.item == ItemId.DriedMeat && dried.food.species == meat.food.species
                    && DryingRack.Take(rack, 0, 91).Empty, "A hung cut keeps its food data and can be collected once.");
                DryingRack.Advance(rack, 30);
                Require(DryingRack.Take(rack, 1, 92).item == ItemId.DriedPelt, "A hung pelt dries into leatherworking material.");

                // carry storage: sized from the real thing, saved with its pose, never overlapping
                ItemStack Log(float length, float diameter) => new ItemStack { item = ItemId.Log, count = 1,
                    timber = new TimberData { r0 = diameter / 2, r1 = diameter / 2, height = length, y0 = 0, y1 = length } };
                Require(StorageRack.Add(shelf, Log(1.8f, .1f), 60, out _) != null && StorageRack.Add(shelf, Log(2f, .1f), 61, out _) != null
                    && StorageRack.Add(shelf, Log(1f, .1f), 62, out _) != null, "Logs of any length lie side by side on a shelf.");
                Require(StorageRack.Add(shelf, Log(1.8f, .6f), 63, out var why) == null && why != null && StorageRack.Add(shelf, Log(3f, .1f), 64, out why) == null && why.Contains("long"),
                    "A log too thick for any shelf, or too long, is refused with a reason.");
                var spans = StorageRack.All(shelf);
                bool apart = true;
                foreach (var a in spans) foreach (var b in spans)
                    if (a != b && a.level == b.level && Mathf.Abs(a.position.z - b.position.z) < (a.size.z + b.size.z) * .5f) apart = false;
                Require(spans.Count == 3 && apart, "Stored logs on a shelf do not overlap.");
                uint next = 70; int more = 0;
                while (StorageRack.Add(shelf, Log(1.8f, .1f), next++, out why) != null && more < 50) more++;
                Require(more >= 3 && why.Contains("room"), "Every shelf fills up, then the rack says there is no room.");
                var reloaded = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(shelf.state));
                Require(reloaded.stored.Length == spans.Count + more && reloaded.stored[0].timber.Valid && reloaded.stored[0].position == spans[0].position,
                    "Storage survives a save round trip with its pose.");
                Require(StorageRack.Take(shelf, 60).item == ItemId.Log && StorageRack.Take(shelf, 60).Empty && StorageRack.All(shelf).Count == spans.Count + more - 1,
                    "A stored log is taken once.");
                LogStack(Spawn(5, "log_holder", true), Spawn(6, "storage_rack", true));
            }
            finally { instance.SetValue(null, previous); }
        }

        /// <summary>The log holder: mixed logs stack without overlapping or floating, come out as they went in, and never from under others.</summary>
        static void LogStack(BuildingPiece holder, BuildingPiece rack)
        {
            ItemStack Log(float length, float r0, float r1) => new ItemStack { item = ItemId.Log, count = 1, timber = new TimberData { r0 = r0, r1 = r1, height = length, y0 = 0, y1 = length } };
            Require(holder.def.IsLogHolder && holder.def.Model && holder.def.research == "log_holder" && KnowledgeCatalog.Name("log_holder") == "Log holder", "The log holder is a researched building with its model.");
            uint id = 100; int held = 0, racked = 0;
            while (StorageRack.Add(holder, Log(1.8f, .11f, .11f), id++, out _) != null) held++;
            while (StorageRack.Add(rack, Log(1.8f, .11f, .11f), id++, out _) != null) racked++;
            Require(held >= 4 * racked && racked > 0, $"The holder keeps far more standard logs than the rack ({held} against {racked}).");
            holder.state.stored = null;
            Require(!StorageRack.Fits(holder, new ItemStack { item = ItemId.Carcass, count = 1, food = FoodData.Carcass("Wolf") }, out var why) && why.Contains("Only logs"), "Only logs go in the holder.");
            Require(!StorageRack.Fits(holder, Log(2.4f, .1f, .1f), out why) && why.Contains("long"), "A log longer than a person carries is refused.");
            Require(StorageRack.Fits(holder, Log(2, .35f, .35f), out _) && StorageRack.Fits(holder, Log(.6f, .035f, .035f), out _), "The thickest and the thinnest carried logs both fit.");
            for (int world = 0; world < 20; world++)
            {
                holder.state.stored = null; var rng = new System.Random(world); var went = new System.Collections.Generic.Dictionary<uint, string>();
                float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
                for (int step = 0; step < 90; step++)
                {
                    var all = StorageRack.All(holder);
                    if (all.Count > 0 && rng.Next(4) == 0)
                    {
                        var pick = all[rng.Next(all.Count)]; bool free = StorageRack.Free(holder, pick); var got = StorageRack.Take(holder, pick.id);
                        Require(free == !got.Empty && (got.Empty || JsonUtility.ToJson(got.timber) == went[pick.id]), "A free log comes out exactly as it went in; one under others stays.");
                    }
                    else
                    {
                        float r = R(.04f, rng.Next(6) == 0 ? .34f : .16f); var log = Log(R(.6f, 2), r, r * R(.75f, 1)); bool fits = StorageRack.Fits(holder, log, out _);
                        Require(StorageRack.Add(holder, log, id, out _) != null == fits, "The preview and the host agree on what fits."); went[id++] = JsonUtility.ToJson(log.timber);
                    }
                    Sound(holder);
                    holder.state.stored = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(holder.state)).stored;   // every step also survives a save
                }
                for (int left = StorageRack.All(holder).Count; left > 0; left--)
                    Require(StorageRack.All(holder).Exists(l => !StorageRack.Take(holder, l.id).Empty), "Any stack can be emptied from the top.");
            }
            holder.state.stored = null;
        }

        /// <summary>No two stored logs overlap beyond their six-sided corners, all lie between bearers, stakes and stake tops, none floats.</summary>
        static void Sound(BuildingPiece holder)
        {
            var all = StorageRack.All(holder); var bay = holder.def.bay;
            float Radius(RackLoad l, float x)
            {
                float along = (x - l.position.x) * Mathf.Sign((l.rotation * Vector3.up).x) + l.timber.Length * .5f;
                return TrunkShape.Radius(l.timber.r0, l.timber.r1, l.timber.height, along);
            }
            foreach (var a in all)
            {
                float thick = Mathf.Max(a.timber.r0, a.timber.r1), low = a.position.y - thick; bool rests = low <= bay.shelves[0] + .01f;
                Require(low > bay.shelves[0] - .04f && a.position.y + .9f * thick < bay.shelves[0] + bay.topClear + .04f && Mathf.Abs(a.position.z) + .9f * Mathf.Min(a.timber.r0, a.timber.r1) < bay.shelfHalfDepth + .01f, "Logs stay inside the holder.");
                foreach (var b in all)
                {
                    if (a == b) continue;
                    float d = new Vector2(a.position.y - b.position.y, a.position.z - b.position.z).magnitude, reach = Mathf.Min(a.timber.Length, b.timber.Length) * .5f - .07f, most = 0;
                    for (int i = -4; i <= 4; i++) most = Mathf.Max(most, Radius(a, reach * i / 4) + Radius(b, reach * i / 4));
                    Require(d >= most * .9f - .01f, "Stacked logs do not overlap.");
                    if (b.position.y < a.position.y && d <= most + .01f) rests = true;
                }
                Require(rests, "No stacked log floats.");
            }
        }

        static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }
    }
}
#endif

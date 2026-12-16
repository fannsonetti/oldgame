
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    internal enum CraftState { Ready, Locked, Materials, Tools, Space, Blocked }

    internal readonly struct CraftCheck
    {
        public readonly CraftState State;
        public readonly string Reason;
        public bool Ready => State == CraftState.Ready;
        public CraftCheck(CraftState state, string reason) { State = state; Reason = reason; }
    }

    /// <summary>A prepared exchange. Only the touched slots are reserved or written back.</summary>
    internal sealed class CraftPlan
    {
        readonly ItemStack[] before;
        public readonly ItemStack[] After;
        public readonly ulong Mask;

        CraftPlan(ItemStack[] before, ItemStack[] after, ulong mask)
        {
            this.before = before;
            After = after;
            Mask = mask;
        }

        /// <summary>A plan over any slot array (a research table's): only <paramref name="mask"/>'s slots are checked and written.</summary>
        public static CraftPlan Of(ItemStack[] before, ItemStack[] after, ulong mask) => new CraftPlan((ItemStack[])before.Clone(), after, mask);

        public bool Matches(ItemStack[] current)
        {
            if (current == null || current.Length != Inventory.Size) return false;
            for (int i = 0; i < Inventory.Size; i++)
                if (Contains(Mask, i) && JsonUtility.ToJson(before[i]) != JsonUtility.ToJson(current[i])) return false;
            return true;
        }

        public static bool Contains(ulong mask, int slot) => (mask & (1UL << slot)) != 0;

        public static bool ValidSnapshot(ItemStack[] slots)
        {
            for (int i = 0; i < Inventory.Size; i++)
            {
                var stack = slots[i];
                if (stack.Empty) continue;
                if (!Items.Known(stack.item) || !Inventory.Accepts(i, stack.item) || stack.count > Items.Get(stack.item).maxStack
                    || stack.craftWear != Inventory.SafeWear(stack)) return false;
                if (Inventory.HasData(stack.item) && FoodData.Checked(stack.food) == null) return false;
            }
            return true;
        }

        public static void Apply(ItemStack[] target, ItemStack[] source, ulong mask)
        {
            for (int i = 0; i < Inventory.Size; i++)
                if (Contains(mask, i)) target[i] = source[i];
        }

        public static int Available(ItemStack[] slots, Recipe recipe, ItemId item, bool bench = false, ulong reserved = 0)
        {
            int count = 0;
            for (int i = bench ? Workbench.First : 0; i < (bench ? Workbench.ToolsStart : Inventory.Carry); i++)
                if (!Contains(reserved, i) && recipe.Takes(slots[i], item)) count += slots[i].count;
            return count;
        }

        public static int ToolSlot(ItemStack[] slots, CraftTool tool, bool bench = false, ulong reserved = 0)
        {
            int best = -1;
            int remaining = 0;
            int maximum = Items.CraftDurability(tool.Item);
            for (int i = bench ? Workbench.ToolsStart : 0; i < (bench ? Workbench.End : Inventory.Carry); i++)
            {
                var stack = slots[i];
                if (Contains(reserved, i) || stack.Empty || stack.item != tool.Item) continue;
                int uses = maximum - stack.craftWear;
                if (uses < tool.wear) continue;
                if (best < 0 || uses > remaining) { best = i; remaining = uses; }
            }
            return best;
        }

        public static CraftCheck Prepare(ItemStack[] slots, Recipe recipe, bool creative, out CraftPlan plan,
            int destination = -1, bool bench = false, ulong reserved = 0)
        {
            plan = null;
            if (destination != -1 && (bench || !CanTarget(slots, recipe, destination)))
                return new CraftCheck(CraftState.Space, "Choose an empty, compatible slot");
            var next = (ItemStack[])slots.Clone();
            ulong touched = 0, tools = 0;
            Dictionary<ItemId, FoodData> foodInputs = null;

            if (!creative)
            {
                foreach (var need in recipe.materials)
                {
                    int missing = need.count - Available(slots, recipe, need.Item, bench, reserved);
                    if (missing > 0) return Missing(recipe, need, missing);
                }
            }

            if (!creative || bench)
            {
                foreach (var tool in recipe.tools)
                {
                    int i = ToolSlot(slots, tool, bench, reserved);
                    if (i < 0) return new CraftCheck(CraftState.Tools, "Need a usable " + Items.Get(tool.Item).name.ToLowerInvariant());
                    tools |= 1UL << i;
                    if (tool.wear == 0 || creative) continue;
                    next[i].craftWear += tool.wear;
                    if (next[i].craftWear >= Items.CraftDurability(tool.Item)) next[i] = default;
                }
            }

            if (!creative)
            {
                foreach (var need in recipe.materials)
                {
                    int remaining = need.count;
                    for (int i = (bench ? Workbench.ToolsStart : Inventory.Carry) - 1;
                         i >= (bench ? Workbench.First : 0) && remaining > 0; i--)
                    {
                        if (Contains(tools | reserved, i) || !recipe.Takes(next[i], need.Item)) continue;
                        int used = Mathf.Min(remaining, next[i].count);
                        remaining -= used;
                        if (FoodData.Has(next[i].food))
                        {
                            foodInputs ??= new Dictionary<ItemId, FoodData>();
                            foodInputs.TryAdd(need.Item, next[i].food);
                        }
                        next[i].count -= used;
                        if (next[i].Empty) next[i] = default;
                        touched |= 1UL << i;
                    }
                    if (remaining > 0) return Missing(recipe, need, remaining);
                }
            }

            for (int index = 0; index < recipe.outputs.Length; index++)
            {
                var output = recipe.outputs[index];
                var stack = new ItemStack { item = output.Item, count = output.count };
                if (!string.IsNullOrEmpty(output.copyFoodFrom))
                {
                    var source = (ItemId)Enum.Parse(typeof(ItemId), output.copyFoodFrom);
                    if (foodInputs != null && foodInputs.TryGetValue(source, out var food)) stack.food = food.Copy();
                    else if (creative) stack.food = Inventory.DefaultFood(source);
                    if (!FoodData.Has(stack.food)) return new CraftCheck(CraftState.Materials, "Need a usable " + Items.Get(source).name.ToLowerInvariant());
                }
                if (destination >= 0 && index == 0)
                {
                    next[destination] = stack;
                    touched |= 1UL << destination;
                    continue;
                }
                if (Inventory.Place(next, stack, reserved, bench ? Workbench.First : 0,
                        bench ? Workbench.ToolsStart : Inventory.Carry) > 0)
                    return new CraftCheck(CraftState.Space, bench ? "Make room in the workbench storage" : "Make room in your pack for all outputs");
            }

            for (int i = 0; i < Inventory.Carry; i++)
                if (slots[i].item != next[i].item || slots[i].count != next[i].count || slots[i].food != next[i].food)
                    touched |= 1UL << i;
            plan = new CraftPlan((ItemStack[])slots.Clone(), next, touched | tools);
            return default;
        }

        public static bool CanTarget(ItemStack[] slots, Recipe recipe, int destination) =>
            destination >= 0 && destination < Inventory.Size && slots[destination].Empty
            && Inventory.Accepts(destination, recipe.outputs[0].Item)
            && recipe.outputs[0].count <= Items.Get(recipe.outputs[0].Item).maxStack;

        static CraftCheck Missing(Recipe recipe, CraftAmount need, int count) =>
            new CraftCheck(CraftState.Materials, "Need " + (need.Item == ItemId.RawMeat && recipe.preparation == "fresh_cut"
                ? "a fresh cut of meat" : count + " more " + Items.Get(need.Item).name.ToLowerInvariant()));
    }

    internal static class Workbench
    {
        public const int First = Inventory.HotbarSize, MaterialCount = 15, ToolsStart = First + MaterialCount;
        public static readonly ItemId[] Tools = Recipe.All.Where(recipe => recipe.station == "primitive_workbench")
            .SelectMany(recipe => recipe.tools).Select(tool => tool.Item).Distinct().ToArray();
        public static int End => ToolsStart + Tools.Length;

        /// <summary>Puts an older save's tools in today's rack, spares among the materials. Returns what does not fit.</summary>
        public static List<ItemStack> Rearrange(ItemStack[] slots)
        {
            var left = new List<ItemStack>();
            for (int i = ToolsStart; slots != null && i < slots.Length; i++)
            {
                if (!slots[i].Empty) left.Add(slots[i]);
                slots[i] = default;
            }
            for (int n = left.Count - 1; n >= 0; n--)
            {
                int to = ToolsStart + Array.IndexOf(Tools, left[n].item);
                if (to < ToolsStart || to >= slots.Length || !slots[to].Empty) to = Array.FindIndex(slots, First, MaterialCount, s => s.Empty);
                if (to < 0) continue;
                slots[to] = left[n]; left.RemoveAt(n);
            }
            return left;
        }

        public static bool Is(CraftStation station) => station?.id == "workbench" || station?.id == "primitive_workbench";
        /// <summary>The Smithy does everything the primitive workbench does.</summary>
        public static bool Serves(CraftStation at, CraftStation needed) => at == needed || at?.id == "workbench" && needed?.id == "primitive_workbench";

        public static ItemStack[] Slots(BuildingPiece piece)
        {
            var slots = piece.state.workbench;
            if (slots?.Length == Inventory.Size) return slots;
            var resized = new ItemStack[Inventory.Size];
            if (slots != null) Array.Copy(slots, resized, Mathf.Min(slots.Length, resized.Length));
            return piece.state.workbench = resized;
        }

        public static bool TryGet(uint site, Vector3 position, out BuildingPiece piece)
        {
            var world = BuildingWorld.Instance;
            piece = null;
            return world && world.pieces.TryGetValue(site, out piece)
                && piece && CraftingRules.AtStation(site, CraftingCatalog.Station("primitive_workbench"), position);
        }

        /// <summary>A storage chest keeps only the material range of the shared slot array: 15 plain slots, no tool rack.</summary>
        public static bool IsChest(BuildingPiece piece) => piece && piece.def.IsChest;

        /// <summary>A completed workbench, storage chest or research table within reach: anything with storage slots.</summary>
        public static bool TryGetStorage(uint site, Vector3 position, out BuildingPiece piece, out ResearchStation research)
        {
            research = null;
            if (TryGet(site, position, out piece)) return true;
            if (CraftingRules.AtStation(site, CraftingCatalog.Station("storage_chest"), position)) { piece = BuildingWorld.Instance.pieces[site]; return true; }
            return ResearchTable.TryGet(site, position, out piece, out research);
        }

        public static void Commit(BuildingPiece piece, ItemStack[] result, ulong mask)
        {
            var slots = (ItemStack[])Slots(piece).Clone();
            CraftPlan.Apply(slots, result, mask);
            piece.state.workbench = slots;
            BuildingWorld.Instance.Commit(piece);
        }

        /// <summary>Moves between a pack and a station's storage (indices from Inventory.Size). <paramref name="research"/> set:
        /// the storage is that research table's samples, tray and instruments.</summary>
        public static bool Move(ItemStack[] player, ItemStack[] bench, ulong playerLock, ulong benchLock,
            int from, int to, int count, bool apply, ResearchStation research = null, bool chest = false)
        {
            bool aBench = from >= Inventory.Size, bBench = to >= Inventory.Size;
            int a = aBench ? from - Inventory.Size : from;
            int b = bBench ? to - Inventory.Size : to;
            var source = aBench ? bench : player;
            var target = bBench ? bench : player;
            if (from == to || !aBench && !bBench || !InRange(a, aBench, research, chest) || !InRange(b, bBench, research, chest)
                || CraftPlan.Contains(aBench ? benchLock : playerLock, a)
                || CraftPlan.Contains(bBench ? benchLock : playerLock, b)) return false;
            var item = source[a];
            var other = target[b];
            if (item.Empty || count <= 0 || !Accepts(b, bBench, item.item, research, chest)) return false;
            int amount = Mathf.Min(count, item.count);
            int limit = Limit(b, bBench, item.item, research, chest);
            if (other.Empty || other.CanMerge(item))
            {
                int have = other.Empty ? 0 : other.count;
                amount = Mathf.Min(amount, limit - have);
                if (amount <= 0) return false;
                if (!apply) return true;
                target[b] = item;
                target[b].count = have + amount;
                item.count -= amount;
                source[a] = item.Empty ? default : item;
            }
            else
            {
                if (amount != item.count || amount > limit || !Accepts(a, aBench, other.item, research, chest)
                    || other.count > Limit(a, aBench, other.item, research, chest)) return false;
                if (apply) { source[a] = other; target[b] = item; }
            }
            return true;
        }

        public static ulong MoveMask(int from, int to, bool bench)
        {
            ulong mask = 0;
            if ((from >= Inventory.Size) == bench) mask |= 1UL << (from % Inventory.Size);
            if ((to >= Inventory.Size) == bench) mask |= 1UL << (to % Inventory.Size);
            return mask;
        }

        static bool InRange(int slot, bool bench, ResearchStation research, bool chest) => !bench ? slot >= 0 && slot < Inventory.Size
            : research != null ? slot >= ResearchTable.First && slot < ResearchTable.End(research) : slot >= First && slot < (chest ? ToolsStart : End);
        static bool Accepts(int slot, bool bench, ItemId item, ResearchStation research, bool chest) => !bench ? Inventory.Accepts(slot, item)
            : research != null ? ResearchTable.Accepts(research, slot, item)
            : Inventory.Accepts(slot, item) && (slot < ToolsStart || !chest && Tools[slot - ToolsStart] == item);
        static int Limit(int slot, bool bench, ItemId item, ResearchStation research, bool chest) => !bench ? Items.Get(item).maxStack
            : research != null ? ResearchTable.Limit(research, slot, item) : slot >= ToolsStart && !chest ? 1 : Items.Get(item).maxStack;
    }
}


using System;
using UnityEngine;

namespace Primal.Gameplay
{
    internal static class CraftingRules
    {
        // the drying rack works for whoever hangs something on it; knowing how to build one is the research
        static readonly CraftProgress AgeOne = new CraftProgress(1);

        public static string Locked(Recipe recipe, CraftStation station) => Locked(recipe, station, AgeOne);

        public static string Locked(Recipe recipe, CraftStation station, CraftProgress progress) =>
            progress.Locked(recipe.age, recipe.research, recipe.discovery)
            ?? (station == null ? null : progress.Locked(station.age, station.research, station.discovery));

        public static CraftCheck Context(Recipe recipe, uint site, Vector3 position, AnatomicalHealth health, bool hauling, CraftProgress progress)
        {
            var station = CraftingCatalog.Required(recipe);
            var locked = Locked(recipe, station, progress);
            if (locked != null) return new CraftCheck(CraftState.Locked, locked);
            if (station?.id == "drying_rack")
                return new CraftCheck(CraftState.Blocked, "Hang it on a drying rack");
            if (station == null && site != 0 || station != null && !AtStation(site, station, position))
                return new CraftCheck(CraftState.Blocked, station == null ? "Make this by hand" : "Use a completed " + station.name.ToLowerInvariant());
            if (!health || health.IsIncapacitated || !health.Functional(BodyPart.LeftArm) && !health.Functional(BodyPart.RightArm))
                return new CraftCheck(CraftState.Blocked, "You need a functional arm to craft");
            if (hauling) return new CraftCheck(CraftState.Blocked, "Free your hands to craft");
            return default;
        }

        public static bool AtStation(uint site, CraftStation station, Vector3 position)
        {
            var world = BuildingWorld.Instance;
            if (!world || site == 0 || !world.pieces.TryGetValue(site, out var piece) || !piece || !piece.Complete
                || !Workbench.Serves(CraftingCatalog.Station(piece.def.id), station)) return false;
            var near = position + Vector3.up;
            for (int i = 0; i < piece.Count; i++)
                if (piece.DistanceTo(i, near) <= PlayerBuilder.InteractReach) return true;
            return false;
        }
    }

    [RequireComponent(typeof(Inventory), typeof(AnatomicalHealth))]
    public sealed class PlayerCrafting : MonoBehaviour
    {
        Inventory inventory;
        AnatomicalHealth health;
        Recipe active;
        CraftPlan plan;
        BuildingPiece bench;
        uint site, request;
        int destination = -1;
        ulong transferMask;
        bool transferring, cancelling;
        float started, finished;
        PlayerKnowledge knowledge;
        internal Action<uint, string, uint, ulong, int> Send;
        internal Action<uint> SendCancel;
        internal Action<uint, uint, int, int, int, ItemStack, ItemStack> SendTransfer;
        internal event Action Changed;
        /// <summary>A craft finished and its result is in hand.</summary>
        internal event Action<Recipe> Made;
        // a rig without knowledge (play-mode checks) knows everything
        CraftProgress Unlocked => (knowledge ? knowledge : knowledge = GetComponent<PlayerKnowledge>()) ? knowledge.Unlocked : CraftProgress.All;

        internal Recipe Active => active;
        internal uint Site => site;
        internal bool Busy => active != null || transferring;
        internal bool Cancelling => cancelling;
        internal int Destination => destination;
        internal ItemStack Preview => active != null && destination >= 0 ? plan.After[destination] : default;
        internal string Notice { get; private set; }
        internal float Progress => active == null ? 0 : Mathf.InverseLerp(started, finished, Time.time);

        void Awake()
        {
            inventory = GetComponent<Inventory>();
            health = GetComponent<AnatomicalHealth>();
        }

        internal CraftCheck Check(Recipe recipe, uint station, out CraftPlan proposed, int target = -1)
        {
            proposed = null;
            var check = CraftingRules.Context(recipe, station, transform.position, health, inventory.Hauling, Unlocked);
            if (!check.Ready) return check;
            if (Workbench.Is(CraftingCatalog.Required(recipe)))
            {
                if (!Workbench.TryGet(station, transform.position, out var piece))
                    return new CraftCheck(CraftState.Blocked, "Use a completed workbench");
                return CraftPlan.Prepare(Workbench.Slots(piece), recipe, health.creative, out proposed, target, true, piece.CraftReservation);
            }
            return CraftPlan.Prepare(inventory.slots, recipe, health.creative, out proposed, target);
        }

        internal bool StartCraft(Recipe recipe, uint station, int target = -1)
        {
            if (Busy || recipe == null || CraftingCatalog.Find(recipe.id) != recipe) return false;
            var check = Check(recipe, station, out var proposed, target);
            if (!check.Ready)
            {
                Notice = check.Reason;
                Changed?.Invoke();
                return false;
            }
            active = recipe;
            plan = proposed;
            site = station;
            destination = target;
            started = Time.time;
            finished = started + recipe.seconds;
            Notice = null;
            if (Workbench.Is(CraftingCatalog.Required(recipe)))
            {
                Workbench.TryGet(site, transform.position, out bench);
                if (Send == null) bench.CraftReservation |= plan.Mask;
            }
            else inventory.Reserve(plan);
            Changed?.Invoke();
            Send?.Invoke(++request, recipe.id, station, plan.Mask, destination);
            return true;
        }

        internal bool MoveAtBench(uint station, int from, int to, int count, bool apply)
        {
            if (Busy || !Workbench.TryGetStorage(station, transform.position, out var piece, out var research)) return false;
            var storage = Workbench.Slots(piece);
            if (!Workbench.Move(inventory.slots, storage, inventory.CraftReservation, piece.CraftReservation, from, to, count, false, research, Workbench.IsChest(piece)))
                return false;
            if (!apply) return true;

            ulong mask = Workbench.MoveMask(from, to, false);
            if (SendTransfer != null)
            {
                transferMask = mask;
                transferring = true;
                inventory.Reserve(mask);
                Notice = null;
                Changed?.Invoke();
                SendTransfer(++request, station, from, to, count,
                    from >= Inventory.Size ? storage[from - Inventory.Size] : inventory.slots[from],
                    to >= Inventory.Size ? storage[to - Inventory.Size] : inventory.slots[to]);
                return true;
            }

            var next = (ItemStack[])storage.Clone();
            Workbench.Move(inventory.slots, next, inventory.CraftReservation, piece.CraftReservation, from, to, count, true, research, Workbench.IsChest(piece));
            Workbench.Commit(piece, next, Workbench.MoveMask(from, to, true));
            Notice = null;
            inventory.Touch();
            Changed?.Invoke();
            return true;
        }

        internal void Cancel()
        {
            if (active == null || cancelling) return;
            if (SendCancel == null) { Finish("Crafting cancelled"); return; }
            cancelling = true;
            Changed?.Invoke();
            SendCancel(request);
        }

        void Update()
        {
            if (active == null || Send != null) return;
            var check = CraftingRules.Context(active, site, transform.position, health, inventory.Hauling, Unlocked);
            if (!check.Ready) { Finish(check.Reason); return; }
            if (Time.time < finished) return;
            var source = bench ? Workbench.Slots(bench) : inventory.slots;
            if (plan.Matches(source)) Finish(null, plan.After);
            else Finish("Your reserved supplies changed");
        }

        internal bool Receive(uint id, string refusal, ulong mask, ItemStack[] result)
        {
            if (!Busy || request != id) return false;
            if (transferring)
            {
                if (refusal == null && (result == null || mask != transferMask)) return false;
                transferring = false;
                Notice = refusal;
                if (result != null) inventory.CompleteCraft(result, mask);
                else inventory.ReleaseCraft();
                Changed?.Invoke();
                return true;
            }
            if (refusal == null && (result == null || mask != (Workbench.Is(CraftingCatalog.Required(active)) ? 0 : plan.Mask)))
                return false;
            Finish(refusal, result);
            return true;
        }

        void Finish(string refusal, ItemStack[] result = null)
        {
            var recipe = active;
            ulong mask = plan.Mask;
            var piece = bench;
            bool atBench = Workbench.Is(CraftingCatalog.Required(recipe));
            active = null;
            plan = null;
            bench = null;
            cancelling = false;
            destination = -1;
            Notice = refusal ?? "Made " + recipe.Name.ToLowerInvariant() + " ×" + recipe.outputs[0].count;
            if (atBench)
            {
                if (piece && Send == null)
                {
                    piece.CraftReservation &= ~mask;
                    if (result != null) Workbench.Commit(piece, result, mask);
                }
            }
            else if (result != null) inventory.CompleteCraft(result, mask);
            else inventory.ReleaseCraft();
            Changed?.Invoke();
            if (refusal == null && result != null) { GetComponent<PlayerKnowledge>()?.Gain(Progression.Craft(recipe)); Made?.Invoke(recipe); }
        }

        void OnDisable()
        {
            if (active != null) Finish("Crafting interrupted");
            if (transferring)
            {
                transferring = false;
                inventory.ReleaseCraft();
            }
        }
    }
}

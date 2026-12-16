using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A research table's storage. It shares the workbench's per-piece slot array (BuildingRecord.workbench): one sample slot, then
    /// a slot for each kind of instrument the station's data names.
    /// </summary>
    internal static class ResearchTable
    {
        public const int First = Inventory.HotbarSize;
        /// <summary>Slots a station may use: storage indices below Inventory.Carry accept any item.</summary>
        public const int Capacity = Inventory.Carry - First;

        public static ResearchStation Of(BuildingPiece piece) => piece ? KnowledgeCatalog.StationFor(piece.def.id) : null;
        public const int Instruments = First + 1;
        public static int End(ResearchStation s) => Instruments + s.instruments.Length;
        public static bool IsInstrument(ResearchStation s, int slot) => slot >= Instruments && slot < End(s);
        /// <summary>What the instrument in a slot is for.</summary>
        public static string Use(ResearchStation s, int slot) => IsInstrument(s, slot) ? s.instruments[slot - Instruments] : null;

        /// <summary>What may sit in a slot: something to study, or an instrument that does what its slot is for.</summary>
        public static bool Accepts(ResearchStation s, int slot, ItemId item) =>
            Inventory.Accepts(slot, item) && (slot == First ? KnowledgeCatalog.Researchable(item) : IsInstrument(s, slot) && KnowledgeCatalog.InstrumentFor(item)?.use == Use(s, slot));

        public static int Limit(ResearchStation s, int slot, ItemId item) => IsInstrument(s, slot) ? 1 : Items.Get(item).maxStack;

        /// <summary>From any older layout (before version 5 two samples, a tray and four plain slots; before 6 other instrument kinds)
        /// to this one. Returns what no longer has a place on the table.</summary>
        public static List<ItemStack> Rearrange(ItemStack[] slots, ResearchStation station)
        {
            var left = new List<ItemStack>();
            if (slots == null) return left;
            for (int i = Instruments; i < Mathf.Min(slots.Length, First + 9); i++)
            {
                if (!slots[i].Empty) left.Add(slots[i]);
                slots[i] = default;
            }
            for (int i = left.Count - 1; i >= 0; i--)
            {
                var s = left[i]; int to = -1;
                for (int k = First; k < End(station) && to < 0; k++) if (slots[k].Empty && k < slots.Length && Accepts(station, k, s.item) && (k > First || KnowledgeCatalog.InstrumentFor(s.item) == null)) to = k;
                if (to < 0) continue;
                slots[to] = s; slots[to].count = Mathf.Min(s.count, Limit(station, to, s.item));
                s.count -= slots[to].count;
                if (s.count > 0) left[i] = s; else left.RemoveAt(i);
            }
            return left;
        }

        /// <summary>A completed research station within reach of <paramref name="position"/>.</summary>
        public static bool TryGet(uint site, Vector3 position, out BuildingPiece piece, out ResearchStation station)
        {
            piece = null; station = null;
            var world = BuildingWorld.Instance;
            if (!world || site == 0 || !world.pieces.TryGetValue(site, out piece) || !piece || !piece.Complete) return false;
            station = Of(piece);
            return station != null && InReach(piece, position);
        }

        public static bool InReach(BuildingPiece piece, Vector3 position)
        {
            var near = position + Vector3.up;
            for (int i = 0; i < piece.Count; i++)
                if (piece.DistanceTo(i, near) <= PlayerBuilder.InteractReach) return true;
            return false;
        }

        /// <summary>A point on the table top, where hands work and samples lie.</summary>
        public static Vector3 WorkPoint(BuildingPiece piece) => piece.transform.TransformPoint(new Vector3(0, .78f, 0));

        // places on the model (Camp_PS1.blend, research_table_c0..c2) in the piece's frame: the log round let into the top, and the
        // ledge below the pegged rail, with a bay for each instrument
        static readonly Vector3 SampleSpot = new Vector3(0, .738f, -.07f);
        const float LedgeTop = .999f, LedgeZ = .19f, LedgeWidth = 1.2f, RailFront = .262f, RailHeight = .246f, Lean = 14, Tall = .3f;

        /// <summary>Where the thing in a slot is shown: the sample lies on the log round, small instruments lie on the ledge and
        /// long ones stand on it, leaning on the rail. <paramref name="b"/> is its mesh's bounds.</summary>
        public static void Place(ResearchStation s, int slot, Bounds b, Transform shown)
        {
            var size = b.size; var at = SampleSpot; float scale = 1;
            if (IsInstrument(s, slot))
            {
                at = new Vector3(((slot - Instruments + .5f) / s.instruments.Length - .5f) * LedgeWidth, LedgeTop, LedgeZ);
                if (size.y >= Tall)
                {
                    at.z = RailFront - RailHeight * Mathf.Tan(Lean * Mathf.Deg2Rad);
                    shown.localRotation = Quaternion.Euler(Lean, 0, 0);
                    shown.localPosition = at - shown.localRotation * new Vector3(b.center.x, b.min.y, b.max.z);
                    return;
                }
            }
            // lying down, its length along the table
            var lay = size.y > size.x && size.y > size.z ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            var box = lay * size;
            if (Mathf.Abs(box.z) > Mathf.Abs(box.x)) { lay = Quaternion.Euler(0, 90, 0) * lay; box = lay * size; }
            if (slot == First) scale = Mathf.Min(1, 1.3f / Mathf.Abs(box.x), .22f / Mathf.Abs(box.y), .56f / Mathf.Abs(box.z)); // clear of the ledge and the edges
            shown.localRotation = lay; shown.localScale = Vector3.one * scale;
            shown.localPosition = at + Vector3.up * (Mathf.Abs(box.y) * scale / 2) - lay * b.center * scale;
        }
    }

    /// <summary>Experiment checks and results, shared by the local survivor and the host judging a guest.</summary>
    internal static class ResearchRules
    {
        public const float FireReach = 4;

        /// <summary>The instrument slot holding a suitable tool of this kind, or -1.</summary>
        public static int Installed(BuildingPiece piece, ResearchStation station, IGrouping<string, ItemId> kind)
        {
            int slot = ResearchTable.Instruments + Array.IndexOf(station.instruments, kind.Key);
            return slot >= ResearchTable.Instruments && Workbench.Slots(piece)[slot] is var s && !s.Empty && kind.Contains(s.item) ? slot : -1;
        }

        /// <summary>"Flint knife or bone knife".</summary>
        public static string Names(IEnumerable<ItemId> tools) => string.Join(" or ", tools.Select((t, i) => i == 0 ? Items.Get(t).name : Items.Get(t).name.ToLowerInvariant()));

        /// <summary>Conditions around the table now: a lit campfire close by.</summary>
        public static HashSet<string> Surroundings(BuildingPiece piece)
        {
            var have = new HashSet<string>();
            var world = BuildingWorld.Instance;
            if (world)
                foreach (var other in world.pieces.Values)
                    if (other && other.Complete && other.def.fuelled && CampfireFuel.Strength(other.state) > 0
                        && (other.transform.position - piece.transform.position).sqrMagnitude <= FireReach * FireReach) { have.Add("fire"); break; }
            return have;
        }

        /// <summary>Nothing left to learn from it. An artifact may be studied once even by someone who knows all it shows.</summary>
        public static bool Done(Experiment e, KnowledgeState know, MushroomStrain sample) =>
            e.Lore ? MushroomResearch.Done(e.lore, know, sample) : Done(e, know);
        public static bool Done(Experiment e, KnowledgeState know) =>
            e.reveals.All(know.Discovered) && (!KnowledgeCatalog.Artifact(e.Sample) || know.studied.Contains(e.sample));

        /// <summary>Why the experiment cannot run on this sample (from the knowledge and table alone), or null.</summary>
        public static string Refusal(Experiment e, BuildingPiece piece, ResearchStation station, int sample, KnowledgeState know, ulong reserved)
        {
            var slots = Workbench.Slots(piece);
            if (sample != ResearchTable.First || slots[sample].Empty || KnowledgeCatalog.Sample(slots[sample].item) != e.Sample) return "Put a sample of " + Items.Get(e.Sample).name.ToLowerInvariant() + " on the table";
            if (CraftPlan.Contains(reserved, sample)) return "That sample is being studied";
            if (station.tier < e.tier) return "Needs a better research station";
            var missing = e.requires.FirstOrDefault(d => !know.Discovered(d));
            if (missing != null)
                return "First learn more: " + (KnowledgeCatalog.Revealing(missing).FirstOrDefault()?.name.ToLowerInvariant() ?? "another experiment");
            if (e.Lore && MushroomResearch.Refusal(e.lore, know, slots[sample].mushroom) is string lore) return lore;
            if (Done(e, know, slots[sample].mushroom)) return "Nothing more to learn from this";
            foreach (var kind in e.Instruments)
                if (Installed(piece, station, kind) < 0) return "Needs an installed " + Names(kind).ToLowerInvariant();
            if (e.needs.Length > 0 && e.needs.Except(Surroundings(piece)).FirstOrDefault() is string lacking)
                return lacking == "fire" ? "Needs a lit campfire close to the table" : "Needs " + KnowledgeCatalog.CapabilityName(lacking).ToLowerInvariant();
            return null;
        }

        /// <summary>The table after the experiment: sample kept, damaged, used up or changed; instruments worn. <paramref name="left"/>
        /// is what the researcher takes away.</summary>
        public static string Prepare(Experiment e, BuildingPiece piece, ResearchStation station, int sample, KnowledgeState know, ulong reserved, out CraftPlan plan, out List<ItemStack> left)
        {
            plan = null; left = new List<ItemStack>();
            string refusal = Refusal(e, piece, station, sample, know, reserved);
            if (refusal != null) return refusal;
            var slots = Workbench.Slots(piece);
            var next = (ItemStack[])slots.Clone();
            ulong touched = 1UL << sample;

            ref var s = ref next[sample];
            var outcome = e.Outcome;
            if (outcome == ExperimentOutcome.Damage && e.Into == ItemId.None && Items.CraftDurability(s.item) > 0)
            {
                s.craftWear++;
                if (s.craftWear >= Items.CraftDurability(s.item)) s = default;
            }
            else if (outcome != ExperimentOutcome.Preserve)
            {
                var original = s;
                s.count--;
                if (s.count <= 0) s = default;
                var into = e.Into;
                if (into != ItemId.None && outcome != ExperimentOutcome.Destroy)
                {
                    var result = new ItemStack { item = into, count = 1, tint = original.tint };
                    if (s.Empty && KnowledgeCatalog.Researchable(into)) s = result; // the changed sample stays put, ready for the next test
                    else left.Add(result);
                }
            }
            foreach (var b in e.byproducts) left.Add(new ItemStack { item = b.Item, count = b.count });

            // one use of each instrument the experiment relies on
            foreach (var kind in e.Instruments)
            {
                int i = Installed(piece, station, kind);
                if (CraftPlan.Contains(reserved, i)) return "That instrument is in use";
                int wear = KnowledgeCatalog.InstrumentFor(next[i].item).wear;
                touched |= 1UL << i;
                if (wear <= 0 || Items.CraftDurability(next[i].item) <= 0) continue;
                next[i].craftWear += wear;
                if (next[i].craftWear >= Items.CraftDurability(next[i].item)) next[i] = default;
            }
            plan = CraftPlan.Of(slots, next, touched);
            return null;
        }

        /// <summary>Whether a survivor in this state can work at a table at all.</summary>
        public static string Context(AnatomicalHealth health, bool hauling)
        {
            if (!health || health.IsIncapacitated || !health.Functional(BodyPart.LeftArm) && !health.Functional(BodyPart.RightArm))
                return "You need a functional arm to experiment";
            return hauling ? "Free your hands to experiment" : null;
        }

        /// <summary>One line for new findings of one kind.</summary>
        public static string Describe(Discovery[] found)
        {
            var names = found.Select(d => d.Property ? Items.Get(d.Material).name + " · " + d.name.ToLowerInvariant() : d.name).ToArray();
            return (found[0].Property ? "Material understood: " : found[0].kind == "technique" ? "Technique discovered: " : "Concept discovered: ")
                + string.Join(", ", names.Take(3)) + (names.Length > 3 ? $" and {names.Length - 3} more" : "");
        }
    }

    /// <summary>
    /// The local survivor running experiments at a research table. Alone or as host the result is applied here; a guest asks
    /// the host, which checks the table, the sample and the guest's own knowledge before anything changes.
    /// </summary>
    [RequireComponent(typeof(Inventory), typeof(AnatomicalHealth))]
    public sealed class PlayerResearch : MonoBehaviour
    {
        Inventory inventory; AnatomicalHealth health; PlayerKnowledge knowledge; CharacterPresentation body;
        CraftPlan plan; BuildingPiece piece; List<ItemStack> left; MushroomStrain sampleStrain;
        uint request; float started, finishes; bool cancelling;
        internal Action<uint, string, uint, int> Send;
        internal Action<uint> SendCancel;
        internal event Action Changed;

        public Experiment Active { get; private set; }
        public uint Site { get; private set; }
        public int SampleSlot { get; private set; } = -1;
        public string Notice { get; private set; }
        /// <summary>The last experiment finished, so the table can show what it taught.</summary>
        public Experiment Finished { get; private set; }
        public bool Busy => Active != null;
        public bool Cancelling => cancelling;
        public float Progress => Active == null ? 0 : Mathf.InverseLerp(started, finishes, Time.time);
        public float Left => Active == null ? 0 : Mathf.Max(0, finishes - Time.time);

        void Awake()
        {
            inventory = GetComponent<Inventory>();
            health = GetComponent<AnatomicalHealth>();
            knowledge = GetComponent<PlayerKnowledge>();
        }

        /// <summary>The researcher has moved on from the last result.</summary>
        public void Forget() { Finished = null; Notice = null; }

        /// <summary>Why the experiment cannot start now, or null.</summary>
        public string Check(Experiment e, uint site, int sample)
        {
            if (Busy) return "Already experimenting";
            if (!ResearchTable.TryGet(site, transform.position, out var table, out var station)) return "Use a completed research table";
            return ResearchRules.Context(health, inventory.Hauling)
                ?? ResearchRules.Prepare(e, table, station, sample, knowledge.State, table.CraftReservation, out _, out _);
        }

        public bool Begin(Experiment e, uint site, int sample)
        {
            if (e == null || Busy) return false;
            Notice = Check(e, site, sample);
            if (Notice != null) { Changed?.Invoke(); return false; }
            ResearchTable.TryGet(site, transform.position, out piece, out var station);
            ResearchRules.Prepare(e, piece, station, sample, knowledge.State, piece.CraftReservation, out plan, out left);
            Finished = null; Active = e; Site = site; SampleSlot = sample; sampleStrain = Workbench.Slots(piece)[sample].mushroom;
            started = Time.time; finishes = started + e.seconds;
            if (Send == null) piece.CraftReservation |= plan.Mask;
            Changed?.Invoke();
            Send?.Invoke(++request, e.id, site, sample);
            return true;
        }

        public void Cancel()
        {
            if (Active == null || cancelling) return;
            if (SendCancel == null) { Finish("Experiment abandoned"); return; }
            cancelling = true;
            Changed?.Invoke();
            SendCancel(request);
        }

        void Update()
        {
            if (Active == null) return;
            if (!body) body = GetComponentInChildren<CharacterPresentation>();
            // hands at work on the table: the existing stoop-and-work pose, mirrored to other survivors like any gathering
            if (piece && body && !cancelling) body.Gather(ResearchTable.WorkPoint(piece));
            if (Send != null) return; // the host decides when a guest's experiment ends
            string refusal = ResearchRules.Context(health, inventory.Hauling);
            if (refusal == null && !ResearchTable.TryGet(Site, transform.position, out _, out _)) refusal = "You moved away from the table";
            if (refusal != null) { Finish(refusal); return; }
            if (Time.time < finishes) return;
            if (!plan.Matches(Workbench.Slots(piece))) { Finish("The table changed during the experiment"); return; }
            var e = Active;
            Workbench.Commit(piece, plan.After, plan.Mask);
            Effects(e, piece);
            var mine = left;
            Finish(null, e);
            TakeAway(mine);
            knowledge.Study(e, sampleStrain);
        }

        /// <summary>The host's answer to a guest's experiment. The table and knowledge arrive through their own messages.</summary>
        internal bool Receive(uint id, string refusal, List<ItemStack> taken)
        {
            if (Active == null || request != id) return false;
            var e = Active;
            if (refusal == null && piece) Effects(e, piece);
            Finish(refusal, refusal == null ? e : null);
            if (refusal == null) TakeAway(taken);
            return true;
        }

        // into the pack; what does not fit falls at the survivor's feet
        void TakeAway(List<ItemStack> stacks) { if (stacks != null && stacks.Count > 0) GetComponent<PlayerInteraction>().Give(stacks.ToArray()); }

        void Finish(string refusal, Experiment done = null)
        {
            Finished = done;
            if (Send == null && piece) piece.CraftReservation &= ~(plan?.Mask ?? 0);
            Notice = refusal;
            Active = null; plan = null; left = null; piece = null; cancelling = false; SampleSlot = -1;
            Changed?.Invoke();
        }

        /// <summary>What everyone nearby sees and hears when an experiment strikes, cuts or burns its sample.</summary>
        internal static void Effects(Experiment e, BuildingPiece table)
        {
            var at = ResearchTable.WorkPoint(table);
            if (e.Instruments.Any(k => k.Key == "percussion")) BuildingFx.Stone(at, e.Outcome == ExperimentOutcome.Destroy);
            else if (e.Outcome != ExperimentOutcome.Preserve) BuildingFx.Hit(at);
        }

        void OnDisable() { if (Active != null) Finish("Experiment interrupted"); }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// One carcass or cut out in the world: lying, hanging, on the table or over a fire. <see cref="animal"/> 0 or more:
    /// an untouched body still wearing its living rig. <see cref="at"/>/<see cref="turns"/> are the settled part (or bone) poses.
    /// </summary>
    [Serializable] public class FoodRecord
    {
        public uint id, station; public int slot, animal = -1;
        public FoodData food;
        public Vector3 position; public Quaternion rotation = Quaternion.identity;
        /// <summary>On a planet, where this lies (see Planet.PlanetRecords); empty elsewhere.</summary>
        public Primal.Planet.Place place;
        /// <summary>Degrees the meat has been rolled on the spit.</summary>
        public float turn;
        public float spitStart, spitWidth;
        public bool settled; public Vector3[] at; public Quaternion[] turns;
    }

    public enum FoodOpKind { Place, Take, Skin, Cut, Split, HangDrying, CollectDrying, Shear, StoreRack, TakeRack } // sent as numbers: append only

    /// <summary>One request about food in the world. A guest sends it to the host; everyone else runs it directly.</summary>
    [Serializable] public class FoodOp
    {
        /// <summary>StoreRack: <see cref="part"/> is the item (log or carcass) and <see cref="food"/> or <see cref="timber"/> its data. TakeRack: <see cref="id"/> is the load.</summary>
        public FoodOpKind kind; public uint id, station; public int part; public float amount; public FoodData food; public TimberData timber;
        public Vector3 position; public Quaternion rotation = Quaternion.identity;
    }

    public enum Station { None, Frame, Table, Fire }

    /// <summary>
    /// Every carcass and cut in the world. The authority applies requests, cooks, and settles bodies; everyone shows them.
    /// Records are mirrored into the save file. Food in the local player's own pack cools here too.
    /// </summary>
    public sealed class FoodWorld : MonoBehaviour
    {
        public const float Reach = 10, TableHeight = .79f, CookStep = .2f, ShareEvery = .5f;
        public const int TablePieces = 6;
        public static FoodWorld Instance { get; private set; }
        public readonly Dictionary<uint, FoodRecord> records = new Dictionary<uint, FoodRecord>();
        sealed class View { public FoodBody body; public CookingFx fx; public string made; public float paintAt; public bool restored; }
        readonly Dictionary<uint, View> views = new Dictionary<uint, View>();
        GameplaySession session; BuildingWorld buildings; AnimalField animals;

        public Action<FoodOp> Request;
        public event Action<FoodRecord> Changed;
        public event Action<uint> Removed;
        /// <summary>The local player receives this (picked up, cut off, skinned off, or refused).</summary>
        public event Action<ItemStack> Given;
        float cookAt, shareAt;
        double cooled;
        uint localIds = 1;

        public void Begin(GameplaySession owner)
        {
            if (!Instance) Instance = this; session = owner; buildings = owner ? owner.Buildings : null; animals = owner ? owner.Animals : null;
            cooled = session ? session.clock.Elapsed : Time.time;
            cookAt = Time.time + CookStep;
            if (buildings) buildings.Removed += StationGone;
            var save = SaveSystem.Current;
            if (save?.food == null) return;
            foreach (var r in save.food.ToArray())
            {
                r.food = FoodData.Checked(r.food);
                if (r.food == null) { save.food.Remove(r); continue; }
                var piece = Piece(r.station);
                if (piece && piece.def.fuelled) // Older campfires had an integrated spit.
                {
                    r.station = 0; r.slot = 0; r.settled = false; r.at = null;
                    r.position = piece.transform.position + piece.transform.right * (1 + r.id % 5 * .25f) + Vector3.up * .5f;
                }
                records[r.id] = r;
                if (r.animal >= 0 && animals && !animals.RestoreCorpse(r)) { records.Remove(r.id); save.food.Remove(r); }
            }
            if (Authority) RestoreSpitIntervals();
        }
        void OnDestroy() { if (buildings) buildings.Removed -= StationGone; if (Instance == this) Instance = null; }

        bool Authority => Request == null;
        uint NextId()
        {
            var save = SaveSystem.Current;
            uint id = save != null ? save.nextFood++ : localIds++;
            while (id == 0 || records.ContainsKey(id)) id = save != null ? save.nextFood++ : localIds++;
            return id;
        }

        // ------------------------------------------------------------------ stations
        public static Station StationOf(BuildingPiece p) => !p || !p.Complete ? Station.None : p.def.id == "skinning_frame" ? Station.Frame
            : p.def.id == "butchering_table" ? Station.Table : p.def.IsSpit ? Station.Fire : Station.None;
        BuildingPiece Piece(uint id) => buildings && id != 0 && buildings.pieces.TryGetValue(id, out var p) ? p : null;
        public Station StationOf(FoodRecord r) => StationOf(Piece(r.station));

        public FoodRecord At(uint station, int slot) { foreach (var r in records.Values) if (r.station == station && r.slot == slot) return r; return null; }

        public bool CanPlace(BuildingPiece piece, FoodData food, out string refusal) =>
            StationOf(piece) == Station.Fire ? TrySpitInterval(piece, food, out _, out _, out refusal) : Slot(piece, food, out refusal) >= 0;

        /// <summary>The seat this food would take on a frame or table, or -1 and why not.</summary>
        int Slot(BuildingPiece piece, FoodData food, out string refusal)
        {
            refusal = null; var kind = StationOf(piece);
            if (kind != Station.Frame && kind != Station.Table || !FoodData.Has(food)) { refusal = "Nothing to put it on"; return -1; }
            if (kind == Station.Frame)
            {
                if (!food.Whole || food.removed != 0) { refusal = "Only a whole carcass hangs here"; return -1; }
                if (At(piece.Id, 0) != null) { refusal = "Something already hangs here"; return -1; }
                return 0;
            }
            if (food.Whole) { if (At(piece.Id, 0) == null) return 0; refusal = "A carcass already lies here"; return -1; }
            for (int i = 1; i <= TablePieces; i++) if (At(piece.Id, i) == null) return i;
            refusal = "The table is full"; return -1;
        }

        const float SpitClearance = .01f;
        static float SpitWidth(FoodData food) => FoodLook.SpitMount(food, out _, out _) + SpitClearance;

        void RestoreSpitIntervals()
        {
            var changed = new HashSet<uint>();
            foreach (var r in records.Values)
            {
                var piece = Piece(r.station);
                if (r.food.IsLimb || StationOf(piece) != Station.Fire) continue;
                var limits = piece.def.SpitLimits;
                if (Mathf.Abs(r.spitWidth - SpitWidth(r.food)) > .0001f
                    || r.spitStart < limits.x || r.spitStart + r.spitWidth > limits.y + .0001f)
                    changed.Add(r.station);
            }

            foreach (uint station in changed)
            {
                var piece = Piece(station);
                var saved = new List<FoodRecord>();
                foreach (var r in records.Values)
                    if (r.station == station && !r.food.IsLimb) saved.Add(r);
                saved.Sort((a, b) => a.spitStart.CompareTo(b.spitStart));
                foreach (var r in saved) records.Remove(r.id);
                int overflow = 0;
                foreach (var r in saved)
                {
                    if (TrySpitInterval(piece, r.food, out r.spitStart, out r.spitWidth, out _, centerWhole: false))
                        Place(r, out r.position, out r.rotation);
                    else
                    {
                        // Old layouts can be too full after a cut turns lengthwise. Keep any overflow beside the spit.
                        r.station = 0; r.slot = 0; r.settled = false; r.at = null; r.turns = null;
                        r.spitStart = r.spitWidth = 0;
                        r.position = piece.transform.TransformPoint((overflow++ - 1) * .4f, .5f, 1);
                    }
                    records[r.id] = r;
                }
            }
            if (changed.Count > 0) session?.MarkDirty();
        }

        bool TrySpitInterval(BuildingPiece piece, FoodData food, out float start, out float width, out string refusal, bool centerWhole = true)
        {
            var limits = piece.def.SpitLimits;
            start = limits.x + SpitClearance;
            width = SpitWidth(food);
            refusal = "Too large for this spit";
            if (width > limits.y - start) return false;

            var occupied = new List<FoodRecord>();
            foreach (var r in records.Values) if (r.station == piece.Id) occupied.Add(r);
            occupied.Sort((a, b) => a.spitStart.CompareTo(b.spitStart));
            foreach (var r in occupied)
            {
                if (start + width <= r.spitStart) break;
                start = Mathf.Max(start, r.spitStart + r.spitWidth);
            }
            refusal = start + width <= limits.y ? null : "No room between the meat and supports";
            if (refusal != null) return false;
            if (food.Whole && centerWhole)
            {
                // a whole carcass sits in the middle of the free stretch it was given, not against the left support
                float gapEnd = limits.y;
                foreach (var r in occupied) if (r.spitStart >= start + width - 1e-4f) { gapEnd = r.spitStart; break; }
                start += Mathf.Max(0, (gapEnd - start - width) * .5f);
            }
            return true;
        }

        /// <summary>Where a record's model frame goes on its station (or its own place on the ground).</summary>
        void Place(FoodRecord r, out Vector3 position, out Quaternion rotation)
        {
            position = r.position; rotation = r.rotation;
            var piece = Piece(r.station); if (!piece) return;
            var t = piece.transform; var c = r.food.Config;
            switch (StationOf(piece))
            {
                case Station.Frame:
                {
                    var hook = new Vector3(0, 2.05f, 0);
                    var model = piece.def.Model;
                    if (model) foreach (var child in model.GetComponentsInChildren<Transform>()) if (child.name.EndsWith(c.hook)) hook = model.transform.InverseTransformPoint(child.position);
                    rotation = t.rotation * Quaternion.LookRotation(Vector3.down, Vector3.back);   // head down, belly to the front
                    position = t.TransformPoint(hook) - rotation * FoodLook.Hang(c.skinnedModel);
                    break;
                }
                case Station.Table:
                    if (r.food.Whole)
                    {
                        // on its side along the table, a hand's breadth above it, to settle
                        rotation = t.rotation * Quaternion.Euler(0, 90, 0) * Quaternion.Euler(0, 0, 90);
                        position = t.TransformPoint(0, TableHeight + (c.hauled ? .32f : .13f), 0);
                    }
                    else
                    {
                        int i = r.slot - 1;
                        position = t.TransformPoint(-.7f + .7f * (i % 3), TableHeight + .14f, i < 3 ? .16f : -.16f);
                        rotation = t.rotation * Quaternion.Euler(0, 90, 0);
                    }
                    break;
                case Station.Fire:
                    FoodLook.SpitMount(r.food, out var offset, out var mount);
                    position = piece.SpitRotor.TransformPoint(offset + Vector3.right * r.spitStart);
                    rotation = piece.SpitRotor.rotation * mount;
                    break;
            }
        }

        // ------------------------------------------------------------------ requests
        public void Submit(FoodOp op, Vector3 from)
        {
            if (Request != null) Request(op);
            else foreach (var s in Execute(op, from)) Given?.Invoke(s);
        }

        /// <summary>Guests: the host handed this back.</summary>
        public void Receive(ItemStack stack)
        {
            if (stack.item == ItemId.None || !Enum.IsDefined(typeof(ItemId), stack.item)) return;
            if (FoodData.Has(stack.food)) { stack.food = FoodData.Checked(stack.food); if (stack.food == null) return; }
            if (stack.item == ItemId.Log) { stack.timber = TimberData.Checked(stack.timber); stack.count = 1; Given?.Invoke(stack); return; }
            stack.count = Mathf.Clamp(stack.count, 1, 50); Given?.Invoke(stack);
        }

        /// <summary>The authority's side of a request from a player standing at <paramref name="from"/>. Returns what that player gets.</summary>
        public List<ItemStack> Execute(FoodOp op, Vector3 from)
        {
            var back = new List<ItemStack>();
            if (op == null || float.IsNaN(op.amount) || !Finite(op.position)) return back;
            if (op.kind == FoodOpKind.StoreRack || op.kind == FoodOpKind.TakeRack)
            {
                var rack = Piece(op.station);
                bool reachable = rack && rack.def.IsStorageRack && rack.Complete
                    && Vector3.Distance(rack.transform.TransformPoint(rack.def.bay.Centre), from + Vector3.up) <= PlayerBuilder.InteractReach + 1.2f;
                if (op.kind == FoodOpKind.StoreRack)
                {
                    var stack = new ItemStack { item = (ItemId)op.part, count = 1, timber = op.timber, food = FoodData.Checked(op.food) };
                    if (!StorageRack.Supports(stack.item)) return back;
                    if (stack.item == ItemId.Carcass && stack.food == null) return back;
                    if (stack.item == ItemId.Log) stack.timber = TimberData.Checked(stack.timber);
                    if (reachable && StorageRack.Add(rack, stack, NextId(), out _) != null) buildings.Commit(rack);
                    else back.Add(stack);   // nothing changed: it goes back to the one who carried it
                }
                else if (reachable)
                {
                    var stack = StorageRack.Take(rack, op.id);
                    if (!stack.Empty) { buildings.Commit(rack); back.Add(stack); }
                }
                return back;
            }
            if (op.kind == FoodOpKind.HangDrying || op.kind == FoodOpKind.CollectDrying)
            {
                var rack = Piece(op.station);
                bool reachable = rack && rack.def.IsDryingRack && rack.Complete && op.part >= 0 && op.part < DryingRack.Hooks
                    && Vector3.Distance(rack.transform.TransformPoint(DryingRack.Anchor(op.part)), from + Vector3.up)
                        <= PlayerBuilder.InteractReach + .2f;
                if (op.kind == FoodOpKind.HangDrying)
                {
                    var food = FoodData.Checked(op.food);
                    ItemId item = (ItemId)op.id;
                    if (food == null || item != ItemId.Pelt && item != ItemId.RawMeat) return back;
                    var input = new ItemStack { item = item, count = 1, food = food };
                    if (reachable && DryingRack.RecipeFor(input) != null && DryingRack.Hang(rack, op.part, input, NextId()))
                        buildings.Commit(rack);
                    else back.Add(input);
                }
                else if (reachable)
                {
                    var stack = DryingRack.Take(rack, op.part, op.id);
                    if (!stack.Empty) { buildings.Commit(rack); back.Add(stack); }
                }
                return back;
            }
            if (op.kind == FoodOpKind.Place)
            {
                var food = FoodData.Checked(op.food); if (food == null) return back;
                var piece = Piece(op.station);
                int slot = 0; bool fits = op.station == 0 && (op.position - from).sqrMagnitude <= Reach * Reach;
                float start = 0, width = 0;
                if (op.station != 0 && piece && Vector3.Distance(piece.transform.position, from) <= Reach)
                {
                    if (StationOf(piece) == Station.Fire)
                    {
                        slot = -1;
                        fits = TrySpitInterval(piece, food, out start, out width, out _);
                    }
                    else { slot = Slot(piece, food, out _); fits = slot >= 0; }
                }
                if (!fits) { back.Add(food.Stack()); return back; }
                var made = new FoodRecord { id = NextId(), station = op.station, slot = slot, food = food, spitStart = start, spitWidth = width, position = op.position, rotation = Normalised(op.rotation) };
                if (piece) { Place(made, out made.position, out made.rotation); }
                Add(made);
                return back;
            }
            // a living animal: op.id is its id, amount this stroke's share of the fleece
            if (op.kind == FoodOpKind.Shear) { if (animals) back.AddRange(animals.Shear((int)op.id, op.amount, from)); return back; }
            if (!records.TryGetValue(op.id, out var r) || Vector3.Distance(Where(r), from) > Reach) return back;
            var station = StationOf(r);
            switch (op.kind)
            {
                case FoodOpKind.Take:
                    back.Add(r.food.Stack());
                    Remove(r.id);
                    break;
                case FoodOpKind.Skin:
                    if (station != Station.Frame || !r.food.Whole || r.food.skinned) break;
                    var bird = r.food.Config;
                    if (bird.Pluckable && !r.food.plucked)
                    {
                        r.food.pluck = Mathf.Min(1, r.food.pluck + Mathf.Clamp(op.amount, 0, .34f));
                        if (r.food.pluck >= .999f)
                        {
                            r.food.plucked = r.food.skinned = true; r.food.pluck = r.food.skin = 1;
                            if (bird.feathers > 0) back.Add(new ItemStack { item = ItemId.Feather, count = bird.feathers });
                        }
                        Share(r);
                        break;
                    }
                    r.food.skin = Mathf.Min(1, r.food.skin + Mathf.Clamp(op.amount, 0, .34f));
                    if (r.food.skin >= .999f)
                    {
                        r.food.skinned = true; r.food.skin = 1;
                        if (!string.IsNullOrEmpty(bird.peltModel)) back.Add(new ItemStack { item = ItemId.Pelt, count = 1, food = new FoodData { species = r.food.species, skinned = true } });
                        // an unshorn fleece comes off with the hide; a shorn one gave its wool already
                        int wool = r.food.wool > 0 ? Mathf.RoundToInt(bird.wool * r.food.wool) : 0;
                        if (wool > 0) back.Add(new ItemStack { item = ItemId.Wool, count = wool, tint = r.food.tint });
                        r.food.wool = 0;
                        if (bird.antlers > 0) back.Add(new ItemStack { item = ItemId.Antler, count = bird.antlers });
                    }
                    Share(r);
                    break;
                case FoodOpKind.Cut:
                {
                    if (station != Station.Table) break;
                    var got = r.food.Quick ? r.food.ButcherNext() : r.food.Butcher(op.part); if (got == null) break;
                    back.AddRange(got);
                    if (r.food.Cleared) { Remove(r.id); break; }
                    r.settled = false;   // what is left rolls to rest again from where it lies
                    Share(r);
                    break;
                }
                case FoodOpKind.Split:
                {
                    if (station != Station.Table || !r.food.CanSplit) break;
                    var piece = Piece(r.station);
                    var half = r.food.Split();
                    int slot = Slot(piece, half, out _);
                    r.settled = false; r.at = null; Place(r, out r.position, out r.rotation); Share(r);
                    if (slot < 0) { back.Add(half.Stack()); break; }
                    var other = new FoodRecord { id = NextId(), station = r.station, slot = slot, food = half };
                    Place(other, out other.position, out other.rotation); Add(other);
                    break;
                }
            }
            return back;
        }

        public Vector3 Where(FoodRecord r)
        {
            if (views.TryGetValue(r.id, out var v) && v.body) return v.body.Bounds.center;
            var a = r.animal >= 0 && animals ? animals.Find(r.animal) : null;
            return a ? a.Centre : r.position;
        }

        void Add(FoodRecord r)
        {
            records[r.id] = r;
            var save = SaveSystem.Current; if (save != null) { save.food ??= new List<FoodRecord>(); save.food.RemoveAll(x => x.id == r.id); save.food.Add(r); }
            Share(r);
        }

        void Share(FoodRecord r) { session?.MarkDirty(); Changed?.Invoke(r); }

        /// <summary>Takes a record (and an untouched body with it) out of the world.</summary>
        public void Remove(uint id)
        {
            if (!records.TryGetValue(id, out var r)) return;
            Drop(id);
            SaveSystem.Current?.food?.RemoveAll(x => x.id == id);
            session?.MarkDirty();
            if (r.animal >= 0 && animals) { var a = animals.Find(r.animal); if (a) animals.Remove(a); }
            Removed?.Invoke(id);
        }

        /// <summary>Planets: the scene moved by this much. Records follow their bodies; one on the ground that has come round the planet
        /// moves to its nearest copy, and a body left behind by its station's move is laid on it again.</summary>
        public void OriginMoved(Vector3 by)
        {
            foreach (var r in records.Values)
            {
                r.position += by; if (r.at != null) for (int i = 0; i < r.at.Length; i++) r.at[i] += by;
                if (r.animal >= 0) continue; // the animal carries its carcass (AnimalField.Recopy)
                if (r.station != 0)
                {
                    var piece = Piece(r.station);
                    if (piece && views.TryGetValue(r.id, out var v) && v.body && (v.body.transform.position - piece.transform.position).sqrMagnitude > 100 * 100) Reshow(r.id);
                    continue;
                }
                if (!World.Current.Recopy(r.position, out var m)) continue;
                r.position = m.to; r.rotation = m.Rotation(r.rotation);
                if (r.at != null) for (int i = 0; i < r.at.Length; i++) r.at[i] = m.Point(r.at[i]);
                if (r.turns != null) for (int i = 0; i < r.turns.Length; i++) r.turns[i] = m.Rotation(r.turns[i]);
                Reshow(r.id);
            }
        }
        /// <summary>The ground was worked: what lies on it goes with it.</summary>
        internal void Reworked(Func<Vector3, float> by)
        {
            foreach (var r in records.Values)
            {
                if (r.station != 0 || r.animal >= 0) continue; float up = by(r.position); if (up == 0) continue;
                r.position.y += up; if (r.at != null) for (int i = 0; i < r.at.Length; i++) r.at[i].y += up; Reshow(r.id);
            }
        }

        /// <summary>Takes a record's body away; the next update makes it again where the record says.</summary>
        void Reshow(uint id) { if (views.TryGetValue(id, out var v) && v.body) { v.body.gameObject.SetActive(false); Destroy(v.body.gameObject); } views.Remove(id); }

        void Drop(uint id)
        {
            records.Remove(id);
            if (views.TryGetValue(id, out var v) && v.body) Destroy(v.body.gameObject);
            views.Remove(id);
        }

        /// <summary>Guests: the host's word on one record.</summary>
        public void Apply(FoodRecord r)
        {
            if (r == null || !Finite(r.position)) return;
            r.food = FoodData.Checked(r.food); if (r.food == null) return;
            r.rotation = Normalised(r.rotation); records[r.id] = r;
            if (views.TryGetValue(r.id, out var v) && v.body)
            {
                v.body.food = r.food; v.body.Show();
                if (r.settled && !v.restored) v.restored = v.body.Restore(r.at, r.turns, true);
                if (!r.settled) v.restored = false;
            }
        }
        public void ApplyRemoved(uint id)
        {
            if (!records.TryGetValue(id, out var r)) return;
            if (r.animal >= 0 && animals) { var a = animals.Find(r.animal); if (a) animals.Remove(a); }
            Drop(id);
        }

        // ------------------------------------------------------------------ severed limbs
        /// <summary>Authority: a limb came off someone. One record, thrown from where it was cut; guests are told of it.</summary>
        public void Dismember(FoodData limb, Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            if (!Authority || FoodData.Checked(limb) == null || !Finite(position)) return;
            var r = new FoodRecord { id = NextId(), food = limb, position = position, rotation = Normalised(rotation) };
            Add(r); Show(r);
            if (views[r.id].body) views[r.id].body.Push(velocity);
        }

        // ------------------------------------------------------------------ dead animals
        /// <summary>Authority: an animal died. Its body stays as it is until someone takes it.</summary>
        public void Corpse(Animal a)
        {
            if (!Authority || a.species.carcass == null || !a.species.carcass.Valid) return;
            foreach (var r in records.Values) if (r.animal == a.id) return;
            var body = FoodData.Carcass(a.species.displayName); body.wool = a.wool; body.tint = a.woolTint;
            Add(new FoodRecord { id = NextId(), animal = a.id, food = body, position = a.transform.position, rotation = a.transform.rotation });
        }
        public FoodRecord CorpseOf(int animal) { foreach (var r in records.Values) if (r.animal == animal) return r; return null; }
        /// <summary>An animal body was cleared away by the wildlife.</summary>
        public void Forget(int animal) { var r = CorpseOf(animal); if (r != null && Authority) { r.animal = -1; Remove(r.id); } }

        void StationGone(uint station)
        {
            if (!Authority) return;
            foreach (var r in records.Values)
            {
                if (r.station != station) continue;
                if (views.TryGetValue(r.id, out var current) && current.body)
                {
                    current.body.transform.SetParent(transform, true);
                    r.rotation = current.body.transform.rotation;
                }
                r.position = Where(r) + Vector3.up * .1f; r.station = 0; r.slot = 0; r.settled = false; r.at = null; Share(r);
            }
        }

        // ------------------------------------------------------------------ frame
        void Update()
        {
            float now = Time.time;
            if (Authority && now >= cookAt)
            {
                double worldNow = session ? session.clock.Elapsed : now;
                double seconds = worldNow - cooled;
                while (seconds > 0)
                {
                    float step = (float)System.Math.Min(seconds, 30);
                    Simulate(step); seconds -= step;
                }
                cooled = worldNow; cookAt = now + CookStep;
            }
            bool share = Authority && now >= shareAt; if (share) shareAt = now + ShareEvery;
            foreach (var r in records.Values)
            {
                if (r.animal >= 0) { ShowCorpse(r); continue; }
                if (r.station != 0 && !Piece(r.station)) continue;   // a guest still waiting for the structure
                Show(r);
                if (!share) continue;
                bool onFire = StationOf(r) == Station.Fire && Heat(r) > 0, warm = false;
                foreach (var s in r.food.cooking) warm |= s.Warm;
                if (onFire || warm) Share(r);
            }
        }

        float Heat(FoodRecord r)
        {
            var spit = Piece(r.station);
            return spit ? buildings.SpitHeat(spit) : 0;
        }

        void Simulate(float dt)
        {
            foreach (var r in records.Values)
            {
                var spit = Piece(r.station);
                bool mounted = StationOf(spit) == Station.Fire;
                float fire = mounted ? Heat(r) : 0;
                if (mounted) r.turn = spit.state.spitAngle;
                for (int i = 0; i < r.food.cooking.Length; i++)
                {
                    var s = r.food.cooking[i];
                    if (r.food.Whole && r.food.Removed(i) || fire <= 0 && !s.Warm) continue;
                    Cooking.Tick(s, r.food.Thickness(i), fire, r.turn, dt);
                }
            }
        }

        void ShowCorpse(FoodRecord r)
        {
            var a = animals ? animals.Find(r.animal) : null; if (!a) return;
            if (Authority && a.Settled && !r.settled) { a.Capture(out r.at, out r.turns); r.settled = true; r.position = a.Centre; Share(r); }
            else if (!Authority && r.settled && !a.Restored) a.Restore(r.at, r.turns);
        }

        void Show(FoodRecord r)
        {
            if (!views.TryGetValue(r.id, out var v)) views[r.id] = v = new View();
            var f = r.food; var station = StationOf(r);
            string seat = $"{r.station}:{r.slot}:{station}:";
            string made = $"{seat}{f.skinned}:{f.removed}:{f.fraction:F3}";
            if (!v.body || v.made != made)
            {
                // a part cut away or a hide coming off leaves what remains where it lay
                Vector3[] at = null; Quaternion[] turns = null;
                bool sameSeat = v.body && v.made.StartsWith(seat) && v.body.food.Whole;
                if (sameSeat) v.body.Capture(out at, out turns);
                if (v.body) { v.body.gameObject.SetActive(false); Destroy(v.body.gameObject); }
                v.body = FoodBody.Create(f, transform); v.body.record = r.id; v.made = made; v.restored = false;
                Place(r, out var position, out var rotation);
                v.body.transform.SetPositionAndRotation(position, rotation);
                if (station == Station.Fire)
                {
                    v.body.transform.SetParent(Piece(r.station).SpitRotor, true);
                    v.body.Rigid();
                    v.fx = CookingFx.Add(v.body.transform);
                }
                else
                {
                    v.body.Ragdoll(station == Station.Frame);
                    if (r.settled) v.restored = v.body.Restore(r.at, r.turns, true);
                    else if (at != null) v.body.Restore(at, turns, false);
                }
                Physics.SyncTransforms();
            }
            if (station == Station.Fire)
            {
                v.fx.transform.position = v.body.transform.position;
                v.fx.transform.rotation = Quaternion.identity;
                Sizzle(v.fx, r);
            }
            else if (Authority && !r.settled && v.body.Settled) { v.body.Capture(out r.at, out r.turns); r.settled = true; v.restored = true; Share(r); }
            if (Time.time >= v.paintAt)
            {
                v.paintAt = Time.time + .4f;
                v.body.food = f; v.body.Paint(); v.body.Show();
            }
        }

        void Sizzle(CookingFx fx, FoodRecord r)
        {
            float fire = Heat(r), hot = 0, charring = 0, steam = 0;
            foreach (var s in r.food.cooking)
                for (int i = 0; i < CookState.Sides; i++)
                {
                    hot = Mathf.Max(hot, Mathf.InverseLerp(60, 280, s.heat[i]));
                    bool scorching = fire > 0 && (s.heat[i] > 230 || s.brown[i] > 1.6f && s.heat[i] > 110);
                    if (scorching) charring = Mathf.Max(charring, Mathf.Clamp01(.35f + s.burn[i]));
                    if (s.core > 45 && s.moisture > .2f) steam = Mathf.Max(steam, s.moisture);
                }
            fx.Set(hot * Mathf.Lerp(.5f, 1, r.food.Fat * 4), charring, hot > .1f ? steam : 0);
        }

        /// <summary>The view of a record, if one is up.</summary>
        public FoodBody Body(uint id) => views.TryGetValue(id, out var v) ? v.body : null;

        static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)) && v.sqrMagnitude < 1e10f;
        static Quaternion Normalised(Quaternion q) => q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > .01f ? Quaternion.Normalize(q) : Quaternion.identity;
    }
}

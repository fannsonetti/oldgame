using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Fit: set the next component in place. Seat: a hammer blow on the loose one. Fuel, Light, Clean: tend a campfire.
    /// Wreck: a blow with <see cref="BuildOp.item"/> on an abandoned structure.</summary>
    public enum BuildOpKind : byte { Place, Fit, Seat, Repair, Dismantle, Toggle, Fuel, Light, Clean, Extinguish, SpitPress, SpitHold, SpitRelease, Wreck } // sent as bytes: append only

    /// <summary>One request to change the built world. A guest sends it to the host; everyone else runs it directly.</summary>
    public struct BuildOp
    {
        /// <summary>For Fit and Seat, <see cref="count"/> is the component; for Fit, <see cref="amount"/> is how much of <see cref="item"/> the builder gave.</summary>
        public BuildOpKind kind; public uint piece; public string def; public Vector3 position; public Quaternion rotation; public ItemId item; public int count; public float amount; public TimberData timber;
        public void Write(BinaryWriter w)
        {
            // where, as every machine understands it (see World.Send): on a planet, the canonical place and its turn
            var sent = World.Current.Send(position, out bool turned); var turn = HalfTurn.Rotation(rotation, turned);
            w.Write((byte)kind); w.Write(piece); w.Write(def ?? ""); w.Write(sent.x); w.Write(sent.y); w.Write(sent.z);
            w.Write(turn.x); w.Write(turn.y); w.Write(turn.z); w.Write(turn.w); w.Write((int)item); w.Write(count); w.Write(amount);
            w.Write(timber == null ? "" : JsonUtility.ToJson(timber));
        }
        public static BuildOp Read(BinaryReader r)
        {
            var op = new BuildOp
            {
                kind = (BuildOpKind)r.ReadByte(), piece = r.ReadUInt32(), def = r.ReadString(), position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), item = (ItemId)r.ReadInt32(), count = r.ReadInt32(), amount = r.ReadSingle(),
                timber = ReadTimber(r),
            };
            op.position = World.Current.Receive(op.position, out bool turned); op.rotation = HalfTurn.Rotation(op.rotation, turned);
            return op;
        }
        static TimberData ReadTimber(BinaryReader r) { var json = r.ReadString(); return string.IsNullOrEmpty(json) ? null : TimberData.Checked(JsonUtility.FromJson<TimberData>(json)); }
    }

    /// <summary>Where a piece would go and whether it may.</summary>
    public struct Placement
    {
        public Vector3 position; public Quaternion rotation; public bool valid, snapped; public string reason;
        public uint leftPostOwner, rightPostOwner;
        public bool SharesPost(int component) => component == 0 && leftPostOwner != 0 || component == 1 && rightPostOwner != 0;
    }

    /// <summary>
    /// Every structure in the world: placement and snapping, structural support, and the authoritative state changes
    /// (place, fit a component, seat it, repair, dismantle, open). State is mirrored into the save file as it changes.
    /// </summary>
    public sealed class BuildingWorld : MonoBehaviour
    {
        public const float Reach = 7, HostReach = 10, SnapRadius = 1.6f;
        public static BuildingWorld Instance { get; private set; }
        public readonly Dictionary<uint, BuildingPiece> pieces = new Dictionary<uint, BuildingPiece>();
        readonly List<BuildingPiece> spits = new List<BuildingPiece>();
        readonly List<BuildingPiece> dryingRacks = new List<BuildingPiece>();
        readonly List<BuildingPiece> gates = new List<BuildingPiece>();
        GameplaySession session;
        internal float WorldDelta => session ? session.clock.Delta : Time.deltaTime;
        /// <summary>Every socket in the world by its 10 cm cell. Pieces never move, so it changes only as they come and go.</summary>
        readonly Dictionary<Vector3Int, List<(BuildingPiece piece, int socket)>> sockets = new Dictionary<Vector3Int, List<(BuildingPiece, int)>>();
        /// <summary>Bumped whenever a piece comes, goes or changes, so a cached placement knows it is stale.</summary>
        int version;

        /// <summary>Set on a guest: requests go to the host instead of running here.</summary>
        public Action<BuildOp> Request;
        /// <summary>Raised on the authority after a piece is created or changes, and when one is gone.</summary>
        public event Action<BuildingPiece> Changed;
        public event Action<uint> Removed;
        /// <summary>Authority: a survivor's last strike finished a structure (the guest's id, or "" for the host's own).</summary>
        public event Action<BuildingPiece, string> Built;
        /// <summary>Materials handed back to the local player (a refused fit, or a dismantle).</summary>
        public event Action<ItemId, int, TimberData> Refunded;

        public void Begin(GameplaySession owner)
        {
            if (!Instance) Instance = this; session = owner;
            var save = SaveSystem.Current;
            if (save?.buildings != null) foreach (var record in save.buildings)
            {
                // before the split, every "storage_rack" was the drying rack
                if (!save.racksSplit && record.def == "storage_rack") record.def = "drying_rack";
                record.spitAt = Time.timeAsDouble;
                record.spitRemaining = 0;
                record.spitSpinning = false;
                if (record.def == "campfire" && !record.separateSpit)
                {
                    record.separateSpit = true;
                    if (record.placed >= 2)
                    {
                        record.starterFuel = true;
                        record.seated = BuildingDefinition.Find("campfire").Components[1].hits;
                    }
                }
                Spawn(record, false);
            }
            if (save != null) save.racksSplit = true;
            Recompute();
            // racks stocked by hand in the scene: the authority places each once per world
            if (save != null && (!session || session.HasWorldAuthority))
            {
                save.seededStocks ??= new List<string>(); save.buildings ??= new List<BuildingRecord>();
                foreach (var stock in FindObjectsOfType<StorageRackStock>())
                {
                    if (save.seededStocks.Contains(stock.Key)) continue;
                    save.seededStocks.Add(stock.Key);
                    uint id = save.nextBuilding++;
                    while (id == 0 || pieces.ContainsKey(id)) id = save.nextBuilding++;
                    stock.Seed(this, save.buildings, id, () => save.nextFood++);
                }
                foreach (var old in FindObjectsOfType<AbandonedStructure>())
                {
                    if (!old.definition) { Debug.LogWarning("[Primal] Abandoned structure without a definition: " + old.name, old); continue; }
                    if (string.IsNullOrEmpty(old.key)) { Debug.LogWarning("[Primal] Abandoned structure without a key is not placed: " + old.name, old); continue; }
                    if (save.seededStocks.Contains(old.key)) continue;
                    save.seededStocks.Add(old.key);
                    uint id = save.nextBuilding++;
                    while (id == 0 || pieces.ContainsKey(id)) id = save.nextBuilding++;
                    var record = old.Record(id);
                    save.buildings.Add(record);
                    if (Spawn(record, true) is var stood && stood) seeded.Add(stood);
                }
                Recompute();
                SeedStarterCamp(save);
                session?.MarkDirty();
            }
            // the scene's copies only show where things go: what stands in the world is the save's
            foreach (var old in FindObjectsOfType<AbandonedStructure>()) old.gameObject.SetActive(false);
        }

        const string StarterCampKey = "starter_camp";
        // where a new world's survivors wake, in metres from the first arrival point (they stand in a row 6 m along x, facing +z)
        /// <summary>The fire's spot relative to the first arrival point.</summary>
        public static readonly Vector3 CampFire = new Vector3(3.4f, 0, 5.2f);
        // Captured from the hand-edited Props in Assets/Scenes/MainMenu.unity, relative to the fire.
        static readonly (string def, Vector3 at, Vector3 angles)[] Camp =
        {
            ("campfire", new Vector3(0, -.11f, 0), Vector3.zero),
            ("lean_to", new Vector3(-2.060f, -.040f, 4.090f), new Vector3(0, 218.26f, 0)),
            ("lean_to", new Vector3(-3.256f, -.040f, 2.135f), new Vector3(0, 43.43f, 0)),
            ("bed", new Vector3(-2.283f, -.078f, 3.596f), new Vector3(.04f, 124.52f, .05f)),
            ("bed", new Vector3(-2.842f, -.078f, 2.373f), new Vector3(0, 311.32f, 0)),
            ("crafting_station", new Vector3(2.200f, -.017f, 2.319f), new Vector3(0, 235f, 0)),
            ("drying_rack", new Vector3(2.245f, -.025f, 2.777f), new Vector3(0, 55.18f, 0)),
        };

        /// <summary>Lay out the menu camp once per new world. Worlds that already built are left alone.</summary>
        void SeedStarterCamp(SaveData save)
        {
            if (save.seededStocks.Contains(StarterCampKey)) return;
            save.seededStocks.Add(StarterCampKey);
            if (save.buildings.Exists(b => !b.abandoned)) return;
            var arrival = session && session.spawnPoints != null && session.spawnPoints.Length > 0 && session.spawnPoints[0] ? session.spawnPoints[0].position : Vector3.zero;
            var land = World.Current;
            Vector3 Ground(Vector3 offset) { var at = arrival + offset; if (land.GroundAt(at.x, at.z, out float y)) at.y = y + offset.y; return at; }
            foreach (var (name, offset, angles) in Camp)
            {
                var def = BuildingDefinition.Find(name);
                if (!def) continue;
                uint id = save.nextBuilding++;
                while (id == 0 || pieces.ContainsKey(id)) id = save.nextBuilding++;
                var record = new BuildingRecord { id = id, def = def.id, position = Ground(CampFire + offset), rotation = Quaternion.Euler(angles), health = def.maxHealth, separateSpit = def.fuelled,
                    placed = def.Components.Length, seated = def.Components.Length > 0 ? def.Components[def.Components.Length - 1].hits : 0 };
                if (name == "drying_rack")
                {
                    var species = new[] { "Wolf", "Rabbit", "Sheep" };
                    record.drying = new DryingLoad[species.Length];
                    for (int i = 0; i < species.Length; i++)
                        record.drying[i] = new DryingLoad { id = save.nextFood++, input = new ItemStack { item = ItemId.Pelt, count = 1, food = new FoodData { species = species[i], skinned = true } }, remaining = 1 };
                }
                save.buildings.Add(record);
                var piece = SpawnSeeded(record);
                if (piece) StarterFuel(piece);
            }
        }

        internal BuildingPiece SpawnSeeded(BuildingRecord record) { var piece = Spawn(record, true); Recompute(); if (piece) seeded.Add(piece); return piece; }
        /// <summary>Placed as this session began: a party that set out together was handed the world before these stood in it.</summary>
        internal readonly List<BuildingPiece> seeded = new List<BuildingPiece>();
        void OnDestroy() { if (Instance == this) { Instance = null; Shader.SetGlobalFloat(CutCount, 0); } }

        // ------------------------------------------------------------------ requests
        /// <summary>Runs a request here, or sends it to the host. Refunds for this player arrive through <see cref="Refunded"/>.</summary>
        public void Submit(BuildOp op, Vector3 from)
        {
            if (Request != null) Request(op);
            else foreach (var r in Execute(op, from)) Refunded?.Invoke(r.item, r.count, r.timber);
        }

        /// <summary>Guests: the host returned these.</summary>
        public void Refund(ItemId item, int count, TimberData timber = null) { if (count > 0 && Enum.IsDefined(typeof(ItemId), item) && item != ItemId.None) Refunded?.Invoke(item, Mathf.Min(count, 500), timber); }

        /// <summary>The authority's side of a request from a player standing at <paramref name="from"/>. Returns what that player gets back.</summary>
        public List<ItemStack> Execute(BuildOp op, Vector3 from, string actor = "")
        {
            var back = new List<ItemStack>();
            if (!Finite(op.position) || op.kind == BuildOpKind.Place && !Finite(op.rotation) || float.IsNaN(op.amount)) return back;
            pieces.TryGetValue(op.piece, out var piece);
            int given = op.kind == BuildOpKind.Fit ? Mathf.Clamp(Mathf.RoundToInt(op.amount), 0, 100) : op.kind == BuildOpKind.Fuel ? Mathf.Clamp(op.count, 0, CampfireFuel.Slots) : 0;
            if (op.kind != BuildOpKind.Place && (!piece || Vector3.Distance(piece.transform.position, from) > HostReach))
            {
                if (given > 0) back.Add(new ItemStack { item = op.item, count = given, timber = op.timber }); // it went nowhere
                return back;
            }
            switch (op.kind)
            {
                case BuildOpKind.Place:
                {
                    var def = BuildingDefinition.Find(op.def);
                    // the authority judges each builder by their own knowledge; a guest is checked against their saved survivor
                    // ponytail: a creative guest is still held to what they know here, pass creative through BuildOp if that matters
                    bool known = def && (string.IsNullOrEmpty(actor) ? def.Known
                        : SaveSystem.Current?.Find(actor)?.knowledge?.Knows(def.research) ?? string.IsNullOrEmpty(def.research));
                    if (!def || !known || Vector3.Distance(op.position, from) > HostReach) break;
                    var plan = new Placement { position = op.position, rotation = Normalised(op.rotation) };
                    Physics.SyncTransforms();
                    Validate(def, ref plan, from);
                    if (!plan.valid) break;
                    var save = SaveSystem.Current;
                    uint id = save != null ? save.nextBuilding++ : NextLocalId();
                    while (id == 0 || pieces.ContainsKey(id)) id = save != null ? save.nextBuilding++ : NextLocalId();
                    var record = new BuildingRecord { id = id, def = def.id, position = plan.position, rotation = plan.rotation, health = def.maxHealth,
                        leftPostOwner = plan.leftPostOwner, rightPostOwner = plan.rightPostOwner, separateSpit = def.fuelled };
                    // amount above zero: placed finished (creative)
                    if (op.amount > 0 && def.Components.Length > 0) { record.placed = def.Components.Length; record.seated = def.Components[record.placed - 1].hits; }
                    var created = Spawn(record, true);
                    Recompute();
                    if (created.Stability <= 0) { Despawn(created.Id); break; } // the snapshot it was placed against changed
                    StarterFuel(created); Store(created);
                    break;
                }
                case BuildOpKind.Fit:
                {
                    // the component the builder meant must still be the next, of what they hold, with no one standing in it
                    int next = piece.Next;
                    bool fits = next >= 0 && next == op.count && CanBuild(piece) && piece.Components[next].item == op.item && given >= piece.Components[next].amount
                        && (op.item != ItemId.Log || piece.Components[next].AcceptsLog(TimberData.Checked(op.timber).EffectiveDiameter)) && !piece.Occupied(next, null, out _);
                    if (!fits) { if (given > 0) back.Add(new ItemStack { item = op.item, count = given, timber = op.timber }); break; }
                    if (given > piece.Components[next].amount) back.Add(new ItemStack { item = op.item, count = given - piece.Components[next].amount });
                    if (op.item == ItemId.Log)
                    {
                        if (piece.state.timber == null || piece.state.timber.Length != piece.Count) Array.Resize(ref piece.state.timber, piece.Count);
                        piece.state.timber[next] = TimberData.Checked(op.timber);
                    }
                    piece.state.placed = next + 1; piece.state.seated = 0;
                    Store(piece);
                    break;
                }
                case BuildOpKind.Seat:
                {
                    // two builders striking at once both count, up to what it takes
                    if (piece.Loose < 0 || piece.Loose != op.count) break;
                    piece.state.seated++;
                    if (piece.Complete) { piece.state.health = piece.def.maxHealth; StarterFuel(piece); Recompute(); }
                    Store(piece);
                    if (piece.Complete) Built?.Invoke(piece, actor); // only once: a finished piece has nothing loose to strike
                    break;
                }
                case BuildOpKind.Wreck:
                {
                    int power = KnowledgeCatalog.WreckingPower(op.item);
                    if (!piece.state.abandoned || power == 0 || !WithinReach(piece, from)) break;
                    piece.state.health -= power;
                    if (piece.state.health > 0) Store(piece); else Salvage(piece);
                    break;
                }
                case BuildOpKind.Repair:
                    if (!piece.Damaged || piece.state.abandoned) break;
                    piece.state.health = Mathf.Min(piece.def.maxHealth, piece.state.health + Mathf.Clamp(op.amount, 0, .5f) * piece.def.maxHealth);
                    Store(piece);
                    break;
                case BuildOpKind.Toggle:
                    // a chest's lid is set, not flipped (count 1 open, 0 shut), so a repeated request changes nothing
                    if (piece.def.IsChest && piece.Complete && piece.state.open != op.count > 0) { piece.state.open = op.count > 0; Store(piece); }
                    if (!piece.def.openable || !piece.Complete) break;
                    // a positive swing carries the leaf toward -z: away from someone at +z
                    if (!piece.state.open) piece.state.reverse = piece.transform.InverseTransformPoint(from).z < 0;
                    piece.state.open = !piece.state.open; Store(piece);
                    break;
                case BuildOpKind.Fuel:
                {
                    // wood and thatch go in separately, up to a full fire of each; whatever does not fit comes back
                    int room = piece.def.fuelled && piece.Complete ? CampfireFuel.Room(piece.state, op.item) : 0, take = Mathf.Min(given, Mathf.Max(0, room));
                    if (given > take) back.Add(new ItemStack { item = op.item, count = given - take });
                    if (take == 0) break;
                    if (op.item == ItemId.Wood) piece.state.wood += take; else piece.state.thatch += take;
                    Store(piece);
                    break;
                }
                case BuildOpKind.Light:
                    if (!piece.def.fuelled || !piece.Complete || piece.state.lit || CampfireFuel.Fuel(piece.state) <= 0) break;
                    piece.state.lit = true; Store(piece);
                    break;
                case BuildOpKind.Extinguish:
                    if (!piece.def.fuelled || !piece.Complete || !piece.state.lit) break;
                    piece.state.lit = false; Store(piece);
                    break;
                case BuildOpKind.SpitPress:
                case BuildOpKind.SpitHold:
                case BuildOpKind.SpitRelease:
                    if (Vector3.Distance(piece.transform.position, from) <= PlayerButcher.InteractReach + 1)
                        TurnSpit(piece, op.kind, actor);
                    break;
                case BuildOpKind.Clean:
                    if (!piece.def.fuelled || piece.state.lit || piece.state.ash <= 0) break;
                    piece.state.ash = 0; Store(piece);
                    break;
                case BuildOpKind.Dismantle:
                {
                    if (piece.state.abandoned || PostInUse(piece)) break;
                    // a blueprint gives back everything set in it; a finished piece about half
                    bool built = piece.Complete;
                    var comps = piece.Components;
                    for (int i = 0; i < comps.Length && i < piece.state.placed; i++)
                    {
                        if (piece.PostOwner(i) != 0 || built && piece.def.fuelled && i == 1) continue;
                        int n = built ? comps[i].amount / 2 : comps[i].amount;
                        if (n <= 0) continue;
                        if (comps[i].item == ItemId.Log)
                        {
                            var timber = piece.state.timber != null && i < piece.state.timber.Length ? piece.state.timber[i] : null;
                            if (timber == null) { timber = TimberData.Standard; timber.r0 = timber.r1 = Mathf.Max(timber.r0, comps[i].minLogDiameter * .5f); }
                            back.Add(new ItemStack { item = ItemId.Log, count = n, timber = timber }); continue;
                        }
                        int at = back.FindIndex(s => s.item == comps[i].item);
                        if (at < 0) back.Add(new ItemStack { item = comps[i].item, count = n }); else { var s = back[at]; s.count += n; back[at] = s; }
                    }
                    Remove(piece.Id);
                    break;
                }
            }
            return back;
        }

        /// <summary>Damage from any future source: weather, raids, fire. A piece at 0 health falls.</summary>
        public void Damage(uint id, float amount)
        {
            if (Request != null || !pieces.TryGetValue(id, out var piece) || !piece.Complete) return;
            piece.state.health -= Mathf.Max(0, amount);
            if (piece.state.health <= 0) Remove(id); else Store(piece);
        }

        static bool WithinReach(BuildingPiece piece, Vector3 from)
        {
            for (int i = 0; i < piece.Count; i++) if (piece.DistanceTo(i, from + Vector3.up) <= PlayerBuilder.InteractReach + 1) return true;
            return false;
        }

        /// <summary>Authority: an abandoned structure comes apart. It leaves one piece to study and about a third of what it was made
        /// of (its logs as split wood), lying loose where it stood. The structure goes first, so it can only happen once.</summary>
        void Salvage(BuildingPiece piece)
        {
            var drops = new List<ItemStack>();
            var fragment = KnowledgeCatalog.FragmentOf(piece.def.id);
            if (fragment != ItemId.None) drops.Add(new ItemStack { item = fragment, count = 1 });
            foreach (var cost in piece.def.Costs)
            {
                int n = cost.item == ItemId.Log ? cost.count : cost.count / 3;
                if (n > 0) drops.Add(new ItemStack { item = cost.item == ItemId.Log ? ItemId.Wood : cost.item, count = Mathf.Min(n, Items.Get(cost.item == ItemId.Log ? ItemId.Wood : cost.item).maxStack) });
            }
            var centre = piece.transform.position + Vector3.up * .5f;
            Remove(piece.Id);
            Physics.SyncTransforms();
            if (!session || !session.ResourceNodes) return;
            for (int i = 0; i < drops.Count; i++)
                session.ResourceNodes.DropStack(drops[i], centre + Quaternion.Euler(0, i * 137, 0) * Vector3.forward * (i == 0 ? 0 : .6f), i * 67);
        }

        uint localIds = 1 << 30;
        uint NextLocalId() => localIds++;

        public bool PostInUse(BuildingPiece piece)
        {
            if (!piece.def.IsFencing) return false;
            foreach (var p in pieces.Values)
                if (p.PostOwner(0) == piece.Id || p.PostOwner(1) == piece.Id) return true;
            return false;
        }

        public bool CanBuild(BuildingPiece piece)
        {
            if (piece.BuiltStability <= 0) return false;
            for (int i = 0; i < 2; i++)
            {
                uint id = piece.PostOwner(i);
                if (id == 0) continue;
                if (!pieces.TryGetValue(id, out var source)) return false;
                var at = piece.transform.TransformPoint(piece.Components[i].bounds.center);
                int post = source.transform.InverseTransformPoint(at).x < 0 ? 0 : 1;
                if (!source.Secured(post)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ pieces
        BuildingPiece Spawn(BuildingRecord record, bool fresh)
        {
            var def = BuildingDefinition.Find(record.def);
            if (!def) { Debug.LogWarning("[Primal] Unknown structure in save: " + record.def); return null; }
            if (pieces.ContainsKey(record.id)) Despawn(record.id);
            var piece = BuildingPiece.Create(def, record, transform);
            if (def.IsGate) gates.Add(piece);
            if (def.IsSpit) spits.Add(piece);
            if (def.IsDryingRack) dryingRacks.Add(piece);
            pieces[record.id] = piece; Physics.SyncTransforms();
            Index(piece, true);
            piece.grounded = record.abandoned || def.groundContact && OnGround(def, record.position, piece.transform.rotation); // asked again when the land is worked (Reworked)
            if (!fresh && record.health <= 0 && piece.Complete) record.health = def.maxHealth;
            Touch();
            return piece;
        }

        void Despawn(uint id)
        {
            if (!pieces.TryGetValue(id, out var piece)) return;
            Index(piece, false);
            if (piece.def.IsGate) gates.Remove(piece);
            if (piece.def.IsSpit) spits.Remove(piece);
            if (piece.def.IsDryingRack) dryingRacks.Remove(piece);
            pieces.Remove(id); piece.gameObject.SetActive(false); Destroy(piece.gameObject);
            Touch();
        }

        void Index(BuildingPiece piece, bool add)
        {
            if (piece.def.sockets == null) return;
            for (int i = 0; i < piece.def.sockets.Length; i++)
            {
                var key = Key(piece.SocketPosition(i));
                Index(key, piece, i, add);
                var authored = Key(piece.transform.TransformPoint(piece.def.sockets[i].position));
                if (authored != key) Index(authored, piece, i, add);
            }
        }

        void Index(Vector3Int key, BuildingPiece piece, int socket, bool add)
        {
            if (!sockets.TryGetValue(key, out var list))
            {
                if (!add) return;
                sockets[key] = list = new List<(BuildingPiece, int)>();
            }
            if (add) list.Add((piece, socket));
            else { list.Remove((piece, socket)); if (list.Count == 0) sockets.Remove(key); }
        }

        void Touch() { version++; cutsDirty = true; }

        /// <summary>Planets: the scene moved by this much. Records follow their pieces, a piece that has come round the planet moves to its
        /// nearest copy, and the socket index is built again where the pieces now stand.</summary>
        public void OriginMoved(Vector3 by)
        {
            bool recopied = false;
            foreach (var p in pieces.Values)
            {
                p.state.position += by;
                if (!World.Current.Recopy(p.transform.position, out var m)) continue;
                p.transform.SetPositionAndRotation(m.Point(p.transform.position), m.Rotation(p.transform.rotation));
                p.state.position = m.Point(p.state.position); p.state.rotation = m.Rotation(p.state.rotation); recopied = true;
            }
            sockets.Clear(); Physics.SyncTransforms();
            foreach (var p in pieces.Values) Index(p, true);
            if (recopied) Recompute(); else Touch();
        }

        /// <summary>Removes a piece and anything that stood only on it, everywhere.</summary>
        void Remove(uint id)
        {
            Forget(id); Collapse();
        }

        /// <summary>The ground was worked near some pieces: those that stood on it are asked again whether they do, and the authority lets fall what nothing holds.</summary>
        internal void Reworked(Func<Vector3, float, bool> near, bool authority)
        {
            bool changed = false;
            foreach (var p in pieces.Values)
            {
                if (!p || p.state.abandoned || !p.def.groundContact || !near(p.transform.position, p.def.LocalBounds.extents.magnitude + .5f)) continue;
                bool stands = OnGround(p.def, p.transform.position, p.transform.rotation); if (stands == p.grounded) continue; p.grounded = stands; changed = true;
            }
            if (!changed) return; if (authority) Collapse(); else Recompute();
        }

        void Collapse()
        {
            var fallen = new List<uint>();
            do
            {
                Recompute(); fallen.Clear();
                foreach (var p in pieces.Values)
                    if (p.Stability <= 0 || MissingPost(p.PostOwner(0)) || MissingPost(p.PostOwner(1))) fallen.Add(p.Id);
                // ponytail: collapsed pieces are lost with whatever was set in them; drop them as items once loose items persist
                foreach (var f in fallen) Forget(f);
            } while (fallen.Count > 0);
        }

        bool MissingPost(uint id) => id != 0 && !pieces.ContainsKey(id);

        void Forget(uint id)
        {
            if (pieces.TryGetValue(id, out var piece) && piece.state.workbench != null && session && session.ResourceNodes)
            {
                int index = 0;
                foreach (var stack in piece.state.workbench)
                {
                    if (stack.Empty) continue;
                    float angle = index++ * 2.4f;
                    var offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (.55f + .04f * index);
                    session.ResourceNodes.DropStack(stack, piece.transform.position + offset + Vector3.up, 0);
                }
            }
            if (piece && piece.def.IsDryingRack && session && session.ResourceNodes)
            {
                for (int hook = 0; hook < DryingRack.Hooks; hook++)
                {
                    var load = DryingRack.At(piece, hook);
                    if (load != null) session.ResourceNodes.DropStack(load.Stack, piece.transform.TransformPoint(DryingRack.Anchor(hook)), 0);
                }
            }
            if (piece && piece.def.IsStorageRack && piece.state.stored != null)
                foreach (var load in StorageRack.All(piece))
                {
                    if (piece.def.IsLogHolder)
                    {
                        // the stack as it lay, spread a little so no two start inside each other, then it slumps.
                        // ponytail: dropped logs always lie along world x, so a turned holder's logs turn as they fall; send a yaw with LogDrop if that shows
                        var p = load.position; float start = p.y * 1.2f + .15f;
                        if (session && session.ResourceNodes) session.ResourceNodes.DropLog(piece.transform.position + new Vector3(p.x, start - TimberYard.DropHeight, p.z * 1.2f), load.timber);
                        continue;
                    }
                    var at = piece.transform.TransformPoint(load.position) + Vector3.up * .3f;
                    if (load.item == ItemId.Carcass) { if (FoodWorld.Instance) FoodWorld.Instance.Submit(new FoodOp { kind = FoodOpKind.Place, food = load.food, position = at, rotation = piece.transform.rotation }, at); }
                    else if (session && session.ResourceNodes) session.ResourceNodes.DropStack(load.Stack, at, 0);
                }
            Despawn(id);
            SaveSystem.Current?.buildings?.RemoveAll(b => b.id == id);
            session?.MarkDirty();
            Removed?.Invoke(id);
        }

        public float SpitHeat(BuildingPiece spit)
        {
            float heat = 0;
            foreach (var fire in pieces.Values)
            {
                if (!fire.def.fuelled || !fire.Complete || !fire.state.lit) continue;
                var local = spit.transform.InverseTransformPoint(fire.transform.position);
                if (Mathf.Abs(local.x) > .35f || Mathf.Abs(local.z) > .32f || local.y < -.32f || local.y > .2f) continue;
                heat = Mathf.Max(heat, CampfireFuel.Heat(fire.state));
            }
            return heat;
        }

        static void StarterFuel(BuildingPiece piece)
        {
            if (!piece.def.fuelled || !piece.Complete || piece.state.starterFuel) return;
            piece.state.starterFuel = true;
            piece.state.wood += piece.Components[1].amount;
        }

        void TurnSpit(BuildingPiece piece, BuildOpKind kind, string actor)
        {
            if (!piece.def.IsSpit || !piece.Complete) return;
            AdvanceSpit(piece);
            if (kind == BuildOpKind.SpitPress)
            {
                if (piece.SpitOperator != null && piece.SpitOperator != actor) return;
                piece.SpitOperator = actor;
                piece.SpitTimeout = Time.unscaledTime + 1;
                piece.state.spitRemaining += 90;
            }
            else
            {
                if (piece.SpitOperator != actor) return;
                if (kind == BuildOpKind.SpitHold)
                {
                    piece.SpitTimeout = Time.unscaledTime + 1;
                    if (piece.state.spitSpinning) return;
                    piece.state.spitSpinning = true;
                }
                else
                {
                    piece.SpitOperator = null;
                    if (!piece.state.spitSpinning) return;
                    piece.state.spitSpinning = false;
                }
            }
            Store(piece);
        }

        void Update()
        {
            if (Request == null)
                foreach (var rack in dryingRacks)
                    if (rack.Complete && DryingRack.Advance(rack, Time.deltaTime)) Store(rack);

            foreach (var piece in spits)
            {
                if (Request != null) { piece.AnimateSpit(Time.deltaTime); continue; }
                bool finished = AdvanceSpit(piece);
                if (piece.SpitOperator != null && Time.unscaledTime >= piece.SpitTimeout)
                {
                    piece.SpitOperator = null;
                    if (piece.state.spitSpinning) { piece.state.spitSpinning = false; finished = true; }
                }
                if (finished) Store(piece);
            }
        }

        static bool AdvanceSpit(BuildingPiece piece)
        {
            var r = piece.state;
            double now = Time.timeAsDouble;
            float step = (float)Math.Max(0, now - r.spitAt) * BuildingPiece.SpitSpeed;
            r.spitAt = now;
            if (!r.spitSpinning) step = Mathf.Min(step, r.spitRemaining);
            if (step <= 0) return false;
            r.spitAngle = Mathf.Repeat(r.spitAngle + step, 360);
            r.spitRemaining = Mathf.Max(0, r.spitRemaining - step);
            piece.ShowSpit();
            return !r.spitSpinning && r.spitRemaining == 0;
        }

        void Store(BuildingPiece piece)
        {
            piece.Refresh(); Touch();
            var save = SaveSystem.Current;
            if (save != null)
            {
                save.buildings ??= new List<BuildingRecord>();
                int at = save.buildings.FindIndex(b => b.id == piece.Id);
                if (at < 0) save.buildings.Add(piece.state); else save.buildings[at] = piece.state;
                session?.MarkDirty();
            }
            Changed?.Invoke(piece);
        }

        /// <summary>The authority saves and shares a piece that changed by itself (a fire burning down).</summary>
        public void Commit(BuildingPiece piece) { if (Request == null && pieces.ContainsKey(piece.Id)) Store(piece); }

        /// <summary>Guests: the host's word on one piece.</summary>
        public void Apply(BuildingRecord record)
        {
            if (record == null || !Finite(record.position) || !Finite(record.rotation)) return;
            record.rotation = Normalised(record.rotation);
            if (pieces.TryGetValue(record.id, out var piece) && piece.def.id == record.def && piece.transform.position == record.position && Quaternion.Angle(piece.transform.rotation, record.rotation) < .01f)
            {
                bool was = piece.Complete;
                record.placed = Mathf.Clamp(record.placed, 0, piece.Count);
                piece.QueueSpit(record);
                piece.state = record; piece.Refresh(); Touch();
                if (was == piece.Complete) return; // support only changes when something turns solid
            }
            else if (!Spawn(record, false)) return;
            Recompute();
        }

        public void ApplyRemoved(uint id) { Despawn(id); Recompute(); }

        // ------------------------------------------------------------------ support
        /// <summary>
        /// Joins pieces whose sockets meet or that rest on each other, then spreads support out from the ground: a piece
        /// touching the ground starts at 1 less its own cost, and each piece passes on what it has less the next one's cost.
        /// </summary>
        public void Recompute()
        {
            Physics.SyncTransforms(); Link(); Spread(false); Spread(true); Touch();
        }

        void Link()
        {
            foreach (var p in pieces.Values) p.links.Clear();
            foreach (var list in sockets.Values)
                for (int a = 0; a < list.Count; a++)
                    for (int b = a + 1; b < list.Count; b++)
                    {
                        var (pa, sa) = list[a]; var (pb, sb) = list[b];
                        if (pa == pb || !Joined(pa, sa, pb, sb)) continue;
                        Link(pa, pb);
                    }
            foreach (var p in pieces.Values)
                if (p.def.IsFencing)
                    for (int i = 0; i < p.def.sockets.Length; i++)
                    {
                        var socket = p.def.sockets[i];
                        if (socket.kind != SocketKind.FenceEnd) continue;
                        var at = p.SocketPosition(i);
                        foreach (var (other, j) in NearbySockets(at, true))
                            if (p.Id < other.Id && Joined(p, i, other, j)) Link(p, other);
                    }
            foreach (var p in pieces.Values) { var under = Beneath(p.transform.position, p.transform.up, p); if (under) Link(p, under); }
        }

        static void Link(BuildingPiece a, BuildingPiece b) { if (!a.links.Contains(b)) a.links.Add(b); if (!b.links.Contains(a)) b.links.Add(a); }

        void Spread(bool builtOnly)
        {
            var queue = new Queue<BuildingPiece>();
            foreach (var p in pieces.Values)
            {
                // built-only: what the ground and finished pieces could hold up; only finished pieces pass support on
                float s = p.grounded ? 1 - p.def.supportCost : 0;
                if (builtOnly) p.BuiltStability = s; else p.Stability = s;
                if (s > 0 && (!builtOnly || p.Complete)) queue.Enqueue(p);
            }
            while (queue.Count > 0)
            {
                var p = queue.Dequeue(); float have = builtOnly ? p.BuiltStability : p.Stability;
                foreach (var n in p.links)
                {
                    float next = have - n.def.supportCost, current = builtOnly ? n.BuiltStability : n.Stability;
                    if (next <= current + 1e-4f) continue;
                    if (builtOnly) n.BuiltStability = next; else n.Stability = next;
                    if (!builtOnly || n.Complete) queue.Enqueue(n);
                }
            }
        }

        // Non-fencing sockets still use their authored grid. Fence ends can land just across a cell boundary after a turn.
        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 10), Mathf.RoundToInt(p.y * 10), Mathf.RoundToInt(p.z * 10));

        IEnumerable<(BuildingPiece piece, int socket)> NearbySockets(Vector3 at, bool fenceEnd)
        {
            var key = Key(at);
            int radius = fenceEnd ? 1 : 0;
            for (int x = -radius; x <= radius; x++)
                for (int y = -radius; y <= radius; y++)
                    for (int z = -radius; z <= radius; z++)
                        if (sockets.TryGetValue(key + new Vector3Int(x, y, z), out var list))
                            foreach (var socket in list) yield return socket;
        }

        static bool Joined(BuildingPiece a, int sa, BuildingPiece b, int sb)
        {
            var A = a.def.sockets[sa]; var B = b.def.sockets[sb];
            return JoinsAt(A, a.SocketPosition(sa), a.SocketRotation(sa), b, sb)
                || FenceEnds(A, B) && (a.def.IsGate || b.def.IsGate)
                    && (LegacyFenceEnd(a, sa) - LegacyFenceEnd(b, sb)).sqrMagnitude < .015f * .015f
                    && Vector3.Dot(a.transform.up, b.transform.up) > .7f
                || FenceEnds(A, B) && Key(a.transform.TransformPoint(A.position)) == Key(b.transform.TransformPoint(B.position))
                    && Facing(a.SocketRotation(sa), b.SocketRotation(sb), false); // legacy straight fencing used the authored endpoints
        }

        // Older gates snapped at the span edge. Keep those links without moving saved structures.
        static Vector3 LegacyFenceEnd(BuildingPiece piece, int socket) => piece.def.IsGate
            ? piece.transform.TransformPoint(piece.def.sockets[socket].position) : piece.SocketPosition(socket);

        static bool FenceEnds(BuildSocket a, BuildSocket b) => a.kind == SocketKind.FenceEnd && b.kind == SocketKind.FenceEnd;

        static bool JoinsAt(BuildSocket own, Vector3 at, Quaternion rotation, BuildingPiece target, int socket)
        {
            var other = target.def.sockets[socket];
            if (!own.Joins(other)) return false;
            if (!FenceEnds(own, other)) return Facing(rotation, target.SocketRotation(socket), own.anyYaw || other.anyYaw);
            return (at - target.SocketPosition(socket)).sqrMagnitude < .015f * .015f
                && Vector3.Dot(rotation * Vector3.up, target.SocketRotation(socket) * Vector3.up) > .7f; // spans on a hill differ in pitch
        }

        static bool Facing(Quaternion a, Quaternion b, bool anyYaw) =>
            Vector3.Dot(a * Vector3.forward, b * Vector3.forward) < -.9f && (anyYaw || Mathf.Abs(Vector3.Dot(a * Vector3.right, b * Vector3.right)) > .9f);

        /// <summary>The structure directly under a piece's base, if it rests on one.</summary>
        static BuildingPiece Beneath(Vector3 basePoint, Vector3 up, BuildingPiece self)
        {
            foreach (var hit in Physics.RaycastAll(basePoint + up * .1f, -up, .25f, ~0, QueryTriggerInteraction.Collide))
            {
                var p = hit.collider.GetComponentInParent<BuildingPiece>();
                if (p && p != self) return p;
            }
            return null;
        }

        /// <summary>Its base meets ground (anything solid that is not a structure) at its centre or a footprint corner.</summary>
        public static bool OnGround(BuildingDefinition def, Vector3 position, Quaternion rotation)
        {
            var b = def.LocalBounds;
            foreach (var corner in Footprint(b))
            {
                var at = position + rotation * new Vector3(corner.x, 0, corner.y);
                if (GroundHeight(at, 2, out float y) ? y >= at.y - def.maxGap - .08f && y <= at.y + 1.5f
                    : World.Current.Endless && World.Current.FloorAt(at + Vector3.up, out y) && y >= at.y - def.maxGap - .08f && y <= at.y + 1.5f) return true; // a planet's ground far from every player is not there to touch
            }
            return false;
        }

        static IEnumerable<Vector2> Footprint(Bounds b)
        {
            yield return new Vector2(b.center.x, b.center.z);
            float x0 = b.min.x * .9f, x1 = b.max.x * .9f, z0 = b.min.z * .9f, z1 = b.max.z * .9f;
            yield return new Vector2(x0, z0); yield return new Vector2(x1, z0); yield return new Vector2(x0, z1); yield return new Vector2(x1, z1);
        }

        /// <summary>Highest non-structure surface under a point, searching from <paramref name="above"/> metres over it.</summary>
        public static bool GroundHeight(Vector3 at, float above, out float height)
        {
            height = float.NegativeInfinity; bool any = false;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * above, Vector3.down, above + 4, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<BuildingPiece>() || hit.collider.GetComponentInParent<PlayerMotor>()) continue;
                if (hit.point.y > height) { height = hit.point.y; any = true; }
            }
            return any;
        }

        /// <summary>Direct hits take priority over interaction bounds, with solid scenery occluding both.</summary>
        public BuildingPiece AimAt(Ray view, Transform player, float reach, out Vector3 point)
        {
            point = default;
            var near = player.position + Vector3.up;
            float limit = Vector3.Distance(view.origin, player.position) + reach + 1;
            float solid = limit, geometry = limit;
            BuildingPiece direct = null;
            foreach (var hit in Physics.RaycastAll(view, limit, ~0, QueryTriggerInteraction.Collide))
            {
                if (hit.collider.transform.IsChildOf(player) || Vector3.Dot(hit.point - player.position, view.direction) < -.3f) continue;
                var piece = hit.collider.GetComponentInParent<BuildingPiece>();
                if (!hit.collider.isTrigger) solid = Mathf.Min(solid, hit.distance);
                if (!piece || piece.transform.parent != transform || hit.distance >= geometry || (hit.point - near).sqrMagnitude > reach * reach) continue;
                geometry = hit.distance; direct = piece;
            }
            if (direct && geometry <= solid) { point = view.GetPoint(geometry); return direct; }

            BuildingPiece fallback = null;
            float best = solid;
            foreach (var piece in pieces.Values)
            {
                if ((piece.transform.position - near).sqrMagnitude > HostReach * HostReach) continue;
                if (!piece.InteractionHit(view, out float distance) || distance >= solid || distance > best) continue;
                var at = view.GetPoint(distance);
                if (Vector3.Dot(at - player.position, view.direction) < -.3f || (at - near).sqrMagnitude > reach * reach) continue;
                if (distance == best && fallback && piece.Id > fallback.Id) continue;
                best = distance; point = at; fallback = piece;
            }
            return fallback;
        }

        // ------------------------------------------------------------------ placement
        // The last answer, and what it was asked: an unchanged question within a moment gets the same answer without searching.
        BuildingDefinition cachedDef; Vector3Int cachedAim, cachedFrom; int cachedStep, cachedVersion = -1; float cachedYaw, cachedAt; bool cachedSnap; Placement cached;
        readonly List<(float score, Placement place, bool pivot)> candidates = new List<(float, Placement, bool)>();
        readonly List<(float fit, Placement place)> ways = new List<(float, Placement)>();
        readonly List<BuildingPiece> met = new List<BuildingPiece>();

        /// <summary>
        /// Where <paramref name="def"/> goes for a view ray. With <paramref name="snap"/>, the nearest free socket of any
        /// piece (blueprints too) within reach wins; otherwise, or when nothing fits, it stands on the ground or a floor.
        /// <paramref name="step"/> turns snapped pieces, including 15-degree turns around fence ends.
        /// </summary>
        public Placement Solve(BuildingDefinition def, Ray view, Transform player, bool snap, int step, float yaw)
        {
            float maxRange = Vector3.Distance(view.origin, player.position) + Reach;
            Vector3 aim = view.origin + view.direction * maxRange; RaycastHit ground = default; bool hit = false; BuildingPiece hitPiece = null;
            float best = float.MaxValue;
            foreach (var h in Physics.RaycastAll(view, maxRange, ~0, QueryTriggerInteraction.Collide))
            {
                if (h.distance >= best || h.collider.transform.IsChildOf(player)) continue;
                var p = h.collider.GetComponentInParent<BuildingPiece>();
                if (h.collider.isTrigger && !p) continue;
                if (Vector3.Dot(h.point - player.position, view.direction) < 0) continue; // between the camera and the builder
                best = h.distance; ground = h; hit = true; hitPiece = p; aim = h.point;
            }
            var flat = aim - player.position; flat.y = 0;
            if (flat.magnitude > Reach) { aim = player.position + flat.normalized * Reach + Vector3.up * (aim.y - player.position.y); }

            // the aim moves in 2 cm steps and the builder in 5 cm ones; re-check at least four times a second for people walking in
            var aimKey = new Vector3Int(Mathf.RoundToInt(aim.x * 50), Mathf.RoundToInt(aim.y * 50), Mathf.RoundToInt(aim.z * 50));
            var fromKey = new Vector3Int(Mathf.RoundToInt(player.position.x * 20), Mathf.RoundToInt(player.position.y * 20), Mathf.RoundToInt(player.position.z * 20));
            if (def == cachedDef && snap == cachedSnap && step == cachedStep && yaw == cachedYaw && version == cachedVersion && aimKey == cachedAim && fromKey == cachedFrom && Time.unscaledTime - cachedAt < .25f) return cached;
            cachedDef = def; cachedSnap = snap; cachedStep = step; cachedYaw = yaw; cachedVersion = version; cachedAim = aimKey; cachedFrom = fromKey; cachedAt = Time.unscaledTime;
            return cached = Search(def, player, snap, step, yaw, aim, hit, ground, hitPiece);
        }

        Placement Search(BuildingDefinition def, Transform player, bool snap, int step, float yaw, Vector3 aim, bool hit, RaycastHit ground, BuildingPiece hitPiece)
        {
            if (snap && def.sockets != null && def.sockets.Length > 0)
            {
                var centre = def.LocalBounds.center;
                candidates.Clear();
                foreach (var t in pieces.Values)
                {
                    if (t.def.sockets == null || (t.transform.position - aim).sqrMagnitude > 64) continue;
                    for (int ts = 0; ts < t.def.sockets.Length; ts++)
                    {
                        var tPos = t.SocketPosition(ts); float d = Vector3.Distance(tPos, aim);
                        if (d > SnapRadius) continue;
                        var tRot = t.SocketRotation(ts); var target = t.def.sockets[ts];
                        if (target.kind == SocketKind.FenceEnd && def.IsFencing)
                        {
                            // Start straight and keep the same end attached while R swings the free end.
                            int os = Array.FindIndex(def.sockets, s => s.kind == SocketKind.FenceEnd && Vector3.Dot(Quaternion.Euler(s.euler) * Vector3.forward, t.transform.InverseTransformDirection(tRot * Vector3.forward)) < -.9f);
                            if (os < 0) continue;
                            var turn = FollowGround(def, os, tPos, Quaternion.Euler(0, t.transform.eulerAngles.y + step * 15f, 0));
                            var pivot = new Placement { position = tPos - turn * def.SocketOffset(os), rotation = turn, snapped = true };
                            candidates.Add((d, pivot, true));
                            continue;
                        }
                        // every way it can meet this socket, in quarter turns of the target; R picks among them
                        ways.Clear();
                        for (int k = 0; k < 4; k++)
                        {
                            var rot = t.transform.rotation * Quaternion.Euler(0, k * 90, 0);
                            for (int os = 0; os < def.sockets.Length; os++)
                            {
                                var own = def.sockets[os];
                                if (!own.Joins(target) || !Facing(rot * Quaternion.Euler(own.euler), tRot, own.anyYaw || target.anyYaw)) continue;
                                var place = new Placement { position = tPos - rot * def.SocketOffset(os), rotation = rot, snapped = true };
                                bool seen = false;
                                foreach (var w in ways) if ((w.place.position - place.position).sqrMagnitude < 1e-4f && Quaternion.Angle(w.place.rotation, rot) < 1) { seen = true; break; }
                                // prefer ways that rest on the most sockets (a roof on both walls), then reach toward the aim; scored once
                                if (!seen) ways.Add((-Joins(def, place) * 2 + Vector3.Distance(place.position + rot * centre, aim), place));
                            }
                        }
                        if (ways.Count == 0) continue;
                        ways.Sort((a, b) => a.fit.CompareTo(b.fit));
                        var chosen = ways[((step % ways.Count) + ways.Count) % ways.Count].place;
                        candidates.Add((d + Vector3.Distance(chosen.position + chosen.rotation * centre, aim) * .25f, chosen, false));
                    }
                }
                candidates.Sort((a, b) => a.score.CompareTo(b.score));
                Placement first = default; bool any = false;
                for (int i = 0; i < candidates.Count && i < 8; i++)
                {
                    var place = candidates[i].place;
                    Validate(def, ref place, player.position);
                    if (place.valid || i == 0 && candidates[i].pivot) return place;
                    if (!any) { first = place; any = true; }
                }
                if (any && (def.requireSnap || !hit)) return first;
            }

            var free = new Placement { position = aim, rotation = Quaternion.Euler(0, yaw, 0) };
            if (def.requireSnap) { free.reason = "Needs something to join"; return free; }
            if (!hit) { free.reason = "Nothing to stand on"; return free; }
            if (hitPiece)
            {
                if (!def.allowOnFloors || ground.normal.y < .8f) { free.reason = "Needs level ground or a floor"; return free; }
            }
            else
            {
                if (!def.allowTerrain) { free.reason = "Needs a foundation"; return free; }
                if (Vector3.Angle(ground.normal, Vector3.up) > def.maxSlope) { free.reason = "Too steep"; return free; }
                if (def.alignToSurface) free.rotation = Quaternion.FromToRotation(Vector3.up, ground.normal) * free.rotation;
                else
                {
                    // stand on the highest ground under it; the rest may fall away by its gap allowance
                    float low = float.MaxValue, high = float.MinValue;
                    foreach (var c in Footprint(def.LocalBounds))
                        if (GroundHeight(aim + free.rotation * new Vector3(c.x, 0, c.y), 3, out float y)) { low = Mathf.Min(low, y); high = Mathf.Max(high, y); }
                    if (high > float.MinValue)
                    {
                        free.position.y = high - .03f;
                        if (high - low > def.maxGap) { free.reason = "Ground too uneven"; return free; }
                    }
                }
            }
            Validate(def, ref free, player.position);
            return free;
        }

        /// <summary>A fence span pinned at its <paramref name="os"/> end and tilted so the other end meets the ground there, within the
        /// piece's slope limit. Posts lean with the span. A few passes settle it, as tilting shortens the span's reach.</summary>
        static Quaternion FollowGround(BuildingDefinition def, int os, Vector3 pin, Quaternion yaw)
        {
            int far = Array.FindIndex(def.sockets, (s) => s.kind == SocketKind.FenceEnd), other = Array.FindLastIndex(def.sockets, (s) => s.kind == SocketKind.FenceEnd);
            if (far == os) far = other; if (far == os || far < 0) return yaw;
            var span = def.SocketOffset(far) - def.SocketOffset(os); var flat = yaw * span; flat.y = 0;
            float limit = Mathf.Tan(def.maxSlope * Mathf.Deg2Rad), reach = flat.magnitude, rise = 0; var rot = yaw;
            for (int i = 0; i < 3 && reach > .01f; i++)
            {
                var end = pin + flat.normalized * reach;
                if (!GroundHeight(new Vector3(end.x, pin.y, end.z), 3, out float y)) return rot;
                rise = Mathf.Clamp(y - pin.y, -limit * reach, limit * reach);
                var slope = (flat.normalized * reach + Vector3.up * rise).normalized;
                rot = Quaternion.FromToRotation((yaw * span).normalized, slope) * yaw; // pitch only: no roll
                var tilted = rot * span; tilted.y = 0; reach = tilted.magnitude;
            }
            return rot;
        }

        /// <summary>The existing pieces whose sockets a placement's sockets would meet: looked up by cell, not searched.</summary>
        List<BuildingPiece> Meeting(BuildingDefinition def, Placement place)
        {
            met.Clear();
            if (def.sockets == null) return met;
            for (int i = 0; i < def.sockets.Length; i++)
            {
                var own = def.sockets[i]; var at = place.position + place.rotation * def.SocketOffset(i);
                var rot = place.rotation * Quaternion.Euler(own.euler);
                foreach (var (t, ts) in NearbySockets(at, own.kind == SocketKind.FenceEnd))
                    if (!met.Contains(t) && JoinsAt(own, at, rot, t, ts)) met.Add(t);
            }
            return met;
        }

        /// <summary>How many existing pieces a placement's sockets would meet.</summary>
        int Joins(BuildingDefinition def, Placement place) => Meeting(def, place).Count;

        static readonly Collider[] overlaps = new Collider[32];
        const float FenceOverlapTolerance = .002f;
        static BoxCollider probe;
        /// <summary>A box shaped like each tested part, parked far below the world, for measuring how deep overlaps go.</summary>
        static BoxCollider Probe
        {
            get
            {
                if (probe) return probe;
                var go = new GameObject("Building overlap probe") { hideFlags = HideFlags.HideAndDontSave, layer = 2 };
                go.transform.position = new Vector3(0, -10000, 0);
                probe = go.AddComponent<BoxCollider>(); probe.isTrigger = true;
                return probe;
            }
        }

        /// <summary>Checks a placement for collisions and support, and fills in why it fails.</summary>
        void Validate(BuildingDefinition def, ref Placement place, Vector3 from)
        {
            place.valid = false;
            var flat = place.position - from; flat.y = 0;
            if (flat.magnitude > Reach + 1) { place.reason = "Too far"; return; }
            if (def.IsSpit)
                foreach (var spit in spits)
                    if ((spit.transform.position - place.position).sqrMagnitude < .25f)
                    { place.reason = "A cooking spit already stands here"; return; }
            var joined = Meeting(def, place);
            var under = Beneath(place.position, place.rotation * Vector3.up, null);
            place.leftPostOwner = def.IsFencing ? FindPostOwner(def, place, joined, 0) : 0;
            place.rightPostOwner = def.IsFencing ? FindPostOwner(def, place, joined, 1) : 0;
            for (int part = 0; part < def.parts.Length; part++)
            {
                if (place.SharesPost(part)) continue;
                var p = def.parts[part];
                var size = p.size; var centre = place.position + place.rotation * p.center; var rot = place.rotation * Quaternion.Euler(p.euler);
                int hits = Physics.OverlapBoxNonAlloc(centre, size * .5f, overlaps, rot, ~0, QueryTriggerInteraction.Collide);
                var contacts = hits == overlaps.Length ? Physics.OverlapBox(centre, size * .5f, rot, ~0, QueryTriggerInteraction.Collide) : overlaps;
                for (int i = 0; i < (contacts == overlaps ? hits : contacts.Length); i++)
                {
                    var c = contacts[i];
                    if (c == Probe || c is TerrainCollider || c.name == "Terrain") continue;
                    var piece = c.GetComponentInParent<BuildingPiece>();
                    if (c.isTrigger && !piece) continue;
                    bool fencing = def.IsFencing || piece && piece.def.IsFencing;
                    if (!fencing && piece && piece.def.openable && piece == under) continue;
                    bool person = c.GetComponentInParent<PlayerMotor>();
                    bool baseContact = def.IsFencing && piece && !piece.def.IsFencing && (piece == under || joined.Contains(piece)) && p.center.y - p.size.y * .5f < 0;
                    float tolerance = person ? .01f : baseContact ? .065f : fencing ? FenceOverlapTolerance : .12f;
                    var testSize = size; var testCentre = centre;
                    // Preserve the lower-half clearance for slopes at ordinary joints.
                    if (!fencing && p.shape != PartShape.Box) { testSize.y *= .5f; testCentre -= rot * Vector3.up * size.y * .25f; }
                    if (!Penetrates(testSize, testCentre, rot, c, c.transform.position, c.transform.rotation, tolerance)) continue;
                    if (def.IsFencing && piece && piece.def.IsFencing && joined.Contains(piece)
                        && !OutsideFenceJoint(def, place, p, piece, c, c.transform.position, c.transform.rotation)) continue;
                    place.reason = piece ? "Blocked by " + piece.def.displayName.ToLowerInvariant() : person ? "Someone is standing there" : "Blocked";
                    return;
                }
                foreach (var gate in gates)
                {
                    if (!gate.GateDisplaced || (gate.transform.position - centre).sqrMagnitude > Mathf.Pow(size.magnitude * .5f + 2.5f, 2)) continue;
                    foreach (var c in gate.Colliders)
                    {
                        if (!c.enabled || gate.ComponentOf(c) < 2) continue;
                        gate.ClosedPose(c, out var at, out var turn);
                        if (!Penetrates(size, centre, rot, c, at, turn, FenceOverlapTolerance)) continue;
                        if (def.IsFencing && joined.Contains(gate) && !OutsideFenceJoint(def, place, p, gate, c, at, turn)) continue;
                        place.reason = "Blocked by gate";
                        return;
                    }
                }
            }
            float stability = def.groundContact && OnGround(def, place.position, place.rotation) ? 1 - def.supportCost : 0;
            if (def.requireSnap && joined.Count == 0) { place.reason = "Needs something to join"; return; }
            if (under) stability = Mathf.Max(stability, under.Stability - def.supportCost);
            foreach (var t in joined) stability = Mathf.Max(stability, t.Stability - def.supportCost);
            if (stability <= 0) { place.reason = "Unsupported"; return; }
            place.valid = true; place.reason = null;
        }

        static uint FindPostOwner(BuildingDefinition def, Placement place, List<BuildingPiece> joined, int component)
        {
            float x = def.Components[component].bounds.center.x;
            var at = place.position + place.rotation * new Vector3(x, 0, 0);
            uint id = 0;
            foreach (var piece in joined)
            {
                if (!piece.def.IsFencing || id != 0 && id < piece.Id) continue;
                int post = piece.transform.InverseTransformPoint(at).x < 0 ? 0 : 1;
                var offset = new Vector3(piece.Components[post].bounds.center.x, 0, 0);
                if (piece.PostOwner(post) == 0 && (piece.transform.TransformPoint(offset) - at).sqrMagnitude < .015f * .015f) id = piece.Id;
            }
            return id;
        }

        static bool Penetrates(Vector3 size, Vector3 centre, Quaternion rotation, Collider c, Vector3 at, Quaternion turn, float tolerance)
        {
            var probe = Probe; probe.size = size;
            return Physics.ComputePenetration(probe, centre, rotation, c, at, turn, out _, out float depth) && depth >= tolerance;
        }

        static bool OutsideFenceJoint(BuildingDefinition def, Placement place, BuildPart part, BuildingPiece piece, Collider c, Vector3 at, Quaternion turn)
        {
            if (part.shape != PartShape.Box || part.euler != Vector3.zero) return true;
            float min = part.center.x - part.size.x * .5f, max = part.center.x + part.size.x * .5f;
            // Recheck the part with the end of the joint trimmed off. An overlap along the span still blocks placement.
            for (int i = 0; i < def.sockets.Length; i++)
            {
                var own = def.sockets[i];
                if (own.kind != SocketKind.FenceEnd) continue;
                var offset = def.SocketOffset(i);
                var joint = place.position + place.rotation * offset;
                for (int j = 0; j < piece.def.sockets.Length; j++)
                {
                    if (!FenceEnds(own, piece.def.sockets[j]) || !JoinsAt(own, joint, place.rotation * Quaternion.Euler(own.euler), piece, j)) continue;
                    float clear = Mathf.Max(def.FenceJointClearance, piece.def.FenceJointClearance);
                    if (offset.x < 0) min = Mathf.Max(min, offset.x + clear); else max = Mathf.Min(max, offset.x - clear);
                    break;
                }
            }
            if (max <= min) return false;
            var size = part.size; size.x = max - min;
            var centre = part.center; centre.x = (max + min) * .5f;
            return Penetrates(size, place.position + place.rotation * centre, place.rotation, c, at, turn, FenceOverlapTolerance);
        }

        // ------------------------------------------------------------------ grass under foundations
        // Foundations on the ground clear the grass drawn under them: a shader mask, so the terrain and its vegetation are never changed.
        public const int MaxCuts = 16;
        static readonly int CutCount = Shader.PropertyToID("_PrimalGrassCutCount"), CutFrames = Shader.PropertyToID("_PrimalGrassCut"), CutSizes = Shader.PropertyToID("_PrimalGrassCutSize");
        readonly Vector4[] cutFrames = new Vector4[MaxCuts], cutSizes = new Vector4[MaxCuts];
        readonly List<(float distance, BuildingPiece piece)> cutters = new List<(float, BuildingPiece)>();
        bool cutsDirty = true; Vector3 cutsFrom = new Vector3(float.MaxValue, 0, 0);

        void LateUpdate()
        {
            BuildingLook.Breathe(Time.time);
            var cam = Camera.main; if (!cam) return;
            var eye = cam.transform.position;
            if (!cutsDirty && (eye - cutsFrom).sqrMagnitude < 64) return;
            cutsDirty = false; cutsFrom = eye; cutters.Clear();
            foreach (var p in pieces.Values)
                if (p.def.category == BuildCategory.Foundations && p.grounded) cutters.Add(((p.transform.position - eye).sqrMagnitude, p));
            cutters.Sort((a, b) => a.distance.CompareTo(b.distance));
            int n = Mathf.Min(MaxCuts, cutters.Count);
            for (int i = 0; i < n; i++)
            {
                var p = cutters[i].piece; var b = p.def.LocalBounds; var centre = p.transform.TransformPoint(b.center); var right = p.transform.right;
                cutFrames[i] = new Vector4(centre.x, centre.z, right.x, right.z);
                cutSizes[i] = new Vector4(b.extents.x + .12f, b.extents.z + .12f, 0, 0);
            }
            Shader.SetGlobalVectorArray(CutFrames, cutFrames); Shader.SetGlobalVectorArray(CutSizes, cutSizes); Shader.SetGlobalFloat(CutCount, n);
        }

        // ------------------------------------------------------------------ climate (for the future temperature system)
        /// <summary>How sheltered a point is, 0..1: a built roof overhead counts half, enclosing walls the rest. Insulation averages what encloses it.</summary>
        public static float Shelter(Vector3 point, out float insulation)
        {
            float covered = 0, walls = 0, warmth = 0; int hits = 0;
            if (Physics.Raycast(point + Vector3.up * .2f, Vector3.up, out var roof, 12, ~0, QueryTriggerInteraction.Ignore))
            {
                var p = roof.collider.GetComponentInParent<BuildingPiece>();
                if (p && p.Complete) { covered = p.def.shelter; warmth += p.def.insulation; hits++; }
            }
            for (int i = 0; i < 8; i++)
            {
                var dir = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                if (!Physics.Raycast(point + Vector3.up * .8f, dir, out var side, 8, ~0, QueryTriggerInteraction.Ignore)) continue;
                var p = side.collider.GetComponentInParent<BuildingPiece>();
                if (p && p.Complete) { walls += p.def.shelter / 8; warmth += p.def.insulation; hits++; }
            }
            insulation = hits > 0 ? warmth / hits : 0;
            return Mathf.Clamp01(covered * .5f + walls * .5f);
        }

        static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z)) && v.sqrMagnitude < 1e10f;
        static bool Finite(Quaternion q) => !(float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w)) && (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w) > .01f;
        static Quaternion Normalised(Quaternion q) => Quaternion.Normalize(q);
    }
}

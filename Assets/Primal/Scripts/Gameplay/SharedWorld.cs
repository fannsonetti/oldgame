using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The running co-op world. Each machine simulates its own player; the host owns the resource field, the clock and
    /// the save file, and relays players to each other.
    /// </summary>
    // ponytail: friends-only trust. Guests are authoritative over their movement, health and inventory;
    // move those to the host if strangers can ever join.
    public sealed partial class SharedWorld : MonoBehaviour, ILiveWorld
    {
        bool ILiveWorld.Admit(LobbyMember member) => Admit(member);
        void ILiveWorld.SendJoinState(string to) => SendJoinState(to);

        const float SendInterval = 1f / 15, SlowInterval = 2, HostReach = 3;
        const float ClockInterval = .25f;
        const float ArrowReach = ArrowShot.Speed * ArrowShot.Flight + .5f * ArrowShot.Gravity * ArrowShot.Flight * ArrowShot.Flight + 3;

        sealed class Peer
        {
            public PlayerMotor motor; public AnatomicalHealth health; public CharacterPresentation body;
            public Vector3 position; public float yaw; public byte punches; public uint sequence, action; public bool heard;
            public uint sentBed;
            public float nextWreck, nextDig;
            public uint craftCommit;
            public RemoteCraft craft;
        }

        GameplaySession session;
        NetworkLobbyService net;
        string[] party;
        readonly Dictionary<string, Peer> peers = new Dictionary<string, Peer>();
        // when each player last threw something: only then may their blows arrive from beyond arm's reach
        readonly Dictionary<string, float> threw = new Dictionary<string, float>();
        bool RecentlyThrew(string id) => threw.TryGetValue(id, out var at) && Time.time - at < ThrowFlight;
        const float ThrowFlight = ThrownItem.Flight + 2;
        // shortcut: replay the small in-session resource mutations on entry; use a compact snapshot if long-lived servers are added.
        readonly List<(byte type, byte[] data)> resourceHistory = new List<(byte, byte[])>();
        PlayerMotor me, bruiser;
        [System.Serializable] sealed class MushroomCellPacket { public MushroomStrain[] strains; }

        string requester;
        float nextState, nextSlow, nextClock, clockSpeed = -1;
        // on a planet, bodies far apart hear of each other less often (see Due)
        const float FarApart = 780, FarInterval = .5f, Interest = 300;
        readonly Dictionary<(string about, string to), float> lastSent = new Dictionary<(string, string), float>();
        uint sequence, action, clockSequence;
        bool host, inventoryDirty;

        public void Begin(GameplaySession owner, NetworkLobbyService service)
        {
            session = owner; net = service; party = net.BindWorld(this); host = net.IsLeader;
            World.Current.Beside = sent => Anchor(sent, null);
            var save = SaveSystem.Current;
            var localSlot = System.Array.IndexOf(party, net.LocalId);
            if (localSlot >= 0) Spawn(localSlot, save.character, save.appearance);
            for (int slot = 0; slot < party.Length; slot++)
                if (slot != localSlot && !string.IsNullOrEmpty(party[slot]))
                {
                    var survivor = save.Find(party[slot]);
                    Spawn(slot, survivor?.character ?? CharacterKind.Caveman, survivor?.appearance ?? default);
                }
            var field = session.ResourceNodes;
            if (field)
            {
                if (host)
                {
                    field.Used += OnUsed;
                    field.BushChanged += SendBush;
                    field.LogDropped += (id, at, timber, upright) => ShareResource(NetworkLobbyService.LogDrop,
                        w => { w.Write(id); WritePoint(w, at); w.Write(JsonUtility.ToJson(timber)); w.Write(upright); });
                    field.ItemSpawned += (id, stack, at, yaw) => ShareResource(NetworkLobbyService.ItemSpawn,
                        w => { w.Write(id); w.Write(JsonUtility.ToJson(stack)); WritePlace(w, at, yaw); });
                    // laid out as this session began (a new world's camp): guests' copies of the save are older than that
                    foreach (var l in field.CaptureLoose())
                        if (save.loose == null || !save.loose.Exists(s => s.id == l.id))
                            ShareResource(NetworkLobbyService.ItemSpawn, w => { w.Write(l.id); w.Write(JsonUtility.ToJson(l.stack)); WritePlace(w, l.at, l.yaw); });
                }
                else
                {
                    field.BushRequest = (id, harvest) => SendAction(NetworkLobbyService.BushUse, w => { w.Write(id); w.Write(harvest); });
                    field.DropLogRequest = (at, timber, upright) => SendAction(NetworkLobbyService.LogDrop, w => { WritePoint(w, at); w.Write(JsonUtility.ToJson(timber)); w.Write(upright); });
                    field.DropItemRequest = (stack, at, yaw) => { var json = JsonUtility.ToJson(stack); SendAction(NetworkLobbyService.ItemDrop, w => { w.Write(json); WritePlace(w, at, yaw); }); };
                }
                if (!host) field.Request = (s, point, keen) => net.Send(party[0], NetworkLobbyService.Use, w => { w.Write(s.id); WriteSpot(w, point); w.Write(keen); });
                // felled timber: cuts are decided by the host and applied everywhere in its order; it says where pieces come to rest
                if (host) { field.Timber.Cut += SendCut; field.Timber.Rested += SendRest; }
                // landmarks: blows travel as ordinary uses; only the host decides when one grows back
                if (host && field.Landmarks) field.Landmarks.Regrown = (id, dx, dz) => ShareResource(NetworkLobbyService.LandmarkRegrow, w =>
                {
                    var off = new Vector2(dx, dz); if (field.Landmarks.TryHome(id, out var home)) off = HalfTurn.Direction(off, TurnedAt(home)); // the offset as the canonical ground lies
                    w.Write(id); w.Write(off.x); w.Write(off.y);
                });
                else field.Timber.Request = (piece, y, toward, hits, keen) => net.Send(party[0], NetworkLobbyService.TimberCut, w => WriteCut(w, piece, y, toward, hits, keen));
            }
            if (!host && session.Scatter)
                session.Scatter.RequestMushrooms = key => net.Send(party[0], NetworkLobbyService.MushroomCellRequest, w => w.Write(key));
            // the host runs the creatures; guests show what it sends
            var brute = FindObjectOfType<BruiserBody>();
            if (brute)
            {
                bruiser = brute.GetComponent<PlayerMotor>();
                if (host) brute.Hit = BruiserHit;
                else
                {
                    brute.enabled = false;
                    var health = brute.GetComponent<AnatomicalHealth>(); health.hasStateAuthority = false;
                    peers[""] = new Peer { motor = bruiser, health = health, body = brute.GetComponentInChildren<CharacterPresentation>(), position = brute.transform.position };
                }
            }
            var animals = session.Animals;
            if (animals && !host) { animals.authority = false; animals.Request = blow => net.Send(party[0], NetworkLobbyService.AnimalHit, w => { w.Write(blow.id); w.Write(blow.hitbox); w.Write((byte)blow.weapon); w.Write(blow.damage); bool t = me && TurnedAt(me.transform.position); Write(w, HalfTurn.Direction(blow.offset, t)); Write(w, HalfTurn.Direction(blow.impulse, t)); w.Write(blow.piercing); w.Write(blow.thrown); }); }
            if (animals && host) { animals.Bit = CreatureHit; animals.Slain += OnGuestKill; }
            var builds = session.Buildings;
            if (builds)
            {
                // the host owns every structure; guests ask and are told
                if (host) { builds.Changed += SendPiece; builds.Removed += SendGone; builds.Built += OnGuestBuilt; foreach (var piece in builds.seeded) if (piece) SendPiece(piece); }
                else builds.Request = op => SendAction(NetworkLobbyService.Build, op.Write);
            }
            var food = session.Food;
            if (food)
            {
                if (host) { food.Changed += SendFood; food.Removed += SendFoodGone; }
                else food.Request = op =>
                {
                    var move = World.Current.Outgoing(op.position); var sent = JsonUtility.FromJson<FoodOp>(JsonUtility.ToJson(op)); sent.position = move.to; sent.rotation = move.Rotation(op.rotation);
                    var json = JsonUtility.ToJson(sent); SendAction(NetworkLobbyService.Food, w => w.Write(json));
                };
            }
            BindFarm(); BindGround();
            net.Message += OnMessage;
            // the host decides who carries whom; a guest asks
            if (!host && me) me.GetComponent<PlayerCarry>().Request = target => SendAction(NetworkLobbyService.Carry, w => w.Write((sbyte)SlotOf(target)));
            if (!host && me)
            {
                var crafter = me.GetComponent<PlayerCrafting>();
                crafter.Send = SendCraft;
                crafter.SendCancel = SendCraftCancel;
                crafter.SendTransfer = SendBenchTransfer;
            }
            if (me) { me.GetComponent<PlayerInteraction>().Hit = SendHit; me.GetComponent<PlayerInteraction>().Shot = SendShot;me.GetComponent<PlayerInteraction>().Threw = SendThrow;me.GetComponent<PlayerInteraction>().ExtractedArrow=SendArrowRemoval; }
            net.ReplayEarly();
        }

        bool Spawn(int slot, CharacterKind kind, CharacterAppearance appearance)
        {
            string id = party[slot]; bool local = id == net.LocalId;
            var motor = session.SpawnPlayer(slot, kind, local, local, appearance);
            if (!motor) return false;
            if (host) motor.GetComponent<PlayerCarry>().Changed += SendCarry;
            var shown = motor.GetComponentInChildren<CharacterPresentation>(); if (shown) shown.playerName = net.Find(id)?.username;
            if (local)
            {
                me = motor; motor.GetComponent<Inventory>().Changed += () => inventoryDirty = true;
                BindKnowledge(motor.GetComponent<PlayerKnowledge>(), motor.GetComponent<PlayerResearch>());
                return true;
            }
            var peer = peers[id] = new Peer { motor = motor, health = motor.GetComponent<AnatomicalHealth>(), body = motor.GetComponentInChildren<CharacterPresentation>(), position = motor.transform.position };
            var save = SaveSystem.Current;
            if (peer.body) peer.body.Worn = save.WornBy(id, !host && slot == 0 && save.Find(id) == null, kind);
            session.Rest(slot).Restedness = Mathf.Clamp01(save.Find(id)?.restedness ?? 0);
            var markers = FindObjectOfType<WorldMarkers>();
            if (markers)
            {
                var head = motor.transform;
                foreach (var bone in head.GetComponentsInChildren<Transform>()) if (bone.name == "Head") { head = bone; break; }
                markers.Name(head, net.Find(id)?.username ?? "Player");
            }
            return true;
        }

        void OnDestroy()
        {
            if (me && me.GetComponent<PlayerInteraction>()) { me.GetComponent<PlayerInteraction>().Hit = null; me.GetComponent<PlayerInteraction>().Shot = null;me.GetComponent<PlayerInteraction>().Threw = null;me.GetComponent<PlayerInteraction>().ExtractedArrow=null; }
            if (bruiser) bruiser.GetComponent<BruiserBody>().Hit = null;
            if (session && session.Animals) session.Animals.Bit = null;
            if (net) { net.Message -= OnMessage; net.UnbindWorld(this); }
            World.Current.Beside = null;
            if (session && session.ResourceNodes)
            {
                session.ResourceNodes.Used -= OnUsed; session.ResourceNodes.BushChanged -= SendBush;
                session.ResourceNodes.BushRequest = null; session.ResourceNodes.DropLogRequest = null; session.ResourceNodes.Request = null; session.ResourceNodes.DropItemRequest = null;
                var timber = session.ResourceNodes.Timber; if (timber) { timber.Cut -= SendCut; timber.Rested -= SendRest; timber.Request = null; }
                if (session.ResourceNodes.Landmarks) session.ResourceNodes.Landmarks.Regrown = null;
            }
            if (session && session.Food) { session.Food.Changed -= SendFood; session.Food.Removed -= SendFoodGone; session.Food.Request = null; }
            UnbindFarm(); UnbindGround();
            if (session && session.Buildings) { session.Buildings.Changed -= SendPiece; session.Buildings.Removed -= SendGone; session.Buildings.Request = null; }
        }


        void Update()
        {
            foreach (var peer in peers.Values)
            {
                if (!peer.motor || !peer.heard || peer.motor.Carried) continue; // a carried body is placed by its carrier
                var t = peer.motor.transform; float k = 1 - Mathf.Exp(-18 * Time.deltaTime);
                if ((t.position - peer.position).sqrMagnitude > 9) peer.motor.Teleport(peer.position, Quaternion.Euler(0, peer.yaw, 0));
                else t.SetPositionAndRotation(Vector3.Lerp(t.position, peer.position, k), Quaternion.Slerp(t.rotation, Quaternion.Euler(0, peer.yaw, 0), k));
            }
            if (Time.unscaledTime >= nextState && me) { nextState = Time.unscaledTime + SendInterval; SendState(); }
            bool slow = Time.unscaledTime >= nextSlow;
            if (slow) nextSlow = Time.unscaledTime + SlowInterval;
            if (host)
            {
                TickCrafts();
                TickExperiments();
                TickExploration();
                bool sync = Time.unscaledTime >= nextClock || clockSpeed != session.clock.Speed;
                if (sync) { nextClock = Time.unscaledTime + ClockInterval; clockSpeed = session.clock.Speed; clockSequence++; }
                for (int slot = 1; slot < party.Length; slot++)
                {
                    string id = party[slot];
                    var rest = session.Rest(slot);
                    if (string.IsNullOrEmpty(id) || !rest || !peers.TryGetValue(id, out var peer)) continue;
                    if (peer.sentBed != rest.Bed) SendRest(id, peer, rest);
                    if (sync) net.Send(id, NetworkLobbyService.Clock, w => { w.Write(clockSequence); session.clock.Write(w); w.Write(rest.Restedness); WriteWeather(w); WriteRotation(w); }, false);
                }
            }
            if (!host && me && (slow || inventoryDirty)) SendSelf();
        }

        internal void SendRestRequest(uint bed) => SendAction(NetworkLobbyService.Sleep, w => w.Write(bed));

        void SendRest(string id, Peer peer, PlayerRest rest)
        {
            peer.sentBed = rest.Bed;
            net.Send(id, NetworkLobbyService.Sleep, w => { w.Write(rest.Bed); w.Write(rest.Restedness); });
        }

        internal void SaveRest(int slot, float rested)
        {
            if (slot >= party.Length || string.IsNullOrEmpty(party[slot])) return;
            var record = SaveSystem.Current?.Find(party[slot]);
            if (record != null) record.restedness = rested;
        }

        internal void DropDeparted()
        {
            List<string> gone = null;
            foreach (var id in peers.Keys) if (net.Find(id) == null) (gone ??= new List<string>()).Add(id);
            if (gone == null) return;
            foreach (var id in gone)
            {
                int slot = System.Array.IndexOf(party, id);
                if (peers.TryGetValue(id, out var departing)) ReleaseRemoteCraft(departing);
                session.RemovePlayer(slot); peers.Remove(id); party[slot] = null;
                SendRoster(slot, null, default, default, null);
            }
            session.SaveWorld();
        }

        internal bool Admit(LobbyMember member)
        {
            if (!host || !session.Ready) return false;
            DropDeparted();
            int slot = System.Array.IndexOf(party, null, 1);
            if (slot < 0 || peers.ContainsKey(member.id)) return false;
            var save = SaveSystem.Current;
            var previous = save.Find(member.id);
            var kind = previous?.character ?? member.character;
            var appearance = previous?.appearance ?? member.appearance;
            save.Remember(member.id, member.username, kind, appearance);
            save.Dress(); session.MarkDirty();
            if (session.Groundwork) session.Groundwork.Planet.CaptureGround(save.planet ??= new Planet.PlanetState()); // the world they are handed has the ground as it is now
            party[slot] = member.id;
            if (!Spawn(slot, kind, appearance)) { party[slot] = null; return false; }
            Time.timeScale = PauseMenu.TimeScale = 1;
            SendRoster(slot, member.id, kind, appearance, member.id);
            return true;
        }

        internal void SendJoinState(string to)
        {
            var rest = session.Rest(System.Array.IndexOf(party, to));
            if (rest) net.Send(to, NetworkLobbyService.Clock, w => { w.Write(++clockSequence); session.clock.Write(w); w.Write(rest.Restedness); WriteWeather(w); WriteRotation(w); });
            foreach (var message in resourceHistory) net.Send(to, message.type, w => w.Write(message.data));
            foreach (var bush in changedBushes.Values) net.Send(to, NetworkLobbyService.BushState, w => WriteBush(w, bush, default));
            SendFarm(to); SendGroundRests(to);
            foreach (var player in session.Players.Values)
                if (player && player.GetComponent<PlayerCarry>().Carrying) WriteCarry(to, player.GetComponent<PlayerCarry>());
        }

        // ------------------------------------------------------------------ carrying the wounded
        int SlotOf(Component player)
        {
            if (player) foreach (var pair in session.Players) if (pair.Value && pair.Value.gameObject == player.gameObject) return pair.Key;
            return -1;
        }

        PlayerCarry CarryAt(int slot) => session.Players.TryGetValue(slot, out var player) && player ? player.GetComponent<PlayerCarry>() : null;

        void SendCarry(PlayerCarry carrier) { foreach (var id in peers.Keys) if (id.Length > 0) WriteCarry(id, carrier); }

        void WriteCarry(string to, PlayerCarry carrier)
        {
            int slot = SlotOf(carrier), target = SlotOf(carrier.Carrying);
            if (slot >= 0) net.Send(to, NetworkLobbyService.Carry, w => { w.Write((byte)slot); w.Write((sbyte)target); });
        }

        void ReadCarry(string from, BinaryReader r)
        {
            if (host)
            {
                if (!peers.TryGetValue(from, out var peer) || !peer.motor || !AcceptAction(peer, r)) return;
                int wanted = r.ReadSByte();
                var carrier = peer.motor.GetComponent<PlayerCarry>(); var target = CarryAt(wanted);
                // reach is generous: both positions are a send interval old
                if (wanted < 0) carrier.Set(null);
                else if (PlayerCarry.Refusal(carrier, target, PlayerCarry.Reach + 1) == null) carrier.Set(target);
            }
            else if (from == party[0])
            {
                var carrier = CarryAt(r.ReadByte()); int target = r.ReadSByte();
                if (carrier) carrier.Set(target < 0 ? null : CarryAt(target));
            }
        }

        void ShareResource(byte type, System.Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            write(writer); writer.Flush();
            byte[] data = stream.ToArray();
            resourceHistory.Add((type, data));
            foreach (var id in peers.Keys) net.Send(id, type, w => w.Write(data));
        }

        void SendRoster(int slot, string id, CharacterKind kind, CharacterAppearance appearance, string except)
        {
            foreach (var to in peers.Keys)
                if (to != except) net.Send(to, NetworkLobbyService.WorldRoster, w => { w.Write((byte)slot); w.Write(id ?? ""); w.Write((byte)kind); w.Write(appearance.Wire); });
        }

        void ReadRoster(BinaryReader r)
        {
            int slot = r.ReadByte(); string id = r.ReadString(); var kind = (CharacterKind)r.ReadByte();
            var appearance = CharacterAppearance.FromWire(r.ReadString());
            if (slot <= 0 || slot >= party.Length || party[slot] == net.LocalId || party[slot] == id) return;
            if (!string.IsNullOrEmpty(party[slot]))
            {
                if (peers.TryGetValue(party[slot], out var departing)) ReleaseRemoteCraft(departing);
                session.RemovePlayer(slot);
                peers.Remove(party[slot]);
            }
            party[slot] = string.IsNullOrEmpty(id) ? null : id;
            if (party[slot] != null) Spawn(slot, kind, appearance);
        }

        // ------------------------------------------------------------------ players
        void SendState()
        {
            if (host && bruiser) SendBody(bruiser, ""); // the empty id is the bruiser
            SendBody(me, net.LocalId);
            if (!host) return;
            if (!session.Animals) return;
            foreach (var pair in peers)
            {
                // on a planet each player hears of the animals round them; with one origin, of all of them
                var near = pair.Value.motor ? pair.Value.motor.transform.position : Vector3.zero;
                if (World.Current.Endless && pair.Value.motor) net.Send(pair.Key, NetworkLobbyService.Animals, w => session.Animals.Write(w, a => Flat(a - near) < Interest), false);
                else net.Send(pair.Key, NetworkLobbyService.Animals, session.Animals.Write, false);
            }
        }

        void SendBody(PlayerMotor motor, string owner)
        {
            var body = motor.GetComponentInChildren<CharacterPresentation>();
            var health = motor.GetComponent<AnatomicalHealth>().Capture(++sequence);
            var s = motor.Capture();
            var sent = World.Current.Send(motor.transform.position, out bool turned); float yaw = HalfTurn.Yaw(motor.transform.eulerAngles.y, turned);
            var gatherAt = body ? World.Current.Send(body.GatherPoint, out _) : default;
            System.Action<BinaryWriter> write = w =>
            {
                w.Write(owner); Write(w, sent); w.Write(yaw);
                w.Write(s.grounded); w.Write(s.crouching); w.Write(s.sprinting);
                w.Write(s.speed); w.Write(s.crawlPhase); w.Write(s.groundDistance); w.Write(s.verticalSpeed); w.Write(s.jumpWindup);
                w.Write((byte)(s.diving ? (s.swimming ? 203 : 102) + Mathf.RoundToInt(s.dive * (s.swimming ? 50 : 100)) : s.swimming ? 1 + Mathf.RoundToInt(s.dive * 100) : 0)); // 1-101 swims, 102-202 dives through the air, 203-253 goes under
                w.Write((sbyte)Mathf.RoundToInt(s.swimPitch));
                Write(w, HalfTurn.Direction(s.velocity, turned)); Write(w, HalfTurn.Direction(s.acceleration, turned)); Write(w, HalfTurn.Direction(s.moveDirection, turned));
                Write(w, HalfTurn.Direction(s.desiredVelocity, turned)); Write(w, HalfTurn.Direction(s.groundNormal, turned));
                w.Write(health.head); w.Write(health.torso); w.Write(health.leftArm); w.Write(health.rightArm); w.Write(health.leftLeg); w.Write(health.rightLeg); w.Write(health.sequence);
                w.Write(health.severed); w.Write(health.bleed); w.Write(health.stain); w.Write(health.bruising);
                w.Write((byte)health.stabs.Length); foreach (var stab in health.stabs) w.Write(stab);
                w.Write((byte)health.marks.Length);
                foreach(var mark in health.marks){w.Write(mark.triangle);Write(w,mark.barycentric);w.Write(mark.kind);w.Write(mark.strength);}
                w.Write(health.bandaged); w.Write(health.bandageBlood); w.Write(health.bandageDirt);
                w.Write(health.toxin); w.Write(health.poisoned);
                w.Write((sbyte)(body ? body.Treating : -1));
                w.Write(body ? body.PunchCount : (byte)0); w.Write((sbyte)(body ? body.PunchArm : 0)); w.Write((byte)(body ? body.Held : ItemId.None));
                w.Write((uint)(body ? body.Worn : Outfit.None));
                w.Write(body ? body.AimPitch : 0f);
                w.Write((sbyte)(body && body.BowDraw >= 0 ? Mathf.RoundToInt(body.BowDraw * 100) : -1));
                bool gathering = body && (body.Gathering || body.PickingUp && body.PickupMotion >= 0);
                w.Write(gathering);
                if (gathering) { Write(w, gatherAt); w.Write(body.PickingUp); w.Write(body.PickupMotion); }
                w.Write(body && body.Held == ItemId.Log ? JsonUtility.ToJson(body.CarriedLogData) : "");
                w.Write(body && FoodData.Has(body.HeldFood) ? JsonUtility.ToJson(body.HeldFood) : "");
                w.Write(body ? body.EatTime : -1f);
                w.Write(body ? body.SleepBed : 0u); // observers play the lie-down, sleep and get-up clips from it
                w.Write(health.embedded); w.Write(health.organs);
                w.Write(health.wound); w.Write(health.fracture); w.Write(health.contamination); w.Write(health.infection);
                w.Write(health.splinted); w.Write(health.bandageKind); w.Write(health.medicine); w.Write(health.medicineKind);
                w.Write(body && body.HeldMushroom?.shape == body.Held ? JsonUtility.ToJson(body.HeldMushroom) : "");
                // what mushrooms are doing to this body: levels, hue, and counters for each fart, hiccup and burst
                if (motor.TryGetComponent(out MushroomEffects effects)) effects.Write(w); else { w.Write((byte)0); w.Write(new byte[4]); w.Write(false); }
            };
            if (!host) net.Send(party[0], NetworkLobbyService.State, write, false);
            else foreach (var pair in peers) if (Due(owner, motor, pair.Key, pair.Value.motor)) net.Send(pair.Key, NetworkLobbyService.State, write, false);
        }


        void ReadState(string from, BinaryReader r)
        {
            string id = r.ReadString();
            if (host) id = from; // a guest only speaks for itself
            if (!peers.TryGetValue(id, out var peer) || !peer.motor) return;
            // placed beside the nearest other body: a body that went round the planet must not keep its own copy apart from everyone
            var sentAt = ReadVector(r); var position = World.Current.Receive(sentAt, Anchor(sentAt, peer.motor), out bool turned); float yaw = HalfTurn.Yaw(Read(r), turned);
            var s = new MotorState { grounded = r.ReadBoolean(), crouching = r.ReadBoolean(), sprinting = r.ReadBoolean() };
            s.speed = Read(r); s.crawlPhase = Read(r); s.groundDistance = Read(r); s.verticalSpeed = Read(r); s.jumpWindup = Read(r);
            int swim = r.ReadByte(); s.diving = swim > 101; s.swimming = swim > 0 && swim < 102 || swim > 202; s.dive = Mathf.Clamp01(swim > 202 ? (swim - 203) / 50f : swim > 101 ? (swim - 102) / 100f : (swim - 1) / 100f); s.swimPitch = Mathf.Clamp(r.ReadSByte(), -90, 90);
            s.velocity = HalfTurn.Direction(ReadVector(r), turned); s.acceleration = HalfTurn.Direction(ReadVector(r), turned); s.moveDirection = HalfTurn.Direction(ReadVector(r), turned);
            s.desiredVelocity = HalfTurn.Direction(ReadVector(r), turned); s.groundNormal = HalfTurn.Direction(ReadVector(r), turned);
            var health = new AnatomicalHealth.Snapshot { head = r.ReadSingle(), torso = r.ReadSingle(), leftArm = r.ReadSingle(), rightArm = r.ReadSingle(), leftLeg = r.ReadSingle(), rightLeg = r.ReadSingle(), sequence = r.ReadUInt32() };
            health.severed = r.ReadByte(); health.bleed = r.ReadBytes(6); health.stain = r.ReadBytes(6); health.bruising = r.ReadBytes(6);
            health.stabs = new ushort[Mathf.Min(r.ReadByte(), AnatomicalHealth.MaximumStabs)];
            for (int i = 0; i < health.stabs.Length; i++) health.stabs[i] = r.ReadUInt16();
            int markCount=r.ReadByte();if(markCount>AnatomicalHealth.MaximumMarks)throw new InvalidDataException("Too many contact wounds");
            health.marks=new AnatomicalHealth.ContactMark[markCount];
            for(int i=0;i<markCount;i++)health.marks[i]=new AnatomicalHealth.ContactMark{triangle=r.ReadUInt16(),barycentric=ReadVector(r),kind=r.ReadByte(),strength=r.ReadByte()};
            health.bandaged = r.ReadByte(); health.bandageBlood = r.ReadBytes(6); health.bandageDirt = r.ReadBytes(6);
            health.toxin = r.ReadByte(); health.poisoned = r.ReadBoolean();
            int treating = Mathf.Clamp(r.ReadSByte(), -1, 5);
            byte punches = r.ReadByte(); int arm = r.ReadSByte(); var heldItem = (ItemId)r.ReadByte();
            var worn = (Outfit)r.ReadUInt32();
            float aim = Mathf.Clamp(Read(r), -90, 90);
            int bowDraw = r.ReadSByte();
            bool gathering = r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean();
            Vector3 gatherPoint = gathering ? World.Current.Receive(ReadVector(r), position, out _) : default;
            bool pickingUp = gathering && r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean();
            float pickupMotion = gathering && r.BaseStream.Position < r.BaseStream.Length ? Read(r) : -1;
            string timberJson = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : "";
            string foodJson = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : "";
            float eating = r.BaseStream.Position < r.BaseStream.Length ? Mathf.Min(Read(r), PlayerInteraction.EatDuration) : -1;
            uint sleepBed = r.BaseStream.Position + 4 <= r.BaseStream.Length ? r.ReadUInt32() : 0;
            if (r.BaseStream.Position + 8 <= r.BaseStream.Length) { health.embedded = r.ReadBytes(6); health.organs = r.ReadUInt16(); }
            if (r.BaseStream.Position + 24 <= r.BaseStream.Length) { health.wound = r.ReadBytes(6); health.fracture = r.ReadBytes(6); health.contamination = r.ReadBytes(6); health.infection = r.ReadBytes(6); }
            if (r.BaseStream.Position + 19 <= r.BaseStream.Length)
            {
                health.splinted = r.ReadByte(); health.bandageKind = r.ReadBytes(6);
                health.medicine = r.ReadBytes(6); health.medicineKind = r.ReadBytes(6);
            }
            string heldJson = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : "";
            var heldStrain = heldJson.Length > 0
                ? JsonUtility.FromJson<MushroomStrain>(heldJson) : null;
            bool hasEffects = r.BaseStream.Position < r.BaseStream.Length;
            // unreliable delivery: drop anything older than what is already shown
            if (peer.heard && unchecked((int)(health.sequence - peer.sequence)) <= 0) return;
            if (hasEffects && peer.motor.TryGetComponent(out MushroomEffects mushroomEffects)) mushroomEffects.Read(r);
            if (peer.body) { peer.body.SetRemoteFood(foodJson); peer.body.HeldMushroom = heldStrain?.Valid == true && heldStrain.shape == heldItem ? heldStrain : null; peer.body.EatTime = eating; peer.body.SleepBed = sleepBed; }
            if (peer.body) { peer.body.SetRemoteTimber(timberJson); peer.body.Held = heldItem; } // before the swing: it picks the weapon animation
            if (peer.body && peer.body.Worn != worn) peer.body.Worn = worn;
            if (peer.body) { peer.body.AimPitch = aim; peer.body.BowDraw = bowDraw < 0 ? -1 : Mathf.Min(bowDraw, 100) / 100f; } // the swing clip poses the weapon from the punch count and held item
            if (peer.heard && punches != peer.punches && peer.body && (arm == 0 || arm == 1)) peer.body.Punch(arm);
            peer.position = position; peer.yaw = yaw; peer.punches = punches; peer.sequence = health.sequence; peer.heard = true;
            peer.motor.Mirror(s); peer.health.ApplySnapshot(health);
            if (peer.body) peer.body.Treating = treating;
            if (peer.body)
            {
                if (gathering && (gatherPoint - position).sqrMagnitude <= HostReach * HostReach)
                {
                    if (pickingUp && pickupMotion >= 0) peer.body.GatherPickup(gatherPoint, pickupMotion);
                    else peer.body.Gather(gatherPoint, pickingUp);
                }
                else if (peer.body.PickingUp) peer.body.EndPickup();
            }
            if (!host) return;
            // relay the original bytes, now under the sender's real id
            r.BaseStream.Position = 1; r.ReadString();
            var rest = r.ReadBytes((int)(r.BaseStream.Length - r.BaseStream.Position));
            foreach (var other in peers) if (other.Key != from && Due(from, peer.motor, other.Key, other.Value.motor)) net.Send(other.Key, NetworkLobbyService.State, w => { w.Write(from); w.Write(rest); }, false);
        }

        void SendSelf()
        {
            inventoryDirty = false;
            var survival = me.GetComponent<PlayerSurvival>();
            var self = new Survivor { inventory = me.GetComponent<Inventory>().slots, carryingLog = me.GetComponent<Inventory>().CarryingLog, carriedTimber = me.GetComponent<Inventory>().CarriedTimber, carriedCarcass = me.GetComponent<Inventory>().Carcass, hunger = survival.hunger, thirst = survival.thirst, sickness = survival.sickness, body = me.GetComponent<AnatomicalHealth>().Capture(0) };
            if (me.TryGetComponent(out PlayerTemperature climate)) { self.wetness = climate.wetness; self.exposure = climate.exposure; }
            self.mushroomDoses = survival.MushroomDoses.Save(Time.timeAsDouble);
            var json = JsonUtility.ToJson(self);
            net.Send(party[0], NetworkLobbyService.Self, w => { w.Write(json); w.Write(craftAcknowledged); });
        }

        void StoreSelf(string from, Survivor state, uint craftAck)
        {
            var record = SaveSystem.Current?.Find(from);
            if (record == null || state == null) return;
            if (peers.TryGetValue(from, out var peer) && craftAck == peer.craftCommit
                && state.inventory != null && state.inventory.Length <= Inventory.Size)
            {
                if (session.Scatter)
                    for (int i = 0; i < state.inventory.Length; i++)
                        if (!session.Scatter.CanonicalizeMushroom(ref state.inventory[i])) state.inventory[i] = default;
                record.inventory = state.inventory; // Inventory.Load validates slots
            }
            record.carryingLog = state.carryingLog; record.carriedTimber = state.carryingLog ? TimberData.Checked(state.carriedTimber) : null;
            record.hunger = Mathf.Clamp01(state.hunger); record.thirst = Mathf.Clamp01(state.thirst); record.body = state.body; // validated when restored
            record.carriedCarcass = FoodData.Checked(state.carriedCarcass); record.sickness = Mathf.Clamp(state.sickness, 0, PlayerSurvival.MaxSickness);
            record.wetness = Mathf.Clamp01(state.wetness); record.exposure = Mathf.Clamp01(state.exposure);
            record.mushroomDoses = state.mushroomDoses ?? new System.Collections.Generic.List<MushroomDoseState>(); // validated when loaded
            // knowledge is not taken from the guest: the host keeps it (SharedWorldKnowledge)
            session.MarkDirty();
        }

        // ------------------------------------------------------------------ resources
        // ------------------------------------------------------------------ blows
        // A blow is applied by whoever owns the victim: a player's own machine, or the host for the bruiser.
        void SendHit(BodyPartHitbox hit, float damage, ItemId weapon, Vector3 point, bool piercing, Vector3 impulse, float depth, bool thrown)
        {
            string target = null;
            if (hit.owner.GetComponent<BruiserBody>()) target = "";
            else foreach (var pair in peers) if (pair.Value.health == hit.owner) { target = pair.Key; break; }
            if (target == null) return;
            var offset = point - hit.owner.transform.position;
            if (host) DispatchHit(net.LocalId, target, hit.part, damage, weapon, offset, piercing, impulse, depth, thrown);
            else WriteHit(party[0], target, hit.part, damage, weapon, offset, piercing, impulse, depth, "", thrown);
        }

        /// <summary>Gets what a blow really cost back to the player who struck it, for their hitmarker. Guests go through the host.</summary>
        void Report(string attacker, Vector3 point, float amount)
        {
            if (attacker == net.LocalId) { if (me) me.GetComponent<PlayerInteraction>().Mark(point, amount); }
            else net.Send(host ? attacker : party[0], NetworkLobbyService.Dealt, w => { w.Write(attacker); w.Write(amount); WritePoint(w, point); });
        }

        void WriteHit(string to, string target, BodyPart part, float damage, ItemId weapon, Vector3 offset, bool piercing=false, Vector3 impulse=default, float depth=-1, string attacker="", bool thrown=false)
        {
            bool t = TurnedAtBody(target); // the blow's directions as the canonical ground lies round the victim
            net.Send(to, NetworkLobbyService.Hit, w => { w.Write(target); w.Write((byte)part); w.Write(damage); w.Write((byte)weapon); Write(w, HalfTurn.Direction(offset, t)); w.Write(piercing); Write(w, HalfTurn.Direction(Vector3.ClampMagnitude(impulse, 25), t)); w.Write(depth); w.Write(attacker); w.Write(thrown); });
        }

        static float ReactionReach(Transform player, float baseline)
        {
            return player && player.TryGetComponent(out PlayerMotor survivor) ? baseline * Mathf.Pow(survivor.BodySize, .65f) : baseline;
        }

        static bool ValidHit(BodyPart part, float damage) => (int)part >= 0 && (int)part <= 5 && damage > 0 && damage <= Combat.MaxDamage;

        static float Apply(AnatomicalHealth victim, BodyPart part, float damage, ItemId weapon, Vector3 offset, bool piercing=false, Vector3 impulse=default, float depth=-1, bool thrown=false) =>
            Combat.Strike(victim, part, weapon, damage, victim.transform.position + Vector3.ClampMagnitude(offset, 3), piercing, Vector3.ClampMagnitude(impulse, 25), depth, thrown);

        void DispatchHit(string attacker, string target, BodyPart part, float damage, ItemId weapon, Vector3 offset, bool piercing=false, Vector3 impulse=default, float depth=-1, bool thrown=false)
        {
            if (!ValidHit(part, damage)) return;
            var victim = target == "" ? (bruiser ? bruiser.GetComponent<AnatomicalHealth>() : null) : target == net.LocalId ? me.GetComponent<AnatomicalHealth>() : peers.TryGetValue(target, out var p) ? p.health : null;
            var source = attacker == net.LocalId ? me.transform : peers.TryGetValue(attacker, out var a) && a.motor ? a.motor.transform : null;
            if (!victim || !source || victim.transform == source || Vector3.Distance(source.position, victim.transform.position) > (weapon == ItemId.Arrow || weapon == ItemId.Slingshot || thrown && RecentlyThrew(attacker) ? ArrowReach : ReactionReach(source, HostReach + 1))) return;
            if (target == "" || target == net.LocalId)
            {
                bool wasDead = victim.IsDead; var at = victim.transform.position + Vector3.ClampMagnitude(offset, 3);
                float lost = Apply(victim, part, damage, weapon, offset, piercing, impulse, depth, thrown);
                if (!wasDead) Report(attacker, at, lost);
            }
            else WriteHit(target, target, part, damage, weapon, offset, piercing, impulse, depth, attacker, thrown);
            var striker = source.GetComponent<AnatomicalHealth>();
            if (!striker || !striker.creative || victim.creative) return;
            // a creative blow kills; a guest victim is told to by command
            if (target == "" || target == net.LocalId) victim.ApplyDamage(BodyPart.Torso, 100000);
            else SendCommand(System.Array.IndexOf(party, target), "kill");
        }

        void BruiserHit(PlayerMotor victim, BodyPart part, float damage, Vector3 point, Vector3 impulse) => CreatureHit(victim, part, damage, ItemId.None, point, impulse);

        void CreatureHit(PlayerMotor victim, BodyPart part, float damage, ItemId weapon, Vector3 point, Vector3 impulse)
        {
            var offset = point - victim.transform.position;
            if (victim == me) Apply(me.GetComponent<AnatomicalHealth>(), part, damage, weapon, offset, false, impulse);
            else foreach (var pair in peers) if (pair.Value.motor == victim) WriteHit(pair.Key, pair.Key, part, damage, weapon, offset, false, impulse);
        }


        void SendAction(byte type, System.Action<BinaryWriter> payload)
        {
            uint id = ++action;
            net.Send(party[0], type, w => { w.Write(id); payload(w); });
        }

        bool AcceptAction(Peer peer, BinaryReader r)
        {
            uint id = r.ReadUInt32();
            if (id <= peer.action) return false;
            peer.action = id;
            return true;
        }

        /// <summary>Every bush changed this session, for late joiners (their copy of the save is older).</summary>
        readonly Dictionary<int, BushState> changedBushes = new Dictionary<int, BushState>();

        static void WriteBush(BinaryWriter w, BushState state, ItemStack reward)
        {
            w.Write(state.id); w.Write(state.stage); w.Write(state.berries); w.Write(state.nextGrowth); w.Write(state.fiber); w.Write(state.sticks);
            w.Write((byte)reward.item); w.Write(reward.count);
            w.Write(state.hasPosition); w.Write(state.x); w.Write(state.z);
        }

        void SendBush(BushState state, ItemStack reward)
        {
            changedBushes[state.id] = state;
            foreach (var id in peers.Keys)
                net.Send(id, NetworkLobbyService.BushState, w => WriteBush(w, state, id == requester ? reward : default));
        }

        void OnUsed(ResourceField.Source source, Vector3 from, Vector3 point)
        {
            if (source.IsPickup && requester != null && peers.TryGetValue(requester, out var picker) && picker.body) picker.body.ShowPickup(source.visual);
            var tool = session.ResourceNodes.LastTool; float keen = session.ResourceNodes.LastKeen;
            void WriteUse(BinaryWriter w, bool mine, string collector)
            {
                w.Write(source.id); WritePoint(w, from); w.Write(mine); WriteSpot(w, point); w.Write(collector); w.Write((byte)tool); w.Write(source.regrowAt); w.Write(keen);
                if (source.IsPickup && source.stack.mushroom != null) w.Write(JsonUtility.ToJson(source.stack));
            }
            const byte type = NetworkLobbyService.Used;
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            WriteUse(writer, false, ""); writer.Flush();
            resourceHistory.Add((type, stream.ToArray()));
            foreach (var id in peers.Keys) net.Send(id, type, w => WriteUse(w, id == requester, requester ?? net.LocalId));
        }

        static void WriteCut(BinaryWriter w, int piece, float y, Vector2 toward, int hits, float keen) { w.Write(piece); w.Write(y); w.Write(toward.x); w.Write(toward.y); w.Write((byte)hits); w.Write(keen); }
        void SendCut(int piece, float y, Vector2 toward, int hits, float keen) => ShareResource(NetworkLobbyService.TimberCut, w => WriteCut(w, piece, y, toward, hits, keen));
        void SendRest(TimberPiece piece)
        {
            int at = piece.id; var position = piece.transform.position; var rotation = piece.transform.rotation;
            var sent = World.Current.Send(position, out bool turned); rotation = HalfTurn.Rotation(rotation, turned);
            ShareResource(NetworkLobbyService.TimberRest, w => { w.Write(at); Write(w, sent); w.Write(rotation.x); w.Write(rotation.y); w.Write(rotation.z); w.Write(rotation.w); });
        }

        public bool IsHost => host;
        public bool IsMultiplayer => !host || peers.Count > 0;

        /// <summary>Host: have the guest in this slot run a console command on their own survivor.</summary>
        public bool SendCommand(int slot, string line)
        {
            if (!host || slot < 0 || slot >= party.Length || string.IsNullOrEmpty(party[slot]) || !peers.ContainsKey(party[slot])) return false;
            net.Send(party[slot], NetworkLobbyService.ConsoleCommand, w => w.Write(line));
            return true;
        }

        void OnMessage(string from, byte type, BinaryReader r)
        {
            if (ReceiveKnowledge(from, type, r)) return;
            if (type == NetworkLobbyService.State) ReadState(from, r);
            else if (type == NetworkLobbyService.Sleep)
            {
                if (host && peers.TryGetValue(from, out var peer) && AcceptAction(peer, r))
                {
                    var rest = session.Rest(System.Array.IndexOf(party, from));
                    uint bed = r.ReadUInt32();
                    if (rest)
                    {
                        if (bed == 0 || peer.heard && peer.motor.Grounded && !(peer.body && peer.body.Held == ItemId.Log))
                            session.SetRest(rest, bed, peer.position);
                        SendRest(from, peer, rest);
                    }
                }
                else if (!host) session.Rest(System.Array.IndexOf(party, net.LocalId))?.Mirror(r.ReadUInt32(), Read(r), true);
            }
            else if (!host && type == NetworkLobbyService.WorldRoster) ReadRoster(r);
            else if (type == NetworkLobbyService.Carry) ReadCarry(from, r);
            else if (type == NetworkLobbyService.ConsoleCommand)
            {
                var console = FindObjectOfType<GameConsole>();
                if (!host && from == party[0] && console) console.FromHost(r.ReadString());
            }
            else if (type == NetworkLobbyService.Shot)
            {
                string shooter = r.ReadString(); if (host) shooter = from;uint shot=r.ReadUInt32();
                var origin = ReadPoint(r, out bool turned); var direction = HalfTurn.Direction(ReadVector(r), turned); float damage = Read(r), speed = Read(r);
                if (!peers.TryGetValue(shooter, out var peer) || !peer.motor || direction.sqrMagnitude < .9f || direction.sqrMagnitude > 1.1f || speed < 1 || speed > ArrowShot.Speed || damage <= 0 || damage > Combat.MaxDamage || Vector3.Distance(origin, peer.motor.transform.position) > 3) return;
                ArrowShot.Visual(peer.health, origin, direction, damage, speed,shot,peer.body && peer.body.Held == ItemId.Slingshot ? ItemId.Stone : ItemId.Arrow);
                if (peer.body) peer.body.ReleaseBow();
                if (host) foreach (var id in peers.Keys) if (id != shooter) WriteShot(id, shooter,shot,origin,direction,damage,speed);
            }
            else if (type == NetworkLobbyService.Threw)
            {
                string thrower = r.ReadString(); if (host) thrower = from; uint id = r.ReadUInt32();
                var origin = ReadPoint(r, out bool turned); var direction = HalfTurn.Direction(ReadVector(r), turned); float speed = Read(r); var item = (ItemId)r.ReadByte();
                if (!peers.TryGetValue(thrower, out var peer) || !peer.motor || !Throwables.TryGet(item, out var profile) || direction.sqrMagnitude < .9f || direction.sqrMagnitude > 1.1f || speed < .5f || speed > profile.maxSpeed + .5f || Vector3.Distance(origin, peer.motor.transform.position) > 3) return;
                threw[thrower] = Time.time;
                ThrownItem.Visual(peer.health, item, origin, direction, speed, id);
                if (peer.body) peer.body.ThrowRelease();
                if (host) foreach (var other in peers.Keys) if (other != thrower) WriteThrow(other, thrower, id, origin, direction, speed, item);
            }
            else if(type==NetworkLobbyService.ArrowRemoved)
            {
                string shooter=r.ReadString();uint shot=r.ReadUInt32();if(host)shooter=from;
                if(!peers.TryGetValue(shooter,out var peer))return;
                ArrowShot.RemoveVisual(peer.health,shot);
                if(host)foreach(var id in peers.Keys)if(id!=shooter)WriteArrowRemoval(id,shooter,shot);
            }
            else if (type == NetworkLobbyService.Hit)
            {
                string target = r.ReadString(); var part = (BodyPart)r.ReadByte(); float damage = Read(r);
                bool t = TurnedAtBody(target); var weapon = (ItemId)r.ReadByte(); var offset = HalfTurn.Direction(ReadVector(r), t);bool piercing=r.ReadBoolean(); var impulse=HalfTurn.Direction(ReadVector(r), t);
                float depth = r.BaseStream.Position + 4 <= r.BaseStream.Length ? Mathf.Clamp(r.ReadSingle(), -1, Anatomy.MaxDepth) : -1; if (float.IsNaN(depth)) depth = -1;
                string attacker = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : "";
                bool thrown = r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean();
                if (host) DispatchHit(from, target, part, damage, weapon, offset, piercing, impulse, depth, thrown);
                else if (from == party[0] && target == net.LocalId && me && ValidHit(part, damage))
                {
                    var self = me.GetComponent<AnatomicalHealth>(); bool wasDead = self.IsDead; var at = self.transform.position + Vector3.ClampMagnitude(offset, 3);
                    float lost = Apply(self, part, damage, weapon, offset, piercing, impulse, depth, thrown);
                    if (!wasDead && attacker.Length > 0) Report(attacker, at, lost);
                }
            }
            else if (type == NetworkLobbyService.Dealt)
            {
                string attacker = r.ReadString(); float amount = Read(r); var point = ReadPoint(r);
                if (host ? attacker == net.LocalId || peers.ContainsKey(attacker) : from == party[0] && attacker == net.LocalId) Report(attacker, point, amount);
            }
            else if (host && type == NetworkLobbyService.AnimalHit)
            {
                bool t = peers.TryGetValue(from, out var striker) && TurnedAt(striker.position);
                var blow = new AnimalField.Blow { id = r.ReadInt32(), hitbox = r.ReadInt32(), weapon = (ItemId)r.ReadByte(), damage = Read(r), offset = HalfTurn.Direction(ReadVector(r), t), impulse = HalfTurn.Direction(ReadVector(r), t), piercing = r.ReadBoolean(), thrown = r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean(), guest = from };
                var animals = session.Animals;
                if (animals && blow.damage > 0 && blow.damage <= Combat.MaxDamage && peers.TryGetValue(from, out var hunter) && hunter.motor && animals.Within(blow.id, hunter.position, hunter.body && Items.Ammo(hunter.body.Held) != ItemId.None || RecentlyThrew(from) ? ArrowReach : ReactionReach(hunter.motor.transform, HostReach + 1)))
                {
                    var prey = animals.animals.Find(a => a && a.id == blow.id); // there: Within found it
                    var at = prey.transform.position + (blow.hitbox < 0 ? Vector3.up * prey.species.body.hitHeight : Vector3.ClampMagnitude(blow.offset, 3));
                    float lost = animals.Strike(blow);
                    if (lost >= 0)
                    {
                        Report(from, at, lost);
                        if (blow.thrown && RecentlyThrew(from))
                        {
                            var record = SaveSystem.Current?.Find(from);
                            if (record != null)
                            {
                                record.knowledge ??= new KnowledgeState();
                                if (!record.knowledge.Discovered("concept.projectiles"))
                                {
                                    record.knowledge.discovered.Add("concept.projectiles");
                                    SyncKnowledge(from);
                                }
                            }
                        }
                    }
                    if (hunter.health.creative) animals.Kill(blow.id);
                }
            }
            else if (!host && type == NetworkLobbyService.Animals) { if (session.Animals) session.Animals.Read(r); }
            else if (host && type == NetworkLobbyService.Self)
            {
                var state = JsonUtility.FromJson<Survivor>(r.ReadString());
                StoreSelf(from, state, r.BaseStream.Position < r.BaseStream.Length ? r.ReadUInt32() : 0);
            }
            else if (host && type == NetworkLobbyService.Craft) ReceiveCraft(from, r);
            else if (host && type == NetworkLobbyService.CraftCancel) ReceiveCraftCancel(from, r);
            else if (host && type == NetworkLobbyService.BenchMove) ReceiveBenchTransfer(from, r);
            else if (!host && from == party[0] && type == NetworkLobbyService.CraftResult) ReceiveCraftResult(r);
            else if (host && type == NetworkLobbyService.BushUse)
            {
                var field = session.ResourceNodes;
                if (!field || !peers.TryGetValue(from, out var peer) || !peer.motor || !AcceptAction(peer, r)) return;
                var bush = field.Get(r.ReadInt32());
                bool harvest = r.ReadBoolean();
                if (!field.WithinReach(bush, peer.position, ReactionReach(peer.motor.transform, HostReach)) || !bush.IsBush || peer.body && peer.body.Held != ItemId.None) return;
                requester = from;
                try { var taken = field.UseBush(bush, harvest); if (!taken.Empty) GainFor(from, ResourceField.XpFor(bush, ItemId.None)); }
                finally { requester = null; }
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.BushState)
            {
                var state = new BushState { id = r.ReadInt32(), stage = r.ReadInt32(), berries = r.ReadInt32(), nextGrowth = r.ReadInt64(), fiber = r.ReadInt32(), sticks = r.ReadInt32() };
                var reward = new ItemStack { item = (ItemId)r.ReadByte(), count = r.ReadInt32() };
                state.hasPosition = r.ReadBoolean(); state.x = r.ReadInt32(); state.z = r.ReadInt32();
                session.ResourceNodes?.ApplyBush(state);
                if (!reward.Empty && me) me.GetComponent<PlayerInteraction>().Give(new[] { reward });
            }
            else if (host && type == NetworkLobbyService.MushroomCellRequest)
            {
                int key = r.ReadInt32();
                if (!peers.TryGetValue(from, out var explorer) || !explorer.motor || !session.Scatter) return;
                var strains = session.Scatter.MushroomCell(key, explorer.motor.transform.position);
                if (strains != null)
                    net.Send(from, NetworkLobbyService.MushroomCellState, w =>
                    { w.Write(key); w.Write(JsonUtility.ToJson(new MushroomCellPacket { strains = strains })); });
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.MushroomCellState)
            {
                int key = r.ReadInt32();
                if (session.Scatter) session.Scatter.ApplyMushroomCell(key, JsonUtility.FromJson<MushroomCellPacket>(r.ReadString())?.strains);
            }
            else if (host && type == NetworkLobbyService.Use)
            {
                var field = session.ResourceNodes;
                if (!field || !peers.TryGetValue(from, out var peer) || !peer.motor) return;
                int sourceId = r.ReadInt32(); var source = field.Get(sourceId);
                var point = r.BaseStream.Position < r.BaseStream.Length ? ReadSpot(r) : default;
                float keen = r.BaseStream.Position < r.BaseStream.Length ? Mathf.Clamp01(Read(r)) : 1; // the guest's own edge
                if (!field.WithinReach(source, peer.position, ReactionReach(peer.motor.transform, HostReach)) || source.IsBush || source.IsPickup && peer.body && peer.body.Held != ItemId.None)
                {
                    net.Send(from, NetworkLobbyService.PickupRejected, w => w.Write(sourceId)); return;
                }
                if (point != default && (point - peer.position).sqrMagnitude > 25) point = default; // a blow lands within arm's reach
                requester = from;
                try
                {
                    if (!field.Use(source, peer.position, out var reward, peer.body ? peer.body.Held : ItemId.None, point, keen)) net.Send(from, NetworkLobbyService.PickupRejected, w => w.Write(sourceId));
                    else GainFor(from, ResourceField.XpFor(source, peer.body ? peer.body.Held : ItemId.None));
                }
                finally { requester = null; }
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.Used)
            {
                var field = session.ResourceNodes; if (!field) return;
                int used = r.ReadInt32(); var at = ReadPoint(r); bool mine = r.ReadBoolean();
                var point = r.BaseStream.Position < r.BaseStream.Length ? ReadSpot(r) : default;
                string collector = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : party[0];
                var tool = r.BaseStream.Position < r.BaseStream.Length ? (ItemId)r.ReadByte() : ItemId.HandAxe;
                float regrowAt = r.BaseStream.Position < r.BaseStream.Length ? Read(r) : 0;
                float keen = r.BaseStream.Position < r.BaseStream.Length ? Read(r) : 1;
                var mushroom = r.BaseStream.Position < r.BaseStream.Length ? ReadStack(r) : default;
                var source = field.Get(used);
                if (source == null && mushroom.mushroom == null)
                    source = field.Timber.Pickup(used) ?? session.Scatter?.LoadSource(used, at);
                // the host has the final word, even if this machine thinks a regrowing source is still empty
                if (source != null && source.remaining <= 0 && source.regrows) { source.remaining = source.yield; if (source.visual) source.visual.SetActive(true); }
                var visual = source?.visual;
                if (source != null && source.IsPickup && !mine && peers.TryGetValue(collector, out var picker) && picker.body) picker.body.ShowPickup(visual);
                bool ok = field.Use(source, at, out var reward, source != null && (source.IsPickup || source.IsBush) ? ItemId.None : tool, point, keen);
                if (mushroom.mushroom != null)
                {
                    if (source == null) session.Scatter?.RememberRemoteMushroomPickup(used);
                    reward = new[] { mushroom };
                }
                if (ok && source.regrows && source.remaining <= 0 && regrowAt > 0) source.regrowAt = regrowAt;
                if (mine && me)
                {
                    var hands = me.GetComponent<PlayerInteraction>();
                    if (mushroom.mushroom != null || source != null && source.IsPickup) hands.PickupResult(used, mushroom.mushroom != null || ok ? reward : null, visual);
                    else if (ok) hands.Give(reward);
                }
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.PickupRejected) me?.GetComponent<PlayerInteraction>().PickupResult(r.ReadInt32(), null);
            else if (host && type == NetworkLobbyService.TimberCut)
            {
                var timber = session.ResourceNodes ? session.ResourceNodes.Timber : null;
                if (!timber || !peers.TryGetValue(from, out var peer) || !peer.motor || !peer.body || !ResourceField.CanBreakStone(peer.body.Held)) return;
                int piece = r.ReadInt32(); float y = Read(r); var toward = new Vector2(Read(r), Read(r)); int hits = r.ReadByte(); float keen = Mathf.Clamp01(Read(r));
                hits = (hits & 3) | (peer.body.Held == ItemId.StoneAxe ? TimberPiece.StoneBlow : 0); // what the host sees them hold, not what they claim
                if (!timber.pieces.TryGetValue(piece, out var log) || (log.transform.TransformPoint(0, Mathf.Clamp(y, log.y0, log.y1), 0) - peer.position).sqrMagnitude > 16) return;
                if (timber.Apply(piece, y, toward, hits, keen)) GainFor(from, Progression.Tool(peer.body.Held)); // Apply raises Cut, which tells everyone
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.TimberCut)
            {
                int piece = r.ReadInt32(); float y = Read(r); var toward = new Vector2(Read(r), Read(r)); int hits = r.ReadByte(); float keen = Read(r);
                session.ResourceNodes?.Timber.Apply(piece, y, toward, hits, keen);
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.LandmarkRegrow)
            {
                int id = r.ReadInt32(); var off = new Vector2(Read(r), Read(r)); var marks = session.ResourceNodes ? session.ResourceNodes.Landmarks : null;
                if (marks && marks.TryHome(id, out var home)) off = HalfTurn.Direction(off, TurnedAt(home));
                if (marks && Mathf.Abs(off.x) < 50 && Mathf.Abs(off.y) < 50) marks.Regrow(id, off.x, off.y);
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.TimberRest)
            {
                int piece = r.ReadInt32(); var position = ReadPoint(r, out bool turned); var rotation = HalfTurn.Rotation(new Quaternion(Read(r), Read(r), Read(r), Read(r)), turned);
                session.ResourceNodes?.Timber.Rest(piece, position, rotation);
            }
            else if (!host && from == party[0] && type == NetworkLobbyService.ItemSpawn)
            {
                int id = r.ReadInt32(); var stack = ReadStack(r); var at = ReadPoint(r, out bool turned); float yaw = HalfTurn.Yaw(Read(r), turned);
                if (!stack.Empty) session.ResourceNodes?.SpawnItem(id, stack, at, yaw);
            }
            else if (host && type == NetworkLobbyService.ItemDrop)
            {
                if (!peers.TryGetValue(from, out var peer) || !peer.motor || !AcceptAction(peer, r)) return;
                var stack = ReadStack(r); var at = ReadPoint(r, out bool turned); float yaw = HalfTurn.Yaw(Read(r), turned);
                if (!stack.Empty && session.ResourceNodes && (at - peer.position).sqrMagnitude <= 9
                    && (stack.mushroom == null || session.Scatter && session.Scatter.CanonicalizeMushroom(ref stack)))
                    session.ResourceNodes.DropStack(stack, at, yaw);
            }
            else if (type == NetworkLobbyService.LogDrop)
            {
                var field = session.ResourceNodes; if (!field) return;
                if (host)
                {
                    if (!peers.TryGetValue(from, out var peer) || !peer.motor || !AcceptAction(peer, r)) return;
                    var at = ReadPoint(r);
                    var timber = TimberData.Checked(JsonUtility.FromJson<TimberData>(r.ReadString()));
                    bool upright = r.ReadBoolean();
                    if ((at - peer.position).sqrMagnitude <= 9) field.DropLog(at, timber, upright);
                }
                else if (from == party[0])
                {
                    int id = r.ReadInt32(); var at = ReadPoint(r);
                    var timber = TimberData.Checked(JsonUtility.FromJson<TimberData>(r.ReadString()));
                    field.SpawnDroppedLog(id, at, timber, r.ReadBoolean());
                }
            }
            else if (host && type == NetworkLobbyService.Build)
            {
                var builds = session.Buildings;
                if (!builds || !peers.TryGetValue(from, out var builder) || !builder.motor || !AcceptAction(builder, r)) return;
                var op = BuildOp.Read(r);
                if (op.kind == BuildOpKind.Place && !builder.health.creative) op.amount = 0; // only creative places finished structures
                if (op.kind == BuildOpKind.Wreck)
                {
                    // the tool the host sees in hand, no faster than it can be swung
                    op.item = builder.body ? builder.body.Held : ItemId.None;
                    var move = WeaponMove.For(op.item);
                    if (Time.time < builder.nextWreck || builder.health.IsIncapacitated) return;
                    builder.nextWreck = Time.time + (move?.interval ?? 1) * .7f;
                }
                foreach (var back in builds.Execute(op, builder.position, from))
                    net.Send(from, NetworkLobbyService.BuildRefund, w => { w.Write((int)back.item); w.Write(back.count); w.Write(back.timber == null ? "" : JsonUtility.ToJson(back.timber)); });
            }
            else if (host && type == NetworkLobbyService.Food)
            {
                var world = session.Food;
                if (!world || !peers.TryGetValue(from, out var cook) || !cook.motor || !AcceptAction(cook, r)) return;
                var op = JsonUtility.FromJson<FoodOp>(r.ReadString()); if (op == null) return;
                var move = World.Current.Incoming(op.position); op.position = move.to; op.rotation = move.Rotation(op.rotation);
                foreach (var back in world.Execute(op, cook.position))
                {
                    var json = JsonUtility.ToJson(back);
                    net.Send(from, NetworkLobbyService.FoodGive, w => w.Write(json));
                }
            }
            else if (host && type == NetworkLobbyService.FarmUse) ReadFarmUse(from, r);
            else if (host && type == NetworkLobbyService.GroundUse) ReadGroundUse(from, r);
            else if (!host && from == party[0] && type == NetworkLobbyService.GroundState) ReadGroundState(r);
            else if (!host && from == party[0] && type == NetworkLobbyService.GroundRest) ReadGroundRest(r);
            else if (!host && from == party[0] && type == NetworkLobbyService.FarmState) session.Farm?.Apply(r);
            else if (!host && from == party[0] && type == NetworkLobbyService.FoodState) session.Food?.Apply(Arrived(JsonUtility.FromJson<FoodRecord>(r.ReadString())));
            else if (!host && from == party[0] && type == NetworkLobbyService.FoodGone) session.Food?.ApplyRemoved(r.ReadUInt32());
            else if (!host && from == party[0] && type == NetworkLobbyService.FoodGive) session.Food?.Receive(JsonUtility.FromJson<ItemStack>(r.ReadString()));
            else if (!host && from == party[0] && type == NetworkLobbyService.BuildState) session.Buildings?.Apply(Arrived(JsonUtility.FromJson<BuildingRecord>(r.ReadString())));
            else if (!host && from == party[0] && type == NetworkLobbyService.BuildGone) session.Buildings?.ApplyRemoved(r.ReadUInt32());
            else if (!host && from == party[0] && type == NetworkLobbyService.BuildRefund)
            {
                var item = (ItemId)r.ReadInt32(); int count = r.ReadInt32(); var json = r.ReadString();
                session.Buildings?.Refund(item, count, string.IsNullOrEmpty(json) ? null : TimberData.Checked(JsonUtility.FromJson<TimberData>(json)));
            }
            else if (!host && type == NetworkLobbyService.Clock)
            {
                uint stamp = r.ReadUInt32();
                if (unchecked((int)(stamp - clockSequence)) <= 0) return;
                session.clock.Read(r); clockSequence = stamp;
                var rest = session.Rest(System.Array.IndexOf(party, net.LocalId));
                float rested = Read(r);
                if (rest) rest.Restedness = Mathf.Clamp01(rested);
                // the weather rides with the clock: its state, transition and cloud drift, never individual clouds or drops
                bool weather = r.ReadBoolean();
                if (weather && session.Weather) session.Weather.Read(r);
                // Optional trailing fields keep older clock packets readable.
                if ((!weather || session.Weather) && r.BaseStream.Length-r.BaseStream.Position >= 8)
                {
                    session.clock.Rotation = Read(r);
                    session.clock.LunarRotation = Read(r);
                    if (r.BaseStream.Length-r.BaseStream.Position >= 2) session.clock.Tide = Mathf.Min(r.ReadUInt16(),Planet.Tides.Most);
                }
            }
        }

        void WriteRotation(System.IO.BinaryWriter w)
        {
            if (session.clock.SolarPhase.HasValue)
            {
                w.Write(session.clock.Rotation);
                w.Write(session.clock.LunarRotation);
                w.Write((ushort)session.clock.Tide);
            }
        }

        void WriteWeather(System.IO.BinaryWriter w)
        {
            w.Write(session.Weather != null);
            if (session.Weather) session.Weather.Write(w);
        }

        void SendPiece(BuildingPiece piece) { var json = JsonUtility.ToJson(Leaving(piece.state)); foreach (var id in peers.Keys) net.Send(id, NetworkLobbyService.BuildState, w => w.Write(json)); }
        void SendGone(uint piece) { foreach (var id in peers.Keys) net.Send(id, NetworkLobbyService.BuildGone, w => w.Write(piece)); }
        void SendFood(FoodRecord record) { if (peers.Count == 0) return; var json = JsonUtility.ToJson(Leaving(record)); foreach (var id in peers.Keys) net.Send(id, NetworkLobbyService.FoodState, w => w.Write(json)); }
        void SendFoodGone(uint record) { foreach (var id in peers.Keys) net.Send(id, NetworkLobbyService.FoodGone, w => w.Write(record)); }

        /// <summary>A stack off the wire: unknown items come back empty, the count is held to one slot's worth.</summary>
        static ItemStack ReadStack(BinaryReader r)
        {
            var s = JsonUtility.FromJson<ItemStack>(r.ReadString());
            if (s.Empty || s.item == ItemId.Log || !System.Enum.IsDefined(typeof(ItemId), s.item)) return default;
            s.count = Mathf.Min(s.count, Items.Get(s.item).maxStack);
            s.food = Inventory.HasData(s.item) ? FoodData.Checked(s.food) : null; s.timber = null;
            if (string.IsNullOrEmpty(s.mushroom?.id)) s.mushroom = null;
            else if (!s.mushroom.Valid || s.mushroom.shape != s.item) return default;
            s.craftWear = Inventory.SafeWear(s); s.dull = Mathf.Clamp(s.dull, 0, Anatomy.EdgeLife(s.item));
            if ((s.item == ItemId.Pelt || s.item == ItemId.SeveredLimb) && s.food == null) return default;
            if (s.item == ItemId.DriedMeat && !Inventory.CanBeDriedMeat(s.food)) return default;
            return s;
        }

        static void Write(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        void SendShot(uint shot,Vector3 origin, Vector3 direction, float damage, float speed)
        {
            if (host) foreach (var id in peers.Keys) WriteShot(id, net.LocalId,shot,origin,direction,damage,speed);
            else WriteShot(party[0], net.LocalId,shot,origin,direction,damage,speed);
        }
        void WriteShot(string to, string shooter,uint shot,Vector3 origin, Vector3 direction, float damage, float speed) =>
            net.Send(to, NetworkLobbyService.Shot, w => { w.Write(shooter);w.Write(shot); Write(w, origin); Write(w, direction); w.Write(damage); w.Write(speed); });
        void SendThrow(uint id, Vector3 origin, Vector3 direction, float speed, ItemId item)
        {
            threw[net.LocalId] = Time.time;
            if (host) foreach (var other in peers.Keys) WriteThrow(other, net.LocalId, id, origin, direction, speed, item);
            else WriteThrow(party[0], net.LocalId, id, origin, direction, speed, item);
        }
        void WriteThrow(string to, string thrower, uint id, Vector3 origin, Vector3 direction, float speed, ItemId item) =>
            net.Send(to, NetworkLobbyService.Threw, w => { w.Write(thrower); w.Write(id); Write(w, origin); Write(w, direction); w.Write(speed); w.Write((byte)item); });
        void SendArrowRemoval(uint shot)
        {
            if(host)foreach(var id in peers.Keys)WriteArrowRemoval(id,net.LocalId,shot);
            else WriteArrowRemoval(party[0],net.LocalId,shot);
        }
        void WriteArrowRemoval(string to,string shooter,uint shot)=>net.Send(to,NetworkLobbyService.ArrowRemoved,w=>{w.Write(shooter);w.Write(shot);});
        // ------------------------------------------------------------------ positions on the wire
        // Points go out as World.Send makes them and come back by World.Receive, with headings, directions and rotations turned with their
        // copy: the same bytes as ever on a world with one origin, canonical places on a planet (see World).
        static void WritePoint(BinaryWriter w, Vector3 local) => Write(w, World.Current.Send(local, out _));
        static void WritePlace(BinaryWriter w, Vector3 local, float yaw) { Write(w, World.Current.Send(local, out bool turned)); w.Write(HalfTurn.Yaw(yaw, turned)); }
        static Vector3 ReadPoint(BinaryReader r) => World.Current.Receive(ReadVector(r), out _);
        static Vector3 ReadPoint(BinaryReader r, out bool turned) => World.Current.Receive(ReadVector(r), out turned);
        /// <summary>An optional point: zero means none.</summary>
        static void WriteSpot(BinaryWriter w, Vector3 local) { if (local == default) Write(w, default); else WritePoint(w, local); }
        static Vector3 ReadSpot(BinaryReader r) { var v = ReadVector(r); return v == default ? default : World.Current.Receive(v, out _); }
        static bool TurnedAt(Vector3 local) { World.Current.Send(local, out bool turned); return turned; }
        bool TurnedAtBody(string id)
        {
            var body = id == "" ? bruiser : id == net.LocalId ? me : peers.TryGetValue(id, out var p) ? p.motor : null;
            return body && TurnedAt(body.transform.position);
        }
        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        /// <summary>The local point beside which a sent point is placed: the body, this player's or another's, nearest it on the ground.</summary>
        Vector3 Anchor(Vector3 sent, PlayerMotor skip)
        {
            var world = World.Current; var best = me ? me.transform.position : Vector3.zero; float nearest = float.MaxValue;
            void Try(PlayerMotor m)
            {
                if (!m || m == skip) return;
                var at = m.transform.position; float apart = world.Apart(world.Send(at, out _), sent);
                if (apart < nearest) { nearest = apart; best = at; }
            }
            Try(me); foreach (var p in peers.Values) Try(p.motor);
            return best;
        }

        /// <summary>Whether a body's state is due to a player now: always with one origin or when near; on a planet, seldom when far apart.</summary>
        bool Due(string about, PlayerMotor body, string to, PlayerMotor them)
        {
            if (!World.Current.Endless || !body || !them || Flat(body.transform.position - them.transform.position) < FarApart) return true;
            var key = (about, to);
            if (lastSent.TryGetValue(key, out var at) && Time.unscaledTime - at < FarInterval) return false;
            lastSent[key] = Time.unscaledTime; return true;
        }

        /// <summary>A record as it is sent: a copy, its position and rotation (and any loose points) as the canonical ground lies.</summary>
        static BuildingRecord Leaving(BuildingRecord r)
        {
            if (r == null || !World.Current.Endless) return r;
            var move = World.Current.Outgoing(r.position); var copy = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(r));
            copy.position = move.to; copy.rotation = move.Rotation(r.rotation); return copy;
        }
        static BuildingRecord Arrived(BuildingRecord r)
        {
            if (r == null || !World.Current.Endless) return r;
            var move = World.Current.Incoming(r.position); r.position = move.to; r.rotation = move.Rotation(r.rotation); return r;
        }
        static FoodRecord Leaving(FoodRecord r)
        {
            if (r == null || !World.Current.Endless) return r;
            var move = World.Current.Outgoing(r.position); var copy = JsonUtility.FromJson<FoodRecord>(JsonUtility.ToJson(r)); Carry(copy, move); return copy;
        }
        static FoodRecord Arrived(FoodRecord r)
        {
            if (r == null || !World.Current.Endless) return r;
            Carry(r, World.Current.Incoming(r.position)); return r;
        }
        static void Carry(FoodRecord r, Recopied move)
        {
            r.position = move.Point(r.position); r.rotation = move.Rotation(r.rotation);
            if (r.at != null) for (int i = 0; i < r.at.Length; i++) r.at[i] = move.Point(r.at[i]);
            if (r.turns != null) for (int i = 0; i < r.turns.Length; i++) r.turns[i] = move.Rotation(r.turns[i]);
        }

        static float Read(BinaryReader r)
        {
            float f = r.ReadSingle();
            if (float.IsNaN(f) || float.IsInfinity(f)) throw new InvalidDataException("not a finite number");
            return f;
        }
        static Vector3 ReadVector(BinaryReader r) => new Vector3(Read(r), Read(r), Read(r));
    }
}

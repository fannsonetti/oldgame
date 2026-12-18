using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// A planet shared over the game's message framework. Each machine makes the same planet from its seed; only canonical places
    /// travel. Players move themselves, as in the game. The host simulates everything else and decides about every change.
    /// </summary>
    public sealed class PlanetSession : MonoBehaviour, ILiveWorld
    {
        // Message types of the prototype, after the game's own.
        const byte Walks = 60, Joined = 61, FellAsk = 62, Felled = 63, PutAsk = 64, Put = 65, Moving = 66, Away = 67, HitAsk = 68, HitYou = 69, Push = 70, Left = 71, Match = 72, Phase = 73, Say = 74, Here = 75, Tide = 76;
        // Players are heard often from a little further than they are seen, so nobody comes into sight at an old place.
        const float Often = 1f / 15, Seldom = .5f, Near = PlanetWorld.ShownWithin + 80, Interest = 300, Reach = 4;

        /// <summary>The lobby of a trial; null in a world opened from the menu.</summary>
        public LocalLobby Lobby { get; private set; }
        /// <summary>What carries the messages: the trial's lobby or the game's. Null when playing alone without Steam.</summary>
        NetworkLobbyService net; float askAt, saveAt; PlanetWorld opened;
        /// <summary>Why this world cannot be entered, or null.</summary>
        public string Problem { get; private set; }
        public PlanetWorld World => proto.World;
        public bool Host { get; private set; }
        public string[] Party { get; private set; }
        public int Hits { get; private set; } public string HitBy { get; private set; } public int Refused { get; private set; }
        public double BuildMs { get; private set; } public ulong Checksum { get; private set; }
        /// <summary>Guests whose own planet matched the host's, by name.</summary>
        public readonly Dictionary<string, bool> Matches = new Dictionary<string, bool>(); public readonly Dictionary<string, string> Said = new Dictionary<string, string>();
        public int Stage { get; private set; } = -1;
        public bool Ready => World != null && World.Local != null;
        public int MovingSeen { get; private set; }
        PlanetPrototype proto; Task<WorldPlan> building; SaveData entered; readonly Queue<(string from, byte[] data)> early = new Queue<(string, byte[])>(); float often, seldom, tryAt; bool bound; string me; readonly Dictionary<string, HashSet<int>> told = new Dictionary<string, HashSet<int>>(); System.Diagnostics.Stopwatch clock;
        string StateFile => Path.Combine(PlanetPrototype.Folder, "shared-planet.json");

        public void Begin(PlanetPrototype owner, bool host)
        {
            proto = owner; Host = host; me = host ? "host" : PlanetPrototype.Option("name", "guest"); net = Lobby = new GameObject("Local lobby").AddComponent<LocalLobby>(); if (int.TryParse(PlanetPrototype.Option("port"), out int port)) Lobby.port = port;
            Lobby.delay = int.Parse(PlanetPrototype.Option("delay", "0")) / 1000f; Lobby.loss = int.Parse(PlanetPrototype.Option("loss", "0")) / 100f; Lobby.Message += Hear; Lobby.Entered += save => Build(save); Lobby.Changed += Roster; Lobby.Lost += () => Debug.Log("[Planet] Lost the host");
            if (host)
            {
                var save = new SaveData { id = Guid.NewGuid().ToString("N"), worldName = "Planet", seed = proto.seed.ToString(), world = proto.Settings() }; Lobby.World = save; if (!Lobby.PrepareWorld(save, out var error)) throw new InvalidOperationException(error); SaveSystem.Current = save; Build(save);
            }
            gameObject.AddComponent<PlanetTogether>().Begin(proto, this);
        }

        /// <summary>Enters a world that was started in the menu, alone or with the party of its lobby.</summary>
        public void Play(PlanetPrototype owner, SaveData save)
        {
            proto = owner; net = NetworkLobbyService.Instance; if (!net || net.Party == null) net = null;
            me = net ? net.LocalId : "local"; Host = !net || net.IsLeader; if (net) { net.Message += Hear; net.Changed += Roster; }
            Build(save);
        }

        public string NameOf(string id) => (net ? net.Find(id)?.username : null) ?? entered?.Find(id)?.name ?? id;

        /// <summary>The host writes the world file; a guest's copy is never written.</summary>
        void Save()
        {
            if (Lobby || !Host || opened is null || !bound) return;
            try { entered.planet = opened.Capture(); entered.lastPlayedTicks = DateTime.UtcNow.Ticks; SaveSystem.Write(entered); }
            catch (Exception e) { Debug.LogError("[Planet] Could not save the world: " + e.Message); }
        }

        void Build(SaveData save) { entered = save; int seed = SaveSystem.SeedToInt(save.seed); var settings = save.world; clock = System.Diagnostics.Stopwatch.StartNew(); building = Task.Run(() => WorldGenerator.Build(seed, settings)); }

        void OnDestroy() { Save(); if (net) { net.Message -= Hear; net.Changed -= Roster; net.UnbindWorld(this); } }

        void Update()
        {
            if (Lobby && !Host && entered == null && Time.unscaledTime >= tryAt) { tryAt = Time.unscaledTime + 1; if (Lobby.Members.Count == 0) { try { Lobby.Join(me); } catch (Exception) { Lobby.Leave(); } } }
            if (building != null && building.IsFaulted) { Debug.LogException(building.Exception); building = null; Problem = "The planet could not be made."; }
            if (building != null && building.IsCompleted)
            {
                var plan = building.Result; building = null; BuildMs = clock.Elapsed.TotalMilliseconds; Checksum = plan.Checksum;
                // Everything saved or sent names places on this very land. On any other land it would mean nothing, so a world is never opened on one.
                string land = Checksum.ToString("x16"); if (string.IsNullOrEmpty(entered.land)) { if (Host) entered.land = land; } else if (entered.land != land) { Problem = "This world's land comes out differently in this version of the game, so it cannot be entered."; Debug.LogError("[Planet] Made " + land + ", but the world was made as " + entered.land); return; }
                opened = proto.Open(plan); World.Authority = Host; Party = net ? net.BindWorld(this) : new[] { me, null, null, null, null }; bound = true; saveAt = Time.unscaledTime + 60;
                if (Host) { if (PlanetPrototype.Option("load") == "1" && File.Exists(StateFile)) World.Restore(JsonUtility.FromJson<PlanetState>(File.ReadAllText(StateFile))); if (!Lobby && entered.planet != null) World.Restore(entered.planet); World.Felled += id => Tell(Felled, w => w.Write(id)); World.Placed += t => Tell(Put, w => Write(w, t)); proto.Arrive(me, World.Left(me, out var was) || World.Left("local", out was) ? was : (Place?)null); }
                while (early.Count > 0) { var (from, data) = early.Dequeue(); using var r = new BinaryReader(new MemoryStream(data)); Hear(from, r.ReadByte(), r); }
            }
            // a guest whose program was still loading missed the host's word
            if (!Host && bound && !Ready && Problem == null && Time.unscaledTime >= askAt) { askAt = Time.unscaledTime + 2; net.Send(net.LeaderId, Here); }
            if (!Ready) return; if (Time.unscaledTime >= saveAt) { saveAt = Time.unscaledTime + 60; Save(); }
            if (Time.unscaledTime >= often) { often = Time.unscaledTime + Often; bool slow = Time.unscaledTime >= seldom; if (slow) seldom = Time.unscaledTime + Seldom; if (Host) HostTell(slow); else net.Send(net.LeaderId, Walks, w => { w.Write((byte)1); Write(w, World.Local); }, false); }
            if (!Host) Forget();
        }

        // ------------------------------------------------------------------ what travels
        static void Write(BinaryWriter w, in Place p) { w.Write(p.x); w.Write(p.z); w.Write(p.y); w.Write(p.yaw); }
        static Place ReadPlace(BinaryReader r) => new Place { x = r.ReadDouble(), z = r.ReadDouble(), y = r.ReadSingle(), yaw = r.ReadSingle() };
        static void Write(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        void Write(BinaryWriter w, PlanetPlayer p) { w.Write((byte)Array.IndexOf(Party, p.Id)); Write(w, p.Place); Write(w, p.Velocity); }
        static void Write(BinaryWriter w, Thing t) { w.Write(t.Id); w.Write((byte)t.Kind); Write(w, t.Place); Write(w, t.Velocity); }
        double Apart(in Place a, in Place b) => World.Surface.Distance(a.x, a.z, b.x, b.z);
        bool Sane(in Place p) => p.x >= 0 && p.x < World.Surface.Period && p.z >= 0 && p.z <= World.Surface.Half && !float.IsNaN(p.y + p.yaw) && !float.IsInfinity(p.y + p.yaw);

        void Tell(byte type, Action<BinaryWriter> write) { foreach (var p in World.Players) if (!p.Local) net.Send(p.Id, type, write); }

        /// <summary>Every player hears often of players and moving things near them and seldom of players far away; of far things not at all.</summary>
        void HostTell(bool slow)
        {
            if (slow) { double sea = World.SeaTime; foreach (var p in World.Players) if (!p.Local) net.Send(p.Id, Tide, w => w.Write(sea), false); }
            foreach (var to in World.Players)
            {
                if (to.Local) continue; var about = World.Players.FindAll(p => p != to && (slow || Apart(p.Place, to.Place) < Near)); if (about.Count > 0) net.Send(to.Id, Walks, w => { w.Write((byte)about.Count); foreach (var p in about) Write(w, p); }, false);
                if (!told.TryGetValue(to.Id, out var known)) told.Add(to.Id, known = new HashSet<int>()); var things = new List<Thing>(); var leaving = new List<int>();
                foreach (var t in World.Things.Values) { if (t.Kind == ThingKind.Block) continue; bool near = t.View && Apart(t.Place, to.Place) < (known.Contains(t.Id) ? Interest + 30 : Interest); if (near) { things.Add(t); known.Add(t.Id); } else if (known.Remove(t.Id)) leaving.Add(t.Id); }
                if (things.Count > 0) net.Send(to.Id, Moving, w => { w.Write((ushort)things.Count); foreach (var t in things) Write(w, t); }, false);
                foreach (int id in leaving) net.Send(to.Id, Away, w => w.Write(id));
            }
        }

        /// <summary>Guest: moving things the host no longer speaks of are out of sight.</summary>
        void Forget() { List<Thing> old = null; foreach (var t in World.Things.Values) if (t.Kind != ThingKind.Block && Time.unscaledTime - t.Heard > 3) (old ??= new List<Thing>()).Add(t); if (old != null) foreach (var t in old) World.Take(t); }

        // ------------------------------------------------------------------ joining and leaving
        bool ILiveWorld.Admit(LobbyMember member)
        {
            if (!Host || !Ready || Array.IndexOf(Party, member.id) >= 0) return false; int slot = Array.IndexOf(Party, null, 1); if (slot < 0) return false; Party[slot] = member.id; SaveSystem.Current.Remember(member.id, member.username, member.character); return true;
        }

        void ILiveWorld.SendJoinState(string to)
        {
            var known = World.Find(to); var c = World.Plan.Centre(World.Plan.start); Place at; if (known != null) at = known.Place; else if (!World.Left(to, out at)) { var f = World.Surface.Fold(c.x + 3 * Array.IndexOf(Party, to), c.z); at = new Place { x = f.x, z = f.z, y = World.HeightAt(f.x, f.z) + .1f }; }
            var json = JsonUtility.ToJson(World.Capture()); if (known == null) World.Add(to, false, at); told.Remove(to); net.Send(to, Joined, w => { w.Write(WorldGenerator.Version); w.Write(Checksum); w.Write(json); Write(w, at); w.Write(Stage); }); foreach (var p in World.Players) if (!p.Local && p.Id != to) net.Send(p.Id, Say, w => { w.Write("party"); w.Write(string.Join(",", Party)); });
            net.Send(to, Say, w => { w.Write("party"); w.Write(string.Join(",", Party)); });
        }

        void Roster()
        {
            if (!Host || !bound || !World) return;
            for (int i = 1; i < Party.Length; i++) if (Party[i] != null && net.Find(Party[i]) == null && World.Find(Party[i]) == null) Party[i] = null; // left before arriving
            foreach (var p in World.Players.ToArray()) if (!p.Local && net.Find(p.Id) == null) { int slot = Array.IndexOf(Party, p.Id); Party[slot] = null; Matches.Remove(p.Id); World.Remove(p); Tell(Left, w => w.Write((byte)slot)); }
        }

        // ------------------------------------------------------------------ asking
        public void AskFell(int tree) { if (Host) World.Fell(tree); else net.Send(net.LeaderId, FellAsk, w => w.Write(tree)); }
        public void AskPut(ThingKind kind, Place at, Vector3 velocity = default) { if (Host) World.Put(kind, at).Velocity = velocity; else net.Send(net.LeaderId, PutAsk, w => { w.Write((byte)kind); Write(w, at); Write(w, velocity); }); }
        public void AskPush(Thing ball, Vector3 velocity) { if (Host) Shove(ball, velocity); else net.Send(net.LeaderId, Push, w => { w.Write(ball.Id); Write(w, velocity); }); }
        public void AskHit(PlanetPlayer target) { if (Host) net.Send(target.Id, HitYou, w => w.Write(me)); else net.Send(net.LeaderId, HitAsk, w => w.Write((byte)Array.IndexOf(Party, target.Id))); }
        static void Shove(Thing ball, Vector3 velocity) { ball.Velocity = velocity; if (ball.Body) ball.Body.velocity = ball.Region.Frame.ToLocal(velocity, ball.Place, ball.View.transform.position); }
        public void Enter(int stage) { Stage = stage; Said.Clear(); Tell(Phase, w => w.Write(stage)); }
        public void Report(string text) { if (Host) Said[me] = text; else net.Send(net.LeaderId, Say, w => { w.Write("report"); w.Write(text); }); }
        public void SaveState() => File.WriteAllText(StateFile, JsonUtility.ToJson(World.Capture()));

        // ------------------------------------------------------------------ hearing
        void Hear(string from, byte type, BinaryReader r)
        {
            if (type < Walks || type > Tide) return; if (World == null || !bound) { early.Enqueue((from, ((MemoryStream)r.BaseStream).ToArray())); return; }
            if (Host) HostHear(from, type, r); else GuestHear(type, r);
        }

        void Refuse(string what) { Refused++; Debug.Log("[Planet] Refused " + what); }

        void HostHear(string from, byte type, BinaryReader r)
        {
            if (type == Here) { ((ILiveWorld)this).SendJoinState(from); return; }
            var p = World.Find(from); if (p == null) return;
            switch (type)
            {
                case Walks: { r.ReadByte(); r.ReadByte(); var at = ReadPlace(r); var v = ReadVector(r); if (Sane(at)) World.Hear(p, at, v); break; }
                case FellAsk: { int id = r.ReadInt32(); var at = World.TreePlace(id); if (Apart(at, p.Place) > Reach * 2) Refuse($"{from} to fell tree {id}, {Apart(at, p.Place):0.0} m away"); else World.Fell(id); break; }
                case PutAsk: { var kind = (ThingKind)r.ReadByte(); var at = ReadPlace(r); var v = ReadVector(r); if (!Sane(at) || Apart(at, p.Place) > Reach * 2) Refuse($"{from} to place a {kind}, {Apart(at, p.Place):0.0} m away"); else World.Put(kind, at).Velocity = v; break; }
                case Push: { if (World.Things.TryGetValue(r.ReadInt32(), out var t) && Apart(t.Place, p.Place) < Reach * 2) Shove(t, ReadVector(r)); else Refuse(from + " to push"); break; }
                case HitAsk: { int slot = r.ReadByte(); var q = slot < Party.Length && Party[slot] != null ? World.Find(Party[slot]) : null; if (q == null || Apart(q.Place, p.Place) > Reach) { Refuse(from + " to strike " + q?.Id); break; } if (q.Local) { Hits++; HitBy = from; } else net.Send(q.Id, HitYou, w => w.Write(from)); break; }
                case Match: Matches[from] = r.ReadBoolean(); break;
                case Say: r.ReadString(); Said[from] = r.ReadString(); break;
            }
        }

        void GuestHear(byte type, BinaryReader r)
        {
            if (type == Joined)
            {
                if (World.Local != null) return; // asked twice
                int version = r.ReadInt32(); ulong sum = r.ReadUInt64(); var state = JsonUtility.FromJson<PlanetState>(r.ReadString()); var at = ReadPlace(r); Stage = r.ReadInt32(); bool match = version == WorldGenerator.Version && sum == Checksum; net.Send(net.LeaderId, Match, w => w.Write(match));
                if (!match) { Problem = "This computer made a different planet than the host. Both need the same version of the game."; Debug.LogError("[Planet] This machine made a different planet than the host"); return; } World.Restore(state); proto.Arrive(me, at); return;
            }
            if (type == Say) { if (r.ReadString() == "party") { var ids = r.ReadString().Split(','); for (int i = 0; i < Party.Length; i++) Party[i] = i < ids.Length && ids[i] != "" ? ids[i] : null; } return; }
            if (type == Phase) { Stage = r.ReadInt32(); return; }
            if (World.Local == null) return;
            switch (type)
            {
                case Walks:
                    for (int n = r.ReadByte(); n > 0; n--) { int slot = r.ReadByte(); var at = ReadPlace(r); var v = ReadVector(r); string id = slot < Party.Length ? Party[slot] : null; if (id == null || id == me) continue; var p = World.Find(id) ?? World.Add(id, false, at); World.Hear(p, at, v); }
                    break;
                case Felled: World.Fell(r.ReadInt32()); break;
                case Put: { var t = ReadThing(r); t.Heard = Time.unscaledTime; break; }
                case Moving: { int n = r.ReadUInt16(); MovingSeen = n; for (; n > 0; n--) ReadThing(r).Heard = Time.unscaledTime; break; }
                case Away: { if (World.Things.TryGetValue(r.ReadInt32(), out var t)) World.Take(t); break; }
                case HitYou: Hits++; HitBy = r.ReadString(); break;
                case Tide: World.SetSeaTime(r.ReadDouble()); break;
                case Left: { int slot = r.ReadByte(); if (Party[slot] != null) World.Remove(World.Find(Party[slot])); Party[slot] = null; break; }
            }
        }

        Thing ReadThing(BinaryReader r) { int id = r.ReadInt32(); var kind = (ThingKind)r.ReadByte(); var at = ReadPlace(r); var v = ReadVector(r); var t = World.Put(kind, at, id); t.Velocity = v; return t; }
    }
}

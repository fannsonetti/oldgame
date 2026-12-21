using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal
{
    /// <summary>A running world that players can join while it is played: the game's <see cref="SharedWorld"/>, or a planet.</summary>
    public interface ILiveWorld
    {
        /// <summary>Host: makes room for a player who joins or returns. False if there is none.</summary>
        bool Admit(LobbyMember member);
        /// <summary>Host: everything the world file does not tell a player who has just joined.</summary>
        void SendJoinState(string to);
    }

    /// <summary>
    /// An online lobby without the platform: the acknowledged host-to-guest world handoff, the launch signal and the
    /// message channel gameplay uses. Subclasses supply membership and delivery (<see cref="SteamLobbyService"/>).
    /// The host is authoritative for the world file and resources; only the host ever writes the save.
    /// </summary>
    public abstract class NetworkLobbyService : LobbyService
    {
        public const byte Hello = 1, Offer = 2, Ack = 3, Go = 4, Kick = 5, State = 10, Use = 11, Used = 12, Self = 13, Clock = 14, Hit = 15, Animals = 16, AnimalHit = 17, Shot = 18, ArrowRemoved = 19,
            Build = 20, BuildState = 21, BuildGone = 22, BuildRefund = 23, ConsoleCommand = 24, TimberCut = 25, TimberRest = 26, PickupRejected = 27, LogDrop = 28, ItemSpawn = 29, Food = 30, FoodState = 31, FoodGone = 32, FoodGive = 33, ItemDrop = 34, BushUse = 35, BushState = 36,
            Sleep = 37, WorldRoster = 38, Carry = 39, Craft = 40, CraftResult = 41, CraftCancel = 42, BenchMove = 43, LandmarkRegrow = 44,
            Teach = 45, Taught = 46, Experiment = 47, ExperimentResult = 48, ExperimentCancel = 49, Learn = 50, KnowledgeSync = 51, Dealt = 52, Threw = 53, MushroomCellRequest = 54, MushroomCellState = 55, MushroomEaten = 56, MushroomName = 57, FarmUse = 58, FarmState = 59, GroundUse = 60, GroundState = 61, GroundRest = 62,
            Idle = 6; // host to guest: the party is open and has no world yet
        public const float HandoffTimeout = 20;

        [Serializable] sealed class WorldPacket { public int revision; public string[] party; public SaveData save; public SolarOrbits.SkyData sky; }

        public static NetworkLobbyService Instance { get; private set; }
        public override bool IsLocalTest => false;
        /// <summary>Player ids in spawn-slot order for the running (or launching) shared world; slot 0 is the host.</summary>
        public string[] Party { get; private set; }
        /// <summary>Gameplay messages. Sender is already checked: guests only hear the host, the host only its party.</summary>
        public event Action<string, byte, BinaryReader> Message;
        // resource changes that arrive while the guest is still loading the world
        readonly List<(string from, byte[] data)> early = new List<(string, byte[])>();

        SaveData world, offer, launch;
        WorldPacket received;
        ILiveWorld activeWorld;
        readonly HashSet<string> awaiting = new HashSet<string>();
        string[] offered;
        string offeredRoster;
        int revision;
        float offerDeadline, helloDeadline, nextHello;
        Action atMenu;
        bool loadingMenu;

        public override SaveData World
        {
            get => world;
            set
            {
                if (value == null || value == world) { world = value; return; }
                if (partyOpen && IsLeader)
                {
                    // the soul lobby is already open: keep the party and show the guests the world that was chosen
                    var host = Local;
                    value.Claim(LocalId, host != null ? host.username : "You");
                    world = value;
                    foreach (var m in Members.ToArray()) if (m.id != LocalId) SendWorld(m.id, value, new[] { LocalId, m.id }, 0);
                    return;
                }
                Leave();
                atMenu = null; // opening one's own world abandons whatever was queued
                var me = Local;
                value.Claim(LocalId, me != null ? me.username : "You");
                world = value;
                partyOpen = true;
                OpenSession();
            }
        }

        /// <summary>The host's party is open (or opening). Set by <see cref="OpenParty"/> and by choosing a world; cleared by Leave.</summary>
        protected bool partyOpen;
        /// <summary>A platform lobby this player has joined or is joining as a guest.</summary>
        protected virtual bool SessionJoined => false;
        public override bool InParty => partyOpen || SessionJoined;

        public override void OpenParty()
        {
            if (InParty) return;
            partyOpen = true;
            OpenSession();
        }

        protected virtual void Awake() => Instance = this;

        // ------------------------------------------------------------------ platform
        /// <summary>Host: create the platform lobby for the world that was just opened.</summary>
        protected abstract void OpenSession();
        protected abstract void CloseSession();
        protected abstract void Transmit(string to, byte[] data, bool reliable);
        internal string[] BindWorld(ILiveWorld running)
        {
            activeWorld = running;
            var slots = new string[GameplaySession.MaximumPlayers];
            Array.Copy(Party, slots, Party.Length);
            return Party = slots;
        }

        internal void UnbindWorld(ILiveWorld running)
        {
            if (activeWorld == running) activeWorld = null;
        }

        public void Send(string to, byte type, Action<BinaryWriter> write = null, bool reliable = true)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(type); write?.Invoke(writer); writer.Flush();
            Transmit(to, stream.ToArray(), reliable);
        }

        // ------------------------------------------------------------------ lifetime
        public override void Leave()
        {
            bool guest = !IsLeader;
            if (!guest) foreach (var m in Members.ToArray()) if (m.id != LocalId) Send(m.id, Kick);
            partyOpen = false;
            Party = null; activeWorld = null; offer = launch = null; received = null; offered = null; helloDeadline = 0; awaiting.Clear(); early.Clear();
            if (guest) world = null; // a guest never keeps the host's world
            CloseSession();
            if (guest) atMenu ??= () => { }; // off the host's lobby page or out of its world
            Publish();
        }

        /// <summary>Drops the lobby (host gone, removed, no answer) and returns to the menu with the reason.</summary>
        protected void End(string reason)
        {
            Leave();
            WhenAtMenu(() => Fail(reason)); // replaces the plain return Leave queued
        }

        /// <summary>Runs an action once the main menu is up, idle and outside any world lobby.</summary>
        protected void WhenAtMenu(Action action) => atMenu = action;

        /// <summary>Guest: ask the host for its world until it answers.</summary>
        protected void BeginGuest() { helloDeadline = Time.unscaledTime + HandoffTimeout; nextHello = 0; }

        // ------------------------------------------------------------------ handoff (host)
        public override bool PrepareWorld(SaveData save, out string error)
        {
            error = null;
            var party = new[] { LocalId }.Concat(Members.Where(m => m.id != LocalId).Select(m => m.id)).ToArray();
            bool accepted = offer == save && awaiting.Count == 0 && offeredRoster == Roster();
            if (party.Length == 1 || accepted) { Party = accepted ? offered : party; launch = save; return true; }
            if (offer == null)
            {
                offer = save; offered = party; offeredRoster = Roster(); offerDeadline = Time.unscaledTime + HandoffTimeout; revision++;
                for (int i = 1; i < party.Length; i++) awaiting.Add(party[i]);
                for (int i = 1; i < party.Length; i++) SendWorld(party[i], save, party, revision);
            }
            error = "Handing the world to your party…";
            return false;
        }

        /// <summary>Who is here and as whom; an offer is only good while this is unchanged.</summary>
        string Roster() => string.Join(",", Members.Select(m => m.id + ":" + (int)m.character + ":" + m.appearance.Wire).OrderBy(s => s, StringComparer.Ordinal));

        void SendWorld(string to, SaveData save, string[] party, int rev, bool live = false)
        {
            // a copy: a handoff that never completes must not add anyone to the real world
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save));
            copy.mushroomStrains?.Clear(); // mushroom genetics travel in nearby cell snapshots
            // revision 0 only fills the lobby, where a newcomer must still be free to choose a character
            if (rev > 0 && !live) { foreach (var m in Members) copy.Remember(m.id, m.username, m.character, m.appearance); copy.Dress(); }
            var json = JsonUtility.ToJson(new WorldPacket { revision = rev, party = party, save = copy, sky = rev > 0 ? save.sky : null });
            Send(to, Offer, w => w.Write(json));
        }

        /// <summary>Every guest holds the offered world; the host may now start it.</summary>
        protected virtual void HandoffAccepted(SaveData save)
        {
            var menu = FindObjectOfType<MenuController>();
            if (menu) menu.StartGame(save);
        }

        // ------------------------------------------------------------------ receiving
        protected void Receive(string from, byte[] data)
        {
            if (data == null || data.Length == 0 || Find(from) == null || from == LocalId) return;
            try
            {
                using var reader = new BinaryReader(new MemoryStream(data));
                byte type = reader.ReadByte();
                if (IsLeader) HostReceive(from, type, reader);
                else if (from == LeaderId) GuestReceive(from, type, reader);
            }
            catch (Exception e) { Debug.LogWarning($"[Primal] Ignored a bad message from {from}: {e.Message}"); }
        }

        void HostReceive(string from, byte type, BinaryReader reader)
        {
            if (type == Hello)
            {
                if (world != null && Party == null) SendWorld(from, world, new[] { LocalId, from }, 0);
                else if (world == null && Party == null && partyOpen) Send(from, Idle);
                else if (activeWorld as UnityEngine.Object && activeWorld.Admit(Find(from)))
                {
                    int liveRevision = ++revision;
                    SendWorld(from, SaveSystem.Current, Party, liveRevision, true);
                    Send(from, Go, w => w.Write(liveRevision));
                    activeWorld.SendJoinState(from);
                }
            }
            else if (type == Ack)
            {
                if (offer != null && reader.ReadInt32() == revision && awaiting.Remove(from) && awaiting.Count == 0) HandoffAccepted(offer);
            }
            else if (type >= State && Party != null && Array.IndexOf(Party, from) >= 0) Message?.Invoke(from, type, reader);
        }

        void GuestReceive(string from, byte type, BinaryReader reader)
        {
            if (type == Offer)
            {
                var packet = JsonUtility.FromJson<WorldPacket>(reader.ReadString());
                var save = packet?.save;
                if (save == null || save.survivors == null || !Guid.TryParseExact(save.id, "N", out _) || packet.party == null
                    || packet.party.Length > 5 || Array.IndexOf(packet.party, LocalId) < 0 || packet.party[0] != from) return;
                if (Party != null) return;
                if (save.IsPlanet && packet.sky != null && packet.sky.Valid()) save.sky = packet.sky;
                save.remote = true;
                save.worldName ??= "World"; save.seed ??= "";
                bool first = world == null;
                received = packet; helloDeadline = 0;
                if (packet.revision > 0) Send(from, Ack, w => w.Write(packet.revision));
                if (!first && packet.revision > 0) return; // Go launches the latest copy
                world = save;
                if (first) WhenAtMenu(() => { var menu = FindObjectOfType<MenuController>(); if (menu && world != null) menu.OpenSoulLobby(); });
                else Publish();
            }
            else if (type == Idle)
            {
                helloDeadline = 0;
                if (Party == null && world == null) WhenAtMenu(() => { var menu = FindObjectOfType<MenuController>(); if (menu) menu.OpenSoulLobby(); });
            }
            else if (type == Go)
            {
                if (Party != null || received == null || reader.ReadInt32() != received.revision) return;
                atMenu = null; // a live join enters directly, even if Offer queued the lobby screen
                Party = received.party;
                Enter(GuestView(received.save, LocalId));
            }
            else if (type == Kick) End("The host removed you or closed the lobby.");
            else if (type >= State && Party != null)
            {
                if (Message != null) Message(from, type, reader);
                else if (type == Used || type == BuildState || type == BuildGone || type == FoodState || type == FoodGone
                    || type == BushState || type == LogDrop || type == ItemSpawn || type == TimberCut || type == TimberRest || type == LandmarkRegrow || type == FarmState || type == GroundState || type == GroundRest
                    || type == WorldRoster || type == Carry || type == Clock && !early.Exists(packet => packet.data[0] == Clock))
                    early.Add((from, ((MemoryStream)reader.BaseStream).ToArray()));
            }
        }

        /// <summary>Call after subscribing to <see cref="Message"/>.</summary>
        public void ReplayEarly()
        {
            var waiting = early.ToArray(); early.Clear();
            foreach (var (from, data) in waiting) Receive(from, data);
        }

        /// <summary>Gameplay reads the file owner's fields for "me"; point them at the guest's own survivor.</summary>
        public static SaveData GuestView(SaveData save, string me)
        {
            var mine = save.Find(me);
            save.remote = true;
            save.inventory = mine?.inventory; save.carryingLog = mine?.carryingLog ?? false; save.carriedTimber = mine?.carriedTimber; save.carriedCarcass = mine?.carriedCarcass; save.sickness = mine?.sickness ?? 0; save.hunger = mine?.hunger ?? 1; save.thirst = mine?.thirst ?? 1;
            save.restedness = mine?.restedness ?? 0; save.body = mine?.body ?? default;
            save.wetness = mine?.wetness ?? 0; save.exposure = mine?.exposure ?? 0;
            save.mushroomDoses = mine?.mushroomDoses ?? new List<Gameplay.MushroomDoseState>();
            save.granted = mine?.granted ?? 0;
            save.knowledge = mine?.knowledge ?? new KnowledgeState();
            if (mine != null) { save.character = mine.character; save.appearance = mine.appearance; }
            return save;
        }

        protected virtual void Enter(SaveData save)
        {
            SaveSystem.Current = save;
            var menu = FindObjectOfType<MenuController>();
            if (menu) menu.EnterWorld();
        }

        protected virtual void Update()
        {
            if (helloDeadline > 0)
            {
                if (Time.unscaledTime > helloDeadline) End("The host did not send the world.");
                else if (Time.unscaledTime >= nextHello) { nextHello = Time.unscaledTime + 2; Send(LeaderId, Hello); }
            }
            if (offer != null && launch == null)
            {
                bool changed = offeredRoster != Roster();
                bool late = awaiting.Count > 0 && Time.unscaledTime > offerDeadline;
                if (changed || late)
                {
                    offer = null; offered = null; awaiting.Clear();
                    Fail(late ? "A party member did not receive the world. Try again." : "The party changed. Start again when everyone is ready.");
                }
            }
            // only once the host has actually written and committed to the world
            if (launch != null && SaveSystem.Current == launch)
            {
                for (int i = 1; i < Party.Length; i++) Send(Party[i], Go, w => w.Write(revision));
                launch = offer = null;
            }
            RunAtMenu();
        }

        protected virtual void RunAtMenu()
        {
            if (atMenu == null) return;
            var menu = FindObjectOfType<MenuController>();
            if (!menu)
            {
                if (!loadingMenu) { loadingMenu = true; SceneManager.LoadScene(0); }
                return;
            }
            loadingMenu = false;
            if (menu.Busy || !menu.Current) return;
            if (menu.Current is LobbyPage) { menu.Back(); return; } // Back leaves that lobby, so always before the action
            // the soul lobby stays up: joining another party swaps the souls in place
            var action = atMenu; atMenu = null; action();
        }
    }
}

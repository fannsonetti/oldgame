using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using BodyPart = Primal.Gameplay.BodyPart;

namespace Primal.EditorTools
{
    public static class PrimalSharedWorldVerification
    {
        [MenuItem("PRIMAL/Validate Crafting Replication")]
        public static void ValidateCraftingReplication()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var objects = new List<GameObject>();
            var oldSave = SaveSystem.Current;
            var oldLobby = NetworkLobbyService.Instance;
            GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
            object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, flags).Invoke(target, args);
            void Set(object target, string field, object value) => target.GetType().GetField(field, flags).SetValue(target, value);
            void Require(bool passes, string description) { if (!passes) throw new InvalidOperationException(description); }
            void Deliver(SharedWorld receiver, string from, byte[] packet)
            {
                using var reader = new BinaryReader(new MemoryStream(packet));
                Call(receiver, "OnMessage", from, reader.ReadByte(), reader);
            }
            try
            {
                var record = new Survivor { id = "guest", knowledge = KnowledgeState.Through(1) };
                SaveSystem.Current = new SaveData();
                SaveSystem.Current.survivors.Add(record);
                var session = Make("Crafting test session").AddComponent<GameplaySession>();
                var hostLobby = Make("Crafting host transport").AddComponent<LoopbackLobby>(); hostLobby.me = "host";
                var guestLobby = Make("Crafting guest transport").AddComponent<LoopbackLobby>(); guestLobby.me = "guest";
                var host = Make("Crafting host").AddComponent<SharedWorld>();
                var guest = Make("Crafting guest").AddComponent<SharedWorld>();
                Set(host, "session", session); Set(host, "net", hostLobby); Set(host, "host", true);
                var guestMotor = Make("Crafting guest player").AddComponent<PlayerMotor>();
                guestMotor.GetComponent<AnatomicalHealth>().ResetHealth();
                guestMotor.gameObject.AddComponent<PlayerSurvival>();
                var pack = guestMotor.gameObject.AddComponent<Inventory>();
                var crafting = guestMotor.gameObject.AddComponent<PlayerCrafting>();
                Call(crafting, "Awake");
                Set(guest, "me", guestMotor); Set(guest, "net", guestLobby); Set(guest, "party", new[] { "host", "guest" });
                var sendCraft = typeof(SharedWorld).GetMethod("SendCraft", flags);
                Set(crafting, "Send", (Action<uint, string, uint, ulong, int>)Delegate.CreateDelegate(typeof(Action<uint, string, uint, ulong, int>), guest, sendCraft));

                var remote = Make("Crafting host's player proxy").AddComponent<PlayerMotor>();
                var health = remote.GetComponent<AnatomicalHealth>(); health.ResetHealth();
                var peerType = typeof(SharedWorld).GetNestedType("Peer", System.Reflection.BindingFlags.NonPublic);
                var peer = Activator.CreateInstance(peerType, true);
                peerType.GetField("motor").SetValue(peer, remote);
                peerType.GetField("health").SetValue(peer, health);
                peerType.GetField("heard").SetValue(peer, true);
                var peers = (System.Collections.IDictionary)typeof(SharedWorld).GetField("peers", flags).GetValue(host);
                peers.Add("guest", peer);

                pack.Add(ItemId.Fiber, 4);
                var cord = CraftingCatalog.Find("cord");
                Require((bool)Call(crafting, "StartCraft", cord, 0u, -1), "Guest starts a timed craft.");
                Require(!(bool)Call(crafting, "StartCraft", cord, 0u, -1), "One pending request per player.");
                var snapshot = guestLobby.sent[0].data;
                var request = guestLobby.sent[1].data;
                Deliver(host, "guest", snapshot);
                Deliver(host, "guest", request);
                Deliver(host, "guest", request);
                Call(host, "TickCrafts");
                byte[][] Results() => hostLobby.sent.Where(m => m.data[0] == NetworkLobbyService.CraftResult).Select(m => m.data).ToArray();
                Require(Results().Length == 0 && pack.Count(ItemId.Cord) == 0, "The host honors the recipe duration.");

                pack.Add(ItemId.Stick, 1);
                Call(guest, "SendSelf");
                Deliver(host, "guest", guestLobby.sent.Last().data);
                var job = peerType.GetField("craft").GetValue(peer);
                job.GetType().GetField("finishes").SetValue(job, Time.time - 1);
                Call(host, "TickCrafts");
                Require(Results().Length == 1 && record.inventory.Any(s => s.item == ItemId.Cord), "The host spends materials and commits once.");
                Deliver(host, "guest", snapshot);
                Require(record.inventory.Any(s => s.item == ItemId.Cord), "An older inventory snapshot cannot undo the host's commit.");

                var result = Results()[0];
                Deliver(guest, "host", result);
                Deliver(guest, "host", result);
                Deliver(host, "guest", guestLobby.sent.Last().data);
                Deliver(host, "guest", request);
                Require(Results().Length == 1 && pack.Count(ItemId.Cord) == 1 && pack.Count(ItemId.Fiber) == 2 && pack.Count(ItemId.Stick) == 1
                    && record.inventory.Where(s => s.item == ItemId.Cord).Sum(s => s.count) == 1,
                    "Repeated delivery neither duplicates the product nor overwrites an unrelated pickup.");
                Debug.Log("[Primal] Crafting replication checks passed.");
            }
            finally
            {
                SaveSystem.Current = oldSave;
                for (int i = objects.Count - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(objects[i]);
                typeof(NetworkLobbyService).GetProperty("Instance").SetValue(null, oldLobby);
            }
        }

        [MenuItem("PRIMAL/Validate Pickup Replication")]
        public static void ValidatePickupReplication()
        {
            var objects = new List<GameObject>();
            var previous = NetworkLobbyService.Instance;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
            void Set(object target, string name, object value) => target.GetType().GetField(name, flags).SetValue(target, value);
            void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, flags).Invoke(target, args);
            void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
            try
            {
                var lobby = Make("Pickup protocol check").AddComponent<LoopbackLobby>(); lobby.me = "guest";
                var source = Make("Pickup source").AddComponent<PlayerMotor>();
                var body = source.gameObject.AddComponent<CharacterPresentation>();
                var health = source.GetComponent<AnatomicalHealth>(); health.ResetHealth();
                var sender = Make("Pickup sender").AddComponent<SharedWorld>();
                Set(sender, "net", lobby); Set(sender, "party", new[] { "host", "guest" });
                var remote = Make("Pickup proxy").AddComponent<PlayerMotor>();
                var remoteBody = remote.gameObject.AddComponent<CharacterPresentation>();
                var remoteHealth = remote.GetComponent<AnatomicalHealth>(); remoteHealth.hasStateAuthority = false;
                var receiver = Make("Pickup receiver").AddComponent<SharedWorld>();
                Set(receiver, "net", lobby); Set(receiver, "host", true);
                var peerType = typeof(SharedWorld).GetNestedType("Peer", System.Reflection.BindingFlags.NonPublic);
                var peer = Activator.CreateInstance(peerType, true);
                peerType.GetField("motor").SetValue(peer, remote);
                peerType.GetField("body").SetValue(peer, remoteBody);
                peerType.GetField("health").SetValue(peer, remoteHealth);
                var peers = (System.Collections.IDictionary)typeof(SharedWorld).GetField("peers", flags).GetValue(receiver);
                peers.Add("guest", peer); peers.Add("observer", peer);
                void Receive(byte[] packet)
                {
                    using var reader = new BinaryReader(new MemoryStream(packet)); reader.ReadByte();
                    Call(receiver, "ReadState", "guest", reader);
                }
                Vector3 point = source.transform.position + new Vector3(.4f, .1f, .5f);
                body.Gather(point, true); Call(sender, "SendBody", source, "guest");
                var sent = lobby.sent.Last().data; Receive(sent);
                Require(remoteBody.Gathering && remoteBody.GatherPoint == point, "Pickup reach point must survive the guest-to-host state packet");
                Require(remoteBody.PickingUp, "Single pickup motion survives replication");
                Require(lobby.sent.Last().to == "observer", "The host must relay pickup state to the other guests");
                Require(lobby.sent.Last().data.SequenceEqual(sent), "The relay must preserve pickup state");
                Set(body, "lastGather", Time.time - 1); Call(sender, "SendBody", source, "guest");
                Set(remoteBody, "lastGather", Time.time - 1); Receive(lobby.sent.Last().data);
                Require(!remoteBody.Gathering, "Idle state must not restart the pickup animation");
                body.Gather(point); Call(sender, "SendBody", source, "guest");
                // an old packet ends where the pickup part begins: at the flag just before the reach point
                var full = lobby.sent.Last().data;
                var reach = new[] { point.x, point.y, point.z }.SelectMany(BitConverter.GetBytes).ToArray();
                int flag = Enumerable.Range(0, full.Length - reach.Length).Last(i => full.Skip(i).Take(reach.Length).SequenceEqual(reach)) - 1;
                Receive(full.Take(flag).ToArray());
                Require(!remoteBody.Gathering, "State without the optional pickup extension remains readable");
                body.Held = ItemId.Log; Call(sender, "SendBody", source, "guest"); Receive(lobby.sent.Last().data);
                Require(remoteBody.Held == ItemId.Log, "A carried log survives the shared body state packet");
                body.Held = ItemId.None; Call(sender, "SendBody", source, "guest"); Receive(lobby.sent.Last().data);
                Require(remoteBody.Held == ItemId.None, "Putting a log down clears the remote carried item");
                Debug.Log("[Primal] Pickup replication checks PASSED (8 assertions).");
            }
            finally
            {
                for (int i = objects.Count - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(objects[i]);
                typeof(NetworkLobbyService).GetProperty("Instance").SetValue(null, previous);
            }
        }

        [MenuItem("PRIMAL/Verify Shared World (in-process)")]
        public static void Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Run in Play mode.");
            var go = new GameObject("Shared World Verification");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<SharedWorldVerificationRunner>();
        }
    }

    /// <summary>A lobby whose "network" is a direct call, so both ends of the protocol run without Steam.</summary>
    public sealed class LoopbackLobby : NetworkLobbyService
    {
        public string me;
        public bool lost;
        public readonly List<LobbyMember> roster = new List<LobbyMember>();
        public readonly List<(string to, byte[] data)> sent = new List<(string, byte[])>();
        public LoopbackLobby peer;
        public SaveData accepted, entered;
        public override IReadOnlyList<LobbyMember> Members => roster;
        public override string LocalId => me;
        public override string LeaderId => "host";
        public override void Invite() { }
        public override void Remove(string id) { }
        public override void SetAppearance(CharacterKind character) { }
        public override void SetReady(bool ready) { }
        protected override void OpenSession() { }
        protected override void CloseSession() { }
        protected override void Transmit(string to, byte[] data, bool reliable)
        {
            sent.Add((to, data));
            if (!lost && peer && peer.me == to) peer.Deliver(me, data);
        }
        protected override void HandoffAccepted(SaveData save) => accepted = save;
        protected override void Enter(SaveData save) => entered = save;
        public void Deliver(string from, byte[] data) => Receive(from, data);
        public void Tick() => base.Update();
        // driven by the test, so queued menu actions never touch the real menu
        protected override void Update() { }
    }

    public sealed class SharedWorldVerificationRunner : MonoBehaviour
    {
        int checks, failures, earlyId = -1;
        byte[] bushUpdate, forageDrop, mushroomUse;
        ItemStack returningMushroom;
        readonly List<byte[]> mushroomCells = new List<byte[]>();
        readonly List<byte[]> farmPages = new List<byte[]>(); int farmSoil, farmCrops;
        int bushId, bushBerries, forageDropId;
        readonly List<SaveData> created = new List<SaveData>();
        readonly List<GameObject> services = new List<GameObject>();
        void Check(bool condition, string message)
        {
            checks++;
            Directory.CreateDirectory("Temp/PrimalValidation/Networking");
            File.AppendAllText("Temp/PrimalValidation/Networking/results.txt",(condition?"PASS ":"FAIL ")+message+"\n");
            if (condition) return;
            failures++; Debug.LogError("[Shared world verification] " + message);
        }

        LoopbackLobby Service(string id)
        {
            var go = new GameObject("Loopback " + id); DontDestroyOnLoad(go); services.Add(go);
            var s = go.AddComponent<LoopbackLobby>(); s.me = id;
            s.roster.Add(new LobbyMember { id = "host", username = "Host", character = CharacterKind.Caveman });
            s.roster.Add(new LobbyMember { id = "guest", username = "Guest", character = CharacterKind.Cavewoman, ready = true });
            return s;
        }

        /// <summary>Runs the full handoff; leaves both ends launched into the same world.</summary>
        (LoopbackLobby host, LoopbackLobby guest, SaveData save) Handoff()
        {
            var save = SaveSystem.Create("Shared check", "7", 1); created.Add(save);
            save.Remember("local", "You", CharacterKind.Caveman);
            save.Remember("guest", "Guest", CharacterKind.Cavewoman);
            var stored = save.Find("guest"); stored.hunger = .5f; stored.inventory = new[] { new ItemStack { item = ItemId.Flint, count = 3 }, returningMushroom };
            var host = Service("host"); var guest = Service("guest"); host.peer = guest; guest.peer = host;
            host.World = save;
            Check(save.Find("local") == null && save.Find("host") != null, "The \"local\" survivor becomes the host's id");
            guest.Send("host", NetworkLobbyService.Hello);
            Check(guest.World != null && guest.World.remote && guest.World.id == save.id && guest.World.Find("host") != null, "A guest receives the host's world and survivors");

            guest.lost = true; // the guest's acknowledgement never arrives
            Check(!host.PrepareWorld(save, out var error) && error != null && host.accepted == null, "No start without an acknowledgement");
            Check(!host.PrepareWorld(save, out _), "Pressing start again does not skip the acknowledgement");
            var offer = host.sent.Last(m => m.data[0] == NetworkLobbyService.Offer).data;
            guest.lost = false; guest.Deliver("host", offer);
            Check(host.accepted == save && host.PrepareWorld(save, out _), "The host may start once the guest acknowledged");
            Check(guest.entered == null, "Guests wait for the host to commit");
            SaveSystem.Current = save; host.Tick();
            Check(guest.entered != null && guest.Party != null && guest.Party.SequenceEqual(new[] { "host", "guest" }), "Guests launch with the host's slot order");
            Check(guest.entered != null && guest.entered.character == CharacterKind.Cavewoman && Mathf.Approximately(guest.entered.hunger, .5f) && guest.entered.inventory?.Length == Inventory.Size && guest.entered.inventory[0].item == ItemId.Flint && CharacterOutfit.Of(guest.entered.inventory) == CharacterOutfit.For(CharacterKind.Cavewoman), "A returning guest recovers character, hunger and inventory");
            return (host, guest, save);
        }

        IEnumerator LoadGame()
        {
            SceneManager.LoadScene("Game");
            yield return null;
            // a large world takes as long as it takes
            for (float until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until && !(FindObjectOfType<GameplaySession>() is GameplaySession s && s.Players.Count == 2);) yield return null;
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory("Temp/PrimalValidation/Networking");File.WriteAllText("Temp/PrimalValidation/Networking/results.txt","");
            Application.runInBackground = true;
            var previous = SaveSystem.Current;

            // ---------------- hosting
            var (host, guest, save) = Handoff();
            guest.peer = null; host.peer = null; // from here the test plays the other machine
            guest.gameObject.SetActive(false); host.sent.Clear();
            // the service created last owns Instance; the host must be the one gameplay finds
            typeof(NetworkLobbyService).GetProperty("Instance").SetValue(null, host);
            yield return LoadGame();
            var session = FindObjectOfType<GameplaySession>();
            Check(session && session.Players.Count == 2, "The host spawns everyone");
            // the guest's copy of a new world is older than its camp
            var camp = host.sent.Where(m => m.to == "guest" && (m.data[0] == NetworkLobbyService.BuildState || m.data[0] == NetworkLobbyService.ItemSpawn)).Select(m => m.data).ToList();
            int built = BuildingWorld.Instance ? BuildingWorld.Instance.pieces.Count : 0, loose = session ? session.ResourceNodes.CaptureLoose().Count : 0;
            Check(built > 0 && camp.Count(d => d[0] == NetworkLobbyService.BuildState) >= built && camp.Count(d => d[0] == NetworkLobbyService.ItemSpawn) == loose, $"The host shares a new world's camp: {built} pieces, {loose} stacks, {camp.Count} messages");
            if (session && session.Players.Count == 2)
            {
                var mine = session.Players[0]; var theirs = session.Players[1];
                Check(!theirs.GetComponent<LocalPlayerInput>().isLocalPlayer && !theirs.GetComponent<AnatomicalHealth>().hasStateAuthority, "The guest is a remote proxy on the host");
                var mineInventory = mine.GetComponent<Inventory>();
                int legs = Inventory.Carry + (int)Wear.Legs - 1;
                Check(mineInventory.Move(legs, 0), "The host can remove the loincloth");
                host.Tick(); yield return NextState(host);
                var state = host.sent.LastOrDefault(m => m.data[0] == NetworkLobbyService.State).data;
                Check(state != null, "The host sends its player state");
                if (state != null)
                {
                    host.Deliver("guest", state); // the host's own pose, arriving as the guest's
                    yield return new WaitForSecondsRealtime(.5f);
                    using var pose = new BinaryReader(new MemoryStream(state)); pose.ReadByte(); pose.ReadString(); // message type and player id
                    var sent = new Vector3(pose.ReadSingle(), pose.ReadSingle(), pose.ReadSingle()); // the host itself is pushed aside by a guest in the same spot
                    Check(Vector3.Distance(sent, theirs.transform.position) < .1f, "A remote player follows received state");
                    var remoteBody = theirs.GetComponentInChildren<CharacterPresentation>();
                    // a garment that was never shown has no object
                    bool Shown(Outfit piece) { var cloth = remoteBody.Body.transform.Find(piece.ToString()); return cloth && cloth.gameObject.activeSelf; }
                    Check(remoteBody.Worn == Outfit.None && !Shown(Outfit.Loincloth) && !Shown(Outfit.HideDress), "Received clothing state removes the remote loincloth and dress");
                    Check(mineInventory.Move(0, legs), "The host can re-equip the loincloth");
                }
                yield return CheckWeaponNetworking(host,mine,theirs);
                var field = session.ResourceNodes;
                var bush = field.sources.Where(s => s.IsBush && s.bush.berries > 0)
                    .OrderBy(s => (s.position - mine.transform.position).sqrMagnitude).First();
                bushId = bush.id;
                field.UseBush(bush, false);
                bushBerries = bush.bush.berries;
                bushUpdate = host.sent.Last(m => m.data[0] == NetworkLobbyService.BushState).data;
                var pickup = field.sources.Where(s => s.stack.mushroom != null && s.id == s.stack.mushroom.patch)
                    .OrderBy(s => (s.position - mine.transform.position).sqrMagnitude).First();
                var strain = pickup.stack.mushroom;
                var siblings = field.sources.Where(s => s.stack.mushroom?.id == strain.id).ToArray();
                Check(siblings.Length >= 2 && siblings.All(s => s.stack.mushroom == strain &&
                    s.visual.GetComponent<Renderer>().sharedMaterial == pickup.visual.GetComponent<Renderer>().sharedMaterial),
                    "Individually harvestable mushrooms in a patch share the same host record and material");
                var terrain = Terrain.activeTerrain;
                int across = Mathf.CeilToInt(terrain.terrainData.size.x / WorldScatter.Chunk);
                int Cell(Vector3 at)
                {
                    var delta = at - terrain.transform.position;
                    return Mathf.FloorToInt(delta.z / WorldScatter.Chunk) * across + Mathf.FloorToInt(delta.x / WorldScatter.Chunk);
                }
                foreach (int key in field.sources.Where(s => s.stack.mushroom != null && s.id == s.stack.mushroom.patch)
                    .Select(s => Cell(s.position)).Distinct())
                    host.Deliver("guest", Message(NetworkLobbyService.MushroomCellRequest, w => w.Write(key)));
                mushroomCells.AddRange(host.sent.Where(m => m.data[0] == NetworkLobbyService.MushroomCellState).Select(m => m.data));
                Check(mushroomCells.Count > 0, "The host sends authoritative strain snapshots for requested nearby cells");
                theirs.Teleport(pickup.position + Vector3.up * .1f, Quaternion.identity);
                // a state packet moves the proxy back unless the host validates against the received pose
                mine.Teleport(pickup.position + Vector3.up * .1f, Quaternion.identity);
                yield return NextState(host); // also with empty hands again: the host refuses a full one
                host.Deliver("guest", Relabel(host.sent.Last(m => m.data[0] == NetworkLobbyService.State).data));
                host.sent.Clear();
                int pickupId = earlyId = pickup.id, before = field.sources.Count;
                host.Deliver("guest", Message(NetworkLobbyService.Use, w => w.Write(pickupId)));
                Check(field.sources.Count == before - 1 && field.Get(pickupId) == null, "The host applies a guest's gather");
                mushroomUse = host.sent.FirstOrDefault(m => m.to == "guest" && IsUseReward(m.data, pickupId)).data;
                Check(mushroomUse != null, "The host grants the mushroom reward to that guest");
                if (mushroomUse != null)
                {
                    mushroomUse = (byte[])mushroomUse.Clone();
                    mushroomUse[1 + sizeof(int) + 3 * sizeof(float)] = 0; // reconnect replay carries the mutation without granting a second stack
                }
                host.Deliver("guest", Message(NetworkLobbyService.Use, w => w.Write(pickupId)));
                Check(field.sources.Count == before - 1, "A taken pickup cannot be taken twice");
                host.Deliver("guest", Message(NetworkLobbyService.ItemDrop, w =>
                {
                    w.Write(1u); // the guest's first sequenced resource action
                    w.Write(JsonUtility.ToJson(pickup.stack));
                    w.Write(pickup.position.x); w.Write(pickup.position.y); w.Write(pickup.position.z); w.Write(0f);
                }));
                forageDropId = field.CaptureLoose().Last(s => s.stack.mushroom?.id == strain.id).id;
                forageDrop = host.sent.Last(m => m.data[0] == NetworkLobbyService.ItemSpawn).data;
                var self = new Survivor { hunger = .25f, thirst = 7, inventory = new[] { new ItemStack { item = ItemId.Wood, count = 9 }, pickup.stack } };
                host.Deliver("guest", Message(NetworkLobbyService.Self, w => w.Write(JsonUtility.ToJson(self))));
                session.SaveWorld();
                var world = SaveSystem.ListSaves().First(s => s.id == save.id);
                Check(world.gatheredPlants.Any(p => p.item == ItemId.Mushroom)
                    && world.loose.Any(s => s.id == forageDropId && s.stack.mushroom?.id == strain.id)
                    && world.mushroomStrains.Any(s => s.id == strain.id && JsonUtility.ToJson(s) == JsonUtility.ToJson(strain))
                    && world.bushes.Any(b => b.id == bushId && b.berries == bushBerries), "Disk reload keeps the harvested site, patch definition, dropped strain and berry count");
                var written = world.Find("guest");
                returningMushroom = written.inventory[1];
                Check(returningMushroom.mushroom?.id == strain.id, "The host saves the guest's canonical mushroom strain");
                Check(Mathf.Approximately(written.hunger, .25f) && written.thirst == 1 && written.inventory[0].count == 9, "The host saves the guest's clamped progress");
                var returning = NetworkLobbyService.GuestView(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)), "guest");
                returning.Dress();
                Check(CharacterOutfit.Of(returning.inventory) == Outfit.None && returning.granted == (int)CharacterOutfit.For(CharacterKind.Cavewoman), "A returning guest stays undressed without duplicate grants");
                host.Deliver("stranger", Message(NetworkLobbyService.Self, w => w.Write(JsonUtility.ToJson(new Survivor()))));
                Check(Mathf.Approximately(save.Find("guest").hunger, .25f), "Messages from outside the party are ignored");
                yield return CheckMushroomNetworking(host, mine, theirs, save, strain, session);
                yield return CheckFarmNetworking(host, mine, session);
                host.roster.RemoveAt(1); yield return null; yield return null;
                Check(session.Players.Count == 1, "A departed guest is removed");

                SaveSystem.Current = world;
                var sibling = siblings.FirstOrDefault(s => s.id != pickupId);
                SceneManager.LoadScene("Game");
                yield return null;
                var reloaded = FindObjectOfType<GameplaySession>();
                while (reloaded && !reloaded.Ready) yield return null;
                var growth = reloaded && sibling != null ? reloaded.ResourceNodes.Get(sibling.id) : null;
                Check(reloaded && reloaded.ResourceNodes.Get(pickupId) == null
                    && growth != null && JsonUtility.ToJson(growth.stack.mushroom) == JsonUtility.ToJson(strain)
                    && reloaded.ResourceNodes.Get(forageDropId)?.stack.mushroom?.id == strain.id,
                    "Reloading the saved world restores the patch strain and its loose drop, while the harvested mushroom stays gone");
            }
            SceneManager.LoadScene(0); yield return new WaitForSecondsRealtime(1);
            Clear();

            // ---------------- joining
            var joined = Handoff();
            var client = joined.guest; client.peer = null; joined.host.gameObject.SetActive(false); client.sent.Clear();
            File.Delete(Path.Combine(SaveSystem.Folder, joined.save.id + ".json")); // anything there now was written by the guest
            typeof(NetworkLobbyService).GetProperty("Instance").SetValue(null, client);
            SaveSystem.Current = client.entered;
            // The guest reconnects with its saved pack. Resource packets can arrive before the cell's strains.
            if (mushroomUse != null) client.Deliver("host", mushroomUse);
            yield return LoadGame();
            session = FindObjectOfType<GameplaySession>();
            Check(session && session.Players.Count == 2 && session.Players[1].GetComponent<LocalPlayerInput>().isLocalPlayer, "The guest controls slot 1");
            if (session && session.Players.Count == 2)
            {
                var player = session.Players[1];
                var inventory = player.GetComponent<Inventory>();
                Check(inventory.Count(ItemId.Flint) == 3, "The guest's saved inventory is loaded");
                var field = session.ResourceNodes;
                Check(inventory.slots.Any(s => s.mushroom?.id == returningMushroom.mushroom?.id && s.mushroom != null),
                    "A returning guest loads the saved mushroom stack");
                Check(!field.sources.Any(s => s.stack.mushroom != null), "Guests wait for the host's mushroom cell snapshots");
                foreach (var data in mushroomCells) client.Deliver("host", data);
                yield return null;
                Check(BuildingWorld.Instance.pieces.Count == 0 && field.CaptureLoose().Count == 0, "A guest lays out no camp of its own");
                foreach (var message in camp) client.Deliver("host", message);
                yield return null;
                Check(BuildingWorld.Instance.pieces.Count == built && BuildingWorld.Instance.pieces.Values.All(p => p.Complete) && field.CaptureLoose().Count == loose, "The guest sees the host's camp and supplies");
                Check(field.Request != null, "A guest asks the host for resources");
                foreach (var data in farmPages) client.Deliver("host", data);
                Check(farmPages.Count > 0 && session.Farm.soil.Count == farmSoil && session.Farm.crops.Count == farmCrops && farmCrops > 0, "A guest mirrors the host's fields");
                client.sent.Clear(); session.Farm.Submit(new FarmOp { kind = FarmOpKind.Clear, id = session.Farm.crops.Keys.FirstOrDefault() }, player.transform.position);
                Check(client.sent.Any(m => m.to == "host" && m.data[0] == NetworkLobbyService.FarmUse) && session.Farm.crops.Count == farmCrops, "A guest's farm work is a request to the host");
                Check(earlyId >= 0 && field.Get(earlyId) == null, "Changes made while loading are applied");
                if (forageDrop != null)
                {
                    client.Deliver("host", forageDrop);
                    var drop = field.Get(forageDropId);
                    Check(drop != null && drop.stack.count == 1 && JsonUtility.ToJson(drop.stack.mushroom) == JsonUtility.ToJson(returningMushroom.mushroom)
                        && drop.visual.GetComponent<Renderer>().sharedMaterial == ItemModels.HeldMaterial(returningMushroom),
                        "A networked mushroom drop retains host properties and appearance");
                    var sibling = field.sources.FirstOrDefault(s => s.stack.mushroom?.id == returningMushroom.mushroom?.id && s.id != forageDropId);
                    Check(sibling != null && JsonUtility.ToJson(sibling.stack.mushroom) == JsonUtility.ToJson(returningMushroom.mushroom),
                        "The guest's streamed patch matches the host's saved strain");
                }
                if (bushUpdate != null)
                {
                    client.Deliver("host", bushUpdate);
                    var live = field.Get(bushId);
                    var rebound = live == null ? null : field.BushSource(live.position, live.radius / .7f, live.berryBush, live.visual);
                    if (rebound != null) rebound.id = bushId;
                    Check(rebound != null && field.InitBush(rebound) && rebound.bush.hasPosition && rebound.bush.berries == bushBerries,
                        "Guest retains the host berry count when a bush is rebound");
                }
                var pickup = field.sources.First(s => s.stack.mushroom != null && s.visual.name == "Mushroom");
                int id = pickup.id, had = inventory.Count(pickup.item); var item = pickup.item;
                field.Request(pickup, default, 1);
                Check(client.sent.Any(m => m.to == "host" && m.data[0] == NetworkLobbyService.Use) && field.Get(id) != null, "Nothing changes before the host answers");
                client.Deliver("host", Message(NetworkLobbyService.Used, w => { w.Write(id); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(true); }));
                Check(field.Get(id) == null && inventory.Count(item) == had + 1, "The host's answer removes the source and pays out");
                yield return new WaitForSecondsRealtime(.3f); client.Tick(); yield return null;
                session.MarkDirty(); session.SaveWorld();
                Check(!File.Exists(Path.Combine(SaveSystem.Folder, joined.save.id + ".json")), "A guest never writes the host's world");
            }
            SceneManager.LoadScene(0); yield return new WaitForSecondsRealtime(1);
            Clear();
            SaveSystem.Current = previous;
            Debug.Log($"[Shared world verification] {checks} checks; failures: {failures}");
            File.AppendAllText("Temp/PrimalValidation/Networking/results.txt",$"DONE {checks} checks; failures: {failures}\n");
            Destroy(gameObject);
        }

        void Clear()
        {
            foreach (var s in services) Destroy(s);
            services.Clear();
            foreach (var s in created) SaveSystem.Delete(s);
            Check(!created.Any(s => Directory.GetFiles(SaveSystem.Folder, s.id + "*").Length > 0), "Deleting a world leaves none of its files behind");
            created.Clear();
        }

        /// <summary>Mushroom effects cross the network as levels and events; hallucinations stay with the eater; a guest's meal
        /// is recorded by the host, seen by survivors nearby, and its name request goes through the host.</summary>
        IEnumerator CheckMushroomNetworking(LoopbackLobby host, PlayerMotor mine, PlayerMotor theirs, SaveData save, MushroomStrain strain, GameplaySession session)
        {
            var doses = mine.GetComponent<PlayerSurvival>().MushroomDoses;
            var proxy = theirs.GetComponent<MushroomEffects>();
            Check(proxy, "Every survivor body carries mushroom effects");
            if (!proxy) yield break;
            void Give(MushroomProperty p, float level, float age) => doses.Record(new MushroomDose
            {
                property = p, potency = level * MushroomProperties.Scale(p), duration = 300,
                accumulation = MushroomAccumulation.AddWithinDuration
            }, Time.timeAsDouble - age);

            var head = theirs.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
            Vector3 restingHead = head.localScale;
            Give(MushroomProperty.Balloonhead, .7f, 6);
            host.sent.Clear();
            yield return new WaitForSecondsRealtime(.4f);
            var developing = host.sent.LastOrDefault(m => m.data[0] == NetworkLobbyService.State).data;
            Check(developing != null, "The host sends a developing mushroom reaction");
            if (developing == null) yield break;
            host.Deliver("guest", Relabel(developing));
            yield return new WaitForSecondsRealtime(.6f);
            float early = proxy.Level(MushroomProperty.Balloonhead);
            Check(early > 0 && early < .4f, "A remote mushroom reaction is visible before its peak");

            doses.Clear();
            Give(MushroomProperty.Balloonhead, .7f, 24);
            Give(MushroomProperty.Schizophrenic, 1, 24);
            Give(MushroomProperty.Gassy, 1, 12);
            host.sent.Clear();
            yield return new WaitForSecondsRealtime(.4f);
            var peak = host.sent.LastOrDefault(m => m.data[0] == NetworkLobbyService.State).data;
            Check(peak != null, "The host sends the peak reaction");
            if (peak == null) yield break;
            doses.Clear();
            yield return new WaitForSecondsRealtime(2.6f);
            host.Deliver("guest", Relabel(peak));
            yield return new WaitForSecondsRealtime(.65f);
            Check(proxy.Level(MushroomProperty.Balloonhead) > .6f && head.localScale.x > 1.5f * restingHead.x,
                $"The peer interpolates up to the developed head size ({proxy.Level(MushroomProperty.Balloonhead):F2})");
            Check(proxy.Level(MushroomProperty.Schizophrenic) == 0 && !FindObjectsOfType<GameObject>().Any(g => g.name.StartsWith("Apparition")),
                "Another survivor's hallucinations are not drawn here");

            // the guest eats; the host records it and, standing close, sees it
            var record = save.Find("guest"); var watcher = mine.GetComponent<PlayerKnowledge>();
            theirs.Teleport(mine.transform.position + mine.transform.right * 2, Quaternion.identity);
            host.Deliver("guest", Relabel(host.sent.Last(m => m.data[0] == NetworkLobbyService.State).data));
            yield return new WaitForSecondsRealtime(.3f);
            host.sent.Clear();
            host.Deliver("guest", Message(NetworkLobbyService.MushroomEaten, w => { w.Write(900001u); w.Write(JsonUtility.ToJson(strain)); }));
            var evidence = MushroomResearch.Evidence(record?.knowledge, strain.id);
            Check(evidence != null && evidence.consumedPersonally && evidence.experiences.Count == 1, "The host records a guest's meal in the guest's research");
            Check(host.sent.Any(m => m.to == "guest" && m.data[0] == NetworkLobbyService.KnowledgeSync), "The guest is sent its updated research");
            Check(MushroomResearch.Evidence(watcher.State, strain.id)?.observedAnotherSurvivor == true, "A survivor nearby records watching the guest eat");
            host.Deliver("guest", Message(NetworkLobbyService.MushroomEaten, w => { w.Write(900001u); w.Write(JsonUtility.ToJson(strain)); }));
            Check(MushroomResearch.Evidence(record.knowledge, strain.id).experiences.Count == 1, "A replayed meal request is ignored");
            host.Deliver("guest", Message(NetworkLobbyService.MushroomName, w => { w.Write(900002u); w.Write(strain.id); w.Write("Guest cap"); }));
            Check(string.IsNullOrEmpty(evidence.customName), "A strain the guest never examined cannot be named");
            evidence.examinedExterior = true;
            host.Deliver("guest", Message(NetworkLobbyService.MushroomName, w => { w.Write(900003u); w.Write(strain.id); w.Write("Guest cap"); }));
            Check(evidence.customName == "Guest cap" && MushroomResearch.DisplayName(record.knowledge, strain) == "Guest cap", "The host names the strain for the guest");
            session.SaveWorld();
            var stored = SaveSystem.ListSaves().First(s => s.id == save.id).Find("guest");
            Check(MushroomResearch.Evidence(stored?.knowledge, strain.id)?.customName == "Guest cap", "The guest's mushroom research and name are saved by the host for reconnects");
            watcher.State.mushroomEvidence.Clear(); record.knowledge.mushroomEvidence.Clear();
        }

        IEnumerator CheckWeaponNetworking(LoopbackLobby host,PlayerMotor mine,PlayerMotor theirs)
        {
            var inventory=mine.GetComponent<Inventory>();var saved=(ItemStack[])inventory.slots.Clone();
            var slots=(ItemStack[])saved.Clone();slots[FindObjectOfType<GameplayHud>().SelectedSlot]=new ItemStack{item=ItemId.Spear,count=1};inventory.Load(slots);
            var source=mine.GetComponentInChildren<CharacterPresentation>();var remote=theirs.GetComponentInChildren<CharacterPresentation>();
            var health=mine.GetComponent<AnatomicalHealth>();health.RecordContact(0,new Vector3(.2f,.3f,.5f),0,5);
            yield return new WaitForSecondsRealtime(2);
            host.Tick();yield return new WaitForSecondsRealtime(.15f);
            var weaponState=host.sent.Last(m=>m.data[0]==NetworkLobbyService.State).data;
            host.Deliver("guest",weaponState);
            yield return new WaitForSecondsRealtime(.2f);
            Check(source.HeldModel&&remote.HeldModel&&remote.Held==ItemId.Spear,"A remote player holds the weapon the state packet names (its swing clip poses it)");
            Check(theirs.GetComponent<AnatomicalHealth>().Marks.Count==health.Marks.Count,"Localized contact wounds survive the state packet round trip");
            var hands=mine.GetComponent<PlayerInteraction>();Vector3 origin=mine.transform.position+Vector3.up*1.3f;
            hands.Shot?.Invoke(9876,origin,Vector3.forward,20,ArrowShot.Speed);
            var shot=host.sent.Last(m=>m.data[0]==NetworkLobbyService.Shot).data;host.Deliver("guest",shot);
            yield return null;
            Check(FindObjectsOfType<ArrowShot>().Any(a=>a.Id==9876),"Bow release packet creates the other player's visual arrow");
            remote.Held=ItemId.Slingshot;hands.Shot?.Invoke(9877,origin,Vector3.forward,20,ArrowShot.FullSpeed(ItemId.Stone));
            host.Deliver("guest",host.sent.Last(m=>m.data[0]==NetworkLobbyService.Shot).data);
            Check(FindObjectsOfType<ArrowShot>().Any(a=>a.Id==9877&&a.name=="Stone in flight"),"A slingshot's release packet shows a stone, not an arrow");remote.Held=ItemId.Spear;
            hands.ExtractedArrow?.Invoke(9876);
            host.Deliver("guest",host.sent.Last(m=>m.data[0]==NetworkLobbyService.ArrowRemoved).data);
            yield return null;
            Check(!FindObjectsOfType<ArrowShot>().Any(a=>a.Id==9876),"Extraction packet removes the matching remote arrow");
            theirs.Teleport(mine.transform.position + Vector3.forward * .6f, mine.transform.rotation);
            host.Deliver("guest", Message(NetworkLobbyService.Hit, w =>
            {
                w.Write("host"); w.Write((byte)BodyPart.Torso); w.Write(5f); w.Write((byte)ItemId.BoneKnife);
                w.Write(0f); w.Write(1.2f); w.Write(0f); w.Write(true);
                w.Write(0f); w.Write(0f); w.Write(0f); // impact impulse
                w.Write(.04f); w.Write(""); w.Write(false); // depth, attacker placeholder, thrown
            }));
            Check(health.Stabs.Count>0,"Piercing contact classification survives host dispatch to the victim owner");
            health.ResetHealth();
            health.Cut(BodyPart.LeftArm, 12);
            health.BreakBone(BodyPart.LeftLeg, .4f);
            health.Infect(BodyPart.RightLeg, .4f);
            health.Infect(BodyPart.Torso, .4f);
            health.Treat(BodyPart.LeftArm, ItemId.WoolBandage);
            health.Treat(BodyPart.LeftLeg, ItemId.Splint);
            health.Treat(BodyPart.RightLeg, ItemId.FungusSalve);
            health.Treat(BodyPart.Torso, ItemId.HerbPoultice);
            slots[FindObjectOfType<GameplayHud>().SelectedSlot] = new ItemStack { item = ItemId.MushroomChandelier, count = 1 };
            inventory.Load(slots);
            yield return NextState(host);
            host.Deliver("guest", host.sent.Last(m => m.data[0] == NetworkLobbyService.State).data);
            yield return new WaitForSecondsRealtime(.2f);
            Check(remote.Held == ItemId.MushroomChandelier && remote.HeldModel
                && remote.HeldModel.GetComponent<Renderer>().sharedMaterial == ItemModels.HeldMaterial(remote.Held),
                "A remote survivor holds the same mushroom species and material");
            var mirrored = theirs.GetComponent<AnatomicalHealth>();
            Check(mirrored.BandageItem(BodyPart.LeftArm) == ItemId.WoolBandage && mirrored.Splinted(BodyPart.LeftLeg)
                && mirrored.MedicineItem(BodyPart.RightLeg) == ItemId.FungusSalve && mirrored.MedicineItem(BodyPart.Torso) == ItemId.HerbPoultice,
                "A remote survivor retains the wool bandage, splint and both active treatments");
            health.ResetHealth();
            inventory.Load(saved);
        }

        /// <summary>A guest's hoe, seed and harvest arrive as packets; replays and empty hands change nothing.</summary>
        IEnumerator CheckFarmNetworking(LoopbackLobby host, PlayerMotor mine, GameplaySession session)
        {
            var farm = session.Farm; Vector2Int cell = default; bool found = false;
            for (int ring = 0; ring < 80 && !found; ring++) for (int k = 0; k < 8 && !found; k++)
                found = farm.CanTill(cell = FarmWorld.CellOf(mine.transform.position + Quaternion.Euler(0, k * 45, 0) * Vector3.forward * ring * 3), out _);
            Check(found, "Open ground for the guest's field"); if (!found) yield break;
            var at = farm.Centre(cell); var pack = mine.GetComponent<Inventory>(); var hud = FindObjectOfType<GameplayHud>(); int slot = hud.SelectedSlot; var kept = pack.slots[slot];
            uint action = 1000000; // past every number the checks above used
            byte[] Ask(FarmOp op) => Message(NetworkLobbyService.FarmUse, w => { w.Write(++action); w.Write(JsonUtility.ToJson(op)); });
            IEnumerator Pose(ItemId held)
            {
                hud.SelectSlot(slot); pack.slots[slot] = held == ItemId.None ? default : new ItemStack { item = held, count = 1 }; pack.Touch(); mine.Teleport(at + new Vector3(0, .1f, -1), Quaternion.identity);
                yield return new WaitForSecondsRealtime(.5f); host.Deliver("guest", Relabel(host.sent.Last(m => m.data[0] == NetworkLobbyService.State).data)); yield return new WaitForSecondsRealtime(.2f);
            }
            var till = new FarmOp { kind = FarmOpKind.Till, position = at, tool = ItemId.StoneHoe }; int soil = farm.soil.Count;
            yield return Pose(ItemId.None); host.Deliver("guest", Ask(till)); Check(farm.soil.Count == soil, "The host does not take a guest's word for the hoe");
            yield return Pose(ItemId.StoneHoe); host.sent.Clear(); var packet = Ask(till); host.Deliver("guest", packet); host.Deliver("guest", packet); Check(farm.soil.Count == soil + 1, $"The host cultivates for a guest who holds a hoe (sees {session.Players[1].GetComponentInChildren<CharacterPresentation>().Held})");
            yield return new WaitForSecondsRealtime(.3f); Check(host.sent.Any(m => m.to == "guest" && m.data[0] == NetworkLobbyService.FarmState), "The change is sent to the party");
            var spot = FarmWorld.Row(at + new Vector3(-.1f, 0, 0)); host.Deliver("guest", Ask(new FarmOp { kind = FarmOpKind.Plant, crop = CropKind.Wheat, position = spot }));
            var crop = farm.Around(spot, .1f).FirstOrDefault(); Check(crop != null, "A guest's seed is planted");
            if (crop != null)
            {
                crop.growth = 1.1f; host.sent.Clear(); var harvest = new FarmOp { kind = FarmOpKind.Harvest, id = crop.id, position = spot };
                host.Deliver("guest", Ask(harvest)); int paid = host.sent.Count(m => m.data[0] == NetworkLobbyService.FoodGive); host.Deliver("guest", Ask(harvest));
                Check(paid == 2 && host.sent.Count(m => m.data[0] == NetworkLobbyService.FoodGive) == 2 && host.sent.Where(m => m.data[0] == NetworkLobbyService.FoodGive).All(m => m.to == "guest"), $"Two requests for one plant pay once ({paid} stacks)");
                host.Deliver("guest", Ask(new FarmOp { kind = FarmOpKind.Plant, crop = CropKind.Potato, position = spot }));
            }
            foreach (var page in farm.Snapshot()) farmPages.Add(Message(NetworkLobbyService.FarmState, page));
            farmSoil = farm.soil.Count; farmCrops = farm.crops.Count;
            pack.slots[slot] = kept; pack.Touch();
        }

        static byte[] Message(byte type, Action<BinaryWriter> write)
        {
            var stream = new MemoryStream(); var writer = new BinaryWriter(stream);
            writer.Write(type); write(writer); writer.Flush(); return stream.ToArray();
        }

        static bool IsUseReward(byte[] data, int id)
        {
            if (data[0] != NetworkLobbyService.Used) return false;
            using var reader = new BinaryReader(new MemoryStream(data));
            reader.ReadByte();
            if (reader.ReadInt32() != id) return false;
            for (int i = 0; i < 3; i++) reader.ReadSingle();
            return reader.ReadBoolean();
        }

        /// <summary>Waits for a player state sent after the hands and body show what was just changed, however slow the frames are.</summary>
        static IEnumerator NextState(LoopbackLobby host)
        {
            yield return null; yield return null;
            int seen = host.sent.Count; float until = Time.realtimeSinceStartup + 5;
            while (!host.sent.Skip(seen).Any(m => m.data[0] == NetworkLobbyService.State) && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>Finds the sequence before the variable-length injury data, so a replayed state is accepted.</summary>
        static byte[] Relabel(byte[] state)
        {
            var copy = (byte[])state.Clone();
            using var stream = new MemoryStream(copy);
            using var reader = new BinaryReader(stream);
            reader.ReadByte(); reader.ReadString(); // message type and player id
            for (int i = 0; i < 4; i++) reader.ReadSingle(); // position and yaw
            for (int i = 0; i < 3; i++) reader.ReadBoolean(); // grounded, crouching, sprinting
            for (int i = 0; i < 26; i++) reader.ReadSingle(); // five motor scalars, five vectors, six health values
            int at = (int)stream.Position;
            BitConverter.GetBytes(BitConverter.ToUInt32(copy, at) + 1000).CopyTo(copy, at);
            return copy;
        }
    }
}

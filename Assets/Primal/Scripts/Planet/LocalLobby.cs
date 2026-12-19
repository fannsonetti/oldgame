using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The game's lobby and message framework between programs on this computer, for testing without Steam. Messages arrive in order;
    /// a delay can be added to all of them, and a share of the unreliable ones dropped. Only this computer can connect.
    /// </summary>
    public sealed class LocalLobby : NetworkLobbyService
    {
        const byte Name = 255, Roster = 254;
        sealed class Link { public string id; public TcpClient socket; public BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>(); public volatile bool closed; }
        readonly List<LobbyMember> members = new List<LobbyMember>(); readonly List<Link> links = new List<Link>(); readonly ConcurrentQueue<(Link from, byte[] data)> inbox = new ConcurrentQueue<(Link, byte[])>(); readonly Queue<(float due, Link from, byte[] data)> waiting = new Queue<(float, Link, byte[])>();
        TcpListener listener; string me = "host"; bool guest, asked; readonly System.Random luck = new System.Random(1);
        public int port = 47820; public float delay, loss;
        /// <summary>A guest has received the world and the signal to enter it.</summary>
        public event Action<SaveData> Entered; public event Action Lost;
        public long BytesOut { get; private set; } public long BytesIn { get; private set; } public int Dropped { get; private set; }

        /// <summary>Stands in for Steam behind the game's own menu, instead of starting a planet itself.</summary>
        public bool Menu { get; private set; }
        string joining; float tryAt;

        /// <summary>For testing the menu with several programs on one computer: "-locallobby host", or any other name for a guest. Null without the switch.</summary>
        public static LobbyService ForMenu()
        {
            string id = PlanetPrototype.Option("locallobby"); if (id == null) return null;
            var lobby = new GameObject("Local lobby").AddComponent<LocalLobby>(); DontDestroyOnLoad(lobby.gameObject); lobby.Menu = true; lobby.joining = id == "host" ? null : id; lobby.members.Add(lobby.Person("host")); Application.runInBackground = true;
            if (PlanetPrototype.Option("menutrial") != null) lobby.gameObject.AddComponent<PlanetMenuTrial>().Begin(lobby, id);
            if (PlanetPrototype.Option("sharedtrial") != null) lobby.gameObject.AddComponent<PlanetSharedTrial>().Begin(lobby, id);
            return lobby;
        }

        LobbyMember Person(string id) => new LobbyMember { id = id, username = id, ready = Menu };

        public override IReadOnlyList<LobbyMember> Members => members;
        public override string LocalId => me;
        public override string LeaderId => "host";
        protected override bool SessionJoined => guest; // the soul lobby must not open a party of its own
        public override void Invite() { } public override void Remove(string id) { } public override void SetAppearance(CharacterKind character) { } public override void SetReady(bool ready) { }
        protected override void RunAtMenu() { if (Menu) base.RunAtMenu(); }
        protected override void HandoffAccepted(SaveData save) { if (Menu) base.HandoffAccepted(save); }

        protected override void OpenSession()
        {
            members.Clear(); members.Add(Person(me)); listener = new TcpListener(IPAddress.Loopback, port); listener.Start();
            new Thread(() => { try { while (true) Open(listener.AcceptTcpClient()); } catch (Exception) { } }) { IsBackground = true }.Start();
        }

        /// <summary>Joins the host on this computer under a name of one's own. Throws if there is none yet.</summary>
        public void Join(string id)
        {
            me = id; guest = true; asked = false; members.Clear(); members.Add(Person(id)); var socket = new TcpClient(); socket.Connect(IPAddress.Loopback, port); var link = Open(socket); link.id = "host"; link.outbox.Add(Pack(Name, id));
        }

        static byte[] Pack(byte type, string text) { var b = Encoding.UTF8.GetBytes(text); var d = new byte[b.Length + 1]; d[0] = type; b.CopyTo(d, 1); return d; }

        Link Open(TcpClient socket)
        {
            socket.NoDelay = true; var link = new Link { socket = socket }; lock (links) links.Add(link); var stream = socket.GetStream();
            new Thread(() => { try { foreach (var d in link.outbox.GetConsumingEnumerable()) { stream.Write(BitConverter.GetBytes(d.Length), 0, 4); stream.Write(d, 0, d.Length); } } catch (Exception) { } link.closed = true; }) { IsBackground = true }.Start();
            new Thread(() =>
            {
                try { var r = new BinaryReader(stream); while (true) { int n = r.ReadInt32(); if (n <= 0 || n > 64 << 20) break; var d = r.ReadBytes(n); if (d.Length < n) break; inbox.Enqueue((link, d)); } } catch (Exception) { }
                link.closed = true;
            }) { IsBackground = true }.Start();
            return link;
        }

        protected override void Transmit(string to, byte[] data, bool reliable)
        {
            if (!reliable && loss > 0 && luck.NextDouble() < loss) { Dropped++; return; }
            lock (links) foreach (var l in links) if (l.id == to && !l.closed) { l.outbox.Add(data); BytesOut += data.Length + 4; return; }
        }

        protected override void CloseSession()
        {
            listener?.Stop(); listener = null; lock (links) { foreach (var l in links) { l.outbox.CompleteAdding(); l.socket.Close(); } links.Clear(); }
            waiting.Clear(); while (inbox.TryDequeue(out _)) { } members.Clear(); if (guest && Menu) { guest = false; me = "host"; joining = null; } if (!guest) members.Add(Person(me));
        }

        void OnDestroy() { listener?.Stop(); lock (links) foreach (var l in links) { l.outbox.CompleteAdding(); l.socket.Close(); } }

        protected override void Update()
        {
            if (joining != null && !guest && Time.unscaledTime >= tryAt)
            {
                tryAt = Time.unscaledTime + 1; string id = joining;
                try { Join(id); } catch (Exception) { guest = false; me = "host"; members.Clear(); members.Add(Person(me)); }
            }
            while (inbox.TryDequeue(out var m)) waiting.Enqueue((Time.unscaledTime + delay, m.from, m.data));
            while (waiting.Count > 0 && waiting.Peek().due <= Time.unscaledTime)
            {
                var (_, link, data) = waiting.Dequeue(); BytesIn += data.Length + 4; byte type = data[0];
                if (type == Name && !guest) { string id = Encoding.UTF8.GetString(data, 1, data.Length - 1); if (Find(id) != null || members.Count >= capacity) { link.socket.Close(); continue; } link.id = id; members.Add(Person(id)); Announce(); }
                else if (type == Roster && guest)
                {
                    members.Clear(); foreach (var id in Encoding.UTF8.GetString(data, 1, data.Length - 1).Split(',')) members.Add(Person(id)); Publish(); if (!asked) { asked = true; BeginGuest(); }
                }
                else if (link.id != null) Receive(link.id, data);
            }
            List<Link> dead = null; lock (links) foreach (var l in links) if (l.closed) (dead ??= new List<Link>()).Add(l);
            if (dead != null) foreach (var l in dead) { lock (links) links.Remove(l); if (guest) { if (Menu) End("The host left."); else Lost?.Invoke(); } else if (l.id != null) { members.RemoveAll(m => m.id == l.id); Announce(); } }
            base.Update();
        }

        void Announce() { var d = Pack(Roster, string.Join(",", members.ConvertAll(m => m.id))); lock (links) foreach (var l in links) if (l.id != null && !l.closed) l.outbox.Add(d); Publish(); }

        protected override void Enter(SaveData save) { if (Menu) { base.Enter(save); return; } SaveSystem.Current = save; Entered?.Invoke(save); }
    }
}

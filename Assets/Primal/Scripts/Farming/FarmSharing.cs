using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>What a host tells its guests about the fields: pages of whatever visibly changed, checked once a second.</summary>
    public sealed partial class FarmWorld
    {
        const int Page = 400;
        /// <summary>Set on a host with guests: broadcasts one page.</summary>
        public Action<Action<BinaryWriter>> Share;
        readonly HashSet<Vector2Int> soilGone = new HashSet<Vector2Int>();
        readonly List<uint> cropsGone = new List<uint>();
        readonly HashSet<long> wildChanged = new HashSet<long>();
        static int Look(SoilRecord s) => Mathf.RoundToInt(s.moisture * 60);
        static int Look(CropRecord c) => Mathf.RoundToInt(c.growth * 150) | Mathf.Min(31, (int)(c.thirst / 60)) << 12 | (c.dead ? 1 << 20 : 0);

        public void Flush()
        {
            if (Share != null)
            {
                var s = new List<SoilRecord>(); var c = new List<CropRecord>();
                foreach (var r in soil.Values) if (r.sent != Look(r)) { r.sent = Look(r); s.Add(r); }
                foreach (var r in crops.Values) if (r.sent != Look(r)) { r.sent = Look(r); c.Add(r); }
                if (s.Count + c.Count + soilGone.Count + cropsGone.Count + wildChanged.Count > 0)
                    foreach (var page in Pages(false, s, c, soilGone, cropsGone, wildChanged)) Share(page);
            }
            soilGone.Clear(); cropsGone.Clear(); wildChanged.Clear();
        }

        /// <summary>The whole farm, for a player who has just come in.</summary>
        public List<Action<BinaryWriter>> Snapshot() => Pages(true, soil.Values, crops.Values, new Vector2Int[0], new uint[0], taken.Keys);

        List<Action<BinaryWriter>> Pages(bool whole, IEnumerable<SoilRecord> soils, IEnumerable<CropRecord> plants, IEnumerable<Vector2Int> soilOut, IEnumerable<uint> plantsOut, IEnumerable<long> wilds)
        {
            // copies: the writers may run after the sets they came from are cleared
            var s = new List<SoilRecord>(soils); var c = new List<CropRecord>(plants); var so = new List<Vector2Int>(soilOut); var co = new List<uint>(plantsOut); var ws = new List<long>(wilds);
            int most = Mathf.Max(s.Count, c.Count, so.Count, co.Count, ws.Count);
            var pages = new List<Action<BinaryWriter>>();
            for (int from = 0; from == 0 || from < most; from += Page)
            {
                int at = from; bool first = whole && from == 0;
                pages.Add(w =>
                {
                    int Count(int n) { n = Mathf.Clamp(n - at, 0, Page); w.Write((ushort)n); return n; }
                    w.Write(first);
                    for (int i = 0, n = Count(so.Count); i < n; i++) { var cell = Sent(so[at + i]); w.Write(cell.x); w.Write(cell.y); }
                    for (int i = 0, n = Count(co.Count); i < n; i++) w.Write(co[at + i]);
                    for (int i = 0, n = Count(ws.Count); i < n; i++) { w.Write(ws[at + i]); w.Write(taken.ContainsKey(ws[at + i])); }
                    for (int i = 0, n = Count(s.Count); i < n; i++) { var r = s[at + i]; var cell = Sent(new Vector2Int(r.x, r.z)); w.Write(cell.x); w.Write(cell.y); w.Write(r.moisture); }
                    for (int i = 0, n = Count(c.Count); i < n; i++)
                    {
                        var r = c[at + i];
                        var p = World.Current.Send(new Vector3(r.x, 0, r.z), out bool turned);
                        w.Write(r.id); w.Write((byte)r.kind); w.Write(p.x); w.Write(p.z); w.Write(HalfTurn.Yaw(r.yaw, turned)); w.Write(r.growth); w.Write(r.thirst); w.Write(r.dead);
                    }
                });
            }
            return pages;
        }

        // soil cells travel as the cells of the canonical ground (see World.Send); the same numbers with one origin
        static Vector2Int Sent(Vector2Int cell) => World.Current.Endless ? CellOf(World.Current.Send(CentreOf(cell.x, cell.y), out _)) : cell;
        static Vector2Int Arrived(Vector2Int cell) => World.Current.Endless ? CellOf(World.Current.Receive(CentreOf(cell.x, cell.y), out _)) : cell;

        /// <summary>Guests: one page from the host.</summary>
        public void Apply(BinaryReader r)
        {
            if (Authority) return;
            if (r.ReadBoolean()) { soil.Clear(); crops.Clear(); planted.Clear(); taken.Clear(); save.soil.Clear(); save.crops.Clear(); save.wild.Clear(); }
            for (int n = r.ReadUInt16(); n > 0; n--) soil.Remove(Arrived(new Vector2Int(r.ReadInt32(), r.ReadInt32())));
            for (int n = r.ReadUInt16(); n > 0; n--) if (crops.TryGetValue(r.ReadUInt32(), out var c)) Remove(c);
            for (int n = r.ReadUInt16(); n > 0; n--) { long key = r.ReadInt64(); if (r.ReadBoolean()) taken[key] = new WildTaken { key = key }; else taken.Remove(key); }
            for (int n = r.ReadUInt16(); n > 0; n--)
            {
                var cell = Arrived(new Vector2Int(r.ReadInt32(), r.ReadInt32()));
                if (!soil.TryGetValue(cell, out var s)) soil[cell] = s = new SoilRecord { x = cell.x, z = cell.y };
                s.moisture = Mathf.Clamp01(r.ReadSingle());
            }
            for (int n = r.ReadUInt16(); n > 0; n--)
            {
                uint id = r.ReadUInt32(); bool known = crops.TryGetValue(id, out var c);
                if (!known) c = new CropRecord { id = id };
                c.kind = (CropKind)r.ReadByte(); var p = World.Current.Receive(new Vector3(r.ReadSingle(), 0, r.ReadSingle()), out bool turned); c.x = p.x; c.z = p.z; c.yaw = HalfTurn.Yaw(r.ReadSingle(), turned);
                c.growth = r.ReadSingle(); c.thirst = r.ReadSingle(); c.dead = r.ReadBoolean();
                if (!known && c.Def != null && Finite(c.x + c.z)) { crops[id] = c; Index(c); }
            }
            cropsGone.Clear(); Version++;
        }
    }
}

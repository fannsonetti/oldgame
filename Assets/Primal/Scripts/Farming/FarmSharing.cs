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
                    for (int i = 0, n = Count(so.Count); i < n; i++) WriteCell(w, so[at + i].x, so[at + i].y);
                    for (int i = 0, n = Count(co.Count); i < n; i++) w.Write(co[at + i]);
                    for (int i = 0, n = Count(ws.Count); i < n; i++) { w.Write(ws[at + i]); w.Write(taken.ContainsKey(ws[at + i])); }
                    for (int i = 0, n = Count(s.Count); i < n; i++) { var r = s[at + i]; WriteCell(w, r.x, r.z); w.Write(r.moisture); }
                    for (int i = 0, n = Count(c.Count); i < n; i++)
                    {
                        var r = c[at + i];
                        w.Write(r.id); w.Write((byte)r.kind);
                        if (Wire.Canonical) w.Write(Wire.Turn(r.yaw, Wire.Point(w, new Vector3(r.x, 0, r.z)))); else { w.Write(r.x); w.Write(r.z); w.Write(r.yaw); }
                        w.Write(r.growth); w.Write(r.thirst); w.Write(r.dead);
                    }
                });
            }
            return pages;
        }

        /// <summary>A square of soil: on a planet the place of its centre, read back as the square under that place here; elsewhere its numbers.</summary>
        static void WriteCell(BinaryWriter w, int x, int z) { if (Wire.Canonical) Wire.Point(w, CentreOf(x, z)); else { w.Write(x); w.Write(z); } }
        static Vector2Int ReadCell(BinaryReader r) => Wire.Canonical ? CellOf(Wire.Point(r, out _)) : new Vector2Int(r.ReadInt32(), r.ReadInt32());

        /// <summary>Guests: one page from the host.</summary>
        public void Apply(BinaryReader r)
        {
            if (Authority) return;
            if (r.ReadBoolean()) { soil.Clear(); crops.Clear(); planted.Clear(); taken.Clear(); save.soil.Clear(); save.crops.Clear(); save.wild.Clear(); }
            for (int n = r.ReadUInt16(); n > 0; n--) soil.Remove(ReadCell(r));
            for (int n = r.ReadUInt16(); n > 0; n--) if (crops.TryGetValue(r.ReadUInt32(), out var c)) Remove(c);
            for (int n = r.ReadUInt16(); n > 0; n--) { long key = r.ReadInt64(); if (r.ReadBoolean()) taken[key] = new WildTaken { key = key }; else taken.Remove(key); }
            for (int n = r.ReadUInt16(); n > 0; n--)
            {
                var cell = ReadCell(r);
                if (!soil.TryGetValue(cell, out var s)) soil[cell] = s = new SoilRecord { x = cell.x, z = cell.y };
                s.moisture = Mathf.Clamp01(r.ReadSingle());
            }
            for (int n = r.ReadUInt16(); n > 0; n--)
            {
                uint id = r.ReadUInt32(); bool known = crops.TryGetValue(id, out var c);
                if (!known) c = new CropRecord { id = id };
                c.kind = (CropKind)r.ReadByte();
                if (Wire.Canonical) { var at = Wire.Point(r, out bool turned); c.x = at.x; c.z = at.z; c.yaw = Wire.Turn(r.ReadSingle(), turned); }
                else { c.x = r.ReadSingle(); c.z = r.ReadSingle(); c.yaw = r.ReadSingle(); }
                c.growth = r.ReadSingle(); c.thirst = r.ReadSingle(); c.dead = r.ReadBoolean();
                if (!known && c.Def != null && Finite(c.x + c.z)) { crops[id] = c; Index(c); }
            }
            cropsGone.Clear(); Version++;
        }
    }
}

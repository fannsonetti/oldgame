using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Dig and Fill work in any direction (<see cref="PlanetMines"/>); the others shape the surface (<see cref="PlanetEdits"/>).</summary>
    public enum GroundWork { Dig, Level, Raise, Smooth, Fill }

    /// <summary>One kind of work on the surface. Lengths are metres.</summary>
    public struct GroundBrush
    {
        /// <summary>How far it reaches, and the part of that (0..1) which gets the full step.</summary>
        public float radius, core;
        /// <summary>Metres moved by one blow at its middle; for smoothing, the share of the way to the mean.</summary>
        public float step;
        /// <summary>How far ground may ever lie under and over the generated ground.</summary>
        public float maxDepth, maxRaise;
    }

    /// <summary>The ground one tile's players have moved, packed for the save file.</summary>
    [Serializable] public sealed class GroundRecord { public int tile; public string data; }

    /// <summary>A rectangle of the height lattice as it became. X and Z are on the canonical plane and may run past a fold or a lap.</summary>
    public sealed class GroundChange
    {
        public const int Most = 32;
        public int X, Z, W, H;
        /// <summary>Centimetres from the generated ground, rows from south to north.</summary>
        public short[] After;
        /// <summary>What stood there, filled in when the change is made.</summary>
        internal short[] Before;
        public double MidX => X + (W - 1) * .5;
        public double MidZ => Z + (H - 1) * .5;

        public void Write(BinaryWriter w) { w.Write(X); w.Write(Z); w.Write((byte)W); w.Write((byte)H); foreach (short s in After) w.Write(s); }

        /// <summary>Reads a change, or null if it makes no sense.</summary>
        public static GroundChange Read(BinaryReader r)
        {
            var c = new GroundChange { X = r.ReadInt32(), Z = r.ReadInt32(), W = r.ReadByte(), H = r.ReadByte() };
            if (c.W < 1 || c.H < 1 || c.W > Most || c.H > Most || Math.Abs((long)c.X) > 1 << 24 || Math.Abs((long)c.Z) > 1 << 24) return null;
            c.After = new short[c.W * c.H]; for (int k = 0; k < c.After.Length; k++) c.After[k] = r.ReadInt16(); return c;
        }

        /// <summary>Metres the ground rose at a point of the same stretch of plane.</summary>
        internal float Rise(double x, double z)
        {
            double gx = x - X, gz = z - Z; if (gx < 0 || gz < 0 || gx > W - 1 || gz > H - 1) return 0;
            int i = Math.Min((int)gx, Math.Max(0, W - 2)), j = Math.Min((int)gz, Math.Max(0, H - 2)); double u = gx - i, v = gz - j;
            double At(int a, int b) { int k = Math.Min(b, H - 1) * W + Math.Min(a, W - 1); return After[k] - Before[k]; }
            return (float)((At(i, j) * (1 - u) * (1 - v) + At(i + 1, j) * u * (1 - v) + At(i, j + 1) * (1 - u) * v + At(i + 1, j + 1) * u * v) / PlanetEdits.Unit);
        }
    }

    /// <summary>
    /// How far players have moved the ground of a planet, in whole centimetres at the points of the 1 m height lattice. It is added to
    /// the generated ground (<see cref="PlanetGround"/>), which it never changes. Every point has one canonical owner, so tiles share
    /// their edges across folds and laps. Only blocks that were changed exist. Tiles read this while they are built in the background,
    /// so a block is never written in place: a changed one takes its place.
    /// </summary>
    public sealed class PlanetEdits
    {
        public const int Block = 16, Unit = 100;
        const int Cells = Block * Block, PerTile = PlanetSurface.Tile / Block;
        /// <summary>Metres above the sea that no earthwork goes past: within what a tile can hold.</summary>
        const double Floor = PlanetGround.Lowest + 2, Ceiling = PlanetGround.Lowest + PlanetGround.Range - 2;
        readonly ConcurrentDictionary<int, short[]> blocks = new ConcurrentDictionary<int, short[]>();
        readonly int period, half, across; volatile bool any;

        public PlanetEdits(PlanetSurface surface) { period = surface.Period; half = surface.Half; across = period / Block; }

        /// <summary>Whether any ground has been moved at all.</summary>
        public bool Any => any;
        public int Blocks => any ? blocks.Count : 0;

        static int Mod(int v, int n) { v %= n; return v < 0 ? v + n : v; }

        /// <summary>A lattice point's one owner; the same folding as <see cref="PlanetSurface.Fold"/>, in whole numbers.</summary>
        int Key(int x, int z, out int inside)
        {
            x = Mod(x, period); z = Mod(z, period);
            if (z > half || (z == 0 || z == half) && x > half) { x = Mod(period - x, period); z = Mod(period - z, period); }
            inside = z % Block * Block + x % Block; return z / Block * across + x / Block;
        }

        /// <summary>Centimetres the ground was moved at a lattice point, on any copy.</summary>
        public int Point(int x, int z) => any && blocks.TryGetValue(Key(x, z, out int k), out var b) ? b[k] : 0;

        /// <summary>Metres the ground was moved at any place.</summary>
        public double At(double x, double z)
        {
            if (!any) return 0;
            double fx = Math.Floor(x), fz = Math.Floor(z), u = x - fx, v = z - fz; int i = (int)fx, j = (int)fz;
            if (u == 0 && v == 0) return Point(i, j) / (double)Unit;
            return (Point(i, j) * (1 - u) * (1 - v) + Point(i + 1, j) * u * (1 - v) + Point(i, j + 1) * (1 - u) * v + Point(i + 1, j + 1) * u * v) / Unit;
        }

        /// <summary>How bare the soil lies round a lattice point, 0..1: freshly worked ground has lost its cover.</summary>
        public double Bare(int x, int z)
        {
            if (!any) return 0; int most = 0;
            for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) most = Math.Max(most, Math.Abs(Point(x + i, z + j)));
            return GridTools.Smooth(6, 32, most);
        }

        // ------------------------------------------------------------------ working the ground
        /// <summary>What one blow would make of the ground, or null if it changes nothing. <paramref name="level"/> is the height, above the sea, that levelling works towards.</summary>
        public GroundChange Shape(GroundWork work, double x, double z, double level, in GroundBrush brush, Func<double, double, double> generated)
        {
            float reach = Mathf.Clamp(brush.radius, .5f, GroundChange.Most / 2 - 2); int x0 = (int)Math.Ceiling(x - reach), x1 = (int)Math.Floor(x + reach), z0 = (int)Math.Ceiling(z - reach), z1 = (int)Math.Floor(z + reach);
            var c = new GroundChange { X = x0 - 1, Z = z0 - 1, W = x1 - x0 + 3, H = z1 - z0 + 3 }; c.After = new short[c.W * c.H]; bool changed = false;
            double Now(int i, int j) => generated(i, j) + Point(i, j) / (double)Unit;
            for (int j = 0; j < c.H; j++)
                for (int i = 0; i < c.W; i++)
                {
                    int px = c.X + i, pz = c.Z + j, was = Point(px, pz), k = j * c.W + i; c.After[k] = (short)was;
                    double away = Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)) / reach, weight = 1 - GridTools.Smooth(Math.Min(brush.core, .99), 1, away); if (weight <= 0) continue;
                    double bare = generated(px, pz), here = bare + was / (double)Unit, to = here;
                    switch (work)
                    {
                        case GroundWork.Raise: to = here + brush.step * weight; break;
                        case GroundWork.Level: to = here + Math.Max(-brush.step, Math.Min(brush.step, level - here)) * weight; break;
                        case GroundWork.Smooth:
                            double sum = 0; for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++) if (a != 0 || b != 0) sum += Now(px + a, pz + b);
                            to = here + (sum / 8 - here) * Math.Min(1, brush.step) * weight; break;
                    }
                    // limits stop further work; they never undo what is already past them
                    double low = Math.Min(here, Math.Max(Floor, bare - brush.maxDepth)), high = Math.Max(here, Math.Min(Ceiling, bare + brush.maxRaise));
                    int cm = (int)Math.Round((Math.Max(low, Math.Min(high, to)) - bare) * Unit); if (cm == was) continue;
                    c.After[k] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, cm)); changed = true;
                }
            return changed ? c : null;
        }

        /// <summary>Puts a change in place. Doing it twice is the same as doing it once.</summary>
        internal void Apply(GroundChange c)
        {
            c.Before = new short[c.After.Length]; var fresh = new Dictionary<int, short[]>();
            for (int k = 0; k < c.After.Length; k++) c.Before[k] = (short)Point(c.X + k % c.W, c.Z + k / c.W);
            for (int k = 0; k < c.After.Length; k++)
            {
                if (c.After[k] == c.Before[k]) continue; int key = Key(c.X + k % c.W, c.Z + k / c.W, out int inside);
                if (!fresh.TryGetValue(key, out var b)) fresh[key] = b = blocks.TryGetValue(key, out var old) ? (short[])old.Clone() : new short[Cells];
                b[inside] = c.After[k];
            }
            foreach (var b in fresh) if (Array.TrueForAll(b.Value, s => s == 0)) blocks.TryRemove(b.Key, out _); else blocks[b.Key] = b.Value;
            any = blocks.Count > 0;
        }

        // ------------------------------------------------------------------ the save file
        /// <summary>One record per changed tile; none for untouched ground.</summary>
        public List<GroundRecord> Capture()
        {
            var tiles = new SortedDictionary<int, List<int>>(); int wide = across / PerTile;
            foreach (int key in blocks.Keys) { int bx = key % across, bz = key / across, tile = bz / PerTile * wide + bx / PerTile; if (!tiles.TryGetValue(tile, out var list)) tiles[tile] = list = new List<int>(); list.Add(key); }
            var records = new List<GroundRecord>();
            foreach (var t in tiles)
            {
                t.Value.Sort(); using var packed = new MemoryStream();
                using (var w = new BinaryWriter(new DeflateStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)))
                    foreach (int key in t.Value) { w.Write((byte)(key / across % PerTile * PerTile + key % across % PerTile)); foreach (short s in blocks[key]) w.Write(s); }
                records.Add(new GroundRecord { tile = t.Key, data = Convert.ToBase64String(packed.ToArray()) });
            }
            return records;
        }

        /// <summary>Reads saved ground back, before any tile is built. A damaged record leaves its tile as generated.</summary>
        public void Restore(List<GroundRecord> records)
        {
            if (records == null) return; int wide = across / PerTile, rows = half / PlanetSurface.Tile;
            foreach (var r in records)
            {
                if (r == null || r.tile < 0 || r.tile >= wide * (rows + 1)) continue;
                try
                {
                    var read = new List<(int key, short[] block)>(); using var raw = new MemoryStream();
                    using (var d = new DeflateStream(new MemoryStream(Convert.FromBase64String(r.data)), CompressionMode.Decompress)) d.CopyTo(raw);
                    const int size = 1 + Cells * 2; if (raw.Length % size != 0) throw new InvalidDataException("cut short");
                    raw.Position = 0; var b = new BinaryReader(raw);
                    for (int n = (int)(raw.Length / size); n > 0; n--)
                    {
                        int at = b.ReadByte(); var block = new short[Cells]; for (int k = 0; k < Cells; k++) block[k] = b.ReadInt16(); if (at >= PerTile * PerTile) throw new InvalidDataException("no such block");
                        read.Add(((r.tile / wide * PerTile + at / PerTile) * across + r.tile % wide * PerTile + at % PerTile, block));
                    }
                    foreach (var (key, block) in read) blocks[key] = block;
                }
                catch (Exception e) { Debug.LogWarning($"[Primal] The worked ground of tile {r.tile} could not be read and is left as generated: {e.Message}"); }
            }
            any = blocks.Count > 0;
        }
    }
}

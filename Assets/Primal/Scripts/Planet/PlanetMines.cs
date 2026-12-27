using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>One blow that hollowed the ground out, or filled a hollow: a ball, in whole centimetres on the canonical plane, with Y above the sea.</summary>
    public sealed class MineChange
    {
        public const int Most = 300;
        public int X, Y, Z, R; public bool Fill;
        public double MidX => X * .01; public double MidY => Y * .01; public double MidZ => Z * .01; public float Radius => R * .01f;

        public static MineChange At(double x, double y, double z, float radius, bool fill) =>
            new MineChange { X = (int)Math.Round(x * 100), Y = (int)Math.Round(y * 100), Z = (int)Math.Round(z * 100), R = Mathf.RoundToInt(radius * 100), Fill = fill };
        public bool Sound => R > 0 && R <= Most && Math.Abs((long)X) < 1 << 29 && Math.Abs((long)Z) < 1 << 29 && Math.Abs((long)Y) < PlanetMines.Reach * 100;
        public void Write(BinaryWriter w) { w.Write(X); w.Write(Y); w.Write(Z); w.Write((short)R); w.Write(Fill); }
        /// <summary>Reads a change, or null if it makes no sense.</summary>
        public static MineChange Read(BinaryReader r) { var c = new MineChange { X = r.ReadInt32(), Y = r.ReadInt32(), Z = r.ReadInt32(), R = r.ReadInt16(), Fill = r.ReadBoolean() }; return c.Sound ? c : null; }
    }

    /// <summary>
    /// What players have hollowed out of a planet: shafts, tunnels and chambers in any direction. Each point of a half-metre lattice
    /// holds how far it lies outside everything dug there (negative inside). Rock is what lies under the ground's surface and is not dug,
    /// so nothing of the planet itself is copied. Only 8 m blocks that a dig has touched exist. They are kept by canonical place, tile by
    /// tile; a tile nobody is near is packed as it is in the save file. Main thread only.
    /// </summary>
    public sealed class PlanetMines
    {
        public const float Cell = .5f;
        /// <summary>Lattice points along a block, metres along it, and steps to a metre of distance.</summary>
        public const int Block = 16, Span = 8, Unit = 100;
        /// <summary>Metres above or below the sea past which nothing is dug: far beyond any rock, only to keep numbers sound.</summary>
        public const int Reach = 8000;
        const int Cells = Block * Block * Block, PerTile = PlanetSurface.Tile / Span, Untouched = sbyte.MaxValue;
        /// <summary>Where the dug space comes this near to the surface, the terrain gives way to the blocks' own.</summary>
        const float Near = .4f;

        sealed class Tile
        {
            public Dictionary<int, sbyte[]> blocks; public string packed; public float used; public bool broken;
            /// <summary>The blocks to show, and whether each carries some of the surface. Null: work it out again.</summary>
            public List<(Vector3Int at, bool surface)> chunks; public readonly Dictionary<Vector3Int, bool> surface = new Dictionary<Vector3Int, bool>();
        }

        readonly Dictionary<int, Tile> tiles = new Dictionary<int, Tile>(); readonly int period, across, around, rows; readonly Func<int, int, float> height;
        readonly Dictionary<Vector3Int, sbyte> before = new Dictionary<Vector3Int, sbyte>(); int lastKey = -1; Tile last;
        Dictionary<int, sbyte[]> readFrom; int readKey; sbyte[] read; // the block read last

        /// <param name="height">The ground's height above the sea at a point of the 1 m lattice, on any copy.</param>
        public PlanetMines(PlanetSurface surface, Func<int, int, float> height)
        {
            this.height = height; period = surface.Period * 2; across = surface.Period / Span; around = surface.Period / PlanetSurface.Tile; rows = surface.Half / PlanetSurface.Tile;
        }

        /// <summary>Whether anything was ever dug.</summary>
        public bool Any => tiles.Count > 0;
        public int Tiles => tiles.Count;
        /// <summary>Blocks held unpacked, for measurements.</summary>
        public int Loaded { get { int n = 0; foreach (var t in tiles.Values) if (t.blocks != null) n += t.blocks.Count; return n; } }

        /// <summary>Hollows the seed made, such as caves: how far a canonical lattice point lies outside them, as for a dig. They are asked
        /// about but never saved, shown or filled here. Null where there are none.</summary>
        public Func<int, int, int, sbyte> Hollow;

        // ------------------------------------------------------------------ the lattice
        static int Mod(int v, int n) { v %= n; return v < 0 ? v + n : v; }
        static int Div(int v, int n) => v >= 0 ? v / n : (v + 1) / n - 1;
        /// <summary>The same folding as <see cref="PlanetSurface.Fold"/>, in half metres.</summary>
        void Fold(ref int x, ref int z)
        {
            int half = period / 2; x = Mod(x, period); z = Mod(z, period);
            if (z > half || (z == 0 || z == half) && x > half) { x = Mod(period - x, period); z = Mod(period - z, period); }
        }
        static int BlockKey(int bx, int by, int bz) => (by + 2048) << 8 | bz % PerTile << 4 | bx % PerTile;
        static int Cellular(int x, int y, int z) => (Mod(y, Block) * Block + z % Block) * Block + x % Block;

        Tile TileOf(int key)
        {
            if (key == lastKey) return last; if (!tiles.TryGetValue(key, out last)) { lastKey = -1; return null; } lastKey = key; // forgotten whenever tiles rest, so that its time is kept
            last.used = Time.realtimeSinceStartup; if (last.blocks == null) Unpack(key, last); return last;
        }

        sbyte Dug(int x, int y, int z, bool earlier = false)
        {
            if (tiles.Count == 0) return Untouched; Fold(ref x, ref z);
            if (earlier && before.TryGetValue(new Vector3Int(x, y, z), out var was)) return was;
            int bx = x / Block, bz = z / Block; var t = TileOf(bz / PerTile * around + bx / PerTile);
            if (t == null) return Untouched; int key = BlockKey(bx, Div(y, Block), bz); if (t.blocks != readFrom || key != readKey) { readFrom = t.blocks; readKey = key; t.blocks.TryGetValue(key, out read); }
            return read != null ? read[Cellular(x, y, z)] : (sbyte)Untouched;
        }

        /// <summary>As <see cref="Dug(int, int, int, bool)"/>, with the seed's own hollows.</summary>
        int Space(int x, int y, int z, bool earlier = false)
        {
            int dug = Dug(x, y, z, earlier); if (Hollow == null) return dug; Fold(ref x, ref z); return Math.Min(dug, Hollow(x, y, z));
        }

        /// <summary>Metres a place lies outside everything players dug, up to 1.27; negative inside.</summary>
        internal float Dug(double x, double y, double z) => Between(x, y, z, false, false);

        float Between(double x, double y, double z, bool earlier, bool hollows)
        {
            double gx = x * 2, gy = y * 2, gz = z * 2; int i = (int)Math.Floor(gx), j = (int)Math.Floor(gy), k = (int)Math.Floor(gz); float u = (float)(gx - i), v = (float)(gy - j), w = (float)(gz - k), dug = 0;
            for (int n = 0; n < 8; n++)
            {
                float share = ((n & 1) != 0 ? u : 1 - u) * ((n & 2) != 0 ? v : 1 - v) * ((n & 4) != 0 ? w : 1 - w); if (share <= 0) continue;
                int a = i + (n & 1), b = j + (n >> 1 & 1), c = k + (n >> 2); dug += share * (hollows ? Space(a, b, c, earlier) : Dug(a, b, c, earlier));
            }
            return dug / Unit;
        }

        /// <summary>The surface at a point of the half-metre lattice: straight between the metres, as the terrain draws it.</summary>
        internal float Top(int x, int z)
        {
            int i = Div(x, 2), j = Div(z, 2); bool u = (x & 1) != 0, v = (z & 1) != 0;
            if (!u && !v) return height(i, j); if (!v) return (height(i, j) + height(i + 1, j)) * .5f; if (!u) return (height(i, j) + height(i, j + 1)) * .5f;
            return (height(i, j) + height(i + 1, j) + height(i, j + 1) + height(i + 1, j + 1)) * .25f;
        }
        float Top(double x, double z)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(z); float u = (float)(x - i), v = (float)(z - j);
            return Mathf.Lerp(Mathf.Lerp(height(i, j), height(i + 1, j), u), Mathf.Lerp(height(i, j + 1), height(i + 1, j + 1), u), v);
        }

        /// <summary>Metres a place lies inside rock, by its nearer bound; negative in the open air or in a hollow.</summary>
        public float Solid(double x, double y, double z, bool earlier = false) => Solid(x, y, z, Top(x, z), earlier);
        float Solid(double x, double y, double z, float top, bool earlier) => Mathf.Min(top - (float)y, Between(x, y, z, earlier, true));

        bool Touched(double x, double z)
        {
            if (Hollow != null) return true; if (tiles.Count == 0) return false; int i = (int)Math.Floor(x * 2), k = (int)Math.Floor(z * 2); Fold(ref i, ref k); return tiles.ContainsKey(k / Block / PerTile * around + i / Block / PerTile);
        }

        /// <summary>The floor under a place: the first rock below it, or above it if it lies in rock. <paramref name="earlier"/> answers for the time before the last change.</summary>
        public double Floor(double x, double y, double z, bool earlier = false)
        {
            float top = Top(x, z); if (y >= top) y = top; if (!Touched(x, z)) return top; const double step = .25;
            double at = y; float s = Solid(x, at, z, top, earlier);
            if (s > 0) { for (int n = 0; n < 24; n++) { double up = at + step; float t = Solid(x, up, z, top, earlier); if (t <= 0) return at + step * s / (s - t); at = up; s = t; } return y; }
            for (double low = -Reach; at > low;) { double down = at - step; float t = Solid(x, down, z, top, earlier); if (t > 0) return down + step * t / (t - s); at = down; s = t; }
            return at;
        }

        /// <summary>The ground one looks down on at a place: the surface, or the floor of what is open to the sky there.</summary>
        public double Ground(double x, double z) => Floor(x, double.MaxValue, z);

        /// <summary>Whether rock lies over a place that is under the surface.</summary>
        public bool Roofed(double x, double y, double z)
        {
            if (!Touched(x, z)) return false; float top = Top(x, z); if (y > top - .3) return false;
            for (double at = y + .25; at < top; at += .25) if (Solid(x, at, z, top, false) > 0) return true; return false;
        }

        // ------------------------------------------------------------------ digging
        static int Low(double v) => (int)Math.Ceiling(v * 2);
        static int High(double v) => (int)Math.Floor(v * 2);

        /// <summary>Whether a blow would do anything: a dig needs rock to take and must come from a space that is open already, a fill needs a hollow.</summary>
        public bool Would(MineChange c)
        {
            if (!c.Sound || Unread(c)) return false; bool rock = false, open = false; double r = c.Radius;
            for (int k = Low(c.MidZ - r); k <= High(c.MidZ + r); k++) for (int i = Low(c.MidX - r); i <= High(c.MidX + r); i++)
            {
                float top = Top(i, k);
                for (int j = Low(c.MidY - r); j <= High(c.MidY + r); j++)
                {
                    double dx = i * .5 - c.MidX, dy = j * .5 - c.MidY, dz = k * .5 - c.MidZ; if (dx * dx + dy * dy + dz * dz > r * r) continue;
                    int dug = Dug(i, j, k), space = c.Fill ? dug : Space(i, j, k); bool under = top > j * .5f;
                    // a shell between a dig and a cave can be too thin to hold a point of its own; the first one inside the cave then stands for it
                    if (under && dug > 0 && space > -Cell * Unit) rock = true; if (under ? space <= 0 : !c.Fill) open = true; if (rock && open) return true;
                }
            }
            return c.Fill && open;
        }

        /// <summary>Whether a change would write over a record that could not be read. It is left alone, so that it can still be saved from the file.</summary>
        bool Unread(MineChange c)
        {
            int r = High(c.Radius) + 4, i0 = Low(c.MidX), k0 = Low(c.MidZ);
            for (int k = -r; k <= r; k += 2 * r) for (int i = -r; i <= r; i += 2 * r)
            {
                int x = i0 + i, z = k0 + k; Fold(ref x, ref z); var t = TileOf(z / Block / PerTile * around + x / Block / PerTile); if (t != null && t.broken) return true;
            }
            return false;
        }

        /// <summary>Makes a change and returns the blocks whose look it may have altered. Doing a dig twice is the same as doing it once.</summary>
        internal HashSet<Vector3Int> Apply(MineChange c)
        {
            before.Clear(); var shown = new HashSet<Vector3Int>(); if (Unread(c)) return shown; double r = c.Radius + Untouched / (double)Unit;
            int i0 = Low(c.MidX - r), i1 = High(c.MidX + r), j0 = Low(c.MidY - r), j1 = High(c.MidY + r), k0 = Low(c.MidZ - r), k1 = High(c.MidZ + r);
            for (int k = k0; k <= k1; k++) for (int i = i0; i <= i1; i++)
            {
                float top = Top(i, k);
                for (int j = j0; j <= j1 && j * .5f < top + .6f; j++) // nothing is dug out of the air
                {
                    double dx = i * .5 - c.MidX, dy = j * .5 - c.MidY, dz = k * .5 - c.MidZ; int d = Math.Max(-Untouched, Math.Min(Untouched, (int)Math.Round((Math.Sqrt(dx * dx + dy * dy + dz * dz) - c.Radius) * Unit)));
                    int was = Dug(i, j, k), to = c.Fill ? Math.Max(was, -d) : Math.Min(was, d); if (to == was) continue;
                    int x = i, z = k; Fold(ref x, ref z); var at = new Vector3Int(x, j, z); if (!before.ContainsKey(at)) before[at] = (sbyte)was;
                    int bx = x / Block, by = Div(j, Block), bz = z / Block, key = bz / PerTile * around + bx / PerTile; var t = TileOf(key);
                    if (t == null) { tiles[key] = t = new Tile { blocks = new Dictionary<int, sbyte[]>() }; lastKey = -1; t.used = Time.realtimeSinceStartup; }
                    if (!t.blocks.TryGetValue(BlockKey(bx, by, bz), out var b)) { b = new sbyte[Cells]; for (int n = 0; n < Cells; n++) b[n] = Untouched; t.blocks[BlockKey(bx, by, bz)] = b; readFrom = null; }
                    b[Cellular(x, j, z)] = (sbyte)to; t.packed = null; t.chunks = null;
                }
            }
            if (before.Count > 0) Look(i0, j0, k0, i1, j1, k1, shown); return shown;
        }

        /// <summary>The surface was moved over part of the 1 m lattice: the blocks there that must be shown again.</summary>
        internal HashSet<Vector3Int> Resurfaced(GroundChange c)
        {
            var shown = new HashSet<Vector3Int>(); if (!Any) return shown; var columns = new HashSet<Vector3Int>(); Look(c.X * 2, 0, c.Z * 2, (c.X + c.W) * 2, 0, (c.Z + c.H) * 2, columns);
            foreach (var column in columns)
            {
                var t = TileOf(column.z / PerTile * around + column.x / PerTile); if (t == null) continue;
                foreach (var s in new List<Vector3Int>(t.surface.Keys)) if (s.x == column.x && s.z == column.z) t.surface.Remove(s);
                if (t.chunks != null) foreach (var s in t.chunks) if (s.at.x == column.x && s.at.z == column.z) shown.Add(s.at);
                t.chunks = null;
            }
            return shown;
        }

        /// <summary>Every block that reads points in a range, two points beyond it included; what is known of their surface is forgotten.</summary>
        void Look(int i0, int j0, int k0, int i1, int j1, int k1, HashSet<Vector3Int> into)
        {
            for (int bz = Div(k0 - 2, Block); bz <= Div(k1 + 2, Block); bz++) for (int bx = Div(i0 - 2, Block); bx <= Div(i1 + 2, Block); bx++) for (int by = Div(j0 - 2, Block); by <= Div(j1 + 2, Block); by++)
            {
                int x = bx * Block + Block / 2, z = bz * Block + Block / 2; Fold(ref x, ref z); var at = new Vector3Int(x / Block, by, z / Block); into.Add(at);
                var t = TileOf(at.z / PerTile * around + at.x / PerTile); if (t != null) { t.surface.Remove(at); t.chunks = null; }
            }
        }

        // ------------------------------------------------------------------ what is shown
        /// <summary>The blocks of a canonical tile to show; null if nobody dug there.</summary>
        public List<(Vector3Int at, bool surface)> Chunks(int tx, int tz)
        {
            var t = tiles.Count == 0 ? null : TileOf(tz * around + tx); if (t == null) return null; if (t.chunks != null) return t.chunks;
            var list = new List<(Vector3Int, bool)>();
            foreach (int key in t.blocks.Keys)
            {
                var at = new Vector3Int(tx * PerTile + (key & 15), (key >> 8) - 2048, tz * PerTile + (key >> 4 & 15)); list.Add((at, Surface(t, at)));
                var over = at + Vector3Int.up; if (!t.blocks.ContainsKey(key + 256) && Surface(t, over)) list.Add((over, true)); // the surface may run on into the next block up
            }
            return t.chunks = list;
        }

        bool Surface(Tile t, Vector3Int at)
        {
            if (t.surface.TryGetValue(at, out bool known)) return known; bool found = false; float low = at.y * Span - .75f, high = low + Span + 1.5f;
            for (int k = 0; k <= Block && !found; k++) for (int i = 0; i <= Block && !found; i++) { float top = Top(at.x * Block + i, at.z * Block + k); found = top >= low && top <= high && Open(at.x * Block + i, at.z * Block + k, top); }
            return t.surface[at] = found;
        }

        internal bool Open(int x, int z, float top) { int j = Mathf.FloorToInt(top * 2); float v = top * 2 - j; return Mathf.Lerp(Dug(x, j, z), Dug(x, j + 1, z), v) < Near * Unit; }

        /// <summary>Whether the terrain leaves out a square metre for the blocks to show.</summary>
        public bool Hole(int x, int z) { for (int k = 0; k <= 2; k++) for (int i = 0; i <= 2; i++) if (Open(x * 2 + i, z * 2 + k, Top(x * 2 + i, z * 2 + k))) return true; return false; }

        /// <summary>Whether a block is the last before the far seam (z = Period/2).</summary>
        internal bool Last(int bz) => (bz + 1) * Block == period / 2;

        /// <summary>Copies what a block's surface is made from: its own points and one more on every side.</summary>
        internal void Read(Vector3Int at, sbyte[] into, int side) { for (int j = 0, n = 0; j < side; j++) for (int k = 0; k < side; k++) for (int i = 0; i < side; i++) into[n++] = Dug(at.x * Block + i - 1, at.y * Block + j - 1, at.z * Block + k - 1); }

        // ------------------------------------------------------------------ the save file
        /// <summary>Packs the tiles nobody has asked about for a while.</summary>
        public void Rest(float seconds)
        {
            float now = Time.realtimeSinceStartup;
            foreach (var t in tiles.Values) if (t.blocks != null && !t.broken && now - t.used > seconds) { t.packed ??= Pack(t.blocks); t.blocks = null; t.chunks = null; t.surface.Clear(); }
            lastKey = -1; readFrom = null; read = null;
        }

        /// <summary>One record per tile anyone dug in.</summary>
        public List<GroundRecord> Capture()
        {
            var records = new List<GroundRecord>(); foreach (var t in tiles) records.Add(new GroundRecord { tile = t.Key, data = t.Value.packed ??= Pack(t.Value.blocks) });
            records.Sort((a, b) => a.tile.CompareTo(b.tile)); return records;
        }

        /// <summary>Takes saved records back. Each is unpacked when someone comes near.</summary>
        public void Restore(List<GroundRecord> records)
        {
            tiles.Clear(); lastKey = -1; if (records == null) return;
            foreach (var r in records) if (r != null && r.tile >= 0 && r.tile < around * (rows + 1) && !string.IsNullOrEmpty(r.data)) tiles[r.tile] = new Tile { packed = r.data };
        }

        static string Pack(Dictionary<int, sbyte[]> blocks)
        {
            var keys = new List<int>(blocks.Keys); keys.Sort(); using var packed = new MemoryStream(); var bytes = new byte[Cells];
            using (var w = new BinaryWriter(new DeflateStream(packed, System.IO.Compression.CompressionLevel.Optimal, true))) foreach (int key in keys) { w.Write(key); Buffer.BlockCopy(blocks[key], 0, bytes, 0, Cells); w.Write(bytes); }
            return Convert.ToBase64String(packed.ToArray());
        }

        static void Unpack(int tile, Tile t)
        {
            t.blocks = new Dictionary<int, sbyte[]>();
            try
            {
                var read = new Dictionary<int, sbyte[]>(); using var raw = new MemoryStream(); using (var d = new DeflateStream(new MemoryStream(Convert.FromBase64String(t.packed)), CompressionMode.Decompress)) d.CopyTo(raw);
                const int size = 4 + Cells; if (raw.Length % size != 0) throw new InvalidDataException("cut short"); raw.Position = 0; var b = new BinaryReader(raw);
                for (long n = raw.Length / size; n > 0; n--) { int key = b.ReadInt32(); if (key < 0 || key >> 8 >= 4096) throw new InvalidDataException("no such block"); var block = new sbyte[Cells]; Buffer.BlockCopy(b.ReadBytes(Cells), 0, block, 0, Cells); read[key] = block; }
                t.blocks = read;
            }
            // the record stays as it is in the file, so that nothing is lost for good
            catch (Exception e) { t.broken = true; Debug.LogWarning($"[Primal] The mines of tile {tile} could not be read: {e.Message}"); }
        }
    }

    /// <summary>On the walls of a mine: rock that was laid bare, as against the open ground beside it.</summary>
    public sealed class MineWall : MonoBehaviour { }

    /// <summary>The surface of one block: a smooth skin through the cells where rock meets air.</summary>
    static class MineMesh
    {
        const int N = PlanetMines.Block, S = N + 3, V = N + 2, C = N + 5; // points -1..17, cells -1..16 (the last only along the far seam), columns -2..18
        static readonly sbyte[] dug = new sbyte[S * S * S]; static readonly float[] solid = new float[S * S * S], top = new float[C * C]; static readonly bool[] open = new bool[C * C], hole = new bool[10 * 10];
        static readonly Vector3[] at = new Vector3[V * V * V], slope = new Vector3[V * V * V]; static readonly bool[] has = new bool[V * V * V];

        sealed class Skin
        {
            public readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<Color> tints = new List<Color>(); public readonly List<int> faces = new List<int>();
            public void Clear() { points.Clear(); normals.Clear(); uv.Clear(); tints.Clear(); faces.Clear(); }
            public Mesh Mesh(string name)
            {
                if (faces.Count == 0) return null; var m = new Mesh { name = name }; m.SetVertices(points); m.SetNormals(normals); if (uv.Count > 0) { m.SetUVs(0, uv); m.SetColors(tints); } m.SetTriangles(faces, 0); m.RecalculateBounds(); return m;
            }
        }
        static readonly Skin walls = new Skin(), ground = new Skin(), hull = new Skin(); static readonly int[] joint = new int[V * V * V];
        static readonly int[] hem = { 0, 1, 2, 2, 1, 3, 0, 2, 1, 2, 3, 1 }; // both sides of a strip
        static int P(int i, int j, int k) => ((j + 1) * S + k + 1) * S + i + 1;
        static int Q(int i, int j, int k) => ((j + 1) * V + k + 1) * V + i + 1;
        static int Col(int i, int k) => (k + 2) * C + i + 2;
        static bool Hole(int qx, int qz) => hole[(qz + 1) * 10 + qx + 1];
        static bool Beside(int i, int k) { int x1 = i >> 1, x0 = (i & 1) == 0 ? x1 - 1 : x1, z1 = k >> 1, z0 = (k & 1) == 0 ? z1 - 1 : z1; return Hole(x0, z0) || Hole(x1, z0) || Hole(x0, z1) || Hole(x1, z1); }

        /// <summary>Makes a block's meshes in metres from its lowest corner: bare rock, and the open ground the terrain leaves out there.</summary>
        /// <param name="skin">The rock again with its faces joined, to stand on.</param>
        /// <param name="shade">The same from behind: what keeps the sun out. The faces that are seen point away from it, and have corners of their own between which light would fall.</param>
        /// <param name="turned">Whether the tile lies half-turned, for the ground's own maps.</param>
        internal static void Build(PlanetMines mines, Vector3Int block, bool turned, out Mesh rock, out Mesh land, out Mesh skin, out Mesh shade)
        {
            mines.Read(block, dug, S); walls.Clear(); ground.Clear(); hull.Clear(); System.Array.Clear(joint, 0, joint.Length); int bx = block.x * N, bz = block.z * N; float low = block.y * PlanetMines.Span;
            for (int k = -2; k <= N + 2; k++) for (int i = -2; i <= N + 2; i++) { float t = top[Col(i, k)] = mines.Top(bx + i, bz + k); open[Col(i, k)] = mines.Open(bx + i, bz + k, t); }
            for (int qz = -1; qz <= 8; qz++) for (int qx = -1; qx <= 8; qx++) { bool any = false; for (int n = 0; n < 9; n++) any |= open[Col(qx * 2 + n % 3, qz * 2 + n / 3)]; hole[(qz + 1) * 10 + qx + 1] = any; }
            // past the planet's far seam lies a half-turned copy, whose own far side this is too: the faces along it are nobody's lower side, so both draw them
            int deep = mines.Last(block.z) ? N + 1 : N;
            for (int j = -1; j <= N; j++) for (int k = -1; k <= deep; k++) for (int i = -1; i <= N; i++) { int p = P(i, j, k); solid[p] = Mathf.Min(top[Col(i, k)] - low - j * .5f, dug[p] / (float)PlanetMines.Unit); }
            for (int j = -1; j < N; j++) for (int k = -1; k < deep; k++) for (int i = -1; i < N; i++)
            {
                int c = Q(i, j, k), inside = 0; for (int n = 0; n < 8; n++) if (Corner(i, j, k, n) > 0) inside++; has[c] = inside > 0 && inside < 8; if (!has[c]) continue;
                var sum = Vector3.zero; int cuts = 0;
                for (int a = 0; a < 8; a++) for (int axis = 1; axis < 8; axis <<= 1)
                {
                    if ((a & axis) != 0) continue; float s = Corner(i, j, k, a), e = Corner(i, j, k, a | axis); if (s > 0 == e > 0) continue; float f = s / (s - e);
                    sum += new Vector3((a & 1) + (axis == 1 ? f : 0), (a >> 1 & 1) + (axis == 2 ? f : 0), (a >> 2) + (axis == 4 ? f : 0)); cuts++;
                }
                at[c] = (new Vector3(i, j, k) + sum / cuts) * .5f; var g = Vector3.zero; for (int n = 0; n < 8; n++) { float s = Corner(i, j, k, n); g -= new Vector3((n & 1) != 0 ? s : -s, (n & 2) != 0 ? s : -s, (n & 4) != 0 ? s : -s); }
                slope[c] = g.sqrMagnitude > 1e-8f ? g.normalized : Vector3.up;
            }
            for (int j = 0; j < N; j++) for (int k = 0; k < deep; k++) for (int i = 0; i < N; i++)
            {
                bool here = solid[P(i, j, k)] > 0;
                if (here != solid[P(i + 1, j, k)] > 0) Face(0, i, j, k, here, i + 1, j, k);
                if (here != solid[P(i, j + 1, k)] > 0) Face(1, i, j, k, here, i, j + 1, k);
                if (k < N && here != solid[P(i, j, k + 1)] > 0) Face(2, i, j, k, here, i, j, k + 1);
            }
            for (int qz = 0; qz < 8; qz++) for (int qx = 0; qx < 8; qx++)
            {
                if (!Hole(qx, qz)) continue;
                if (!Hole(qx - 1, qz)) Hem(qx, qz, qx, qz + 1); if (!Hole(qx + 1, qz)) Hem(qx + 1, qz, qx + 1, qz + 1); if (!Hole(qx, qz - 1)) Hem(qx, qz, qx + 1, qz); if (!Hole(qx, qz + 1)) Hem(qx, qz + 1, qx + 1, qz + 1);
            }
            rock = walls.Mesh("Mine"); land = ground.Mesh("Mined ground"); skin = hull.Mesh("Mine skin"); hull.faces.Reverse(); for (int n = 0; n < hull.points.Count; n++) hull.points[n] -= hull.normals[n] * .1f; // a little into the rock, so that it overlaps where a wall turns from the shade to the sun
            shade = hull.Mesh("Mine shade");

            float Corner(int i, int j, int k, int n) => solid[P(i + (n & 1), j + (n >> 1 & 1), k + (n >> 2))];

            // Closes the slit between the terrain's edge and the ground tucked under it: from low down one saw the sky through it, as terrain has no underside.
            // Nothing is dug within Near of the edge, so it never shows from below.
            void Hem(int x0, int z0, int x1, int z1)
            {
                float a = top[Col(x0 * 2, z0 * 2)] - low, b = top[Col(x1 * 2, z1 * 2)] - low, mid = (a + b) * .5f; if (mid < 0 || mid >= PlanetMines.Span) return; int first = ground.points.Count;
                End(x0, z0, a); End(x1, z1, b);
                foreach (int n in hem) ground.faces.Add(first + n);

                void End(int x, int z, float y)
                {
                    var up = new Vector3(top[Col(x * 2 - 1, z * 2)] - top[Col(x * 2 + 1, z * 2)], 1, top[Col(x * 2, z * 2 - 1)] - top[Col(x * 2, z * 2 + 1)]).normalized; float u = ((block.x & 15) * 8 + x) / (float)PlanetSurface.Tile, w = ((block.z & 15) * 8 + z) / (float)PlanetSurface.Tile;
                    for (int n = 0; n < 2; n++) { ground.points.Add(new Vector3(x, n == 0 ? y + .03f : y - .2f, z)); /* terrain keeps heights in steps of 2 cm */ ground.normals.Add(up); ground.uv.Add(turned ? new Vector2(1 - u, 1 - w) : new Vector2(u, w)); ground.tints.Add(Color.white); }
                }
            }

            void Face(int axis, int i, int j, int k, bool here, int i1, int j1, int k1)
            {
                // the surface belongs to the ground where the air beyond it lies over the land, and to a wall where it was dug
                int ai = here ? i1 : i, aj = here ? j1 : j, ak = here ? k1 : k; bool onLand = top[Col(ai, ak)] - low - aj * .5f <= dug[P(ai, aj, ak)] / (float)PlanetMines.Unit;
                if (onLand && !Beside(i, k) && !Beside(i1, k1)) return; // the terrain shows it
                int a, b, c, d; // round the edge, so that the face looks along the axis
                if (axis == 0) { a = Q(i, j - 1, k - 1); b = Q(i, j, k - 1); c = Q(i, j, k); d = Q(i, j - 1, k); }
                else if (axis == 1) { a = Q(i - 1, j, k - 1); b = Q(i - 1, j, k); c = Q(i, j, k); d = Q(i, j, k - 1); }
                else { a = Q(i - 1, j - 1, k); b = Q(i, j - 1, k); c = Q(i, j, k); d = Q(i - 1, j, k); }
                if (!here) (b, d) = (d, b); if (!onLand) { Join(a); Join(b); Join(c); Join(a); Join(c); Join(d); }
                var skin = onLand ? ground : walls; int first = skin.points.Count; var flat = Vector3.Cross(at[c] - at[a], at[d] - at[b]).normalized;
                Vertex(a); Vertex(b); Vertex(c); Vertex(d); skin.faces.Add(first); skin.faces.Add(first + 1); skin.faces.Add(first + 2); skin.faces.Add(first); skin.faces.Add(first + 2); skin.faces.Add(first + 3);

                void Join(int v) { if (joint[v] == 0) { hull.points.Add(at[v]); hull.normals.Add(slope[v]); joint[v] = hull.points.Count; } hull.faces.Add(joint[v] - 1); }

                void Vertex(int v)
                {
                    var p = at[v]; int ci = v % V - 1, ck = v / V % V - 1; float depth = top[Col(ci, ck)] - low - p.y;
                    if (onLand)
                    {
                        if (!Hole(ci >> 1, ck >> 1)) p.y -= .06f; // tucked under the terrain's edge, so that no crack shows
                        float u = ((block.x & 15) * 8 + at[v].x) / PlanetSurface.Tile, w = ((block.z & 15) * 8 + at[v].z) / PlanetSurface.Tile; skin.uv.Add(turned ? new Vector2(1 - u, 1 - w) : new Vector2(u, w)); skin.tints.Add(Color.white); skin.normals.Add(slope[v]);
                    }
                    else
                    {
                        skin.uv.Add((axis == 0 ? new Vector2(p.z, p.y) : axis == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y)) * .5f);
                        var tint = Color.Lerp(new Color(.82f, .62f, .42f), new Color(.8f, .78f, .76f), Mathf.SmoothStep(0, 1, (depth - .8f) / 1.2f)) * Mathf.Lerp(1, .5f, depth / 7); tint.a = 0; skin.tints.Add(tint); skin.normals.Add(flat);
                    }
                    skin.points.Add(p);
                }
            }
        }
    }
}

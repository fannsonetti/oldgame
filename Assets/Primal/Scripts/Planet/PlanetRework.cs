using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    // Ground that players have changed, as it is shown: raised and levelled ground in the tiles themselves (PlanetEdits), and whatever was
    // dug (PlanetMines) in blocks of its own, with a hole in the terrain where a dig opens the surface.

    public sealed partial class PlanetTiles
    {
        /// <summary>The tile if it stands ready; it is not asked for otherwise.</summary>
        internal PlanetGround.Tile Ready(int x, int z) => entries.TryGetValue(z * Ground.TilesAround + x, out var e) && e.task.Status == TaskStatus.RanToCompletion ? e.task.Result : null;

        /// <summary>The ground of a tile was changed within samples i0..i1, j0..j1. Returns the tile if it is ready; one still being built is begun again.</summary>
        internal PlanetGround.Tile Refresh(int x, int z, int i0, int j0, int i1, int j1)
        {
            if (!entries.TryGetValue(z * Ground.TilesAround + x, out var e)) return null; var tile = Ready(x, z);
            if (tile != null) Ground.Refresh(tile, x, z, i0, j0, i1, j1); else e.task = Task.Run(() => Ground.Build(x, z)); return tile;
        }
    }

    public sealed partial class PlanetWorld
    {
        /// <summary>The rock players have dug out.</summary>
        public PlanetMines Mines { get; private set; }
        /// <summary>The colour and grain of bare rock underground: the game's own (see Groundwork).</summary>
        [NonSerialized] public Material mineMaterial;
        /// <summary>The surface was raised, levelled or smoothed, here or by the host's word.</summary>
        public event Action<GroundChange> Reworked;
        /// <summary>Something was dug or filled; true if that altered what one sees from above.</summary>
        public event Action<MineChange, bool> Mined;
        /// <summary>Milliseconds the last change took to show, and the mine blocks shown now.</summary>
        public double LastChange { get; private set; }
        public int MineBlocks { get { int n = 0; foreach (var r in Regions) foreach (var p in r.All) n += p.MineBlocks; return n; } }
        float restAt;

        static int Div(int v, int n) => v >= 0 ? v / n : (v + 1) / n - 1;

        /// <summary>The ground's height above the sea at a point of the 1 m lattice, from its tile when that is ready.</summary>
        float Lattice(int x, int z)
        {
            const int n = PlanetSurface.Tile; int tx = Div(x, n), tz = Div(z, n), i = x - tx * n, j = z - tz * n; var key = Ground.Key(tx, tz); var tile = Tiles.Ready(key.x, key.z);
            if (tile == null) return (float)Ground.Height(x, z, out _); if (key.turned) { i = n - i; j = n - j; } return tile.Heights[j * PlanetGround.Samples + i];
        }

        void OpenMines() => Mines = new PlanetMines(Surface, Lattice);

        /// <summary>Before any tile is built: the ground as it was saved.</summary>
        public void RestoreGround(PlanetState s) { if (s == null) return; Ground.Edits.Restore(s.ground); Mines.Restore(s.mines); }
        public void CaptureGround(PlanetState s) { s.ground = Ground.Edits.Capture(); s.mines = Mines.Capture(); }

        /// <summary>Changes the surface, here and on every loaded copy of the place.</summary>
        public void Rework(GroundChange c)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); Ground.Edits.Apply(c); const int n = PlanetSurface.Tile;
            int x0 = c.X - PlanetGround.Around, x1 = c.X + c.W - 1 + PlanetGround.Around, z0 = c.Z - PlanetGround.Around, z1 = c.Z + c.H - 1 + PlanetGround.Around;
            for (int tz = Div(z0 - 1, n); tz <= Div(z1, n); tz++) for (int tx = Div(x0 - 1, n); tx <= Div(x1, n); tx++) // a tile's last samples are its neighbour's first
            {
                int i0 = Math.Max(0, x0 - tx * n), i1 = Math.Min(n, x1 - tx * n), j0 = Math.Max(0, z0 - tz * n), j1 = Math.Min(n, z1 - tz * n); if (i0 > i1 || j0 > j1) continue;
                var key = Ground.Key(tx, tz); if (key.turned) (i0, j0, i1, j1) = (n - i1, n - j1, n - i0, n - j0);
                var tile = Tiles.Refresh(key.x, key.z, i0, j0, i1, j1);
                foreach (var r in Regions) foreach (var p in r.All) if (p.X == key.x && p.Z == key.z) { p.Reground(tile ?? Ground.Build(key.x, key.z), i0, j0, i1, j1, r.Drawn); Grounded(r, p); }
            }
            Remesh(Mines.Resurfaced(c)); LastChange = clock.Elapsed.TotalMilliseconds; Reworked?.Invoke(c);
        }

        /// <summary>Digs or fills, here and on every loaded copy of the place. False if nothing changed.</summary>
        public bool Mine(MineChange c)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); bool above = Opens(c); var shown = Mines.Apply(c); if (shown.Count == 0) return false;
            Remesh(shown); LastChange = clock.Elapsed.TotalMilliseconds; Mined?.Invoke(c, above || Opens(c)); return true;
        }

        bool Opens(MineChange c)
        {
            int r = Mathf.CeilToInt(c.Radius) + 1, x = (int)Math.Floor(c.MidX), z = (int)Math.Floor(c.MidZ); if (c.MidY + r + 1 < Lattice(x, z) - 8) return false;
            for (int k = z - r; k <= z + r; k++) for (int i = x - r; i <= x + r; i++) if (Mines.Hole(i, k)) return true; return false;
        }

        void Remesh(HashSet<Vector3Int> blocks)
        {
            if (blocks.Count == 0) return; const int per = PlanetSurface.Tile / PlanetMines.Span;
            foreach (var r in Regions) foreach (var p in r.All)
            {
                bool any = false; foreach (var at in blocks) if (at.x / per == p.X && at.z / per == p.Z) { p.Remine(at, r.Drawn); any = true; }
                if (any) p.CutHoles();
            }
            Physics.SyncTransforms();
        }

        /// <summary>Metres a surface change raised the ground at a canonical place.</summary>
        internal float Rise(GroundChange c, double x, double z)
        {
            double Near(double v, double mid) { double p = Surface.Period, d = v - mid; return mid + d - Math.Round(d / p) * p; }
            float up = c.Rise(Near(x, c.MidX), Near(z, c.MidZ)); return up != 0 ? up : c.Rise(Near(-x, c.MidX), Near(-z, c.MidZ));
        }

        void TendMines(PlanetRegion region) { if (Mines.Any) region.Mine(points); }
        void RestMines() { if (!Mines.Any || Time.unscaledTime < restAt) return; restAt = Time.unscaledTime + 10; Mines.Rest(60); }
    }

    public sealed partial class PlanetRegion
    {
        /// <summary>Metres from a player at which blocks under the ground are made and let go. Those at the surface stay as long as their tile.</summary>
        public const float MineReach = 56, MineKeep = 80;
        /// <summary>Milliseconds a frame for making blocks that have come near.</summary>
        const double MineBudget = 4;
        readonly List<(float far, Patch patch, Vector3Int at)> due = new List<(float, Patch, Vector3Int)>(); float mineAt;

        internal void Mine(List<Vector3> around)
        {
            if (due.Count == 0 && Time.unscaledTime < mineAt) return; mineAt = Time.unscaledTime + .2f; due.Clear();
            foreach (var p in patches.Values) p.Want(around, due); if (due.Count == 0) return;
            due.Sort((a, b) => a.far.CompareTo(b.far)); var clock = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
            while (n < due.Count && clock.Elapsed.TotalMilliseconds < MineBudget) { due[n].patch.Remine(due[n].at, drawn); n++; }
            foreach (var p in patches.Values) p.CutHoles(); due.RemoveRange(0, n);
        }

        public sealed partial class Patch
        {
            sealed class MineView { public GameObject root; public Mesh rock, land, skin, shade; public MeshRenderer ground; }
            readonly Dictionary<Vector3Int, MineView> mined = new Dictionary<Vector3Int, MineView>(); readonly List<Vector3Int> leaving = new List<Vector3Int>(); bool holed, holesDue;
            public int MineBlocks => mined.Count;
            /// <summary>Square metres of terrain left out.</summary>
            public int Holes { get; private set; }

            /// <summary>Takes a changed stretch of the tile's samples over.</summary>
            internal void Reground(PlanetGround.Tile tile, int i0, int j0, int i1, int j1, bool drawn)
            {
                const int n = PlanetGround.Samples; int w = i1 - i0 + 1, h = j1 - j0 + 1; var heights = new float[h, w];
                for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) heights[Turned ? h - 1 - j : j, Turned ? w - 1 - i : i] = (float)((tile.Heights[(j0 + j) * n + i0 + i] - PlanetGround.Lowest) / PlanetGround.Range);
                data.SetHeights(Turned ? n - 1 - i1 : i0, Turned ? n - 1 - j1 : j0, heights);
                if (dress != null)
                {
                    for (int k = 0; k < control.Length; k++) { UnityEngine.Object.Destroy(control[k]); control[k] = Picture(tile.Control[k], PlanetGround.WaterSamples, FilterMode.Bilinear); dress.SetTexture(k == 0 ? "_Control" : "_Control" + k, control[k]); }
                    if (tile.Level != null) { if (level) UnityEngine.Object.Destroy(level); level = Picture(tile.Level, Tile, FilterMode.Point); dress.SetTexture("_PrimalWaterMap", level); }
                    Sow(tile); Dress();
                }
                if (!tile.Wet && !tile.Icy && !water && !ice && !pack) return;
                foreach (Transform t in Root.transform) if (t.name == "Water" || t.name == "Ice") { t.gameObject.SetActive(false); UnityEngine.Object.Destroy(t.gameObject); }
                if (water) UnityEngine.Object.Destroy(water); if (ice) UnityEngine.Object.Destroy(ice); if (pack) UnityEngine.Object.Destroy(pack); water = ice = pack = null; packed = null; lifted = 0;
                if (tile.Wet) water = Water(tile); if (tile.Icy && world.iceMaterial) { ice = Ice(tile, false, out _); pack = Ice(tile, true, out packed); Rise(); }
                Show(drawn);
            }

            // ---------------------------------------------------------------- mines
            Vector3 Corner(Vector3Int at)
            {
                const int per = Tile / PlanetMines.Span, s = PlanetMines.Span; float x = (at.x - X * per) * s, z = (at.z - Z * per) * s; return new Vector3(Turned ? Tile - x : x, at.y * s - (float)PlanetGround.Lowest, Turned ? Tile - z : z);
            }
            float Far(Vector3Int at, List<Vector3> around)
            {
                const float half = PlanetMines.Span * .5f; var mid = Root.transform.position + Corner(at) + new Vector3(Turned ? -half : half, half, Turned ? -half : half); float least = float.MaxValue;
                foreach (var p in around) least = Mathf.Min(least, (p - mid).sqrMagnitude); return Mathf.Sqrt(least);
            }

            /// <summary>Names the blocks that should be here and are not, and lets go of those far under the ground nobody is near.</summary>
            internal void Want(List<Vector3> around, List<(float, Patch, Vector3Int)> due)
            {
                var chunks = world.Mines.Chunks(X, Z); if (chunks == null) return;
                foreach (var (at, surface) in chunks)
                {
                    float far = Far(at, around); bool here = mined.ContainsKey(at);
                    if (!here && (surface || far < MineReach)) due.Add((far, this, at)); else if (here && !surface && far > MineKeep) leaving.Add(at);
                }
                foreach (var at in leaving) Let(at); leaving.Clear();
            }

            /// <summary>Makes a block as it is now, if there is anything to it.</summary>
            internal void Remine(Vector3Int at, bool drawn)
            {
                Let(at); holesDue = true; var chunks = world.Mines.Chunks(X, Z); if (chunks == null || !chunks.Exists(c => c.at == at)) return;
                MineMesh.Build(world.Mines, at, Turned, out var rock, out var land, out var skin, out var shade); var view = new MineView { rock = rock, land = land, skin = skin, shade = shade }; mined[at] = view; if (!rock && !land) return;
                view.root = new GameObject("Mine " + at.x + " " + at.y + " " + at.z); view.root.transform.SetParent(Root.transform, false); view.root.transform.localPosition = Corner(at); if (Turned) view.root.transform.localRotation = Quaternion.Euler(0, 180, 0);
                if (rock)
                {
                    // its roofs keep the sun out, which the terrain does not
                    var r = Part("Rock", rock, skin); r.sharedMaterial = world.mineMaterial ? world.mineMaterial : world.groundMaterial; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.gameObject.AddComponent<MineWall>();
                    var dark = new GameObject("Shadow"); dark.transform.SetParent(view.root.transform, false); dark.AddComponent<MeshFilter>().sharedMesh = shade; var d = dark.AddComponent<MeshRenderer>(); d.sharedMaterial = r.sharedMaterial; d.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; d.enabled = drawn;
                }
                if (land) { var r = Part("Ground", land, land); r.sharedMaterial = world.terrainMaterial ? world.terrainMaterial : paint; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; if (dress != null) r.SetPropertyBlock(dress); view.ground = r; }

                MeshRenderer Part(string name, Mesh mesh, Mesh solid)
                {
                    var go = new GameObject(name); go.transform.SetParent(view.root.transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshCollider>().sharedMesh = solid; var r = go.AddComponent<MeshRenderer>(); r.enabled = drawn; return r;
                }
            }

            void Let(Vector3Int at)
            {
                if (!mined.TryGetValue(at, out var v)) return; mined.Remove(at); if (v.root) { v.root.SetActive(false); UnityEngine.Object.Destroy(v.root); } Drop(v);
            }

            /// <summary>Leaves out the terrain where blocks show the ground, once they all stand: until then it stays whole and solid.</summary>
            internal void CutHoles()
            {
                if (!holesDue) return; var chunks = world.Mines.Chunks(X, Z); if (chunks == null) return;
                bool any = false; foreach (var (at, surface) in chunks) if (surface) { any = true; if (!mined.ContainsKey(at)) return; }
                holesDue = false; if (!any && !holed) return; var solid = new bool[Tile, Tile]; for (int j = 0; j < Tile; j++) for (int i = 0; i < Tile; i++) solid[j, i] = true; const int s = PlanetMines.Span, per = Tile / s; Holes = 0;
                foreach (var (at, surface) in chunks) if (surface) for (int k = 0; k < s; k++) for (int i = 0; i < s; i++)
                {
                    int x = (at.x - X * per) * s + i, z = (at.z - Z * per) * s + k, c = Turned ? Tile - 1 - x : x, r = Turned ? Tile - 1 - z : z; if (!solid[r, c] || !world.Mines.Hole(at.x * s + i, at.z * s + k)) continue; solid[r, c] = false; Holes++;
                }
                data.SetHoles(0, 0, solid); holed = Holes > 0; terrain.heightmapPixelError = holed ? .1f : 3; // at full detail its edge lies where the blocks meet it
            }

            void DressMines() { foreach (var v in mined.Values) if (v.ground) v.ground.SetPropertyBlock(dress); }
            void CloseMines() { foreach (var v in mined.Values) Drop(v); mined.Clear(); }
            static void Drop(MineView v) { if (v.rock) UnityEngine.Object.Destroy(v.rock); if (v.land) UnityEngine.Object.Destroy(v.land); if (v.skin) UnityEngine.Object.Destroy(v.skin); if (v.shade) UnityEngine.Object.Destroy(v.shade); }
        }
    }
}

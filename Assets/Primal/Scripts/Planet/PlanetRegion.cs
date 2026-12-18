using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Ground tiles built in the background and kept for a while. One store serves every region, so a tile is only built once.</summary>
    public sealed class PlanetTiles
    {
        sealed class Entry { public Task<PlanetGround.Tile> task; public int used; }
        readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>(); readonly int capacity; int clock;
        public readonly PlanetGround Ground;
        public int Built { get; private set; }
        public int Kept => entries.Count;
        public PlanetTiles(PlanetGround ground, int capacity = 320) { Ground = ground; this.capacity = capacity; }

        /// <summary>The tile if it is ready; otherwise null, and it is being built.</summary>
        public PlanetGround.Tile Get(int x, int z)
        {
            int key = z * Ground.TilesAround + x;
            if (!entries.TryGetValue(key, out var e))
            {
                if (entries.Count >= capacity) Trim();
                entries.Add(key, e = new Entry { task = Task.Run(() => Ground.Build(x, z)) }); Built++;
            }
            e.used = ++clock; if (e.task.IsFaulted) throw e.task.Exception; return e.task.IsCompleted ? e.task.Result : null;
        }

        void Trim()
        {
            var old = new List<KeyValuePair<int, Entry>>(entries); old.Sort((a, b) => a.Value.used.CompareTo(b.Value.used));
            for (int i = 0; i < old.Count / 4; i++) if (old[i].Value.task.IsCompleted) entries.Remove(old[i].Key);
        }
    }

    /// <summary>
    /// One flat stretch of Unity space with streamed ground in it. A guest has one, around its own player. The host has one for each
    /// group of players, so players far apart each stand near an origin. The ground is never turned or moved against its players.
    /// </summary>
    public sealed class PlanetRegion : MonoBehaviour
    {
        /// <summary>Metres around a player within which the ground must be solid.</summary>
        public const float Reach = 224;
        const int Tile = PlanetSurface.Tile;
        public PlanetFrame Frame { get; private set; }
        PlanetWorld world; bool drawn = true;
        readonly Dictionary<Vector2Int, Patch> patches = new Dictionary<Vector2Int, Patch>(); readonly List<Vector2Int> passing = new List<Vector2Int>();
        readonly HashSet<Vector2Int> wanted = new HashSet<Vector2Int>();
        public int Patches => patches.Count;
        public IEnumerable<Patch> All => patches.Values;

        internal void Open(PlanetWorld owner, PlanetFrame frame) { world = owner; Frame = frame; }

        /// <summary>Whether the region is in view. Ground out of view stays solid.</summary>
        public bool Drawn { get => drawn; set { if (drawn == value) return; drawn = value; foreach (var p in patches.Values) p.Show(value); } }

        Vector2Int At(Vector3 local) => new Vector2Int(Mathf.FloorToInt((local.x - Frame.Bay.x) / Tile), Mathf.FloorToInt((local.z - Frame.Bay.z) / Tile));

        /// <summary>Whether the ground around a point is there to stand on.</summary>
        public bool Solid(Vector3 local, float reach = 40)
        {
            Vector2Int a = At(local - new Vector3(reach, 0, reach)), b = At(local + new Vector3(reach, 0, reach));
            for (int j = a.y; j <= b.y; j++) for (int i = a.x; i <= b.x; i++) if (!patches.ContainsKey(new Vector2Int(i, j))) return false;
            return true;
        }

        /// <summary>The patch at a local point, or null.</summary>
        public Patch Under(Vector3 local) => patches.TryGetValue(At(local), out var p) ? p : null;

        /// <summary>The standing tree nearest to a point, of all the ground shown here, and where it stands. -1 if there is none.</summary>
        public int NearestTree(Vector3 local, out Vector3 at)
        {
            int best = -1; float least = float.MaxValue; at = default;
            foreach (var p in patches.Values) { int id = p.Nearest(local, out var there); float d = (there - local).sqrMagnitude; if (id >= 0 && d < least) { least = d; best = id; at = there; } }
            return best;
        }

        /// <summary>Keeps ground around the given points and drops the rest. Adds at most <paramref name="budget"/> patches, nearest first. Returns how many are still missing.</summary>
        public int Stream(List<Vector3> around, int budget)
        {
            int missing = 0; wanted.Clear(); passing.Clear();
            while (true)
            {
                Vector2Int next = default; PlanetGround.Tile ready = null; float best = float.MaxValue; (int x, int z, bool turned) key = default; missing = 0;
                foreach (var at in around)
                {
                    Vector2Int a = At(at - new Vector3(Reach + Tile, 0, Reach + Tile)), b = At(at + new Vector3(Reach + Tile, 0, Reach + Tile));
                    for (int j = a.y; j <= b.y; j++)
                        for (int i = a.x; i <= b.x; i++)
                        {
                            float d = Far(at, i, j); if (d > Reach + 96) continue; // a wider ring is kept than is built, so that walking to and fro does nothing
                            var c = new Vector2Int(i, j); if (patches.ContainsKey(c)) { wanted.Add(c); continue; }
                            if (d > Reach + 48) continue;
                            var plane = Frame.PlaneTile(i, j); var k = world.Ground.Key(plane.x, plane.z); var tile = world.Tiles.Get(k.x, k.z); if (d > Reach) continue;
                            missing++; if (tile != null && d < best) { best = d; next = c; ready = tile; key = k; }
                        }
                }
                if (ready == null || budget-- <= 0) break;
                patches.Add(next, new Patch(world, this, next, key.x, key.z, key.turned != Frame.Turned, ready)); wanted.Add(next);
            }
            foreach (var c in patches.Keys) if (!wanted.Contains(c)) passing.Add(c);
            foreach (var c in passing) { patches[c].Close(); patches.Remove(c); }
            return missing;
        }

        /// <summary>Metres from a point to the square of patch (i, j).</summary>
        float Far(Vector3 at, int i, int j)
        {
            float x = at.x - Frame.Bay.x - i * Tile, z = at.z - Frame.Bay.z - j * Tile; x = Mathf.Max(0, -x, x - Tile); z = Mathf.Max(0, -z, z - Tile); return Mathf.Sqrt(x * x + z * z);
        }

        /// <summary>Moves the origin under the ground. The caller moves everything else by the returned amount.</summary>
        internal Vector3 Recentre(Vector3 local)
        {
            var by = Frame.Recentre(local); var step = new Vector2Int(Mathf.RoundToInt(by.x / Tile), Mathf.RoundToInt(by.z / Tile)); if (step == Vector2Int.zero) return Vector3.zero;
            var moved = new List<Patch>(patches.Values); patches.Clear();
            foreach (var p in moved) { p.Cell += step; p.Root.transform.position += by; patches.Add(p.Cell, p); }
            return by;
        }

        internal void Close() { foreach (var p in patches.Values) p.Close(); patches.Clear(); Destroy(gameObject); }

        /// <summary>One tile of solid ground with its fresh water and trees.</summary>
        public sealed class Patch
        {
            public Vector2Int Cell; public readonly int X, Z; public readonly bool Turned; public readonly GameObject Root;
            readonly PlanetWorld world; readonly Terrain terrain; readonly TerrainData data; readonly Material paint; readonly Texture2D colours; readonly Mesh water; readonly List<GameObject> trees = new List<GameObject>(); readonly List<int> ids = new List<int>();

            internal Patch(PlanetWorld world, PlanetRegion region, Vector2Int cell, int x, int z, bool turned, PlanetGround.Tile tile)
            {
                this.world = world; Cell = cell; X = x; Z = z; Turned = turned;
                data = new TerrainData { heightmapResolution = PlanetGround.Samples, alphamapResolution = 16, baseMapResolution = 16 }; data.size = new Vector3(Tile, (float)PlanetGround.Range, Tile);
                data.SetHeights(0, 0, tile.Placed(turned));
                Root = Terrain.CreateTerrainGameObject(data); Root.name = "Ground " + x + " " + z + (turned ? " turned" : ""); Root.transform.SetParent(region.transform, false);
                Root.transform.position = region.Frame.Bay + new Vector3(cell.x * Tile, (float)(WorldPlan.SeaLevel + PlanetGround.Lowest), cell.y * Tile);
                terrain = Root.GetComponent<Terrain>(); terrain.drawInstanced = false; terrain.heightmapPixelError = 3; terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; terrain.drawTreesAndFoliage = false; terrain.allowAutoConnect = true;
                const int n = PlanetGround.Colours; var pixels = new Color32[n * n]; for (int i = 0; i < pixels.Length; i++) pixels[turned ? pixels.Length - 1 - i : i] = world.Colour(tile.Paint[i], i + x * 31 + z * 17);
                colours = new Texture2D(n, n, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; colours.SetPixels32(pixels); colours.Apply(true, true);
                paint = new Material(world.groundMaterial) { mainTexture = colours }; terrain.materialTemplate = paint;
                if (tile.Wet) water = Water(tile);
                Grow(tile); Show(region.Drawn);
            }

            public void Show(bool drawn) { terrain.enabled = drawn; foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = drawn; }

            Mesh Water(PlanetGround.Tile tile)
            {
                const int n = PlanetGround.WaterSamples; var points = new List<Vector3>(); var faces = new List<int>(); float down = (float)-PlanetGround.Lowest;
                int W(int i, int j) => Turned ? n * n - 1 - (j * n + i) : j * n + i; int H(int i, int j) { int k = j * 4 * PlanetGround.Samples + i * 4; return Turned ? PlanetGround.Samples * PlanetGround.Samples - 1 - k : k; }
                for (int j = 0; j < n - 1; j++)
                    for (int i = 0; i < n - 1; i++)
                    {
                        float a = tile.Water[W(i, j)], b = tile.Water[W(i + 1, j)], c = tile.Water[W(i, j + 1)], d = tile.Water[W(i + 1, j + 1)]; if (float.IsNaN(a + b + c + d)) continue;
                        if (tile.Heights[H(i, j)] >= a && tile.Heights[H(i + 1, j)] >= b && tile.Heights[H(i, j + 1)] >= c && tile.Heights[H(i + 1, j + 1)] >= d) continue;
                        int at = points.Count; points.Add(new Vector3(i * 4, a + down, j * 4)); points.Add(new Vector3(i * 4 + 4, b + down, j * 4)); points.Add(new Vector3(i * 4, c + down, j * 4 + 4)); points.Add(new Vector3(i * 4 + 4, d + down, j * 4 + 4));
                        faces.Add(at); faces.Add(at + 2); faces.Add(at + 1); faces.Add(at + 1); faces.Add(at + 2); faces.Add(at + 3);
                    }
                if (points.Count == 0) return null;
                var mesh = new Mesh { name = "Fresh water" }; mesh.SetVertices(points); mesh.SetTriangles(faces, 0); mesh.RecalculateNormals();
                var go = new GameObject("Water") { layer = 4 }; go.transform.SetParent(Root.transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = world.waterMaterial; return mesh;
            }

            /// <summary>Stand-in trees. Places and ids depend on the canonical tile alone.</summary>
            void Grow(PlanetGround.Tile tile)
            {
                if (!world.StandIns) return;
                int seed = GenNoise.Stream(world.Plan.Seed, 90);
                for (int k = 0; k < PlanetWorld.TreesPerTile; k++)
                {
                    int id = (Z * world.Ground.TilesAround + X) * PlanetWorld.TreesPerTile + k; if (world.Gone(id)) continue;
                    int x = 3 + (int)(GenNoise.Unit(seed, id, 0) * (Tile - 6)), z = 3 + (int)(GenNoise.Unit(seed, id, 1) * (Tile - 6)), at = z * PlanetGround.Samples + x; float h = tile.Heights[at];
                    byte paint = tile.Paint[Mathf.Min(z / 4, PlanetGround.Colours - 1) * PlanetGround.Colours + Mathf.Min(x / 4, PlanetGround.Colours - 1)]; if (h < .6f || paint == Biomes.Riverbed || GenNoise.Unit(seed, id, 2) > (Biomes.All[paint].trees + .12f) * world.Plan.Settings.vegetation / 100f) continue;
                    if (Mathf.Abs(tile.Heights[at + 1] - tile.Heights[at - 1]) > 1.2f) continue;
                    var tree = UnityEngine.Object.Instantiate(world.TreeModel, Root.transform); tree.name = "Tree " + id; tree.SetActive(true);
                    tree.transform.localPosition = new Vector3(Turned ? Tile - x : x, h - (float)PlanetGround.Lowest, Turned ? Tile - z : z); trees.Add(tree); ids.Add(id);
                }
            }

            /// <summary>The tree closest to a local point, or -1.</summary>
            public int Nearest(Vector3 local, out Vector3 at)
            {
                int best = -1; float least = float.MaxValue; at = default;
                for (int i = 0; i < trees.Count; i++) { if (!trees[i]) continue; float d = (trees[i].transform.position - local).sqrMagnitude; if (d < least) { least = d; best = ids[i]; at = trees[i].transform.position; } }
                return best;
            }
            public bool Has(int id) { int i = ids.IndexOf(id); return i >= 0 && trees[i]; }
            internal void Fell(int id) { int i = ids.IndexOf(id); if (i >= 0 && trees[i]) { UnityEngine.Object.Destroy(trees[i]); trees[i] = null; } }

            internal void Close()
            {
                UnityEngine.Object.Destroy(Root); UnityEngine.Object.Destroy(data); UnityEngine.Object.Destroy(paint); UnityEngine.Object.Destroy(colours); if (water) UnityEngine.Object.Destroy(water);
            }
        }
    }
}

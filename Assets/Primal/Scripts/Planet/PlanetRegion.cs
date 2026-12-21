using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Ground tiles built in the background and kept for a while. One store serves every region, so a tile is only built once.</summary>
    public sealed partial class PlanetTiles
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
    public sealed partial class PlanetRegion : MonoBehaviour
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
                var made = new Patch(world, this, next, key.x, key.z, key.turned != Frame.Turned, ready); patches.Add(next, made); wanted.Add(next); world.Grounded(this, made);
            }
            foreach (var c in patches.Keys) if (!wanted.Contains(c)) passing.Add(c);
            foreach (var c in passing) { patches[c].Close(); patches.Remove(c); }
            return missing;
        }

        /// <summary>The tide has moved.</summary>
        internal void Rise() { foreach (var p in patches.Values) p.Rise(); }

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
            foreach (var p in moved) { p.Cell += step; p.Root.transform.position += by; p.Dress(); patches.Add(p.Cell, p); }
            return by;
        }

        internal void Close() { foreach (var p in patches.Values) p.Close(); patches.Clear(); Destroy(gameObject); }

        /// <summary>One tile of solid ground with its fresh water and trees.</summary>
        public sealed partial class Patch
        {
            public Vector2Int Cell; public readonly int X, Z; public readonly bool Turned; public readonly GameObject Root;
            readonly PlanetWorld world; readonly Terrain terrain; readonly TerrainData data; readonly Material paint; readonly Texture2D colours; Mesh water, ice, pack; Transform packed; float lifted; readonly Texture2D[] control; Texture2D level; readonly MaterialPropertyBlock dress; readonly List<GameObject> trees = new List<GameObject>(); readonly List<int> ids = new List<int>();

            internal Patch(PlanetWorld world, PlanetRegion region, Vector2Int cell, int x, int z, bool turned, PlanetGround.Tile tile)
            {
                this.world = world; Cell = cell; X = x; Z = z; Turned = turned;
                data = new TerrainData { heightmapResolution = PlanetGround.Samples, alphamapResolution = 16, baseMapResolution = 16 }; data.size = new Vector3(Tile, (float)PlanetGround.Range, Tile);
                data.SetHeights(0, 0, tile.Placed(turned));
                Root = Terrain.CreateTerrainGameObject(data); Root.name = "Ground " + x + " " + z + (turned ? " turned" : ""); Root.transform.SetParent(region.transform, false);
                Root.transform.position = region.Frame.Bay + new Vector3(cell.x * Tile, (float)(WorldPlan.SeaLevel + PlanetGround.Lowest), cell.y * Tile);
                terrain = Root.GetComponent<Terrain>(); terrain.drawInstanced = false; terrain.heightmapPixelError = 3; terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; terrain.drawTreesAndFoliage = false; terrain.allowAutoConnect = true;
                if (world.terrainMaterial)
                {
                    terrain.basemapDistance = 1000; terrain.materialTemplate = world.terrainMaterial; dress = new MaterialPropertyBlock(); control = new Texture2D[tile.Control.Length];
                    for (int k = 0; k < control.Length; k++) { control[k] = Picture(tile.Control[k], PlanetGround.WaterSamples, FilterMode.Bilinear); dress.SetTexture(k == 0 ? "_Control" : "_Control" + k, control[k]); }
                    if (tile.Level != null) { level = Picture(tile.Level, Tile, FilterMode.Point); dress.SetTexture("_PrimalWaterMap", level); }
                    Dress();
                }
                else
                {
                const int n = PlanetGround.Colours; var pixels = new Color32[n * n]; for (int i = 0; i < pixels.Length; i++) pixels[turned ? pixels.Length - 1 - i : i] = world.Colour(tile.Paint[i], i + x * 31 + z * 17);
                colours = new Texture2D(n, n, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; colours.SetPixels32(pixels); colours.Apply(true, true);
                paint = new Material(world.groundMaterial) { mainTexture = colours }; terrain.materialTemplate = paint;
                }
                if (tile.Wet) water = Water(tile); if (tile.Icy && world.iceMaterial) { ice = Ice(tile, false, out _); pack = Ice(tile, true, out packed); Rise(); }
                Grow(tile); Show(region.Drawn);
            }

            /// <summary>The tile's heights on the graphics card, one sample a metre, both edges included.</summary>
            public Texture HeightMap => data.heightmapTexture;

            Texture2D Picture(Color32[] texels, int side, FilterMode filter)
            {
                if (Turned) { texels = (Color32[])texels.Clone(); Array.Reverse(texels); }
                var t = new Texture2D(side, side, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = filter }; t.SetPixels32(texels); t.Apply(false, true); return t;
            }

            /// <summary>Hands the terrain its own maps; again after a move, since the water map lies at a world position.</summary>
            internal void Dress()
            {
                if (dress == null) return; var p = Root.transform.position;
                dress.SetVector("_PrimalWaterRect", level ? new Vector4(p.x, p.z, 1f / Tile, 1f / Tile) : Vector4.zero); terrain.SetSplatMaterialPropertyBlock(dress); DressMines();
            }

            public void Show(bool drawn) { terrain.enabled = drawn; foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = drawn; }

            /// <summary>Lifts the sea's ice with the tide, in steps too small to see, since each one moves a collider.</summary>
            internal void Rise()
            {
                if (!packed) return; float to = world.Tides.At((X + .5) * Tile, (Z + .5) * Tile); if (Mathf.Abs(to - lifted) < .01f) return;
                lifted = to; packed.localPosition = Vector3.up * to;
            }

            (double x, double z) Plane(Vector3 p) => (X * (double)Tile + (Turned ? Tile - p.x : p.x), Z * (double)Tile + (Turned ? Tile - p.z : p.z));

            Mesh Water(PlanetGround.Tile tile)
            {
                const int n = PlanetGround.WaterSamples; var points = new List<Vector3>(); var faces = new List<int>(); var depths = new List<Vector4>(); var solids = new List<Vector4>(); var flows = new List<Vector2>(); var tints = new List<Color>(); float down = (float)-PlanetGround.Lowest;
                int W(int i, int j) => Turned ? n * n - 1 - (j * n + i) : j * n + i; int H(int i, int j) { int k = j * 4 * PlanetGround.Samples + i * 4; return Turned ? PlanetGround.Samples * PlanetGround.Samples - 1 - k : k; }
                for (int j = 0; j < n - 1; j++)
                    for (int i = 0; i < n - 1; i++)
                    {
                        float a = tile.Water[W(i, j)], b = tile.Water[W(i + 1, j)], c = tile.Water[W(i, j + 1)], d = tile.Water[W(i + 1, j + 1)]; if (float.IsNaN(a + b + c + d)) continue;
                        if (tile.Heights[H(i, j)] >= a && tile.Heights[H(i + 1, j)] >= b && tile.Heights[H(i, j + 1)] >= c && tile.Heights[H(i + 1, j + 1)] >= d) continue;
                        if (world.iceMaterial && tile.Ice[W(i, j)] > 0 && tile.Ice[W(i + 1, j)] > 0 && tile.Ice[W(i, j + 1)] > 0 && tile.Ice[W(i + 1, j + 1)] > 0) continue; // under ice
                        for (int k = 0; k < 4; k++)
                        {
                            int w = W(i + (k & 1), j + (k >> 1)); var s = tile.Streams[w]; var p = Plane(new Vector3((i + (k & 1)) * 4, 0, (j + (k >> 1)) * 4)); depths.Add(new Vector4(Mathf.Max(0, tile.Water[w] - tile.Heights[H(i + (k & 1), j + (k >> 1))]), 0, world.Tides.Share(p.x, p.z), world.Tides.Drains(p.x, p.z, tile.Water[w]))); solids.Add(SeaWaves.Solid(world.Surface, p.x, p.z));
                            flows.Add(Turned ? new Vector2(-s.x, -s.z) : new Vector2(s.x, s.z)); tints.Add(new Color(1, 1 - .5f * Mathf.Clamp01(s.speed * 2 - 1), s.speed, 1));
                        }
                        int at = points.Count; points.Add(new Vector3(i * 4, a + down, j * 4)); points.Add(new Vector3(i * 4 + 4, b + down, j * 4)); points.Add(new Vector3(i * 4, c + down, j * 4 + 4)); points.Add(new Vector3(i * 4 + 4, d + down, j * 4 + 4));
                        faces.Add(at); faces.Add(at + 2); faces.Add(at + 1); faces.Add(at + 1); faces.Add(at + 2); faces.Add(at + 3);
                    }
                if (points.Count == 0) return null;
                var mesh = new Mesh { name = "Fresh water" }; mesh.SetVertices(points); mesh.SetUVs(0, depths); mesh.SetUVs(1, flows); mesh.SetUVs(2, solids); mesh.SetColors(tints); mesh.SetTriangles(faces, 0); mesh.RecalculateNormals();
                var go = new GameObject("Water") { layer = 4 }; go.transform.SetParent(Root.transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = world.freshMaterial ? world.freshMaterial : world.waterMaterial; return mesh;
            }

            /// <summary>Metres the ice stands out of the water, and the height of the edge it shows there.</summary>
            const float Freeboard = .1f, Lip = .5f;
            /// <summary>Metres an ice shelf stands higher than pack ice, once the sea under it is deep enough to float it.</summary>
            const float ShelfRise = 2.2f;

            /// <summary>Solid ice over the frozen part of the sea, rivers and lakes: a sheet cut where the tile's ice field passes 0, with a lip along the cut. It can be walked on.</summary>
            /// <param name="sea">The sea's ice, which rises and falls with the tide, or that of rivers and lakes.</param>
            Mesh Ice(PlanetGround.Tile tile, bool sea, out Transform placed)
            {
                placed = null;
                const int n = PlanetGround.WaterSamples; var points = new List<Vector3>(); var faces = new List<int>(); float down = (float)-PlanetGround.Lowest; var corners = new (Vector3 at, float ice, float ground, bool fresh)[4]; var cut = new List<(Vector3 at, bool edge)>();
                for (int j = 0; j < n - 1; j++)
                    for (int i = 0; i < n - 1; i++)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            int ci = i + (k >= 2 ? 1 : 0), cj = j + (k == 1 || k == 2 ? 1 : 0), w = cj * n + ci, h = cj * 4 * PlanetGround.Samples + ci * 4; // clockwise from above
                            if (Turned) { w = n * n - 1 - w; h = PlanetGround.Samples * PlanetGround.Samples - 1 - h; }
                            bool fresh = !float.IsNaN(tile.Water[w]); float level = (fresh ? tile.Water[w] : ShelfRise * Mathf.Clamp01(tile.Ice[w] - 1) * Mathf.Clamp01(-tile.Heights[h] / 3)) + Freeboard; corners[k] = (new Vector3(ci * 4, level + down, cj * 4), tile.Ice[w], tile.Heights[h] - level, fresh);
                        }
                        // a river's level is known for a few metres beyond its water: carry it on under the bank, so the sheet runs into the ground there
                        int wet = -1; for (int k = 0; k < 4; k++) if (corners[k].fresh) wet = k;
                        if (wet >= 0) for (int k = 0; k < 4; k++) if (!corners[k].fresh)
                        {
                            float rise = corners[k].ground + Freeboard - (corners[wet].at.y - down); if (rise < 0) continue; // ground above plain 0, less the sheet's height
                            corners[k] = (new Vector3(corners[k].at.x, corners[wet].at.y, corners[k].at.z), corners[wet].ice, rise, true);
                        }
                        bool any = false, over = false; foreach (var c in corners) { any |= c.ice > 0; over |= c.ground < (sea ? 1.5f : 0); }
                        if (!any || !over || corners[0].fresh == sea || corners[0].fresh != corners[1].fresh || corners[1].fresh != corners[2].fresh || corners[2].fresh != corners[3].fresh) continue;
                        cut.Clear();
                        for (int k = 0; k < 4; k++)
                        {
                            var a = corners[k]; var b = corners[(k + 1) & 3]; if (a.ice > 0) cut.Add((a.at, false));
                            if (a.ice > 0 == b.ice > 0) continue; var rim = Vector3.Lerp(a.at, b.at, a.ice / (a.ice - b.ice)); if (sea) rim.y = (a.ice > 0 ? a : b).at.y; cut.Add((rim, true)); // a shelf ends in a wall
                        }
                        int first = points.Count; foreach (var c in cut) points.Add(c.at); for (int k = 2; k < cut.Count; k++) { faces.Add(first); faces.Add(first + k - 1); faces.Add(first + k); }
                        for (int k = 0; k < cut.Count; k++)
                        {
                            var a = cut[k]; var b = cut[(k + 1) % cut.Count]; if (!a.edge || !b.edge || cut.Count < 3) continue;
                            Vector3 under = a.at + Vector3.down * Lip, beside = b.at + Vector3.down * Lip; if (sea) under.y = beside.y = down + Freeboard - Lip;
                            int at = points.Count; points.Add(a.at); points.Add(b.at); points.Add(under); points.Add(beside);
                            faces.Add(at); faces.Add(at + 2); faces.Add(at + 1); faces.Add(at + 1); faces.Add(at + 2); faces.Add(at + 3);
                        }
                    }
                if (points.Count == 0) return null;
                // drifted snow and bare blue ice, by canonical place
                var tints = new List<Color>(); int seed = GenNoise.Stream(world.Plan.Seed, 91); double globe = world.Surface.Radius;
                foreach (var p in points)
                {
                    var q = Plane(p); var d = world.Surface.Direction(q.x, q.z); double s = globe / 19;
                    var tint = Color.Lerp(new Color(.66f, .84f, 1), new Color(1.12f, 1.1f, 1.06f), Mathf.Clamp01(.55f + 1.1f * (float)GenNoise.Fbm(seed, d.x * s, d.y * s, d.z * s, 2)));
                    // an overworld's lakes freeze dark and clear, its shelves are old snow
                    if (world.Plan.Settings.Overworld) tint = sea ? Color.Lerp(tint, new Color(1.14f, 1.14f, 1.12f), Mathf.Clamp01((p.y - down - Freeboard) / ShelfRise) * .8f) : tint * new Color(.74f, .88f, .96f);
                    tint.a = 0; tints.Add(tint);
                }
                var mesh = new Mesh { name = "Ice" }; mesh.SetVertices(points); mesh.SetColors(tints); mesh.SetTriangles(faces, 0); mesh.RecalculateNormals();
                var go = new GameObject("Ice"); go.transform.SetParent(Root.transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = world.iceMaterial; go.AddComponent<MeshCollider>().sharedMesh = mesh; placed = go.transform; return mesh;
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
                CloseMines(); UnityEngine.Object.Destroy(Root); UnityEngine.Object.Destroy(data); UnityEngine.Object.Destroy(paint); UnityEngine.Object.Destroy(colours); if (water) UnityEngine.Object.Destroy(water); if (ice) UnityEngine.Object.Destroy(ice); if (pack) UnityEngine.Object.Destroy(pack); if (level) UnityEngine.Object.Destroy(level);
                if (control != null) foreach (var c in control) UnityEngine.Object.Destroy(c);
            }
        }
    }
}

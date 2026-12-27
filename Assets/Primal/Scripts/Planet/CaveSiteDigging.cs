using System;
using System.Collections.Generic;
using Primal.Caves;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Primal.Planet
{
    // Digging in a cave. What players dig is kept by PlanetMines as anywhere else, and only that needs saving. The cave's own
    // rock is trimmed where a dig cut into it, and the surface of the dig is trimmed where it stands out into the cave. Each
    // goes on a little way behind the other, out of sight, so there is never a gap between them.
    public sealed partial class CaveSiteView
    {
        /// <summary>How far the two surfaces go on behind each other. More than the blocks' surface is off from the field it is made from.</summary>
        const float Lap = 0.1f;
        /// <summary>Longest side of a triangle along the edge of a dig.</summary>
        const float Fine = 0.3f;
        /// <summary>How far from the cave's rock the hollow is measured, when only the edge matters.</summary>
        const float Close = 0.5f;

        sealed class Piece { public CaveRock Whole; public GameObject Shown; public MeshFilter Dark; public bool Struck; public Bounds Dug; }
        sealed class Patched { public Mesh Whole; public GameObject Shown; public bool Struck; public Bounds Dug; }

        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Patched> patches = new List<Patched>();
        readonly Dictionary<Vector2Int, TerrainData> grounds = new Dictionary<Vector2Int, TerrainData>();
        readonly Dictionary<Vector2Int, Terrain> terrains = new Dictionary<Vector2Int, Terrain>();
        readonly Dictionary<Vector3Int, Piece> blocks = new Dictionary<Vector3Int, Piece>();
        readonly Dictionary<Vector3Int, GameObject> blockLand = new Dictionary<Vector3Int, GameObject>();
        readonly Dictionary<Vector3Int, sbyte> known = new Dictionary<Vector3Int, sbyte>();
        readonly HashSet<Vector2Int> mouthSquares = new HashSet<Vector2Int>(), holed = new HashSet<Vector2Int>();
        Dictionary<Vector2Int, MaterialPropertyBlock> dresses;
        Transform caveRoot;
        Material[] materials;
        Material landMaterial;
        CaveCut openLand;
        /// <summary>The cave never changes, so what was measured for one blow serves the next.</summary>
        readonly Dictionary<Vector3, float> near = new Dictionary<Vector3, float>();
        readonly Dictionary<Vector3, Vector3> slopes = new Dictionary<Vector3, Vector3>();
        /// <summary>The same for the digs, which only holds until the next blow.</summary>
        readonly Dictionary<Vector3, Vector3> dugSlopes = new Dictionary<Vector3, Vector3>();

        /// <summary>What was dug here. It knows of the cave.</summary>
        public PlanetMines Mines { get; private set; }
        /// <summary>Milliseconds the last blow took to show.</summary>
        public double LastBlow { get; private set; }

        void OpenMines()
        {
            foreach (var hole in mouth.Holes) mouthSquares.Add(new Vector2Int(hole.Key, hole.Value));
            MeasureCrag();
            Mines = new PlanetMines(ground.Plan.Surface, HeightAt) { Hollow = HollowAt };
        }

        void CloseMines()
        {
            pieces.Clear(); patches.Clear(); grounds.Clear(); terrains.Clear(); blocks.Clear(); blockLand.Clear(); holed.Clear(); near.Clear(); slopes.Clear();
        }

        /// <summary>Height of the rock at the corners of the mouth's squares, where the crag stands on the land.</summary>
        readonly Dictionary<Vector2Int, float> crag = new Dictionary<Vector2Int, float>();

        /// <summary>
        /// Digs count what lies under the land's surface as rock, so there the crag must be part of the land. A height for every
        /// metre cannot follow its steep sides. It takes the highest rock near by, and the hollow says where the air begins.
        /// </summary>
        void MeasureCrag()
        {
            foreach (var hole in mouthSquares)
                for (int n = 0; n < 4; n++)
                {
                    var at = new Vector2Int(hole.x + (n & 1), hole.y + (n >> 1));
                    if (crag.ContainsKey(at)) continue;
                    bool within = true;
                    for (int k = 0; k < 4; k++) within &= mouthSquares.Contains(new Vector2Int(at.x - (k & 1), at.y - (k >> 1)));
                    if (!within) continue;
                    float top = HeightAt(at.x, at.y);
                    var plan = ToPlan(at.x, 0, at.y);
                    foreach (var p in entrance.Points)
                        if ((p.x - plan.x) * (p.x - plan.x) + (p.z - plan.z) * (p.z - plan.z) < 1.6f * 1.6f) top = Mathf.Max(top, (float)(p.y + Site.Base) + 0.3f);
                    crag.Add(at, top);
                }
        }

        float HeightAt(int x, int z)
        {
            if (crag.TryGetValue(new Vector2Int(x, z), out float rock)) return rock;
            int tx = Mathf.FloorToInt(x / (float)Tile), tz = Mathf.FloorToInt(z / (float)Tile);
            return tiles.TryGetValue(new Vector2Int(tx, tz), out var t) ? t.Heights[(z - tz * Tile) * PlanetGround.Samples + x - tx * Tile] : (float)ground.Height(x, z, out _);
        }

        sbyte HollowAt(int x, int y, int z)
        {
            var at = new Vector3Int(x, y, z);
            if (known.TryGetValue(at, out sbyte v)) return v;
            const float far = sbyte.MaxValue / (float)PlanetMines.Unit;
            return known[at] = (sbyte)Mathf.RoundToInt(hollow.At(ToPlan(x * 0.5, y * 0.5, z * 0.5), far) * PlanetMines.Unit);
        }

        /// <summary>From a place in the land, with its height above the sea, to the cave's plan.</summary>
        Vector3 ToPlan(double x, double y, double z)
        {
            var p = Site.ToPlan(new CaveVec2(x, z));
            return new Vector3((float)p.X, (float)(y - Site.Base), (float)p.Y);
        }

        (double x, double y, double z) ToLand(Vector3 plan)
        {
            var p = Site.ToGround(new CaveVec2(plan.x, plan.z));
            return (p.X, plan.y + Site.Base, p.Y);
        }

        /// <summary>From the scene to the land, as a change needs it.</summary>
        public (double x, double y, double z) Place(Vector3 scene) => (scene.x + corner.x * (double)Tile, scene.y - WorldPlan.SeaLevel, scene.z + corner.y * (double)Tile);

        /// <summary>One blow at a place in the scene. False if there is nothing to take, or to fill.</summary>
        public bool Strike(Vector3 scene, float radius, bool fill)
        {
            var p = Place(scene);
            var change = MineChange.At(p.x, p.y, p.z, radius, fill);
            return Mines.Would(change) && Apply(change);
        }

        /// <summary>
        /// A dig where a tool meets the rock, with the game's own measures. Struck straight on, a level floor may hold no point
        /// of the mines' lattice within the ball, and count as nothing to dig. Then the blow goes a little deeper.
        /// </summary>
        public bool Dig(Vector3 hit, Vector3 along, out Vector3 middle)
        {
            middle = hit + along * (GroundRules.DigBite - GroundRules.DigRadius);
            if (Strike(middle, GroundRules.DigRadius, false)) return true;
            middle += along * 0.2f;
            return Strike(middle, GroundRules.DigRadius, false);
        }

        public bool Apply(MineChange change)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var shown = Mines.Apply(change);
            if (shown.Count == 0) return false;
            // Its field reaches a little past the ball.
            float reach = change.Radius + sbyte.MaxValue / (float)PlanetMines.Unit;
            Show(shown, new Bounds(ToPlan(change.MidX, change.MidY, change.MidZ), Vector3.one * (2f * reach)));
            LastBlow = clock.Elapsed.TotalMilliseconds;
            return true;
        }

        /// <summary>Takes saved digs over and shows them.</summary>
        public void Restore(List<GroundRecord> records)
        {
            Mines.Restore(records);
            var all = new HashSet<Vector3Int>(blocks.Keys);
            all.UnionWith(blockLand.Keys);
            foreach (var t in tiles.Keys)
            {
                var list = Mines.Chunks(ground.Key(t.x, t.y).x, t.y);
                if (list != null) foreach (var c in list) all.Add(c.at);
            }
            Show(all, new Bounds(Vector3.zero, Vector3.one * 1e6f));
        }

        /// <summary>Metres outside everything open: the cave, its mouth and the digs. Negative in the open. For checks.</summary>
        public float Rock(Vector3 scene)
        {
            var p = Place(scene);
            return Mathf.Min(Mines.Dug(p.x, p.y, p.z), hollow.At(ToPlan(p.x, p.y, p.z), 1.2f));
        }

        /// <summary>Whether a place in the scene lies in rock, farther than this from everything open. For checks.</summary>
        public bool InRock(Vector3 scene, float farther)
        {
            var p = Place(scene);
            if (Mines.Dug(p.x, p.y, p.z) <= farther) return false;
            var plan = ToPlan(p.x, p.y, p.z);
            return !hollow.Inside(plan) && hollow.At(plan, farther + 0.01f) > farther;
        }

        /// <summary>Metres a place in the scene lies above the land; negative under it. For checks.</summary>
        public float Above(Vector3 scene)
        {
            var p = Place(scene);
            return (float)p.y - Surface(p.x, p.z);
        }

        /// <summary>The land with its hill and crag, straight between the metres.</summary>
        float Surface(double x, double z)
        {
            int i = (int)Math.Floor(x), k = (int)Math.Floor(z);
            float u = (float)(x - i), v = (float)(z - k);
            return Mathf.Lerp(Mathf.Lerp(HeightAt(i, k), HeightAt(i + 1, k), u), Mathf.Lerp(HeightAt(i, k + 1), HeightAt(i + 1, k + 1), u), v);
        }

        /// <param name="area">Where the field of the digs changed, in the cave's plan.</param>
        void Show(HashSet<Vector3Int> changed, Bounds area)
        {
            dugSlopes.Clear();
            foreach (var at in changed) Block(at);
            const float far = sbyte.MaxValue / (float)PlanetMines.Unit;
            var dug = new CaveCut(DugAt, DugSlope, HollowSlope, Lap, Fine, far);
            var dugLand = new CaveCut(DugAt, DugSlope, p => Vector3.down, Lap, Fine, far);
            foreach (var piece in pieces)
            {
                if (!area.Intersects(Box(piece.Whole))) continue;
                piece.Dug = Joined(piece.Dug, area);
                dug.Within = piece.Dug;
                var left = piece.Whole.Cut(dug);
                if (left == null && !piece.Struck) continue;
                piece.Struck = left != null;
                Swap(piece, left ?? piece.Whole);
            }
            foreach (var patch in patches)
            {
                if (!area.Intersects(patch.Whole.bounds)) continue;
                patch.Dug = Joined(patch.Dug, area);
                dugLand.Within = patch.Dug;
                var left = Trim(patch.Whole, dugLand, p => p, null, out bool whole);
                if (whole) Remove(left);
                if (whole && !patch.Struck) continue;
                patch.Struck = !whole;
                Give(patch.Shown, whole ? patch.Whole : left, patch.Whole);
            }
            CutTerrain();
            Physics.SyncTransforms();
        }

        float DugAt(Vector3 plan) { var l = ToLand(plan); return Mines.Dug(l.x, l.y, l.z); }
        float HollowNear(Vector3 plan) => hollow.At(plan, Close);
        Vector3 DugSlope(Vector3 plan)
        {
            if (!dugSlopes.TryGetValue(plan, out var way)) dugSlopes.Add(plan, way = CaveCut.Slope(DugAt, plan));
            return way;
        }
        Vector3 HollowSlope(Vector3 plan)
        {
            if (!slopes.TryGetValue(plan, out var way)) slopes.Add(plan, way = CaveCut.Slope(HollowNear, plan));
            return way;
        }

        readonly Dictionary<CaveRock, Bounds> boxes = new Dictionary<CaveRock, Bounds>();
        Bounds Box(CaveRock rock)
        {
            if (boxes.TryGetValue(rock, out var box)) return box;
            box = new Bounds(rock.Points[0], Vector3.zero);
            foreach (var p in rock.Points) box.Encapsulate(p);
            return boxes[rock] = box;
        }

        /// <summary>Both areas in one. An area without size is none yet.</summary>
        static Bounds Joined(Bounds a, Bounds b)
        {
            if (a.size == Vector3.zero) return b;
            a.Encapsulate(b);
            return a;
        }

        void Swap(Piece piece, CaveRock rock)
        {
            var old = piece.Dark.sharedMesh;
            piece.Dark.sharedMesh = Keep(rock.ToShadowMesh());
            Drop(old);
            Give(piece.Shown, rock.ToMesh(), null);
        }

        /// <summary>Another mesh to see and to stand on. The old one goes, unless it is still wanted.</summary>
        void Give(GameObject to, Mesh mesh, Mesh keep)
        {
            var filter = to.GetComponent<MeshFilter>();
            var old = filter.sharedMesh;
            filter.sharedMesh = mesh == keep ? mesh : Keep(mesh);
            to.GetComponent<MeshCollider>().sharedMesh = mesh.vertexCount > 0 ? mesh : null;
            if (old != keep) Drop(old);
        }

        /// <summary>Makes a block of the digs as it is now, less what stands out into the cave.</summary>
        void Block(Vector3Int at)
        {
            if (blocks.TryGetValue(at, out var before))
            {
                stones.Remove(before.Shown.GetComponent<MeshRenderer>());
                Drop(before.Shown.GetComponent<MeshFilter>().sharedMesh);
                Drop(before.Dark.sharedMesh);
                Remove(before.Shown);
                Remove(before.Dark.gameObject);
                blocks.Remove(at);
            }
            if (blockLand.TryGetValue(at, out var beforeLand))
            {
                Drop(beforeLand.GetComponent<MeshFilter>().sharedMesh);
                Remove(beforeLand);
                blockLand.Remove(at);
            }
            var tile = new Vector2Int(at.x / (Tile / PlanetMines.Span), at.z / (Tile / PlanetMines.Span));
            var chunks = Mines.Chunks(tile.x, tile.y);
            if (chunks == null || !chunks.Exists(c => c.at == at)) return;
            MineMesh.Build(Mines, at, false, out var rock, out var land, out var skin, out var shade);
            double x = at.x * (double)PlanetMines.Span, y = at.y * (double)PlanetMines.Span, z = at.z * (double)PlanetMines.Span;
            Vector3 Plan(Vector3 p) => ToPlan(x + p.x, y + p.y, z + p.z);
            openLand ??= new CaveCut(HollowNear, HollowSlope, p => Vector3.down, Lap, Fine, Close);
            // The way into the rock follows the digs, which do change.
            var open = new CaveCut(HollowNear, HollowSlope, DugSlope, Lap, Fine, Close, near);
            if (rock)
            {
                var points = rock.vertices;
                var faces = rock.triangles;
                var kept = new List<CaveCut.Corner>();
                for (int i = 0; i < faces.Length; i += 3) open.Triangle(Plan(points[faces[i]]), Plan(points[faces[i + 1]]), Plan(points[faces[i + 2]]), kept);
                if (kept.Count > 0)
                {
                    var bare = CaveRock.Bare(Site.Cave.Layout, kept.ConvertAll(c => c.At));
                    var piece = new Piece { Whole = bare, Shown = Solid(caveRoot, "Mine " + at.x + " " + at.y + " " + at.z, bare.ToMesh(), null) };
                    piece.Shown.AddComponent<MineWall>();
                    Shade(caveRoot, piece, bare.ToShadowMesh(DugSlope));
                    blocks.Add(at, piece);
                }
            }
            if (land)
            {
                // The land round the mouth already covers its own squares.
                var mesh = Trim(land, openLand, Plan, p => { var l = ToLand(p); return mouthSquares.Contains(new Vector2Int((int)Math.Floor(l.x), (int)Math.Floor(l.z))); }, out _);
                if (mesh.vertexCount == 0) Remove(mesh);
                else
                {
                    var go = Solid(caveRoot, "Mine land " + at.x + " " + at.y + " " + at.z, mesh, landMaterial);
                    if (dresses.TryGetValue(tile, out var dress)) go.GetComponent<MeshRenderer>().SetPropertyBlock(dress);
                    blockLand.Add(at, go);
                }
            }
            foreach (var m in new[] { rock, land, skin, shade }) if (m) Remove(m);
        }

        /// <summary>A piece of land in the cave's plan, trimmed, without the triangles that lie wholly where <paramref name="skip"/> says.</summary>
        static Mesh Trim(Mesh from, CaveCut cut, Func<Vector3, Vector3> plan, Func<Vector3, bool> skip, out bool whole)
        {
            whole = true;
            Vector3[] at = from.vertices, normals = from.normals;
            var uv = from.uv;
            var faces = from.triangles;
            List<Vector3> points = new List<Vector3>(), ups = new List<Vector3>();
            var uvs = new List<Vector2>();
            var white = new List<Color>();
            var order = new List<int>();
            var kept = new List<CaveCut.Corner>();
            var zero = plan(Vector3.zero);
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                Vector3 pa = plan(at[a]), pb = plan(at[b]), pc = plan(at[c]);
                if (skip != null && skip(pa) && skip(pb) && skip(pc)) continue;
                kept.Clear();
                cut.Triangle(pa, pb, pc, kept);
                whole &= cut.Whole;
                foreach (var k in kept)
                {
                    order.Add(points.Count);
                    points.Add(k.At);
                    ups.Add((plan(normals[a] * k.Share.x + normals[b] * k.Share.y + normals[c] * k.Share.z) - zero).normalized);
                    uvs.Add(uv[a] * k.Share.x + uv[b] * k.Share.y + uv[c] * k.Share.z);
                    white.Add(Color.white);
                }
            }
            var mesh = new Mesh { name = from.name };
            mesh.SetVertices(points);
            mesh.SetNormals(ups);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(white);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Leaves out the terrain for the mouth and for every dig that opens the surface: the one list of holes both need.</summary>
        void CutTerrain()
        {
            foreach (var g in grounds)
            {
                var solid = new bool[Tile, Tile];
                bool cut = false;
                for (int j = 0; j < Tile; j++) for (int i = 0; i < Tile; i++) solid[j, i] = true;
                void Out(int x, int z)
                {
                    x -= g.Key.x * Tile; z -= g.Key.y * Tile;
                    if (x < 0 || z < 0 || x >= Tile || z >= Tile) return;
                    solid[z, x] = false;
                    cut = true;
                }
                foreach (var s in mouthSquares) Out(s.x, s.y);
                var list = Mines.Chunks(ground.Key(g.Key.x, g.Key.y).x, g.Key.y);
                if (list != null)
                    foreach (var c in list)
                    {
                        if (!c.surface) continue;
                        for (int k = 0; k < PlanetMines.Span; k++)
                            for (int i = 0; i < PlanetMines.Span; i++)
                            {
                                int x = c.at.x * PlanetMines.Span + i, z = c.at.z * PlanetMines.Span + k;
                                if (Mines.Hole(x, z)) Out(x, z);
                            }
                    }
                if (!cut && !holed.Contains(g.Key)) continue;
                if (cut) holed.Add(g.Key); else holed.Remove(g.Key);
                g.Value.SetHoles(0, 0, solid);
                terrains[g.Key].heightmapPixelError = cut ? 0.1f : 3f;
            }
        }

        void Drop(Object item)
        {
            if (item == null) return;
            made.Remove(item);
            Remove(item);
        }

        static void Remove(Object item)
        {
            if (Application.isPlaying) { if (item is GameObject go) go.SetActive(false); Object.Destroy(item); }
            else Object.DestroyImmediate(item);
        }
    }
}

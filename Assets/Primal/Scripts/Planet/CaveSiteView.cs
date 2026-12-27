using System;
using System.Collections.Generic;
using Primal.Caves;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Primal.Planet
{
    /// <summary>
    /// One cave site with the land over it, for the test scene and its checks: terrain with the mouth cut out, the land
    /// round the cutting, and the rock. Make it on any thread, then <see cref="Raise"/> it on the main one. The south-west
    /// corner of the tile with the mouth lies at x = z = 0, and heights are those of the game.
    /// </summary>
    public sealed partial class CaveSiteView : IDisposable
    {
        const int Tile = PlanetSurface.Tile;
        /// <summary>Land shown beyond the cave, in metres.</summary>
        const double Beyond = 90;

        public readonly CaveSite Site;
        readonly PlanetGround ground;
        readonly CaveHill hill;
        readonly ICaveGround land;
        readonly CaveMouth mouth;
        readonly CaveRock entrance;
        readonly List<CaveRock> rocks = new List<CaveRock>();
        readonly Dictionary<Vector2Int, PlanetGround.Tile> tiles = new Dictionary<Vector2Int, PlanetGround.Tile>();
        readonly Vector2Int corner;
        readonly List<Object> made = new List<Object>();
        readonly List<MeshRenderer> stones = new List<MeshRenderer>();
        readonly CaveHollow hollow;

        public CaveSiteView(CaveSite site, PlanetGround ground)
        {
            Site = site;
            this.ground = ground;
            corner = TileOf(site.Mouth);
            hill = new CaveHill(site);
            land = new CaveHillGround(new PlanetCaveGround(ground), site);
            entrance = CaveRock.Entrance(site, land, out mouth);
            CaveVec2 low = site.Mouth, high = site.Mouth;
            foreach (var m in site.Cave.Layout.Modules)
            {
                rocks.Add(CaveRock.Build(site.Cave.Layout, m.Index));
                foreach (var p in m.Outline)
                {
                    var at = site.ToGround(p);
                    low = new CaveVec2(Math.Min(low.X, at.X), Math.Min(low.Y, at.Y));
                    high = new CaveVec2(Math.Max(high.X, at.X), Math.Max(high.Y, at.Y));
                }
            }
            hollow = new CaveHollow(new List<CaveRock>(rocks) { entrance }, mouth);
            Vector2Int from = TileOf(low - new CaveVec2(Beyond, Beyond)), to = TileOf(high + new CaveVec2(Beyond, Beyond));
            for (int z = Math.Max(0, from.y); z <= Math.Min(ground.TilesAround / 2 - 1, to.y); z++)
                for (int x = from.x; x <= to.x; x++) tiles.Add(new Vector2Int(x, z), Raised(x, z));
        }

        /// <summary>A tile of the planet with the hill on it.</summary>
        PlanetGround.Tile Raised(int x, int z)
        {
            var tile = ground.Build(ground.Key(x, z).x, z);
            for (int j = 0, k = 0; j < PlanetGround.Samples; j++)
                for (int i = 0; i < PlanetGround.Samples; i++, k++) tile.Heights[k] += (float)hill.Rise(new CaveVec2(x * (double)Tile + i, z * (double)Tile + j));
            return tile;
        }

        static Vector2Int TileOf(CaveVec2 at) => new Vector2Int((int)Math.Floor(at.X / Tile), (int)Math.Floor(at.Y / Tile));

        /// <summary>A place in the land, in the scene. The height is above the sea.</summary>
        public Vector3 At(CaveVec2 land, double height) => new Vector3((float)(land.X - corner.x * (double)Tile), (float)(height + WorldPlan.SeaLevel), (float)(land.Y - corner.y * (double)Tile));

        /// <summary>A place in the cave's plan, in the scene. The height is above the cave's zero.</summary>
        public Vector3 InCave(CaveVec2 plan, double height) => At(Site.ToGround(plan), Site.Base + height);

        public void Raise(Transform parent, Material terrainMaterial, CaveStone stone)
        {
            var dress = new Dictionary<Vector2Int, MaterialPropertyBlock>();
            foreach (var t in tiles) dress.Add(t.Key, Land(parent, t.Key, t.Value, terrainMaterial));

            var cave = Child(parent, "Cave").transform;
            cave.localPosition = InCave(new CaveVec2(0, 0), 0);
            cave.localRotation = Quaternion.Euler(0, (float)Site.Turn, 0);
            caveRoot = cave;
            materials = CaveStones.Of(stone);
            landMaterial = terrainMaterial;
            for (int i = 0; i < rocks.Count; i++) Rock(cave, i + " " + Site.Cave.Layout.Modules[i].Def.Id, rocks[i]);
            Rock(cave, "Entrance", entrance);
            // Loose boulders stay whole, whatever is dug beside them.
            Shade(cave, new Piece { Whole = mouth.Boulders, Shown = Solid(cave, "Boulders", mouth.Boulders.ToMesh(), null) }, mouth.Boulders.ToShadowMesh());
            foreach (var t in tiles)
            {
                var mesh = Patch(t.Key);
                if (mesh == null) continue;
                var go = Solid(cave, "Land round the mouth", mesh, terrainMaterial);
                go.GetComponent<MeshRenderer>().SetPropertyBlock(dress[t.Key]);
                go.AddComponent<MineWall>();
                patches.Add(new Patched { Whole = mesh, Shown = go });
            }
            dresses = dress;
            OpenMines();
        }

        public void SetStone(CaveStone stone)
        {
            materials = CaveStones.Of(stone);
            foreach (var r in stones) r.sharedMaterials = materials;
        }

        void Rock(Transform cave, string name, CaveRock rock)
        {
            var piece = new Piece { Whole = rock, Shown = Solid(cave, name, rock.ToMesh(), null) };
            piece.Shown.AddComponent<MineWall>(); // a pick may strike it
            Shade(cave, piece, rock.ToShadowMesh());
            pieces.Add(piece);
        }

        /// <summary>Gives a piece of rock its stone, and the part that keeps the sun out.</summary>
        void Shade(Transform cave, Piece piece, Mesh shadow)
        {
            var r = piece.Shown.GetComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            stones.Add(r);
            var shade = Child(cave, piece.Shown.name + " shadow");
            piece.Dark = shade.AddComponent<MeshFilter>();
            piece.Dark.sharedMesh = Keep(shadow);
            var s = shade.AddComponent<MeshRenderer>();
            s.sharedMaterial = materials[0];
            s.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        /// <summary>A tile of terrain as the game shows it, less the squares of the mouth. Returns the maps its material needs.</summary>
        MaterialPropertyBlock Land(Transform parent, Vector2Int at, PlanetGround.Tile tile, Material material)
        {
            var data = Keep(new TerrainData { heightmapResolution = PlanetGround.Samples, alphamapResolution = 16, baseMapResolution = 16 });
            data.size = new Vector3(Tile, (float)PlanetGround.Range, Tile);
            data.SetHeights(0, 0, tile.Placed(false));
            var solid = new bool[Tile, Tile];
            bool cut = false;
            for (int j = 0; j < Tile; j++) for (int i = 0; i < Tile; i++) solid[j, i] = true;
            foreach (var hole in mouth.Holes)
            {
                int x = hole.Key - at.x * Tile, z = hole.Value - at.y * Tile;
                if (x < 0 || z < 0 || x >= Tile || z >= Tile) continue;
                solid[z, x] = false;
                cut = true;
            }
            if (cut) data.SetHoles(0, 0, solid);
            grounds.Add(at, data);

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Ground " + at.x + " " + at.y;
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = At(new CaveVec2(at.x * (double)Tile, at.y * (double)Tile), PlanetGround.Lowest);
            var terrain = go.GetComponent<Terrain>();
            terrains.Add(at, terrain);
            terrain.drawInstanced = false;
            terrain.heightmapPixelError = cut ? 0.1f : 3f; // at full detail its edge lies where the land round the mouth meets it
            terrain.shadowCastingMode = ShadowCastingMode.Off;
            terrain.drawTreesAndFoliage = false;
            terrain.basemapDistance = 1000;
            terrain.materialTemplate = material;
            var dress = new MaterialPropertyBlock();
            for (int k = 0; k < tile.Control.Length; k++)
            {
                var map = Keep(new Texture2D(PlanetGround.WaterSamples, PlanetGround.WaterSamples, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp });
                map.SetPixels32(tile.Control[k]);
                map.Apply(false, true);
                dress.SetTexture(k == 0 ? "_Control" : "_Control" + k, map);
            }
            dress.SetVector("_PrimalWaterRect", Vector4.zero);
            terrain.SetSplatMaterialPropertyBlock(dress);
            return dress;
        }

        /// <summary>The part of the land round the mouth that belongs to a tile, with a hem along the terrain's edge, or null.</summary>
        Mesh Patch(Vector2Int tile)
        {
            List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var faces = new List<int>();
            void Add(int k, Vector3 aside)
            {
                var p = mouth.Points[k];
                var land = Site.ToGround(new CaveVec2(p.x, p.z));
                points.Add(p + aside);
                normals.Add(mouth.Normals[k]);
                uvs.Add(new Vector2((float)(land.X / Tile - tile.x), (float)(land.Y / Tile - tile.y)));
                faces.Add(faces.Count);
            }
            bool Mine(params int[] corners)
            {
                var sum = Vector3.zero;
                foreach (int k in corners) sum += mouth.Points[k];
                sum /= corners.Length;
                return TileOf(Site.ToGround(new CaveVec2(sum.x, sum.z))) == tile;
            }
            // From an edge point to a place a little outside it, and under the terrain.
            Vector3 Tuck(int k, double out_, float under)
            {
                int n = mouth.EdgePoints;
                Vector3 way = mouth.Points[(k + 1) % n] - mouth.Points[(k + n - 1) % n], p = mouth.Points[k];
                var beside = new CaveVec2(p.x, p.z) + new CaveVec2(way.z, -way.x) * (out_ / Math.Sqrt(way.x * way.x + way.z * way.z));
                return new Vector3((float)beside.X, (float)CaveMouth.Surface(Site, land, beside) - under, (float)beside.Y) - p;
            }
            for (int i = 0; i < mouth.Triangles.Count; i += 3)
            {
                int a = mouth.Triangles[i], b = mouth.Triangles[i + 1], c = mouth.Triangles[i + 2];
                if (!Mine(a, b, c)) continue;
                Add(a, Vector3.zero); Add(b, Vector3.zero); Add(c, Vector3.zero);
            }
            if (points.Count == 0) return null;
            // Terrain keeps its heights in steps of 2 cm, and the shader moves corners to whole pixels. A flap tucked under
            // the terrain's edge shows ground where those leave a pinhole. Its end turns up again, for those who look along the ground.
            for (int i = 0; i < mouth.EdgePoints; i++)
            {
                int j = (i + 1) % mouth.EdgePoints;
                if (!Mine(i, j)) continue;
                Vector3 lowI = Tuck(i, 0.25, 0.06f), lowJ = Tuck(j, 0.25, 0.06f), endI = Tuck(i, 0.3, 0f), endJ = Tuck(j, 0.3, 0f);
                Add(i, Vector3.zero); Add(j, Vector3.zero); Add(j, lowJ);
                Add(i, Vector3.zero); Add(j, lowJ); Add(i, lowI);
                Add(i, lowI); Add(j, lowJ); Add(j, endJ);
                Add(i, lowI); Add(j, endJ); Add(i, endI);
            }
            var white = new List<Color>();
            for (int i = 0; i < points.Count; i++) white.Add(Color.white);
            var mesh = new Mesh { name = "Land round the mouth" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(white);
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        GameObject Solid(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = Child(parent, name);
            go.AddComponent<MeshFilter>().sharedMesh = Keep(mesh);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static GameObject Child(Transform parent, string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            return go;
        }

        T Keep<T>(T item) where T : Object
        {
            item.hideFlags = HideFlags.DontSave;
            made.Add(item);
            return item;
        }

        /// <summary>Lets go of the meshes, maps and terrain data. The objects go with their parent.</summary>
        public void Dispose()
        {
            foreach (var item in made)
                if (item != null) { if (Application.isPlaying) Object.Destroy(item); else Object.DestroyImmediate(item); }
            made.Clear();
            stones.Clear();
            CloseMines();
        }
    }
}

using System;
using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Primal.EditorTools
{
    public static partial class PrimalWorldGenerator
    {
        const string LandmarkFolder = Folder + "/GrasslandModels";
        const string LandmarkPrefabs = LandmarkFolder + "/Prefabs";
        const string FittedLandmarks = LandmarkFolder + "/Fitted";
        const float TalusMin = .38f, TalusStep = .20f;
        static readonly string[] LandmarkModels =
        {
            "Lookout Tor", "Hare Stones", "Split Rock", "Giant Marbles", "Glacial Boulder", "Talus",
            "Sky Arch", "Little Arch", "Wolf Den", "East Hollow", "Tor Shelter", "Ridge Overhang", "Falls Overhang",
            "Broken Oak Branches", "Uprooted Tree", "Windthrown Oak", "Log Bridge"
        };

        static void CheckLandmarkModels()
        {
            foreach (string name in LandmarkModels)
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(LandmarkFolder + "/" + name + ".fbx"))
                    throw new InvalidOperationException("Missing grassland model " + name);
        }

        static void BakeGrasslandLandmarks(Terrain terrain, List<GrasslandPlan.Landmark> marks)
        {
            if (!AssetDatabase.IsValidFolder(LandmarkPrefabs)) AssetDatabase.CreateFolder(LandmarkFolder, "Prefabs");
            if (!AssetDatabase.IsValidFolder(FittedLandmarks)) AssetDatabase.CreateFolder(LandmarkFolder, "Fitted");
            var env = Object.FindObjectOfType<GameplaySession>()?.environment;
            if (!env) throw new InvalidOperationException("Grassland landmarks need the playable environment's textures.");
            var stone = LandmarkMaterial("Weathered stone", env, env.rockTex, Color.white);
            var wet = LandmarkMaterial("Waterfall strata", env, env.rockTex, new Color(.83f, .86f, .81f));
            var bark = LandmarkMaterial("Landmark bark", env, env.barkTex, Color.white);
            var grass = LandmarkMaterial("Meadow Grass", env, env.leavesTex, new Color(1.12f, 1.12f, .94f),
                "Assets/Primal/Resources/Vegetation");
            grass.SetFloat("_Cull", (float)CullMode.Off);
            grass.SetFloat("_Wind", .055f);
            grass.SetColor("_Emission", new Color(.065f, .082f, .035f));
            var sourceWood = ResourceField.WoodMaterial(bark);
            const string woodPath = FittedLandmarks + "/Split wood fibres.asset";
            var woodTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(woodPath);
            if (!woodTexture)
            {
                woodTexture = Object.Instantiate((Texture2D)sourceWood.mainTexture);
                AssetDatabase.CreateAsset(woodTexture, woodPath);
            }
            var sapwood = LandmarkMaterial("Landmark split wood", env, woodTexture, Color.white);
            sapwood.mainTextureScale = new Vector2(3, 6);
            var inside = LandmarkMaterial("Cave interior", env, env.rockTex, new Color(.89f, .87f, .81f));
            inside.SetColor("_Emission", new Color(.105f, .094f, .077f));
            var prefab = new Dictionary<string, GameObject>();
            foreach (string name in LandmarkModels)
            {
                var wrapper = new GameObject(name);
                try
                {
                    var obj = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(LandmarkFolder + "/" + name + ".fbx"));
                    obj.transform.SetParent(wrapper.transform, false);
                    var filter = obj.GetComponentInChildren<MeshFilter>();
                    var renderer = filter.GetComponent<MeshRenderer>();
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        switch (materials[i].name)
                        {
                            case "Landmark Bark": materials[i] = bark; break;
                            case "Landmark SplitWood": materials[i] = sapwood; break;
                            case "Landmark Cave Interior": materials[i] = inside; break;
                            default: materials[i] = stone; break;
                        }
                    }
                    renderer.sharedMaterials = materials;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    if (name != "Broken Oak Branches") filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    if (name == "Broken Oak Branches")
                    {
                        var shape = wrapper.AddComponent<TrunkShape>();
                        shape.basePos = Vector3.down * .22f;
                        shape.r0 = .66f; shape.r1 = .43f; shape.height = 7.03f; shape.crownStart = 3.25f;
                        var trunk = new MeshBuilder();
                        TrunkShape.Surface(trunk, null, shape.basePos, shape.rot, shape.r0, shape.r1, shape.height,
                            TrunkShape.StandingRings(shape.height), null, 0, false, false);
                        shape.trunkVerts = trunk.VertexCount;
                        LandmarkMesh(wrapper.transform, "Tree Bark", SaveFittedMesh("Broken oak trunk", trunk.ToMesh("Tree Bark")), bark, false);
                        var col = wrapper.AddComponent<CapsuleCollider>();
                        col.radius = .58f; col.height = shape.height; col.center = Vector3.up * (shape.height / 2 - .22f);
                    }
                    string saved = LandmarkPrefabs + "/" + name + ".prefab";
                    prefab[name] = PrefabUtility.SaveAsPrefabAsset(wrapper, saved);
                    if (name == "Broken Oak Branches") TreeLodBuilder.Apply(saved);
                }
                finally { Object.DestroyImmediate(wrapper); }
            }
            var talusMeshes = new Mesh[6];
            var talus = prefab["Talus"];
            for (int i = 0; i < talusMeshes.Length; i++)
                talusMeshes[i] = SaveFittedMesh("Talus size " + (i + 1),
                    ScaledStoneUv(talus.GetComponentInChildren<MeshFilter>().sharedMesh, TalusMin + i * TalusStep));

            var root = GameObject.Find("Grassland Landmarks")?.transform ?? new GameObject("Grassland Landmarks").transform;
            var rocks = new GameObject("Rock Formations and Shelters").transform;
            var timber = new GameObject("Fallen Trees and Log Bridges").transform;
            var crossings = new GameObject("Stepping Stones").transform;
            var trees = root.Find("Notable Trees");
            if (!trees) { trees = new GameObject("Notable Trees").transform; trees.SetParent(root, false); }
            var snags = new List<GameObject>();
            var cliffs = new List<GrasslandPlan.Landmark>();
            var caves = new List<(GrasslandPlan.Landmark landmark, MeshFilter model, int inside)>();
            // the ground under the formations starts from its kept copy (holes filled), so every bake fits it the same way
            var ground = PrepareLandmarkGround(terrain, marks);
            landmarkGroundFresh = false;
            foreach (var mark in marks) if (mark.kind == "cliff") SharpenScarp(terrain, ScarpOf(mark), marks);
            try
            {
                foreach (var mark in marks)
                {
                    Vector3 at = new Vector3(mark.x, Ground(terrain, mark.x, mark.z), mark.z);
                    var turn = Quaternion.Euler(0, mark.yaw, 0);
                    string model;
                    switch (mark.kind)
                    {
                        case "tor": model = mark.name; at.y -= .48f * mark.size; break;
                        case "arch": model = mark.name; break;
                        case "split": model = "Split Rock"; break;
                        case "erratics": model = "Giant Marbles"; break;
                        case "boulder": model = "Glacial Boulder"; at.y -= .15f; break;
                        case "cave": case "shelter": // seated on the ground at its mouth, never on the slope it backs into
                            model = mark.name; at.y = Mathf.Min(at.y, Ground(terrain, at + turn * Vector3.forward * 4.5f * mark.size)); break;
                        case "cliff": cliffs.Add(mark); continue;
                        case "snag":
                            var snag = Place(prefab["Broken Oak Branches"], null, mark.name, at,
                                Quaternion.Euler(0, mark.seed % 360, 0), mark.size * 1.27f);
                            snag.AddComponent<LandmarkTree>().sourceId = 300000000 + mark.seed;
                            Tag(snag, 300000000 + mark.seed, "DeadTree", true);
                            snags.Add(snag);
                            continue;
                        case "fallen":
                            MakeFallen(terrain, timber, prefab, mark, at);
                            continue;
                        case "stones":
                            MakeSteppingStones(terrain, crossings, talus, talusMeshes, mark, at);
                            continue;
                        default: continue;
                    }
                    var obj = Place(prefab[model], rocks, mark.name == "Boulder" ? "Boulder " + mark.seed : mark.name, at, turn, mark.size);
                    var f = obj.GetComponentInChildren<MeshFilter>();
                    if (mark.kind == "cave" || mark.kind == "shelter")
                    {
                        var materials = f.GetComponent<MeshRenderer>().sharedMaterials;
                        int submesh = Array.IndexOf(materials, inside);
                        if (submesh < 0) throw new InvalidOperationException(mark.name + " has no cave interior surface.");
                        caves.Add((mark, f, submesh));
                        if (mark.kind == "cave")
                        {
                            var bounce = new GameObject("Entrance bounce").AddComponent<Light>();
                            bounce.transform.SetParent(obj.transform, false);
                            bounce.transform.localPosition = new Vector3(0, 2.25f, -2.25f);
                            bounce.type = LightType.Point;
                            bounce.color = new Color(.80f, .87f, 1);
                            bounce.intensity = .35f;
                            bounce.range = 10f * mark.size;
                            bounce.renderMode = LightRenderMode.ForceVertex;
                        }
                    }
                    string type = mark.kind == "tor" ? "Tor" : mark.kind == "arch" ? "Arch" : mark.kind == "split" ? "Split" : mark.kind == "erratics" ? "Erratics"
                        : mark.kind == "boulder" ? (mark.name == "River Boulder" ? "RiverBoulder" : "Boulder") : null;
                    if (type != null) Tag(obj, 300000000 + mark.seed, type, mark.name != "Boulder" && mark.name != "River Boulder");
                    MatchStoneDensity(f, mark);
                }
                Physics.SyncTransforms();
                var hollows = new List<RockHollow>(); foreach (var cave in caves) hollows.Add(new RockHollow(cave.model, cave.inside));
                foreach (var cliff in cliffs)
                {
                    var scarp = ScarpOf(cliff);
                    MakeEscarpment(terrain, rocks, talus, talusMeshes, scarp, hollows, marks, cliff.name == "Falls Cliff" ? wet : stone); // one stone for Red Ridge, its den and its overhang
                    PaintScarp(terrain, scarp, marks);
                }
                Physics.SyncTransforms();
                foreach (var cave in caves)
                {
                    CutCaveTerrain(terrain, cave.model, cave.inside);
                    MakeCaveApproach(terrain, rocks.Find(cave.landmark.name), stone);
                }
                BakeFalls(terrain, rocks, marks);
                var rockColliders = new List<Collider>(rocks.GetComponentsInChildren<MeshCollider>());
                int asleep = SettleLandmarkScatter(terrain, ground.rects, ground.scatter, rockColliders);
                if (asleep > 0) Debug.Log("[Primal] " + asleep + " authored scatter items now lie under the rock formations and sleep.");
                terrain.Flush();

                ReplaceGroup(root, rocks);
                ReplaceGroup(root, timber);
                ReplaceGroup(root, crossings);
                foreach (var snag in snags)
                {
                    var old = trees.Find(snag.name);
                    if (old) Object.DestroyImmediate(old.gameObject);
                    snag.transform.SetParent(trees, true);
                }
                BakeNotableOaks(terrain, trees, marks);
                var drySoil = Array.Find(terrain.terrainData.terrainLayers, l => l && l.name == "DrySoil");
                BakeBurrows(terrain, root, marks, LandmarkMaterial("Burrow soil", env, drySoil ? drySoil.diffuseTexture : env.floorTex, Color.white), bark, grass);
                Debug.Log(PrimalWaterMap.Bake()); // the falls and the ground round the formations changed: the water levels follow
            }
            catch
            {
                foreach (var group in new[] { rocks, timber, crossings })
                    if (group && !group.parent) Object.DestroyImmediate(group.gameObject);
                foreach (var snag in snags) if (snag && !snag.transform.parent) Object.DestroyImmediate(snag);
                throw;
            }
        }

        static void ReplaceGroup(Transform root, Transform group)
        {
            var old = root.Find(group.name);
            if (old) Object.DestroyImmediate(old.gameObject);
            group.SetParent(root, true);
        }

        static float Ground(Terrain terrain, float x, float z) =>
            terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y;

        static float Ground(Terrain terrain, Vector3 p) => Ground(terrain, p.x, p.z);

        static Material LandmarkMaterial(string name, CampsiteEnvironment env, Texture texture, Color color, string folder = LandmarkPrefabs)
        {
            string path = folder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(env.litShader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.mainTexture = texture;
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Mesh SaveFittedMesh(string name, Mesh mesh)
        {
            mesh.name = name;
            string path = FittedLandmarks + "/" + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!asset)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            // Write through Mesh's API so both rendering and collision refresh on a rebake.
            asset.Clear(false);
            asset.indexFormat = mesh.indexFormat;
            asset.vertices = mesh.vertices;
            asset.normals = mesh.normals;
            asset.uv = mesh.uv;
            asset.colors = mesh.colors;
            asset.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++)
                asset.SetIndices(mesh.GetIndices(i), mesh.GetTopology(i), i, false);
            asset.bounds = mesh.bounds;
            EditorUtility.SetDirty(asset);
            Object.DestroyImmediate(mesh);
            return asset;
        }

        static GameObject Place(GameObject prefab, Transform parent, string name, Vector3 at, Quaternion turn, float scale)
        {
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.SetPositionAndRotation(at, turn);
            obj.transform.localScale = Vector3.one * scale;
            return obj;
        }

        static void LandmarkMesh(Transform root, string name, Mesh mesh, Material material, bool solid)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (solid) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static void MatchStoneDensity(MeshFilter filter, GrasslandPlan.Landmark mark)
        {
            if (Mathf.Approximately(mark.size, 1)) return;
            SetFittedMesh(filter, SaveFittedMesh(mark.name + " " + mark.seed, ScaledStoneUv(filter.sharedMesh, mark.size)));
        }

        static Mesh ScaledStoneUv(Mesh source, float scale)
        {
            var mesh = Object.Instantiate(source);
            var uv = mesh.uv;
            for (int i = 0; i < uv.Length; i++) uv[i] *= scale;
            mesh.uv = uv;
            return mesh;
        }

        static void SetFittedMesh(MeshFilter filter, Mesh mesh)
        {
            filter.sharedMesh = mesh;
            var collider = filter.GetComponent<MeshCollider>();
            if (collider) { collider.sharedMesh = null; collider.sharedMesh = mesh; }
        }

        static void MakeFallen(Terrain terrain, Transform parent, Dictionary<string, GameObject> prefabs, GrasslandPlan.Landmark mark, Vector3 start)
        {
            var delta = new Vector3(mark.x2 - mark.x, 0, mark.z2 - mark.z);
            float length = delta.magnitude;
            bool bridge = mark.y != 0;
            if (bridge) start.y = mark.y - .39f * mark.size;
            string model = bridge ? "Log Bridge" : mark.seed % 2 == 0 ? "Uprooted Tree" : "Windthrown Oak";
            var obj = Place(prefabs[model], parent, mark.name + " " + mark.seed, start, Quaternion.LookRotation(delta), mark.size);
            var filter = obj.GetComponentInChildren<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = obj.transform.InverseTransformPoint(filter.transform.TransformPoint(verts[i]));
                p.z *= length / (12 * mark.size);
                var world = obj.transform.TransformPoint(p);
                if (!bridge) p.y += (Ground(terrain, world) - start.y) / mark.size - .035f;
                verts[i] = filter.transform.InverseTransformPoint(obj.transform.TransformPoint(p));
            }
            mesh.vertices = verts;
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            // Bark at an ordinary log's density: the models' bark runs v = metres along (before the stretch and the scale) and u = 0..1
            // around, so v follows the final length and u repeats like TrunkShape's bark does around a trunk this thick.
            float stretch = length / (12 * mark.size), radius = bridge ? .62f : .42f; // the fallen models' bark is mostly limbs, thinner than the bole
            var uv = mesh.uv; int tiles = TrunkShape.BarkTiles(radius * mark.size);
            var barkVerts = new HashSet<int>(mesh.GetIndices(0));
            for (int i = 0; i < uv.Length; i++)
                uv[i] = barkVerts.Contains(i) ? new Vector2(uv[i].x * tiles, uv[i].y * stretch * mark.size) : uv[i] * mark.size;
            mesh.uv = uv;
            SetFittedMesh(filter, SaveFittedMesh(mark.name + " " + mark.seed, mesh));
            var log = obj.AddComponent<LandmarkLog>();
            log.sourceId = 300000000 + mark.seed;
            if (bridge)
            {
                log.start = new Vector3(0, .05f, 0); log.end = new Vector3(0, .05f, length / mark.size);
                log.r0 = .62f; log.r1 = .48f;
            }
            else
            {
                log.start = new Vector3(0, .49f, 0);
                log.end = new Vector3(0, .23f + (Ground(terrain, start + delta) - start.y) / mark.size, length / mark.size);
            }
            Tag(obj, log.sourceId, bridge ? "LogBridge" : "FallenTree", false);
        }

        static MeshFilter PlaceTalus(GameObject prefab, Mesh[] sizes, Transform parent, string name, Vector3 at, Quaternion rotation, float scale)
        {
            int index = Mathf.Clamp(Mathf.RoundToInt((scale - TalusMin) / TalusStep), 0, sizes.Length - 1);
            var stone = Place(prefab, parent, name, at, rotation, TalusMin + index * TalusStep);
            var filter = stone.GetComponentInChildren<MeshFilter>();
            SetFittedMesh(filter, sizes[index]);
            return filter;
        }

        static void MakeSteppingStones(Terrain terrain, Transform parent, GameObject prefab, Mesh[] sizes, GrasslandPlan.Landmark mark, Vector3 start)
        {
            var group = new GameObject(mark.name + " " + mark.seed).transform;
            group.SetParent(parent, false);
            var delta = new Vector3(mark.x2 - mark.x, 0, mark.z2 - mark.z);
            var side = Vector3.Cross(delta.normalized, Vector3.up);
            var random = new System.Random(mark.seed);
            // broad, flat-topped stones (0.95-1.1 m across) a short stride apart (0.95 m centre to centre: their rounded tops nearly meet,
            // as a walker needs - a 0.3 m gap already drops the player in), each top a hand's breadth above the water, its foot in the bed
            int index = 0; float length = delta.magnitude, count = Mathf.Max(2, Mathf.Round((length - .6f) / .95f)), step = (length - .6f) / count;
            float U(float a, float b) => a + (float)random.NextDouble() * (b - a);
            for (float t = .3f; t <= length - .29f; t += step, index++)
            {
                var p = start + delta.normalized * t + side * U(-.08f, .08f);
                var filter = PlaceTalus(prefab, sizes, group, "Stepping stone", p, Quaternion.identity, .6f);
                var stone = filter.transform; while (stone.parent != group) stone = stone.parent;
                stone.localScale = Vector3.one; Physics.SyncTransforms();
                var unit = filter.GetComponent<Renderer>().bounds.size;
                float top = mark.y + .1f + U(0, .05f), foot = Mathf.Min(top - .45f, Ground(terrain, p) - .12f);
                stone.localScale = new Vector3(U(.95f, 1.1f) / unit.x, (top - foot) / unit.y, U(.95f, 1.05f) / unit.z);
                stone.rotation = Quaternion.Euler(0, U(0, 360), 0);
                Physics.SyncTransforms();
                stone.position += Vector3.up * (top - filter.GetComponent<Renderer>().bounds.max.y);
                Tag(stone.gameObject, 320000000 + mark.seed * 64 + index, "SteppingStone", false);
            }
        }


        [MenuItem("PRIMAL/World/Rebake Grassland Landmarks (keeps terrain and rivers)")]
        static void RebakeGrasslandLandmarks()
        {
            var terrain = Terrain.activeTerrain;
            AssetDatabase.ImportAsset(GrassPlanPath, ImportAssetOptions.ForceUpdate); GrasslandPlan.Reload();
            var plan = JsonUtility.FromJson<GrasslandPlan>(AssetDatabase.LoadAssetAtPath<TextAsset>(GrassPlanPath).text);
            BakeGrasslandLandmarks(terrain, new List<GrasslandPlan.Landmark>(plan.landmarks));
            EditorUtility.SetDirty(terrain.terrainData); AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(terrain.gameObject.scene);
        }

        static void CutCaveTerrain(Terrain terrain, MeshFilter model, int inside)
        {
            var data = terrain.terrainData;
            var origin = terrain.transform.position;
            float cell = data.size.x / data.holesResolution;
            var verts = model.sharedMesh.vertices;
            var triangles = model.sharedMesh.GetTriangles(inside);
            var bounds = new Bounds(model.transform.TransformPoint(verts[triangles[0]]), Vector3.zero);
            for (int i = 0; i < verts.Length; i++) verts[i] = model.transform.TransformPoint(verts[i]);
            foreach (int i in triangles) bounds.Encapsulate(verts[i]);
            int x0 = Mathf.FloorToInt((bounds.min.x - origin.x) / cell);
            int z0 = Mathf.FloorToInt((bounds.min.z - origin.z) / cell);
            int width = Mathf.CeilToInt((bounds.max.x - origin.x) / cell) - x0;
            int depth = Mathf.CeilToInt((bounds.max.z - origin.z) / cell) - z0;
            var mask = new bool[depth, width];
            int removed = 0;
            bool Intersects(Vector3 p)
            {
                float floor = float.PositiveInfinity, roof = float.NegativeInfinity;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = verts[triangles[i]];
                    var u = verts[triangles[i + 1]] - a;
                    var v = verts[triangles[i + 2]] - a;
                    float det = u.x * v.z - v.x * u.z;
                    if (Mathf.Abs(det) < .001f) continue;
                    float x = p.x - a.x, z = p.z - a.z;
                    float s = (x * v.z - z * v.x) / det, t = (u.x * z - u.z * x) / det;
                    if (s < 0 || t < 0 || s + t > 1) continue;
                    float h = a.y + u.y * s + v.y * t;
                    if (det < 0) floor = Mathf.Min(floor, h);
                    else roof = Mathf.Max(roof, h);
                }
                return floor < roof && p.y >= floor - .18f && p.y <= roof + .35f;
            }
            // the rock around the hollow: a cell may only open where this shell roofs it over, so no hole is ever seen from outside
            // (an opened cell beside the rock shows the sea far below, which reads as water under the shelter)
            var shell = model.sharedMesh.subMeshCount > 1 ? new RockHollow(model, inside == 0 ? 1 : 0) : null;
            bool Roofed(Vector3 p)
            {
                if (shell == null) return true;
                for (int i = 0; i < shell.t.Length; i += 3)
                {
                    var a = shell.v[shell.t[i]]; var u = shell.v[shell.t[i + 1]] - a; var w = shell.v[shell.t[i + 2]] - a;
                    float det = u.x * w.z - w.x * u.z; if (Mathf.Abs(det) < .001f) continue;
                    float x = p.x - a.x, z = p.z - a.z, s = (x * w.z - z * w.x) / det, r = (u.x * z - u.z * x) / det;
                    if (s >= 0 && r >= 0 && s + r <= 1 && a.y + u.y * s + w.y * r > p.y) return true;
                }
                return false;
            }
            for (int z = 0; z < depth; z++)
            for (int x = 0; x < width; x++)
            {
                // the ground goes wherever it passes through the hollow (any of the cell's corners, edges or middle), so it never
                // stands in a mouth or a chamber; but only under the shell
                var p = origin + new Vector3((x0 + x + .5f) * cell, 0, (z0 + z + .5f) * cell);
                bool cut = false;
                for (int k = 0; k < 9 && !cut; k++)
                {
                    var q = p + new Vector3((k % 3 - 1) * .5f * cell, 0, (k / 3 - 1) * .5f * cell);
                    q.y = Ground(terrain, q);
                    cut = Intersects(q) && Roofed(q);
                }
                mask[z, x] = !cut;
                if (cut) removed++;
            }
            if (removed == 0) { Debug.Log("[Primal] " + model.transform.root.name + ": the ground stays clear of its hollow, no holes cut."); return; }
            // never fill holes another hollow cut: only clear cells are written as cut
            var holes = data.GetHoles(x0, z0, width, depth);
            for (int z = 0; z < depth; z++) for (int x = 0; x < width; x++) mask[z, x] &= holes[z, x];
            data.SetHoles(x0, z0, mask);
        }

        static void MakeCaveApproach(Terrain terrain, Transform cave, Material material)
        {
            // The hole grid is coarser than the cave mouth. Continue the floor through the seam to intact ground.
            var mesh = new MeshBuilder();
            var points = new Vector3[4, 5];
            var collider = cave.GetComponentInChildren<MeshCollider>();
            var clean = new Color(.91f, .87f, .81f, 0);
            var rim = new Color(.74f, .72f, .66f, 0);
            for (int row = 0; row < 4; row++)
            for (int col = 0; col < 5; col++)
            {
                float t = row / 3f;
                float x = (col - 2) * Mathf.Lerp(1.4f, 1.16f, t);
                float z = Mathf.Lerp(4.65f, .77f, t) + .22f * Mathf.Sin(2.1f * col + .61f * row);
                Vector3 p = cave.TransformPoint(new Vector3(x, 0, z));
                Vector3 inside = cave.TransformPoint(new Vector3(x * .68f, 0, .76f));
                float floor = cave.position.y - .08f * cave.lossyScale.y;
                if (collider.Raycast(new Ray(inside + Vector3.up, Vector3.down), out var rock, 3) && rock.normal.y > .6f)
                    floor = rock.point.y;
                p.y = Mathf.Lerp(Ground(terrain, p) + .03f, floor - .015f, t);
                if (col == 0 || col == 4) p.y -= .29f * cave.lossyScale.y;
                if (row == 0) p.y -= .18f * cave.lossyScale.y;
                points[row, col] = cave.InverseTransformPoint(p);
            }
            for (int row = 0; row < 3; row++)
            for (int col = 0; col < 4; col++)
            {
                var a = points[row, col];
                var b = points[row, col + 1];
                var c = points[row + 1, col + 1];
                var d = points[row + 1, col];
                Vector2 Tex(Vector3 p) => new Vector2(p.x, p.z) * (.38f * cave.lossyScale.x);
                Color aColor = row == 0 || col == 0 ? rim : clean;
                Color bColor = row == 0 || col == 3 ? rim : clean;
                mesh.Quad(a, b, c, d, Tex(a), Tex(b), Tex(c), Tex(d), aColor, bColor, col == 3 ? rim : clean, col == 0 ? rim : clean);
            }
            LandmarkMesh(cave, "Embedded stone threshold", SaveFittedMesh(cave.name + " threshold", mesh.ToMesh("Cave threshold")), material, true);
        }
    }
}

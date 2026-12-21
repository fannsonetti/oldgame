using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Primal.Planet;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Primal.Gameplay
{
    using Kind = Primal.WorldGen.PlantKind;

    [System.Serializable]
    public sealed class GatheredPlant
    {
        public int x, z;
        public ItemId item;
    }
    /// <summary>
    /// Vegetation, rocks and loose resources across the open world, streamed in 64 m chunks. What grows where follows the
    /// terrain's painted biome layers, slope and height, and is a pure function of the chunk, so every machine in a shared
    /// world grows the same land. Chunks near any player are real objects that can be gathered; farther ones around the
    /// camera are one merged low-poly mesh per material; beyond that the terrain colour carries the forest.
    /// </summary>
    public sealed partial class WorldScatter : MonoBehaviour
    {
        public const float Chunk = 64;
        const int IdBase = 100000000, ZoneIdBase = 200000000, PerChunk = 512, Grid = 13, Riverbed = Biomes.Riverbed;
        const int ClusterIdBase = 300000000, ClusterSlots = 6, SpawnedPatchBase = 400000000;
        const float ClusterSpread = 3; // 1.5x further apart, on top of the doubled mushroom size

        // what grows where: one row per terrain layer, in Primal.Biomes
        /// <summary>Plants that are scenery only: no gathering, no source.</summary>
        static bool Decor(Kind k) => k >= Kind.Fern && k != Kind.Bone && PlantItem(k) == ItemId.None;
        /// <summary>What a gatherable plant gives when picked (remembered in the save so it stays picked): reeds cut for thatch,
        /// cattail and sedge leaves stripped for fibre.</summary>
        static ItemId PlantItem(Kind k) => k == Kind.Flower ? ItemId.Wildflower : k == Kind.Mushroom ? ItemId.Mushroom : k == Kind.Herb ? ItemId.MedicinalHerb : k == Kind.Reed ? ItemId.Thatch
            : k == Kind.Cattail || k == Kind.Sedge ? ItemId.Fiber : ItemId.None;
        // weights per point: trees, bushes, rocks, pine, dead, acacia, tall, ferns, reeds, shrubs, cacti, sticks, flint
        static void Mix(float[] w, float[,,] splat, int sz, int sx)
        {
            System.Array.Clear(w, 0, w.Length);
            for (int l = 0; l < Mathf.Min(splat.GetLength(2), Biomes.Count); l++)
            {
                float s = splat[sz, sx, l]; if (s <= 0) continue; var b = Biomes.All[l];
                w[0] += s * b.trees; w[1] += s * b.bushes; w[2] += s * b.rocks; w[3] += s * b.pine; w[4] += s * b.dead; w[5] += s * b.acacia; w[6] += s * b.tall;
                w[7] += s * b.ferns; w[8] += s * b.reeds; w[9] += s * b.shrubs; w[10] += s * b.cacti; w[11] += s * b.sticks; w[12] += s * b.flint;
            }
        }
        struct Item { public Kind kind; public byte variant; public bool flowerCluster; public Vector3 at; public float yaw, scale; public int id; public GameObject authored; public Quaternion rotation; public Vector3 authoredScale; }
        sealed class Cell
        {
            public int x, z; public Item[] items;
            public GameObject near, far, grass;
            public PlanetHabitats.Site site;
            public Mesh formation; public bool regrass, refar;
            public MushroomStrain[] mushrooms;
            public bool mushroomsRaised;
            public float nextMushroomRequest;
            public readonly List<ResourceField.Source> sources = new List<ResourceField.Source>();
            // planets: the canonical chunk this one shows (see Place), whether it lies half-turned, and its canonical corner
            public int canon = -1; public bool turned; public float cx, cz; public float[,,] splat; public int splatRes;
        }
        /// <summary>bounds: the model's extent in its own frame (the far tier's boulder and cactus sizes); farMesh: a tree's LOD3.</summary>
        sealed class Prototype { public GameObject go; public float height; public Bounds bounds; public Mesh farMesh; public Material[] farMaterials; }
        static readonly string[] KindNames = System.Enum.GetNames(typeof(Kind));
        static bool Modelled(Kind k) => EnvironmentModels.Slots(KindNames[(int)k]) != null;
        static int Dominant(float[,,] splat, int sz, int sx)
        {
            int best = 0; for (int l = 1; l < Mathf.Min(splat.GetLength(2), Biomes.Count); l++) if (splat[sz, sx, l] > splat[sz, sx, best]) best = l;
            return best;
        }
        static Bounds ModelBounds(GameObject go, System.Func<string, bool> include = null)
        {
            var total = new Bounds(); bool first = true; var inverse = go.transform.worldToLocalMatrix;
            foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!f.sharedMesh || include != null && !include(f.name)) continue;
                var m = inverse * f.transform.localToWorldMatrix; var b = f.sharedMesh.bounds; var part = new Bounds(m.MultiplyPoint3x4(b.min), Vector3.zero);
                for (int c = 1; c < 8; c++) part.Encapsulate(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) * 2 - 1, (c >> 1 & 1) * 2 - 1, (c >> 2 & 1) * 2 - 1))));
                if (first) { total = part; first = false; } else total.Encapsulate(part);
            }
            return total;
        }
        Material vegetationMaterial, weedMaterial;
        readonly List<Material> bushMaterials = new List<Material>();
        readonly List<Mesh> vegetationMeshes = new List<Mesh>();
        readonly List<GameObject> flowerClusters = new List<GameObject>();
        readonly List<Vector3[]> mushroomPatches = new List<Vector3[]>();
        readonly Dictionary<int, MushroomStrain> strains = new Dictionary<int, MushroomStrain>();
        readonly HashSet<Cell> pendingMushrooms = new HashSet<Cell>();
        internal System.Action<int> RequestMushrooms;
        uint mushroomSeed;

        GameplaySession session; CampsiteEnvironment env; ResourceField field; Terrain terrain;
        readonly Dictionary<int, Cell> cells = new Dictionary<int, Cell>();
        readonly Dictionary<int, List<Item>> authoredCells = new Dictionary<int, List<Item>>();
        readonly HashSet<int> authoredRegions = new HashSet<int>();
        readonly Dictionary<int, int> authoredSourceCells = new Dictionary<int, int>();
        readonly HashSet<int> environmentOnlyCells = new HashSet<int>();
        /// <summary>Gathered-from sources of unloaded chunks: what is left, and when it regrows.</summary>
        readonly Dictionary<int, (int remaining, float regrowAt)> spent = new Dictionary<int, (int, float)>();
        readonly HashSet<(int x, int z, ItemId item)> gatheredPlants = new HashSet<(int, int, ItemId)>();
        readonly List<Prototype>[] prototypes = new List<Prototype>[System.Enum.GetValues(typeof(Kind)).Length];
        readonly List<int> zonesHere = new List<int>();
        readonly List<Vector3> players = new List<Vector3>();
        readonly Queue<(Cell cell, int job)> work = new Queue<(Cell, int)>();
        readonly List<(float distance, Cell cell, int job)> pending = new List<(float, Cell, int)>();
        readonly List<int> stale = new List<int>();
        int across; Vector3 origin; float nextPlan;

        public int LoadedChunks => cells.Count;
        /// <summary>Jobs still queued: chunks to raise, draw or drop.</summary>
        internal int Waiting => work.Count;

        internal ResourceField.Source LoadSource(int id, Vector3 near)
        {
            int parentId = id >= ClusterIdBase ? IdBase + (id - ClusterIdBase) / ClusterSlots : id;
            if (authoredSourceCells.TryGetValue(parentId, out int authoredKey))
            {
                if (!cells.TryGetValue(authoredKey, out var authoredCell)) cells[authoredKey] = authoredCell = new Cell { x = authoredKey % across, z = authoredKey / across };
                if (!authoredCell.near) { Raise(authoredCell); Discard(ref authoredCell.far); }
                return field.Get(id);
            }
            if (parentId >= ZoneIdBase)
            {
                int x = Index(near.x, origin.x), z = Index(near.z, origin.z);
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = x + dx, cz = z + dz; if (!OnPlanet && (cx < 0 || cz < 0 || cx >= across || cz >= across)) continue;
                    int zoneKey = Key(cx, cz);
                    if (!cells.TryGetValue(zoneKey, out var zoneCell)) cells[zoneKey] = zoneCell = new Cell { x = cx, z = cz };
                    if (!zoneCell.near) { Raise(zoneCell); Discard(ref zoneCell.far); }
                    var found = field.Get(id); if (found != null) return found;
                }
                return null;
            }
            int key = (parentId - IdBase) / PerChunk;
            if (OnPlanet) { if (id < IdBase) return null; var found = Showing(key, near); if (found == null) return null; key = Key(found); }
            else if (id < IdBase || key >= across * across) return null;
            if (!cells.TryGetValue(key, out var cell)) cells[key] = cell = CellAt(key);
            if (!cell.near) { Raise(cell); Discard(ref cell.far); }
            return field.Get(id);
        }

        public void Begin(GameplaySession owner, CampsiteEnvironment environment, ResourceField resources, Terrain world, Vector3 start)
        {
            session = owner; env = environment; field = resources; terrain = world;
            Remember();
            origin = terrain.transform.position;
            across = Mathf.CeilToInt(terrain.terrainData.size.x / Chunk);
            gameObject.AddComponent<DenseGrass>().Begin(terrain, env);
            BuildPrototypes();
            ReadAuthoredRegions();
            Plan(start); // the ground around the arrival is complete before anyone sees it
            while (work.Count > 0) Do(work.Dequeue());
        }

        /// <summary>What the save remembers of the scatter: mushroom strains, gathered plants, and spent sources.</summary>
        void Remember()
        {
            mushroomSeed = MushroomStrains.Seed(SaveSystem.Current?.seed ?? env.seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (SaveSystem.Current?.mushroomStrains != null)
                foreach (var strain in SaveSystem.Current.mushroomStrains)
                    if (strain?.Valid == true) strains[strain.patch] = strain;
            if (SaveSystem.Current?.gatheredPlants != null)
                foreach (var plant in SaveSystem.Current.gatheredPlants) gatheredPlants.Add((plant.x, plant.z, plant.item));
            if (World.Current.Generated && SaveSystem.Current?.spent != null)
                foreach (var s in SaveSystem.Current.spent)
                    if (s.remaining > 0) spent[s.id] = (s.remaining, 0);
                    else if (s.regrow == 0) spent[s.id] = (0, float.PositiveInfinity);
                    else if (s.regrow > field.GrowthTicks) spent[s.id] = (0, field.GrowthSeconds + (s.regrow - field.GrowthTicks) / (float)System.TimeSpan.TicksPerSecond);
            field.Used += RememberPlant;
        }

        void ReadAuthoredRegions()
        {
            foreach (var region in FindObjectsOfType<ScatterAuthoringRegion>())
            {
                int key = region.chunkZ * across + region.chunkX;
                if (region.chunkX < 0 || region.chunkX >= across || region.chunkZ < 0 || region.chunkZ >= across || !authoredRegions.Add(key))
                { Debug.LogError("Invalid or duplicate authored scatter region: " + region.name); continue; }
                var ids = new HashSet<int>();
                foreach (var marker in region.GetComponentsInChildren<ScatterAuthoringItem>())
                {
                    int kind = (int)marker.kind;
                    if (!ids.Add(marker.id) || marker.id < IdBase || kind < 0 || kind >= prototypes.Length || marker.variant < 0 || marker.variant >= prototypes[kind].Count)
                    { Debug.LogError("Invalid authored scatter item: " + marker.name, marker); continue; }
                    int destination = Index(marker.transform.position.z, origin.z) * across + Index(marker.transform.position.x, origin.x);
                    if (!authoredCells.TryGetValue(destination, out var items)) authoredCells[destination] = items = new List<Item>();
                    authoredSourceCells[marker.id] = destination;
                    items.Add(new Item { id = marker.id, kind = (Kind)marker.kind, variant = (byte)marker.variant,
                        at = marker.transform.position, yaw = marker.transform.eulerAngles.y, scale = marker.transform.lossyScale.x,
                        rotation = marker.transform.rotation, authoredScale = marker.transform.lossyScale, authored = marker.gameObject });
                }
                if (region.environmentOnly) environmentOnlyCells.Add(key);
                region.gameObject.SetActive(false);
            }
        }

        static bool EditableEnvironment(Item item)
        {
            switch (item.kind)
            {
                case Kind.Pine: case Kind.Broadleaf: case Kind.Dead: case Kind.Acacia: case Kind.Tall:
                case Kind.Bush: case Kind.Berry: case Kind.Fern: case Kind.Log: case Kind.Stump: return true;
                case Kind.Rock: return item.scale > .45f;
                default: return false;
            }
        }

        /// <summary>Waterside growth from the river environment pass's zones. Authored cells were baked before it, so they keep
        /// growing it alongside their own trees and bushes.</summary>
        static bool RiverZoneItem(Item item)
        {
            var plan = GrasslandPlan.Current; int index = (item.id - ZoneIdBase) / 4000;
            if (item.id < ZoneIdBase || plan == null || index >= plan.zones.Length) return false;
            switch (plan.zones[index].kind) { case "reedbed": case "sedge": case "lilies": case "gravel": case "driftwood": case "riverbush": case "watertrees": return true; default: return false; }
        }

        /// <summary>Land plants never grow under water; reeds, cattails, sedge, lilies, roots, trees and stones may stand in it.</summary>
        static bool Drowned(Item item) => (item.kind == Kind.Bush || item.kind == Kind.Berry || item.kind == Kind.Fern || item.kind == Kind.Shrub || item.kind == Kind.Cactus
            || item.kind == Kind.Flower || item.kind == Kind.Mushroom || item.kind == Kind.Herb || item.kind == Kind.TallGrass) && WaterMap.Depth(item.at) > .05f;

        Item[] Items(Cell cell)
        {
            var items = new List<Item>();
            foreach (var entry in AllItems(cell))
            {
                var item = entry;
                if (Drowned(item)) continue;
                if (!Overworld && (item.kind == Kind.Bush || item.kind == Kind.Berry))
                {
                    if (!item.authored || !item.authored.GetComponent<BushView>())
                    {
                        int variant = BushVariant(ref item.kind, item.at, item.id);
                        if (variant < 0)
                        {
                            if (item.authored) items.Add(entry);
                            continue;
                        }
                        item.variant = (byte)variant;
                    }
                }
                if (item.kind == Kind.Flower && Habitats != null)
                    item.flowerCluster = item.id % 4 != 0;
                else if (item.kind == Kind.Flower && !item.authored && item.id % 8 == 0)
                {
                    var cluster = item;
                    cluster.id = ClusterIdBase + (item.id - IdBase) * ClusterSlots + 1;
                    cluster.flowerCluster = true;
                    cluster.at += Quaternion.Euler(0, item.yaw, 0) * new Vector3(.65f, 0, 0);
                    cluster.at.y = Height(cluster.at.x, cluster.at.z);
                    if (!Drowned(cluster)) items.Add(cluster);
                }
                items.Add(item);
            }
            return items.ToArray();
        }

        Item[] AllItems(Cell cell)
        {
            int key = cell.z * across + cell.x;
            bool covered = authoredRegions.Contains(key);
            authoredCells.TryGetValue(key, out var authored);
            if (!covered && authored == null) return Grow(cell);
            var combined = authored != null ? new List<Item>(authored) : new List<Item>();
            if (covered && !environmentOnlyCells.Contains(key)) return combined.ToArray();
            foreach (var item in Grow(cell))
            {
                if (covered && EditableEnvironment(item) && !RiverZoneItem(item)) continue;
                bool blocked = false;
                if (authored != null) foreach (var obstacle in authored)
                {
                    var marker = obstacle.authored ? obstacle.authored.GetComponent<ScatterAuthoringItem>() : null;
                    if (!marker || marker.hasOriginalPosition && (obstacle.at - marker.originalPosition).sqrMagnitude < .0001f) continue;
                    float dx = item.at.x - obstacle.at.x, dz = item.at.z - obstacle.at.z;
                    if (dx * dx + dz * dz < 1f) { blocked = true; break; }
                }
                if (!blocked) combined.Add(item);
            }
            return combined.ToArray();
        }

        /// <summary>A gathered plant, remembered by where it grew: to the millimetre on a map; on a planet by canonical place to the decimetre,
        /// which every machine and every origin agrees on.</summary>
        (int x, int z, ItemId item) PlantKey(Vector3 position, ItemId item)
        {
            if (!OnPlanet) return (Mathf.RoundToInt(position.x * 1000), Mathf.RoundToInt(position.z * 1000), item);
            var n = Noise(position); return (Mathf.RoundToInt(n.x * 10), Mathf.RoundToInt(n.y * 10), item);
        }

        void RememberPlant(ResourceField.Source source, Vector3 from, Vector3 point)
        {
            var family = ForageArt.IsMushroom(source.item) ? ItemId.Mushroom : ForageArt.Family(source.item);
            if (source.id < IdBase || source.id >= TimberYard.FirstId || source.remaining > 0 ||
                (family != ItemId.Mushroom && family != ItemId.Wildflower && family != ItemId.MedicinalHerb && family != ItemId.Thatch && family != ItemId.Fiber)) return;
            var key = PlantKey(source.position, family);
            if (!gatheredPlants.Add(key)) return;
            var save = SaveSystem.Current;
            if (save != null && session.HasWorldAuthority)
            {
                save.gatheredPlants ??= new List<GatheredPlant>();
                save.gatheredPlants.Add(new GatheredPlant { x = key.x, z = key.z, item = key.item });
                session.MarkDirty();
            }
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat("_PrimalBeds", 0);
            if (field) field.Used -= RememberPlant;
            if (planetGrass) Destroy(planetGrass);
            foreach (var cell in cells.Values) if (cell.formation) Destroy(cell.formation);
            foreach (var mesh in vegetationMeshes) if (mesh) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            if (vegetationMaterial) { if (Application.isPlaying) Destroy(vegetationMaterial); else DestroyImmediate(vegetationMaterial); }
            if (weedMaterial) { if (Application.isPlaying) Destroy(weedMaterial); else DestroyImmediate(weedMaterial); }
            foreach (var m in bushMaterials) if (m) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
        }

#if UNITY_EDITOR
        static WorldScatter authoringBatch;
        public static void BeginAuthoringBatch(CampsiteEnvironment environment, Terrain world)
        {
            var temp = new GameObject("Temporary scatter authoring") { hideFlags = HideFlags.HideAndDontSave };
            authoringBatch = temp.AddComponent<WorldScatter>();
            authoringBatch.env = environment; authoringBatch.terrain = world; authoringBatch.field = temp.AddComponent<ResourceField>();
            authoringBatch.origin = world.transform.position; authoringBatch.across = Mathf.CeilToInt(world.terrainData.size.x / Chunk);
            authoringBatch.BuildPrototypes();
        }
        public static void EndAuthoringBatch()
        {
            if (authoringBatch) DestroyImmediate(authoringBatch.gameObject);
            authoringBatch = null;
        }
        public static Transform ScatterRegionParent(Transform world, int x, int z)
        {
            var root = world.Find("Scatter Regions");
            if (!root) { root = new GameObject("Scatter Regions").transform; root.SetParent(world, false); }
            int bx = x / 8 * 8, bz = z / 8 * 8;
            string name = $"Regions X {bx:D2}-{bx + 7:D2}, Z {bz:D2}-{bz + 7:D2}";
            var block = root.Find(name);
            if (!block) { block = new GameObject(name).transform; block.SetParent(root, false); }
            return block;
        }
        public static string ScatterRegionName(Terrain world, int x, int z)
        {
            Vector3 center = world.transform.position + new Vector3((x + .5f) * Chunk, 0, (z + .5f) * Chunk);
            return $"{Biomes.At(world, center).name} — X {x:D2}, Z {z:D2}";
        }
        /// <summary>Copies one existing generated cell into editable scene objects. Never replaces an authored cell.</summary>
        public static string AuthorCell(CampsiteEnvironment environment, Terrain world, int x, int z, bool checkedExisting = false)
        {
            if (Application.isPlaying || !environment || !world) return "Open the world in edit mode first.";
            int width = Mathf.CeilToInt(world.terrainData.size.x / Chunk);
            if (x < 0 || z < 0 || x >= width || z >= width) return "Cell is outside the terrain.";
            if (!checkedExisting) foreach (var existing in FindObjectsOfType<ScatterAuthoringRegion>())
                if (existing.chunkX == x && existing.chunkZ == z) return "This cell already has authored content.";
            var worldRoot = GameObject.Find("Primal World");
            if (!worldRoot) return "Primal World was not found.";
            string path = "Assets/Primal/World/ScatterRegion_" + x + "_" + z + ".asset";
            if (UnityEditor.AssetDatabase.LoadMainAssetAtPath(path)) return "Region asset already exists; it was not overwritten.";
            bool standalone = !authoringBatch;
            if (standalone) BeginAuthoringBatch(environment, world);
            var generator = authoringBatch;
            var items = generator.Grow(new Cell { x = x, z = z });
            if (!System.Array.Exists(items, EditableEnvironment))
            {
                if (standalone) EndAuthoringBatch();
                return "Empty region.";
            }
            var regionObject = new GameObject(ScatterRegionName(world, x, z));
            regionObject.transform.SetParent(ScatterRegionParent(worldRoot.transform, x, z), false);
            var region = regionObject.AddComponent<ScatterAuthoringRegion>(); region.chunkX = x; region.chunkZ = z; region.environmentOnly = true;
            bool createdAsset = false;
            var meshes = new Dictionary<Mesh, Mesh>(); var materials = new Dictionary<Material, Material>();
            var textures = new Dictionary<Texture, Texture>();
            const string prefabFolder = "Assets/Primal/World/ScatterPrefabs";
            if (!UnityEditor.AssetDatabase.IsValidFolder(prefabFolder)) UnityEditor.AssetDatabase.CreateFolder("Assets/Primal/World", "ScatterPrefabs");
            var categories = new Dictionary<string, Transform>();
            int authoredCount = 0;
            foreach (var item in items)
            {
                if (!EditableEnvironment(item)) continue;
                string category = item.kind == Kind.Rock ? "Rocks" : item.kind == Kind.Bush || item.kind == Kind.Berry ? "Bushes" :
                    item.kind == Kind.Fern ? "Ferns" : item.kind == Kind.Log ? "Logs" : item.kind == Kind.Stump ? "Stumps" : "Trees";
                if (!categories.TryGetValue(category, out var parent))
                { parent = new GameObject(category).transform; parent.SetParent(regionObject.transform, false); categories.Add(category, parent); }
                string prefabPath = prefabFolder + "/" + item.kind + "_" + item.variant + ".prefab";
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab)
                {
                    var instance = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent);
                    instance.name = item.kind == Kind.Broadleaf ? "Broadleaf Tree" : item.kind == Kind.Berry ? "Berry Bush" : item.kind.ToString();
                    instance.transform.SetPositionAndRotation(item.at, Quaternion.Euler(0, item.yaw, 0));
                    instance.transform.localScale = Vector3.one * item.scale;
                    var identity = instance.GetComponent<ScatterAuthoringItem>(); identity.id = item.id;
                    identity.hasOriginalPosition = true; identity.originalPosition = item.at;
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(identity);
                    authoredCount++; continue;
                }
                if (!createdAsset)
                {
                    var holder = new Material(environment.litShader) { name = "Scatter region assets" };
                    UnityEditor.AssetDatabase.CreateAsset(holder, path); createdAsset = true;
                }
                var prototype = generator.prototypes[(int)item.kind][item.variant].go;
                var go = Instantiate(prototype, item.at, Quaternion.Euler(0, item.yaw, 0), parent);
                go.name = item.kind == Kind.Broadleaf ? "Broadleaf Tree" : item.kind == Kind.Berry ? "Berry Bush" : item.kind.ToString();
                go.transform.localScale = Vector3.one * item.scale; go.SetActive(true); authoredCount++;
                var marker = go.AddComponent<ScatterAuthoringItem>(); marker.id = item.id; marker.kind = (ScatterAuthoringItem.ResourceKind)item.kind; marker.variant = item.variant;
                foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    var source = filter.sharedMesh; if (!source) continue;
                    if (!meshes.TryGetValue(source, out var copy)) { copy = Instantiate(source); copy.name = source.name; UnityEditor.AssetDatabase.AddObjectToAsset(copy, path); meshes.Add(source, copy); }
                    filter.sharedMesh = copy;
                    var collider = filter.GetComponent<MeshCollider>(); if (collider) collider.sharedMesh = copy;
                }
                foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = renderer.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var source = mats[i]; if (!source) continue;
                        if (!materials.TryGetValue(source, out var copy))
                        {
                            copy = Instantiate(source); copy.name = source.name;
                            var texture = copy.mainTexture;
                            if (texture && !UnityEditor.AssetDatabase.Contains(texture))
                            {
                                if (!textures.TryGetValue(texture, out var saved))
                                {
                                    var target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
                                    var previous = RenderTexture.active;
                                    Graphics.Blit(texture, target); RenderTexture.active = target;
                                    var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
                                    readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); readable.Apply();
                                    readable.name = texture.name; readable.filterMode = texture.filterMode; readable.wrapMode = texture.wrapMode;
                                    RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
                                    saved = readable; UnityEditor.AssetDatabase.AddObjectToAsset(saved, path); textures.Add(texture, saved);
                                }
                                copy.mainTexture = saved;
                            }
                            UnityEditor.AssetDatabase.AddObjectToAsset(copy, path); materials.Add(source, copy);
                        }
                        mats[i] = copy;
                    }
                    renderer.sharedMaterials = mats;
                }
                UnityEditor.AssetDatabase.SaveAssets();
                marker.id = 0;
                UnityEditor.PrefabUtility.SaveAsPrefabAssetAndConnect(go, prefabPath, UnityEditor.InteractionMode.AutomatedAction);
                marker = go.GetComponent<ScatterAuthoringItem>(); marker.id = item.id;
                marker.hasOriginalPosition = true; marker.originalPosition = item.at;
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(marker);
            }
            if (standalone) { EndAuthoringBatch(); UnityEditor.AssetDatabase.SaveAssets(); }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(regionObject.scene);
            return "Authored " + authoredCount + " environmental objects in region " + x + ", " + z + ". Save the scene to keep them.";
        }
#endif

        void Update()
        {
            if (!terrain && !OnPlanet) return;
            if (work.Count == 0 && Time.unscaledTime >= nextPlan)
            {
                nextPlan = Time.unscaledTime + .4f;
                var cam = Camera.main;
                Plan(cam ? cam.transform.position : players.Count > 0 ? players[0] : Vector3.zero);
            }
            var clock = Stopwatch.StartNew();
            while (work.Count > 0 && clock.Elapsed.TotalMilliseconds < 4) Do(work.Dequeue());
            if (RequestMushrooms != null && pendingMushrooms.Count > 0)
            {
                int sent = 0;
                pendingMushrooms.RemoveWhere(cell => !cell.near || cell.mushrooms != null);
                foreach (var cell in pendingMushrooms)
                {
                    if (Time.unscaledTime < cell.nextMushroomRequest) continue;
                    cell.nextMushroomRequest = Time.unscaledTime + 2;
                    RequestMushrooms(WireKey(cell));
                    if (++sent == 4) break;
                }
            }
        }

        // ------------------------------------------------------------------ what should be loaded
        void Plan(Vector3 view)
        {
            players.Clear();
            foreach (var p in session.Players.Values) if (p) players.Add(p.transform.position);
            if (players.Count == 0) players.Add(view);
            float near = Mathf.Max(1, session.scatterInteractiveDistance);
            float nearDrop = Mathf.Max(near, session.scatterUnloadDistance);
            float grassReach = Mathf.Max(1, session.scatterGrassDistance);
            int detail = Mathf.Clamp(GameSettings.Data.drawDistance, 0, 2);
            float far = Mathf.Max(near, detail == 0 ? session.scatterFarLow : detail == 1 ? session.scatterFarMedium : session.scatterFarHigh);
            pending.Clear();
            Visit(view, far);
            foreach (var p in players) Visit(p, near);
            stale.Clear();
            foreach (var pair in cells)
            {
                var c = pair.Value; float seen = Distance(c, view), close = float.MaxValue;
                foreach (var p in players) close = Mathf.Min(close, Distance(c, p));
                bool nearby = close < near || (c.near && close < nearDrop), shown = seen < far || (c.far && seen < far + Chunk);
                bool grass = seen < grassReach || (c.grass && seen < grassReach + 24);
                float order = Mathf.Min(seen, close);
                // jobs: 0 grow real objects, 1 drop them, 2 build the far mesh, 3 drop it, 4 grass, 5 drop grass
                if (nearby != (bool)c.near) pending.Add((order, c, nearby ? 0 : 1));
                if (!nearby && shown && !c.far) pending.Add((order + 1, c, 2));
                if (c.far && (nearby || !shown)) pending.Add((order + 2, c, 3)); // after its replacement, so nothing blinks
                if (grass != (bool)c.grass) pending.Add((order + 3, c, grass ? 4 : 5));
                if (!nearby && !shown && !grass && !c.near && !c.far && !c.grass) stale.Add(pair.Key);
            }
            foreach (var key in stale) cells.Remove(key);
            pending.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var job in pending) work.Enqueue((job.cell, job.job));
        }

        void Visit(Vector3 centre, float reach)
        {
            int x0 = Index(centre.x - reach, origin.x), x1 = Index(centre.x + reach, origin.x), z0 = Index(centre.z - reach, origin.z), z1 = Index(centre.z + reach, origin.z);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int key = Key(x, z); if (cells.ContainsKey(key)) continue;
                var c = new Cell { x = x, z = z };
                if (Distance(c, centre) < reach) cells.Add(key, c);
            }
        }

        int Index(float world, float start) => OnPlanet ? Mathf.Clamp(Mathf.FloorToInt((world - start) / Chunk), -PlanetHalf, PlanetHalf - 1) : Mathf.Clamp(Mathf.FloorToInt((world - start) / Chunk), 0, across - 1);

        float Distance(Cell c, Vector3 p)
        {
            float x = origin.x + c.x * Chunk, z = origin.z + c.z * Chunk;
            float dx = Mathf.Max(0, Mathf.Max(x - p.x, p.x - x - Chunk)), dz = Mathf.Max(0, Mathf.Max(z - p.z, p.z - z - Chunk));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void Do((Cell cell, int job) w)
        {
            var c = w.cell;
            if (c.items == null && (w.job == 0 || w.job == 2)) c.items = Grown(c);
            switch (w.job)
            {
                case 0: if (!c.near) Raise(c); break;
                case 1: Lower(c); break;
                case 2: if (!c.far && !c.near) c.far = FarMesh(c); break;
                case 3: Discard(ref c.far); break;
                case 4: if (!c.grass) c.grass = Grass(c); break;
                case 5: Discard(ref c.grass); break;
                case 6: case 7: Remake(c, w.job == 6); break; // the ground under it was worked
            }
        }

        // ------------------------------------------------------------------ what grows where
        // The seed is mixed first: System.Random's first draws follow its seed almost linearly, so seeds a fixed step apart
        // (one per candidate slot) gave a sawtooth of jitter and rolls along every row, which showed as diagonal lines of scatter.
        // Baked (authored) cells keep the positions they were baked with; only procedural placement changes.
        System.Random Rng(Cell c, int salt) => new System.Random(Mix(unchecked(Seed * 486187739 + ChunkId(c) * 16777619 + salt)));
        static int Mix(int seed)
        {
            unchecked
            {
                uint h = (uint)seed; h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;
                return (int)(h & 0x7fffffff);
            }
        }

        float[,,] Splat(Cell c, out int resolution)
        {
            if (OnPlanet) return PlanetSplat(c, out resolution);
            var data = terrain.terrainData; resolution = Mathf.CeilToInt(Chunk / data.size.x * data.alphamapWidth);
            int x = Mathf.Clamp(Mathf.FloorToInt(c.x * Chunk / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - resolution);
            int z = Mathf.Clamp(Mathf.FloorToInt(c.z * Chunk / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - resolution);
            return data.GetAlphamaps(x, z, resolution, resolution);
        }

        float Height(float x, float z) => OnPlanet ? PlanetHeight(x, z) : terrain.SampleHeight(new Vector3(x, 0, z)) + origin.y;

        GrasslandFeatures formations;
        PlanetHabitats Habitats => OnPlanet ? planet.Ground.Habitats : null;

        // Terrain-conforming meshes use the same local vertices on a half-turned copy and in both LODs.
        void Formation(Cell c, GameObject root, bool solid)
        {
            var site = c.site;
            if (site.kind == null) return;
            if (!formations) formations = gameObject.AddComponent<GrasslandFeatures>();
            Spot(c, (site.x - c.cx) / Chunk, (site.z - c.cz) / Chunk, out float x, out float z, out _, out _);
            float Ground(float dx, float dz) => (float)planet.Ground.Generated(site.x + dx, site.z + dz, out _, out _);
            float y = Ground(0, 0);
            var mesh = formations.Formation(site.kind, site.size, site.yaw, site.seed, (dx, dz) => Ground(dx, dz) - y);
            var go = new GameObject(site.kind, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(x, y + MapPanel.SeaLevel, z);
            go.transform.rotation = Quaternion.Euler(0, Turn(c, 0), 0);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = env.RockMaterial;
            if (solid)
            {
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                c.formation = mesh;
            }
        }

        Item[] Grow(Cell c)
        {
            if (Overworld) return GrowOverworld(c);
            var data = OnPlanet ? null : terrain.terrainData; var splat = Splat(c, out int res); int chunk = ChunkId(c);
            var items = new List<Item>(); const float step = Chunk / Grid, area = step * step / 100;
            var habitats = Habitats;
            if (habitats != null) c.site = habitats.Landmark((int)(c.cx / Chunk), (int)(c.cz / Chunk));
            var weight = new float[13];
            // the central grassland's hand-made layout (GrasslandPlan): open land, landmark footprints, deposits, thickets...
            var plan = OnPlanet ? null : GrasslandPlan.Current; float cx0 = origin.x + c.x * Chunk, cz0 = origin.z + c.z * Chunk;
            if (plan != null) plan.Overlapping(cx0, cz0, cx0 + Chunk, cz0 + Chunk, zonesHere); else zonesHere.Clear();
            for (int j = 0; j < Grid; j++)
            for (int i = 0; i < Grid; i++)
            {
                int slot = j * Grid + i;
                var rng = Rng(c, 1 + slot * 7919);
                // every cell draws the same numbers whether or not anything grows, so one cell never shifts the next
                float u = (i + .1f + .8f * (float)rng.NextDouble()) / Grid, v = (j + .1f + .8f * (float)rng.NextDouble()) / Grid;
                float roll = (float)rng.NextDouble(), pick = (float)rng.NextDouble(), size = (float)rng.NextDouble(), yaw = (float)rng.NextDouble() * 360;
                // where it stands here (x, z) and on the canonical ground (nx, nz), which every noise below reads so all machines agree
                Spot(c, u, v, out float x, out float z, out float nx, out float nz);
                if (!Inside(x, z)) continue;
                float y = Height(x, z), above = y - MapPanel.SeaLevel; if (above < -SeabedFrom && OnPlanet) { if (Seabed(x, y, z, nx, nz, roll, pick, size, out var found)) { found.id = IdBase + chunk * PerChunk + slot; found.yaw = Turn(c, yaw); found.variant = Modelled(found.kind) ? (byte)EnvironmentModels.Pick(KindNames[(int)found.kind], Riverbed, found.scale, rng.Next(1000)) : (byte)rng.Next(prototypes[(int)found.kind].Count); items.Add(found); } continue; }
                if (above < -.1f) continue;
                int sx = Mathf.Min((int)(u * res), res - 1), sz = Mathf.Min((int)(v * res), res - 1);
                // the swamp's flooded woodland: trees, reeds and roots stand in its shallow water and on its mud banks
                float wet = splat[sz, sx, Biomes.Swamp] + splat[sz, sx, Riverbed] * (splat[sz, sx, Biomes.Swamp] > .05f ? 1 : 0); bool mud = splat[sz, sx, Riverbed] > .2f;
                if (above < (wet > .4f ? -.1f : .45f) || mud && wet < .4f) continue;
                float slope = Slope(x, z); if (slope > 46) continue;
                Mix(weight, splat, sz, sx);
                bool meadow = plan != null && WorldRegions.At(terrain, new Vector3(x, 0, z)) == Biomes.Grassland;
                float open = 0;
                if ((meadow || World.Current.Generated && zonesHere.Count > 0) && Zoned(plan, x, z, out open)) continue; // a landmark stands here
                float trees = weight[0], bushes = weight[1], rocks = weight[2];
                var cover = default(PlanetHabitats.Cover);
                float home = Home(nx, nz);
                if (habitats != null)
                {
                    if (c.site.Contains(nx, nz, 1) || home < 12) continue;
                    cover = habitats.Sample(nx, nz);
                    bool apron = c.site.Contains(nx, nz, 7);
                    float exposure = Mathf.Max(cover.stone, Mathf.InverseLerp(19, 38, slope));
                    if (apron) exposure = Mathf.Max(.8f, exposure);
                    float meadowGrass = splat[sz, sx, Biomes.Grassland];
                    trees *= (.06f + (2.55f + 3.2f * meadowGrass) * cover.grove) * (1 - exposure);
                    bushes *= (.12f + 2.65f * cover.scrub) * (1 - .72f * exposure);
                    rocks *= .22f + 3.7f * exposure;
                    rocks += .21f * exposure * exposure;
                    if (apron) rocks += .23f;
                    weight[12] *= .3f + 2.4f * exposure;
                    weight[11] *= .5f + 1.35f * cover.grove;
                    if (home < 62 && home > 18) rocks = Mathf.Max(rocks, .07f + .15f * exposure);
                    if (home < 100 && home > 40) trees = Mathf.Max(trees, .08f + 1.22f * cover.grove);
                }
                else
                {
                    trees *= Mathf.Clamp(Mathf.PerlinNoise(nx / 55 + 211, nz / 55 + 97) * 3 - .6f, .1f, 1.6f);
                    bushes *= Mathf.Lerp(.4f, 1.6f, Mathf.PerlinNoise(nx / 31 + 7, nz / 31 + 41));
                    rocks *= Mathf.Lerp(.3f, 1.8f, Mathf.PerlinNoise(nx / 47 + 91, nz / 47 + 13));
                    home += (Mathf.PerlinNoise(nx / 23, nz / 23) - .5f) * 24;
                }
                trees *= Mathf.InverseLerp(40, 30, slope) * Mathf.InverseLerp(275, 215, above);
                if (home < 45) trees = 0; else if (home < 120) trees *= Mathf.InverseLerp(45, 120, home) * .8f + .2f;
                if (home < 12) bushes = 0; else if (home < 70) bushes = Mathf.Max(bushes, habitats == null ? .45f : .09f + .86f * cover.scrub);
                if (home < 16) rocks = 0;
                float sticks = trees * .3f + weight[11], flint = rocks * .5f + weight[12];
                if (home < 12) sticks = flint = 0; else if (home < 60) { sticks = Mathf.Max(sticks, habitats == null ? .24f : .13f); flint = Mathf.Max(flint, habitats == null ? .2f : .09f); }
                float flowers = 0, tallGrass = 0, mushrooms = 0, stumps = 0, logs = 0;
                if (meadow)
                {
                    // settlement land stays open; flint gathers in deposits instead of lying everywhere; meadow and grove details
                    trees *= 1 - open; bushes *= 1 - .6f * open; rocks *= 1 - .8f * open; sticks *= 1 - .5f * open;
                    if (home >= 60) flint *= .6f;
                    float g = splat[sz, sx, Biomes.Grassland];
                    flowers = g * .6f * MeadowField.Drift(nx, nz); // the same drifts the turf petals and meadow tint show
                    tallGrass = g * .55f * Mathf.InverseLerp(.6f, .8f, Mathf.PerlinNoise(nx / 33 + 71, nz / 33 + 5)) * (1 - .6f * open);
                    mushrooms = splat[sz, sx, Biomes.Woodland] * .35f * Mathf.PerlinNoise(nx / 17 + 3, nz / 17 + 9);
                    stumps = trees * .1f; logs = trees * .08f;
                    if (home < 20) flowers = tallGrass = 0;
                }
                float under = (habitats != null ? .34f + 1.8f * cover.scrub : Mathf.Lerp(.5f, 1.5f, Mathf.PerlinNoise(nx / 19 + 3, nz / 19 + 77))) * (home < 20 ? 0 : 1);
                float ferns = weight[7] * under, reeds = weight[8] * under * (1 - Mathf.InverseLerp(4, 9, above)), shrubs = weight[9] * under, cacti = weight[10];
                float roots = wet > .4f ? .7f * wet * (1 - Mathf.InverseLerp(.6f, 1.6f, above)) : 0; // along the waterline
                if (habitats != null && home >= 18)
                {
                    float grassland = splat[sz, sx, Biomes.Grassland] + splat[sz, sx, Biomes.AlpineMeadow];
                    float mild = grassland + splat[sz, sx, Biomes.Woodland] + splat[sz, sx, Biomes.Swamp] + splat[sz, sx, Biomes.Rainforest];
                    float bank = cover.bank * Mathf.InverseLerp(23, 6, slope);
                    flowers = grassland * 1.65f * cover.flowers;
                    tallGrass = grassland * .47f * cover.scrub * cover.grass;
                    ferns += mild * (.37f * cover.grove + .42f * bank) * cover.scrub;
                    reeds += mild * 1.9f * bank * bank * (.18f + cover.scrub);
                    shrubs *= .22f + 2.1f * cover.scrub;
                    cacti *= .26f + 2.25f * cover.scrub;
                }
                if (mud) { trees = bushes = rocks = sticks = flint = ferns = shrubs = cacti = 0; reeds = Mathf.Max(reeds, .6f); roots *= 2; }

                var item = new Item { id = IdBase + chunk * PerChunk + slot, at = new Vector3(x, y, z), yaw = Turn(c, yaw), scale = .9f + .2f * size };
                float r = roll / area;
                if (World.Current.Generated)
                {
                    // rocks, sticks and flint take their share first, so the vegetation setting cannot crowd them out or add to them
                    if ((r -= rocks) < 0) { item.kind = Kind.Rock; item.scale = .25f + Mathf.Pow(size, 2.4f) * 2.1f; goto grown; }
                    if ((r -= sticks) < 0) { item.kind = Kind.Stick; item.scale = 1; goto grown; }
                    if ((r -= flint) < 0) { item.kind = Kind.Flint; item.scale = 1; goto grown; }
                    rocks = sticks = flint = 0; r /= World.Current.Vegetation;
                }
                if ((r -= trees) < 0)
                {
                    // shares are already weighted by the biome mix: dead, then acacia, tall canopy, conifer, broadleaf
                    float p = pick;
                    item.kind = (p -= weight[4]) < 0 ? Kind.Dead : (p -= weight[5]) < 0 ? Kind.Acacia : (p -= weight[6]) < 0 ? Kind.Tall : (p -= weight[3]) < 0 ? Kind.Pine : Kind.Broadleaf;
                    item.scale = .75f + .5f * size;
                }
                else if ((r -= bushes) < 0) item.kind = pick < .3f ? Kind.Berry : Kind.Bush;
                else if ((r -= rocks) < 0) { item.kind = Kind.Rock; item.scale = .25f + Mathf.Pow(size, 2.4f) * 2.1f; }
                else if ((r -= sticks) < 0) { item.kind = Kind.Stick; item.scale = 1; }
                else if ((r -= flint) < 0) { item.kind = Kind.Flint; item.scale = 1; }
                else if ((r -= ferns) < 0) item.kind = Kind.Fern;
                else if ((r -= reeds) < 0) item.kind = Kind.Reed;
                else if ((r -= shrubs) < 0) item.kind = Kind.Shrub;
                else if ((r -= cacti) < 0) item.kind = Kind.Cactus;
                else if ((r -= roots) < 0) item.kind = Kind.Roots;
                else if ((r -= flowers) < 0) item.kind = Kind.Flower;
                else if ((r -= tallGrass) < 0) item.kind = Kind.TallGrass;
                else if ((r -= mushrooms) < 0) item.kind = Kind.Mushroom;
                else if ((r -= stumps) < 0) item.kind = Kind.Stump;
                else if ((r -= logs) < 0) item.kind = Kind.Log;
                // dead bushes on arid ground: the last share, so nothing else moves
                else if ((r -= .03f * (splat[sz, sx, Biomes.Desert] + splat[sz, sx, Biomes.Badlands])) < 0) item.kind = Kind.Bush;
                else if ((r -= .05f * (splat[sz, sx, Biomes.Grassland] + splat[sz, sx, Biomes.Woodland] + splat[sz, sx, Biomes.Swamp])) < 0) item.kind = Kind.Herb;
                else if (!meadow && (r -= .12f * (splat[sz, sx, Biomes.Woodland] + splat[sz, sx, Biomes.Taiga] + splat[sz, sx, Biomes.Rainforest])) < 0) item.kind = Kind.Mushroom;
                else continue;
                grown:
                // reeds stand at the waterline, the rest on dry ground; in the swamp, trees and roots wade up to half a metre deep
                bool wades = wet > .4f && (item.kind == Kind.Broadleaf || item.kind == Kind.Dead || item.kind == Kind.Tall || item.kind == Kind.Roots || item.kind == Kind.Reed);
                if (above < (wades ? (item.kind == Kind.Reed ? .1f : -.1f) : item.kind == Kind.Reed ? .45f : .9f)) continue;
                if (habitats != null && item.kind == Kind.Reed && cover.bank > .25f)
                    item.kind = pick < .35f ? Kind.Sedge : pick < .68f ? Kind.Cattail : Kind.Reed;
                // one draw either way; a modelled species is chosen by the biome underfoot
                item.variant = Modelled(item.kind) ? (byte)EnvironmentModels.Pick(KindNames[(int)item.kind], Dominant(splat, sz, sx), item.scale, rng.Next(1000))
                    : (byte)rng.Next(prototypes[(int)item.kind].Count);
                if (item.kind == Kind.Flower) item.variant = (byte)(habitats != null ? cover.species : MeadowField.Species(nx, nz) % prototypes[(int)Kind.Flower].Count); // the patch's colour, as the shaders draw it
                items.Add(item);
            }
            // Independent stream keeps deposits reproducible across every client.
            int count = items.Count;
            for (int n = 0; n < count; n++)
            {
                var rock = items[n];
                if (rock.kind != Kind.Rock || rock.scale <= .3f) continue;
                int slot = rock.id - IdBase - chunk * PerChunk;
                var deposits = Rng(c, 2000001 + slot * 7919);
                // Loose flint concentrates at exposed faces. Isolated meadow stones rarely carry it.
                if (habitats != null)
                {
                    UV(c, rock.at.x, rock.at.z, out float ru, out float rv);
                    var cover = habitats.Sample(c.cx + ru * Chunk, c.cz + rv * Chunk);
                    if (deposits.NextDouble() > .2 + .72 * cover.stone) continue;
                }
                for (int k = 0; k < 2; k++)
                {
                    float angle = (float)deposits.NextDouble() * Mathf.PI * 2;
                    float radius = rock.scale * 1.6f + .5f + (float)deposits.NextDouble() * .7f;
                    angle += c.turned ? Mathf.PI : 0; // drawn on the canonical ground; this copy may lie half-turned
                    var at = rock.at + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                    if (!Inside(at.x, at.z) || Slope(at.x, at.z) > 46) continue;
                    at.y = Height(at.x, at.z);
                    UV(c, at.x, at.z, out float du, out float dv);
                    if (habitats != null && c.site.Contains(c.cx + du * Chunk, c.cz + dv * Chunk)) continue;
                    int ax = Mathf.Clamp((int)(du*res),0,res-1);
                    int az = Mathf.Clamp((int)(dv*res),0,res-1);
                    if (at.y < MapPanel.SeaLevel+1.4f || splat[az,ax,Riverbed] > .2f) continue;
                    items.Add(new Item { id = IdBase + chunk * PerChunk + Grid * Grid + slot * 2 + k, kind=Kind.Flint, at=at, scale=ResourceField.StrewnFlintScale, yaw=angle*Mathf.Rad2Deg });
                }
            }
            if (plan != null) foreach (int zone in zonesHere) ZoneItems(c, plan, zone, items, splat, res);
            return items.ToArray();
        }

        /// <summary>Whether a landmark's footprint covers the point, and how far it lies inside land kept open for settlement.</summary>
        bool Zoned(GrasslandPlan plan, float x, float z, out float open)
        {
            open = 0; bool cleared = false;
            foreach (int i in zonesHere)
            {
                var zone = plan.zones[i]; float d = Mathf.Sqrt((x - zone.x) * (x - zone.x) + (z - zone.z) * (z - zone.z));
                if (zone.kind == "clear") cleared |= d < zone.r;
                else if (zone.kind == "open" || zone.kind == "clearing") open = Mathf.Max(open, Mathf.InverseLerp(zone.r, zone.r * .7f, d));
            }
            return cleared;
        }

        /// <summary>A zone's own items: thickets, flower meadows, mushroom rings, tall grass, flint and stone deposits, grove litter
        /// and bones. The zone's random stream does not depend on the chunk: every chunk draws the whole zone and keeps its share.</summary>
        void ZoneItems(Cell c, GrasslandPlan plan, int index, List<Item> items, float[,,] splat, int res)
        {
            var zone = plan.zones[index]; float density;
            switch (zone.kind)
            {
                case "thicket": density = .07f; break;
                case "flowers": density = .08f; break;
                case "mushrooms": density = .05f; break;
                case "tallgrass": density = .09f; break;
                case "flint": density = .035f; break;
                case "stone": density = .022f; break;
                case "sticks": density = .014f; break;
                case "bones": density = .012f; break;
                case "reeds": density = .9f; break;      // waterside zones: they stand on the wet margin, riverbed paint and all
                case "damp": density = .16f; break;
                case "bankstones": density = .3f; break;
                // the river environment pass's reaches
                case "reedbed": density = .8f; break;
                case "sedge": density = .3f; break;
                case "lilies": density = 1.1f; break;
                case "gravel": density = .3f; break;
                case "driftwood": density = .1f; break;
                case "riverbush": density = .1f; break;
                case "watertrees": density = .04f; break;
                default: return;
            }
            bool waterside = zone.kind == "reeds" || zone.kind == "bankstones" || zone.kind == "reedbed" || zone.kind == "sedge" || zone.kind == "lilies" || zone.kind == "gravel" || zone.kind == "driftwood";
            var rng = new System.Random(unchecked(env.seed * 7919 + index * 104729 + 17)); var data = terrain.terrainData;
            if (zone.kind != "flint" && zone.kind != "stone" && zone.kind != "sticks" && zone.kind != "bones" && zone.kind != "bankstones" && zone.kind != "gravel" && zone.kind != "driftwood")
                density *= World.Current.Vegetation;
            int tries = Mathf.Min(4000, Mathf.RoundToInt(density * Mathf.PI * zone.r * zone.r));
            float x0 = origin.x + c.x * Chunk, z0 = origin.z + c.z * Chunk;
            for (int n = 0; n < tries; n++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, d = zone.r * Mathf.Sqrt((float)rng.NextDouble());
                float pick = (float)rng.NextDouble(), size = (float)rng.NextDouble(), yaw = (float)rng.NextDouble() * 360, keep = (float)rng.NextDouble(); int roll = rng.Next(1000);
                float x = zone.x + Mathf.Cos(a) * d, z = zone.z + Mathf.Sin(a) * d;
                if (x < x0 || x >= x0 + Chunk || z < z0 || z >= z0 + Chunk) continue;
                // soft, patchy edges rather than a stamped disc
                if (keep > Mathf.Lerp(.35f, 1, Mathf.InverseLerp(zone.r, zone.r * .55f, d)) * Mathf.Lerp(.55f, 1.3f, Mathf.PerlinNoise(x / 9 + index, z / 9))) continue;
                float tx = (x - origin.x) / data.size.x, tz = (z - origin.z) / data.size.z;
                if (tx < 0 || tx > 1 || tz < 0 || tz > 1 || data.GetSteepness(tx, tz) > 40) continue;
                float y = Height(x, z); if (y - MapPanel.SeaLevel < .9f) continue;
                if (zone.kind == "lilies") { if (zone.y - y < .3f) continue; y = zone.y + .04f; } // pads float on calm water at least a foot deep
                int sx = Mathf.Clamp((int)((x - x0) / Chunk * res), 0, res - 1), sz = Mathf.Clamp((int)((z - z0) / Chunk * res), 0, res - 1);
                if (splat[sz, sx, Riverbed] > .2f && !waterside || Zoned(plan, x, z, out _)) continue;
                var item = new Item { id = ZoneIdBase + index * 4000 + n, at = new Vector3(x, y, z), yaw = yaw, scale = 1 };
                switch (zone.kind)
                {
                    case "thicket": item.kind = pick < .65f ? Kind.Berry : Kind.Bush; item.scale = .9f + .35f * size; break;
                    case "flowers": item.kind = Kind.Flower; item.scale = .8f + .5f * size; break;
                    case "mushrooms": item.kind = Kind.Mushroom; item.scale = .8f + .6f * size; break;
                    case "tallgrass": item.kind = Kind.TallGrass; item.scale = .85f + .3f * size; break;
                    case "flint": if (pick < .55f) item.kind = Kind.Flint; else { item.kind = Kind.Rock; item.scale = pick < .85f ? .3f + .14f * size : .6f + .8f * size; } break;
                    case "stone": item.kind = Kind.Rock; item.scale = pick < .5f ? .3f + .14f * size : .7f + 1.7f * size * size; break;
                    case "sticks": item.kind = pick < .5f ? Kind.Stick : pick < .7f ? Kind.Stump : pick < .9f ? Kind.Log : Kind.Mushroom; if (item.kind == Kind.Stump || item.kind == Kind.Log) item.scale = .8f + .5f * size; break;
                    case "reeds": item.kind = pick < .82f ? Kind.Reed : Kind.TallGrass; item.scale = .75f + .5f * size; break;
                    case "damp": item.kind = pick < .45f ? Kind.Fern : pick < .85f ? Kind.TallGrass : Kind.Reed; item.scale = .8f + .4f * size; break;
                    case "bankstones": item.kind = Kind.Rock; item.scale = pick < .6f ? .25f + .2f * size : .5f + .6f * size * size; break;
                    case "reedbed": item.kind = pick < .38f ? Kind.Reed : pick < .75f ? Kind.Cattail : Kind.Sedge; item.scale = .8f + .45f * size; break;
                    case "sedge": item.kind = pick < .6f ? Kind.Sedge : pick < .8f ? Kind.TallGrass : pick < .9f ? Kind.Fern : Kind.Cattail; item.scale = .8f + .4f * size; break;
                    case "lilies": item.kind = Kind.Lily; item.scale = .75f + .55f * size; break;
                    case "gravel": item.kind = pick < .18f ? Kind.Flint : Kind.Rock; item.scale = pick < .58f ? .25f + .17f * size : pick < .85f ? .5f + .4f * size : .9f + .4f * size; break;
                    case "driftwood": item.kind = pick < .55f ? Kind.Stick : Kind.Log; item.scale = item.kind == Kind.Log ? .7f + .5f * size : 1; break;
                    case "riverbush": item.kind = pick < .15f ? Kind.Berry : pick < .5f ? Kind.Bush : pick < .8f ? Kind.Fern : Kind.TallGrass; item.scale = .85f + .35f * size; break;
                    case "watertrees": item.kind = pick < .45f ? Kind.Broadleaf : pick < .75f ? Kind.Roots : Kind.Fern; item.scale = item.kind == Kind.Broadleaf ? .8f + .35f * size : .8f + .4f * size; break;
                    default: item.kind = Kind.Bone; break;
                }
                int variants = prototypes[(int)item.kind].Count;
                item.variant = (byte)(item.kind == Kind.Flower ? (index + (roll % 4 == 0 ? 1 + roll % 3 : 0)) % variants : Modelled(item.kind)
                    ? EnvironmentModels.Pick(KindNames[(int)item.kind], Dominant(splat, sz, sx), item.scale, roll) : roll % variants); // mostly one colour per meadow
                items.Add(item);
            }
        }

        void BuildPrototypes()
        {
            var rng = new System.Random(env.seed);
            var holder = new GameObject("Prototypes").transform; holder.SetParent(transform, false);
            for (int k = 0; k < prototypes.Length; k++) prototypes[k] = new List<Prototype>();
            void Add(Kind kind, GameObject go, float height)
            {
                go.transform.SetParent(holder, false); go.SetActive(false);
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.None; // ordinary objects: they leave with the scene
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var m = r.sharedMaterial; m.enableInstancing = true;
                    // the modelled species' bark, wood, stone and cactus skin never fade; their foliage material has it set in the asset
                    if (kind == Kind.Pine || kind == Kind.Broadleaf || kind == Kind.Bush || kind == Kind.Berry || kind == Kind.Acacia || kind == Kind.Tall)
                        if (m != env.BarkMaterial && !m.name.StartsWith("bark_") && !m.name.StartsWith("wood_") && !m.name.StartsWith("env_")) m.SetFloat("_CameraOccluder", 1);
                }
                var shape = go.GetComponent<TrunkShape>();
                var far = go.transform.Find("LOD3");
                prototypes[(int)kind].Add(new Prototype { go = go, height = height,
                    bounds = ModelBounds(go, n => !TreeLod.IsLod(n)),
                    farMesh = far ? far.GetComponent<MeshFilter>().sharedMesh : null, farMaterials = far ? far.GetComponent<Renderer>().sharedMaterials : null });
            }
            // the modelled species (Modeling/World/Environment): one prototype per model, in EnvironmentModels' slot order
            void AddModels(Kind kind)
            {
                foreach (var model in EnvironmentModels.Slots(KindNames[(int)kind]))
                {
                    var go = Instantiate(EnvironmentModels.Load(model)); go.name = model;
                    var shape = go.GetComponent<TrunkShape>();
                    Add(kind, go, shape ? shape.height : kind == Kind.Cactus ? ModelBounds(go).max.y : 1);
                }
            }
            AddModels(Kind.Pine); AddModels(Kind.Broadleaf); AddModels(Kind.Dead);
            for (int i = 0; i < 12; i++) rng.NextDouble(); // the old leaf-card bushes' draws: later prototypes keep their shapes
            BuildBushes(Add);
            AddModels(Kind.Rock);
            Add(Kind.Stick, field.LoosePrototype(ItemId.Stick, env, rng), 0);
            Add(Kind.Flint, field.LoosePrototype(ItemId.Flint, env, rng), 0);
            AddModels(Kind.Acacia); AddModels(Kind.Tall);
            // untinted (the tree leaves' tint turned the atlas lime) and alpha-cut: fern fronds are pixel cut-outs on planes
            vegetationMaterial = new Material(env.LeavesMaterial) { name = "Vegetation atlas", mainTexture = Resources.Load<Texture2D>("Vegetation/vegetation_tex"), color = Color.white };
            vegetationMaterial.SetFloat("_Cutoff", .5f); vegetationMaterial.renderQueue = (int)RenderQueue.AlphaTest;
            vegetationMaterial.SetFloat("_Wind", .08f);
            vegetationMaterial.SetFloat("_Cull", (float)CullMode.Off);
            weedMaterial = new Material(vegetationMaterial) { name = "Water weed", color = new Color(.42f, .55f, .40f) };
            foreach (var name in new[] { "Fern_Large", "Fern_Upright", "Fern_Small" }) Add(Kind.Fern, Vegetation(name, true), 1);
            for (int i = 0; i < 2; i++) env.SkipReedDraws(rng);
            Add(Kind.Reed, Vegetation("Reed", true), 1.8f); Add(Kind.Reed, Vegetation("ReedTall", true), 2.34f);
            foreach (float s in new[] { .6f, .9f }) Add(Kind.Shrub, env.DryShrubPrototype(rng, s), s);
            AddModels(Kind.Cactus);
            foreach (float s in new[] { .8f, 1.1f, 1.5f }) Add(Kind.Roots, env.RootsPrototype(rng, s), s);
            // grassland details, from their own stream so the older kinds keep their shapes
            var more = new System.Random(env.seed + 5);
            foreach (var species in new[] { "Daisy", "Buttercup", "Foxglove", "Harebell" })
            {
                Add(Kind.Flower, Vegetation("Flower" + species, true), .4f);
                var cluster = Vegetation("Flower" + species + "Cluster", true); cluster.transform.SetParent(holder, false); cluster.SetActive(false); flowerClusters.Add(cluster);
            }
            foreach (var mushroom in ForageArt.Mushrooms)
            {
                var go = new GameObject(ForageArt.Get(mushroom).name, typeof(MeshFilter), typeof(MeshRenderer));
                var mesh = ItemModels.Build(mushroom, rng); vegetationMeshes.Add(mesh);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(mushroom);
                Add(Kind.Mushroom, go, mesh.bounds.size.y);
            }
            var patchModels = new[] { "Edible", "Medicinal", "MildlyDangerous", "HighlyDangerous", "Psychoactive", "Anomalous" };
            for (byte i = 0; i < patchModels.Length; i++)
            {
                var model = Resources.Load<GameObject>(ForageArt.MushroomFolder + "Cluster_" + patchModels[i] + "_PS1");
                if (!model) continue;
                var parts = model.GetComponentsInChildren<MeshFilter>();
                var offsets = new Vector3[parts.Length];
                var anchor = parts[0].transform.position;
                for (int j = 1; j < parts.Length; j++) offsets[j] = model.transform.InverseTransformVector(parts[j].transform.position - anchor);
                mushroomPatches.Add(offsets);
            }
            foreach (var herb in ForageArt.Herbs)
            {
                var plant = Vegetation(ForageArt.HerbPlant(herb).Substring("Vegetation/".Length), true);
                foreach (var part in plant.GetComponentsInChildren<Renderer>())
                    part.sharedMaterial = ItemModels.HeldMaterial(herb);
                Add(Kind.Herb, plant, .4f);
            }
            foreach (float h in new[] { .9f, 1.25f }) Add(Kind.TallGrass, GrasslandFeatures.TallGrass(h), h);
            AddModels(Kind.Stump);
            foreach (float s in new[] { .8f, 1.2f }) Add(Kind.Log, GrasslandFeatures.Log(env.BarkMaterial, s), s);
            Add(Kind.Bone, field.LoosePrototype(ItemId.Bone, env, more), 0);
            // waterside plants (river environment pass)
            foreach (var name in new[] { "Cattail", "CattailTall" }) Add(Kind.Cattail, Vegetation(name, true), 1.6f);
            foreach (var name in new[] { "Sedge", "SedgeTussock" }) Add(Kind.Sedge, Vegetation(name, true), .6f);
            var lilyTint = new Material(vegetationMaterial) { name = "Water lilies", color = new Color(.82f, .86f, .80f) }; // the atlas green alone glows beside the meadow
            foreach (var name in new[] { "WaterLily", "WaterLilyPads" })
            {
                var lily = Vegetation(name, false);
                foreach (var r in lily.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = lilyTint;
                Add(Kind.Lily, lily, 0);
            }
            if (Overworld) MarinePrototypes(Add);
        }
        /// <summary>Modelled bushes. Berry variants: red, blue, black, white. Plain: mound, tall, wispy, dead.</summary>
        void BuildBushes(System.Action<Kind, GameObject, float> add)
        {
            Material Cutout(string name, string texture, float u)
            {
                var m = new Material(env.LeavesMaterial) { name = name, mainTexture = Resources.Load<Texture2D>("Vegetation/" + texture), color = Color.white };
                m.SetFloat("_Cutoff", .5f); m.SetFloat("_Wind", .08f); m.SetFloat("_Cull", (float)CullMode.Off); m.renderQueue = (int)RenderQueue.AlphaTest;
                m.mainTextureOffset = new Vector2(u, 0); m.SetFloat("_CameraOccluder", 1); m.enableInstancing = true;
                bushMaterials.Add(m);
                return m;
            }
            var leaves = Cutout("Berry bush leaves", "berry_foliage_tex", 0);
            var filler = Cutout("Filler bushes", "filler_bush_tex", 0);
            var clusters = new Material[BushView.StageOffsets.Length];
            for (int i = 0; i < clusters.Length; i++) clusters[i] = Cutout("Berry clusters " + i, "berry_cluster_tex", BushView.StageOffsets[i]);
            string[] berries = { "BushRed", "BushBlue", "BushBlack", "BushWhite" };
            ItemId[] items = { ItemId.Berries, ItemId.BerriesBlue, ItemId.BerriesBlack, ItemId.BerriesWhite };
            for (int i = 0; i < berries.Length; i++) add(Kind.Berry, BushView.Build(berries[i], items[i], leaves, clusters, vegetationMeshes), 1);
            foreach (var name in new[] { "BushMound", "BushTall", "BushWispy", "BushDead" })
                add(Kind.Bush, BushView.Build(name, ItemId.None, filler, null, vegetationMeshes), 1);
        }

        static bool Forest(int biome) => biome == Biomes.Woodland || biome == Biomes.Rainforest || biome == Biomes.Taiga;
        static bool Arid(int biome) => biome == Biomes.Desert || biome == Biomes.Badlands || biome == Biomes.DrySoil || biome == Biomes.Ash || biome == Biomes.Volcanic;

        int BiomeAt(float x, float z)
        {
            if (OnPlanet) return PlanetBiome(x, z);
            var data = terrain.terrainData;
            int ax = Mathf.Clamp((int)((x - origin.x) / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int az = Mathf.Clamp((int)((z - origin.z) / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
            return Dominant(data.GetAlphamaps(ax, az, 1, 1), 0, 0);
        }

        /// <summary>Which bush grows here. Read from the ground alone, so every machine and every reload agrees. White by water
        /// and in swamp, black deep in forest, blue along forest edges, red in the open; dead bushes on arid ground.</summary>
        int BushVariant(ref Kind kind, Vector3 at, int id)
        {
            int here = BiomeAt(at.x, at.z), woods = 0;
            bool water = here == Biomes.Swamp || here == Riverbed;
            water |= WaterMap.TryGet(at.x, at.z, out float bankLevel, out _, out _) && Mathf.Abs(at.y - bankLevel) < 2;
            for (int i = 0; i < 8; i++)
            {
                var d = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                if (Forest(BiomeAt(at.x + d.x * 18, at.z + d.z * 18))) woods++;
                var bank = at + d * 6;
                water |= WaterMap.TryGet(bank.x, bank.z, out float level, out _, out bool open) && open && Mathf.Abs(at.y - level) < 2;
            }
            bool edge = Forest(here) ? woods < 6 : woods > 0;
            if (kind == Kind.Berry)
            {
                if (water) return 3;
                if (!Arid(here))
                {
                    if ((OnPlanet ? World.Current.RegionAt(at) : WorldRegions.At(terrain, at)) == Biomes.Grassland)
                    {
                        // Stable per bush, independent of scatter iteration and saved harvest state.
                        uint hash = unchecked((uint)id * 2654435761u);
                        hash ^= hash >> 16;
                        int roll = (int)(hash % 100);
                        if (Forest(here) && roll < 10) return 2;
                        return roll < (edge || Forest(here) ? 55 : 30) ? 1 : 0;
                    }
                    if (edge) return 1;
                    if (Forest(here)) return 2;
                    if (here == Biomes.Grassland) return 0;
                }
                kind = Kind.Bush;
            }
            if (Arid(here) && !water) return 3;
            if (edge) return 1;
            var n = Noise(at);
            if (!water && (here == Biomes.Savanna || here == Biomes.Grassland && Mathf.PerlinNoise(n.x / 35, n.y / 35) > .58f)) return 2;
            return here == Biomes.Grassland || here == Biomes.AlpineMeadow ? 0 : -1;
        }

        GameObject Vegetation(string name, bool sways)
        {
            var go = Instantiate(Resources.Load<GameObject>("Vegetation/" + name + "_PS1"));
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = Instantiate(filter.sharedMesh); vegetationMeshes.Add(mesh); filter.sharedMesh = mesh;
                var vertices = mesh.vertices; var colors = new Color[vertices.Length];
                float top = Mathf.Max(.001f, mesh.bounds.max.y);
                for (int i = 0; i < colors.Length; i++) colors[i] = new Color(1, 1, 1, sways ? Mathf.Clamp01(vertices[i].y / top) : 0);
                mesh.colors = colors;
                filter.GetComponent<Renderer>().sharedMaterial = vegetationMaterial;
            }
            return go;
        }


        // ------------------------------------------------------------------ near: real, gatherable objects
        void Raise(Cell c)
        {
            if (c.items == null) c.items = Grown(c);
            c.near = new GameObject("Chunk " + c.x + "," + c.z); c.near.transform.SetParent(transform, false);
            if (!Claim(c)) return; // the same ground shown twice beside a fold point: its plants stand once
            Formation(c, c.near, true);
            for (int n = 0; n < c.items.Length; n++)
            {
                var item = c.items[n]; int id = item.id;
                if (item.kind == Kind.Mushroom) continue;
                var plant = PlantItem(item.kind);
                if (plant != ItemId.None && gatheredPlants.Contains(PlantKey(item.at, plant))) continue;
                bool gathered = spent.TryGetValue(id, out var state);
                if ((item.kind == Kind.Bush || item.kind == Kind.Berry) && field.BushRemoved(id, item.at) || gathered && state.remaining <= 0 && float.IsPositiveInfinity(state.regrowAt)) continue;
                bool bush = item.kind == Kind.Bush || item.kind == Kind.Berry;
                var proto = prototypes[(int)item.kind][item.variant];
                if (item.kind == Kind.Stump || item.kind == Kind.Log)
                {
                    field.Timber.Natural(id, item.at, Quaternion.Euler(0, item.yaw, 0), item.scale,
                        proto.go, item.kind == Kind.Stump);
                    continue;
                }
                // authored bushes keep their place and size but wear the modelled bush
                var model = item.flowerCluster ? flowerClusters[item.variant] : proto.go;
                if (item.authored && (!bush || item.authored.GetComponent<BushView>())) model = item.authored;
                var go = Instantiate(model, item.at, item.authored ? item.rotation : Quaternion.Euler(0, item.yaw, 0), c.near.transform);
                go.name = item.kind == Kind.Bush || item.kind == Kind.Berry ? "Bush" : item.kind.ToString();
                go.transform.localScale = item.authored ? item.authoredScale : Vector3.one * item.scale;
                go.SetActive(true);
                if (Decor(item.kind)) continue;
                ResourceField.Source source;
                switch (item.kind)
                {
                    case Kind.Pine: case Kind.Broadleaf: case Kind.Dead: case Kind.Acacia: case Kind.Tall:
                        source = field.TreeSource(item.at, go.GetComponent<CapsuleCollider>().radius * item.scale, proto.height * item.scale, go); break;
                    case Kind.Bush: case Kind.Berry:
                        source = field.BushSource(item.at, item.scale * 1.3f, item.kind == Kind.Berry, go); break;
                    case Kind.Rock:
                        if (item.scale <= .45f)
                        {
                            go.transform.localScale *= .8f;
                            go.GetComponent<Collider>().enabled = false;
                            source = field.PickupSource(ItemId.Stone, item.at, go); break;
                        }
                        source = field.RockSource(item.at, item.scale * 1.2f, go); break;
                    case Kind.Flower: case Kind.Herb:
                        var reward = item.kind == Kind.Flower ? ForageArt.Flowers[item.variant] : ForageArt.Herbs[item.variant];
                        source = field.PickupSource(reward, item.at, go);
                        source.harvestPlant = true;
                        break;
                    case Kind.Reed: case Kind.Cattail: case Kind.Sedge:
                        source = field.PickupSource(plant, item.at, go); source.label = item.kind == Kind.Reed ? "Reeds" : item.kind == Kind.Cattail ? "Cattails" : "Sedge"; break;
                    default:
                        source = field.PickupSource(item.kind == Kind.Stick ? ItemId.Stick : item.kind == Kind.Bone ? ItemId.Bone : ItemId.Flint, item.at, go); break;
                }
                source.id = id;
                if (source.IsBush && !field.InitBush(source)) continue;
                if (gathered) { source.remaining = state.remaining; source.regrowAt = state.regrowAt; if (state.remaining <= 0 && source.visual) source.visual.SetActive(false); }
                field.RefreshRock(source);
                c.sources.Add(source); field.sources.Add(source);
            }
            if (session.HasWorldAuthority) ResolveMushrooms(c);
            if (c.mushrooms != null) RaiseMushrooms(c);
            else if (System.Array.Exists(c.items, item => item.kind == Kind.Mushroom)) pendingMushrooms.Add(c);
        }

        void ResolveMushrooms(Cell cell)
        {
            if (cell.mushrooms != null) return;
            float[,,] splat = null;
            int resolution = 0;
            List<MushroomStrain> result = null;
            foreach (var item in cell.items)
            {
                if (item.kind != Kind.Mushroom) continue;
                if (!strains.TryGetValue(item.id, out var strain))
                {
                    splat ??= Splat(cell, out resolution);
                    UV(cell, item.at.x, item.at.z, out float u, out float v);
                    int x = Mathf.Clamp((int)(u * resolution), 0, resolution - 1);
                    int z = Mathf.Clamp((int)(v * resolution), 0, resolution - 1);
                    strains[item.id] = strain = MushroomStrains.Generate(mushroomSeed, item.id, Dominant(splat, z, x));
                    if (SaveSystem.Current is SaveData save)
                    {
                        save.mushroomStrains ??= new List<MushroomStrain>();
                        save.mushroomStrains.Add(strain);
                        session.MarkDirty();
                    }
                }
                (result ??= new List<MushroomStrain>()).Add(strain);
            }
            cell.mushrooms = result?.ToArray() ?? System.Array.Empty<MushroomStrain>();
        }

        internal MushroomStrain[] MushroomCell(int key, Vector3 player)
        {
            if (!session.HasWorldAuthority) return null;
            Cell cell;
            if (OnPlanet) { cell = Showing(key, player); if (cell == null) return null; } // a planet's cells travel by canonical chunk
            else if (key < 0 || key >= across * across) return null;
            else if (!cells.TryGetValue(key, out cell)) cell = new Cell { x = key % across, z = key / across };
            if (Distance(cell, player) > Mathf.Max(session.scatterInteractiveDistance, session.scatterUnloadDistance) + Chunk) return null;
            cell.items ??= Items(cell);
            ResolveMushrooms(cell);
            return cell.mushrooms;
        }

        internal void ApplyMushroomCell(int key, MushroomStrain[] hostStrains)
        {
            if (session.HasWorldAuthority || hostStrains == null) return;
            var cell = OnPlanet ? Showing(key, null) : cells.TryGetValue(key, out var found) ? found : null;
            if (cell == null || cell.mushrooms != null) return;
            cell.mushrooms = hostStrains;
            // a few objects, and the chunk is already standing: queued, they waited behind every far mesh still to build
            if (cell.near) RaiseMushrooms(cell);
        }

        internal bool CanonicalizeMushroom(ref ItemStack stack)
        {
            var strain = stack.mushroom;
            if (strain == null || string.IsNullOrEmpty(strain.id)) { stack.mushroom = null; return true; }
            var canonical = MushroomStrains.FromCustomId(strain.id, stack.item);
            if (canonical == null && (!strains.TryGetValue(strain.patch, out canonical) || canonical.id != strain.id || canonical.shape != stack.item)) return false;
            stack.mushroom = canonical;
            return true;
        }

        internal void RememberRemoteMushroomPickup(int sourceId)
        {
            if (sourceId >= IdBase) spent[sourceId] = (0, float.PositiveInfinity);
        }

        void RaiseMushrooms(Cell cell)
        {
            if (cell.mushroomsRaised) return;
            cell.mushroomsRaised = true;
            int index = 0;
            foreach (var item in cell.items)
            {
                if (item.kind != Kind.Mushroom || index >= cell.mushrooms.Length) continue;
                var strain = cell.mushrooms[index++];
                if (strain?.Valid != true || strain.patch != item.id) continue;
                var offsets = mushroomPatches.Count == 0 ? null : mushroomPatches[Mix(item.id) % mushroomPatches.Count];
                // Retain the old cluster footprints for saves with gathered plants at those positions.
                int count = item.id % 8 == 0 ? offsets?.Length ?? 1 : 3;
                count = Mathf.Min(count, ClusterSlots);
                var look = prototypes[(int)Kind.Mushroom][System.Array.IndexOf(ForageArt.Mushrooms, strain.shape)];
                var turn = Quaternion.Euler(0, item.yaw, 0);
                var stack = new ItemStack { item = strain.shape, count = 1, mushroom = strain };
                var material = ItemModels.HeldMaterial(stack);
                for (int i = 0; i < count; i++)
                {
                    int id = i == 0 ? item.id : ClusterIdBase + (item.id - IdBase) * ClusterSlots + i;
                    var at = item.at;
                    var before = at; // where older saves remember this one being picked, before clusters spread out
                    if (i > 0)
                    {
                        var offset = turn * ClusterOffset(offsets, i);
                        before += offset;
                        at += offset * ClusterSpread;
                        at.y = Height(at.x, at.z);
                    }
                    if (spent.ContainsKey(id) || gatheredPlants.Contains(PlantKey(at, ItemId.Mushroom)) || gatheredPlants.Contains(PlantKey(before, ItemId.Mushroom))
                        || WaterMap.Depth(at) > .05f) continue;
                    int variation = Mix(id);
                    var go = Instantiate(look.go, at, turn * Quaternion.Euler(0, variation % 49 - 24, 0), cell.near.transform);
                    go.name = "Mushroom";
                    go.transform.localScale = Vector3.one * (.88f + variation % 25 * .01f);
                    go.GetComponent<MeshRenderer>().sharedMaterial = material;
                    go.SetActive(true);
                    var source = field.PickupSource(strain.shape, at, go);
                    source.id = id; source.stack = stack;
                    cell.sources.Add(source); field.sources.Add(source);
                }
            }
        }

        static Vector3 ClusterOffset(Vector3[] offsets, int i) =>
            offsets != null && offsets.Length > i ? offsets[i] : new Vector3(i == 1 ? -.28f : .29f, 0, .25f);

        /// <summary>Console: drops a new cluster of one random strain around a point. They are ordinary loose items, so they
        /// save, replicate and research like any picked and dropped mushroom.</summary>
        internal string SpawnMushroomCluster(Vector3 at)
        {
            int patch;
            do patch = SpawnedPatchBase + Random.Range(0, 100000000); while (strains.ContainsKey(patch));
            var strain = strains[patch] = MushroomStrains.Generate(mushroomSeed, patch, BiomeAt(at.x, at.z));
            if (SaveSystem.Current is SaveData save)
            {
                save.mushroomStrains ??= new List<MushroomStrain>();
                save.mushroomStrains.Add(strain);
                session.MarkDirty();
            }
            var offsets = mushroomPatches.Count == 0 ? null : mushroomPatches[Random.Range(0, mushroomPatches.Count)];
            int count = Mathf.Min(offsets?.Length ?? 3, ClusterSlots);
            var turn = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            for (int i = 0; i < count; i++)
            {
                var spot = i == 0 ? at : at + turn * ClusterOffset(offsets, i) * ClusterSpread;
                field.DropStack(new ItemStack { item = strain.shape, count = 1, mushroom = strain }, spot, Random.Range(0f, 360f));
            }
            return $"Spawned a cluster of {count} mushrooms.";
        }

        /// <summary>For the save of a generated world: everything taken from it, and when what grows back does.</summary>
        public List<SpentSource> CaptureSpent()
        {
            var present = new HashSet<ResourceField.Source>(field.sources); var now = new Dictionary<int, float>(); var part = new Dictionary<int, int>();
            foreach (var s in spent) if (s.Value.remaining <= 0) now[s.Key] = s.Value.regrowAt; else part[s.Key] = s.Value.remaining;
            foreach (var c in cells.Values)
                foreach (var s in c.sources)
                    {
                    if (s.IsBush) continue;
                    now.Remove(s.id); part.Remove(s.id);
                    if (!present.Contains(s)) now[s.id] = float.PositiveInfinity;
                    else if (s.remaining <= 0) now[s.id] = s.regrowAt;
                    else if (s.remaining < s.yield) part[s.id] = s.remaining;
                }
            foreach (int id in field.Timber.NaturalGone) now[id] = float.PositiveInfinity;
            var list = new List<SpentSource>(now.Count + part.Count);
            foreach (var s in part) if (!now.ContainsKey(s.Key)) list.Add(new SpentSource { id = s.Key, regrow = 1, remaining = s.Value }); // an older build reads regrow 1 as grown back
            foreach (var s in now)
                list.Add(new SpentSource { id = s.Key, regrow = float.IsPositiveInfinity(s.Value) ? 0 : field.GrowthTicks + (long)((s.Value - field.GrowthSeconds) * System.TimeSpan.TicksPerSecond) });
            return list;
        }

        void Lower(Cell c)
        {
            if (!c.near) return;
            pendingMushrooms.Remove(c);
            c.mushroomsRaised = false;
            var present = new HashSet<ResourceField.Source>(field.sources);
            foreach (var s in c.sources)
            {
                if (s.IsBush) continue; // The field owns bush regrowth and permanent removal.
                if (!present.Contains(s)) spent[s.id] = (0, float.PositiveInfinity); // felled or picked up for good
                else if (s.remaining < s.yield) spent[s.id] = (s.remaining, s.remaining <= 0 ? s.regrowAt : 0);
                else spent.Remove(s.id);
            }
            var mine = new HashSet<ResourceField.Source>(c.sources);
            field.sources.RemoveAll(mine.Contains);
            c.sources.Clear();
            Release(c);
            if (c.formation) Destroy(c.formation);
            Discard(ref c.near);
        }

        readonly Dictionary<Material, Material> farFoliage = new Dictionary<Material, Material>();
        /// <summary>The distant stand-ins draw with the old foliage atlases, tinted to read as the modelled foliage (Modeling/World/Environment's env_foliage is darker and bluer).</summary>
        Material FarFoliage(Material source, Color tint)
        {
            if (!farFoliage.TryGetValue(source, out var m)) { m = new Material(source) { name = source.name + " (far)", color = tint }; farFoliage[source] = m; }
            return m;
        }
        // ------------------------------------------------------------------ far: one mesh per material
        GameObject FarMesh(Cell c)
        {
            var leaves = new MeshBuilder(); var rock = new MeshBuilder(); var trees = new Dictionary<Material, List<CombineInstance>>();
            var rng = Rng(c, 2);
            for (int n = 0; n < c.items.Length; n++)
            {
                var item = c.items[n];
                int id = item.id;
                if ((item.kind == Kind.Bush || item.kind == Kind.Berry) && field.BushRemoved(id, item.at) || spent.TryGetValue(id, out var state) &&
                    (float.IsPositiveInfinity(state.regrowAt) || (state.remaining <= 0 && field.GrowthSeconds < state.regrowAt))) continue;
                var proto = prototypes[(int)item.kind][item.variant];
                // a modelled tree stands at distance as its own lowest LOD, in the same materials, so nothing changes as it streams in
                if (proto.farMesh)
                {
                    var place = item.authored ? Matrix4x4.TRS(item.at, item.rotation, item.authoredScale) : Matrix4x4.TRS(item.at, Quaternion.Euler(0, item.yaw, 0), Vector3.one * item.scale);
                    for (int m = 0; m < proto.farMaterials.Length; m++)
                    {
                        if (!trees.TryGetValue(proto.farMaterials[m], out var parts)) trees[proto.farMaterials[m]] = parts = new List<CombineInstance>();
                        parts.Add(new CombineInstance { mesh = proto.farMesh, subMeshIndex = m, transform = place });
                    }
                    continue;
                }
                float h = proto.height * item.scale, s = item.scale;
                var turn = Quaternion.Euler(0, item.yaw, 0);
                var size = proto.bounds.size; float width = Mathf.Max(size.x, size.z) * .5f * s, top = proto.bounds.max.y * s;
                switch (item.kind)
                {
                    case Kind.Cactus:
                        leaves.Frustum(item.at - Vector3.up * .2f, turn, width * .5f, width * .35f, top + .2f, 5, 1, new Color(.55f, .8f, .6f));
                        break;
                    case Kind.Rock:
                        if (item.scale > .8f) rock.Frustum(item.at - Vector3.up * .15f * s, turn, width * .95f, width * .4f, top * .95f + .15f * s, 5, 1, Color.white);
                        break;
                }
            }
            var root = new GameObject("Far " + c.x + "," + c.z); root.transform.SetParent(transform); // kept at the world's zero: the mesh is in world places, and the scatter itself moves with the origin
            Formation(c, root, false);
            foreach (var pair in trees) Merged(root.transform, pair.Key.name, pair.Value, pair.Key);
            Part(root.transform, leaves, FarFoliage(env.LeavesMaterial, new Color(1.4f, 1.4f, 1.6f))); Part(root.transform, rock, env.RockMaterial);
            return root;
        }

        Material planetGrass;
        GameObject Grass(Cell c)
        {
            var rng = Rng(c,3); var splat = Splat(c,out int res); var b = new MeshBuilder();
            var habitats = Habitats;
            // The campsite uses the original material with untinted cards. Only streamed meshes carry biome colours.
            if (habitats != null && !planetGrass)
            {
                planetGrass = new Material(env.GrassMaterial);
                planetGrass.SetFloat("_PlanetCards", 1);
            }
            if (Overworld) GrassOverworld(c, b);
            else for (int n=0;n<1100;n++)
            {
                float u=(float)rng.NextDouble(), v=(float)rng.NextDouble(), roll=(float)rng.NextDouble(), size=(float)rng.NextDouble(), yaw=(float)rng.NextDouble()*180;
                int sx=Mathf.Min((int)(u*res),res-1), sz=Mathf.Min((int)(v*res),res-1);
                float density=0; for(int l=0;l<Mathf.Min(splat.GetLength(2),Biomes.Count);l++) density+=splat[sz,sx,l]*Biomes.All[l].grass;
                Spot(c, u, v, out float x, out float z, out float nx, out float nz);
                var cover = default(PlanetHabitats.Cover);
                if (habitats != null)
                {
                    if (density <= 0 || c.site.Contains(nx, nz)) continue;
                    cover = habitats.Sample(nx, nz);
                    density *= cover.grass;
                }
                // clumps and thin gaps rather than an even sprinkle; the mean density is unchanged
                // the clump field is shared with the turf shader (PrimalClump), so the short grass rises into each clump
                float patch = habitats != null ? .27f + .7f * cover.scrub : Mathf.SmoothStep(0,1,MeadowField.Clump(nx,nz));
                float drift = habitats != null ? .65f + .35f * cover.flowers : Mathf.PerlinNoise(nx*.021f+7,nz*.021f+63);
                if(roll>=density*Chunk*Chunk/1100*Mathf.Lerp(.12f,2.1f,patch)*Mathf.Lerp(.6f,1.35f,drift)) continue;
                if(Home(nx,nz)<(habitats != null ? 5 : 36) || splat[sz,sx,Riverbed]>.15f) continue;
                float y=Height(x,z); if(y<MapPanel.SeaLevel+1.2f || WaterMap.Depth(new Vector3(x,y,z))>-.04f) continue;
                if(Slope(x,z)>38 || Mathf.Abs(Moved(new Vector3(x,y,z)))>TurfGone) continue;
                float s=(size<.28f ? Mathf.Lerp(.18f,.30f,size/.28f) : .35f+size*.45f)*env.tuftHeight*Mathf.Lerp(.75f,1.25f,patch), shade=.82f+(float)rng.NextDouble()*.24f; // narrower: wide per-tuft brightness read as speckle
                var foot=new Color(shade,shade,shade*.9f,0);
                var tip=new Color(shade,shade,shade*.9f,1);
                if (habitats != null)
                {
                    var tint = Biomes.All[Dominant(splat, sz, sx)].color;
                    tint = Color.Lerp(tint, Biomes.All[Biomes.Woodland].color, .4f * cover.grove);
                    foot = tip = tint * shade;
                    foot.a = 0; tip.a = 1;
                    s *= .76f + .55f * cover.scrub + .27f * cover.bank;
                    yaw = Turn(c, yaw);
                }
                for(int q=0;q<2;q++)
                {
                    var d=Quaternion.Euler(0,yaw+q*90,0)*Vector3.right*s*.6f; var p=new Vector3(x,y-.03f,z);
                    b.Quad(p-d,p-d+Vector3.up*s,p+d+Vector3.up*s,p+d,Vector2.zero,Vector2.up,Vector2.one,Vector2.right,foot,tip,tip,foot);
                }
            }
            GrassSkirts(c, b, splat, res);
            var root = new GameObject("Grass " + c.x + "," + c.z); root.transform.SetParent(transform); // as above
            Part(root.transform, b, planetGrass ? planetGrass : env.GrassMaterial);
            FlowerStandIns(c, root.transform);
            Riverbed3D(c, root.transform);
            return root;
        }

        // Daisy, Buttercup, Foxglove, Harebell, muted toward the meadow so a distant flower is a soft dot, not a white speck
        static readonly Color[] FlowerTints = { new Color(.66f, .64f, .56f), new Color(.72f, .60f, .17f), new Color(.54f, .33f, .54f), new Color(.34f, .40f, .66f) };
        Material flowerDistant;

        /// <summary>Mid-range stand-ins for the wildflower models, at the same places and in the same colours (decorative only;
        /// the gatherable flowers are the models). Their shader shows them between the models' reach and the meadow tint's.
        /// Skipped at the lowest draw distance.</summary>
        void FlowerStandIns(Cell c, Transform root)
        {
            if (GameSettings.Data.drawDistance <= 0) return;
            if (!flowerDistant) flowerDistant = Resources.Load<Material>("FlowerDistant");
            if (!flowerDistant) return;
            if (c.items == null) c.items = Grown(c);
            var b = new MeshBuilder();
            foreach (var item in c.items)
            {
                if (item.kind != Kind.Flower || spent.TryGetValue(item.id, out var state) && (float.IsPositiveInfinity(state.regrowAt) || state.remaining <= 0)) continue;
                var tint = FlowerTints[item.variant % FlowerTints.Length]; float s = item.scale;
                for (int q = 0; q < 2; q++)
                {
                    var d = Quaternion.Euler(0, item.yaw + q * 90, 0) * Vector3.right * .2f * s; var p = item.at + Vector3.up * .12f * s; var up = Vector3.up * .22f * s;
                    b.Quad(p - d, p - d + up, p + d + up, p + d, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint, tint, tint, tint);
                }
            }
            Part(root, b, flowerDistant);
        }

        /// <summary>Long grass where grazers and feet don't reach: an uneven skirt around the foot of authored rocks, stumps, logs,
        /// bushes and trunks in the meadow, open on a random side so it never reads as a ring.</summary>
        void GrassSkirts(Cell c, MeshBuilder b, float[,,] splat, int res)
        {
            if (!authoredCells.TryGetValue(Key(c), out var authored)) return;
            var rng = Rng(c, 5); var data = terrain.terrainData;
            foreach (var item in authored)
            {
                float body;
                switch (item.kind)
                {
                    case Kind.Rock: if (item.scale < .45f) continue; body = .55f * item.scale; break;
                    case Kind.Stump: body = .45f * item.scale; break;
                    case Kind.Log: body = .9f * item.scale; break;
                    case Kind.Bush: case Kind.Berry: body = .8f * item.scale; break;
                    case Kind.Pine: case Kind.Broadleaf: case Kind.Dead: case Kind.Tall: body = .5f * item.scale; break;
                    default: continue;
                }
                float gap = (float)rng.NextDouble() * Mathf.PI * 2; int count = 4 + rng.Next(7);
                for (int k = 0; k < count; k++)
                {
                    float a = gap + .6f + (float)rng.NextDouble() * (Mathf.PI * 2 - 1.2f), d = body + .15f + (float)rng.NextDouble() * (.5f + body * .6f);
                    float x = item.at.x + Mathf.Cos(a) * d, z = item.at.z + Mathf.Sin(a) * d, size = (float)rng.NextDouble(), yaw = (float)rng.NextDouble() * 180;
                    float u = (x - origin.x) / Chunk - c.x, v = (z - origin.z) / Chunk - c.z;
                    if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
                    int sx = Mathf.Min((int)(u * res), res - 1), sz = Mathf.Min((int)(v * res), res - 1);
                    if (splat[sz, sx, Biomes.Grassland] + splat[sz, sx, Biomes.Woodland] < .5f || splat[sz, sx, Riverbed] > .15f) continue;
                    float y = Height(x, z); if (y < MapPanel.SeaLevel + 1.2f || WaterMap.Depth(new Vector3(x, y, z)) > -.04f || Mathf.Abs(Moved(new Vector3(x, y, z))) > TurfGone) continue;
                    if (data.GetSteepness((x - origin.x) / data.size.x, (z - origin.z) / data.size.z) > 38) continue;
                    float s = (.4f + .45f * size) * env.tuftHeight, shade = .78f + (float)rng.NextDouble() * .35f;
                    var foot = new Color(shade, shade, shade * .9f, 0); var tip = new Color(shade, shade, shade * .9f, 1);
                    for (int q = 0; q < 2; q++)
                    {
                        var dir = Quaternion.Euler(0, yaw + q * 90, 0) * Vector3.right * s * .6f; var p = new Vector3(x, y - .03f, z);
                        b.Quad(p - dir, p - dir + Vector3.up * s, p + dir + Vector3.up * s, p + dir, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, foot, tip, tip, foot);
                    }
                }
            }
        }

        /// <summary>What lies on the bed in this chunk, merged into one mesh per material (scenery: no objects, colliders or
        /// sources): half-buried stones, sunken boulders, waterlogged branches and weed in the calm shallows. Fine gravel is the
        /// terrain's own bed texture.</summary>
        void Riverbed3D(Cell c, Transform root)
        {
            var rng = Rng(c, 4); var wood = new MeshBuilder();
            var stones = new List<CombineInstance>(); var weeds = new List<CombineInstance>(); Material stoneMat = null;
            for (int n = 0; n < 3600; n++)
            {
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble(), roll = (float)rng.NextDouble(), size = (float)rng.NextDouble(), yaw = (float)rng.NextDouble() * 360;
                float x = origin.x + (c.x + u) * Chunk, z = origin.z + (c.z + v) * Chunk;
                if (!WaterMap.TryGet(x, z, out float level, out float speed, out bool open) || !open) continue;
                var at = new Vector3(x, Height(x, z), z); float depth = level - at.y;
                if (depth < .06f) continue;
                var turn = Quaternion.Euler(0, yaw, 0);
                float stony = .1f + .55f * speed;
                if (roll < stony)
                {
                    bool boulder = roll < stony * .05f && depth > .35f;
                    float s = boulder ? Mathf.Min(.45f + .5f * size, depth + .15f) : .11f + .3f * size * size;
                    var proto = prototypes[(int)Kind.Rock][rng.Next(5)].go; // the small granite boulders; the modelled ones are about twice the old stones' size
                    stoneMat = proto.GetComponent<Renderer>().sharedMaterial; s *= .55f;
                    stones.Add(new CombineInstance { mesh = proto.GetComponent<MeshFilter>().sharedMesh,
                        transform = Matrix4x4.TRS(at - Vector3.up * s * (.18f + .14f * (float)rng.NextDouble()), turn, new Vector3(s, s * .75f, s)) });
                }
                else if (speed < .45f && roll > .975f)
                {
                    float length = .7f + 1.3f * size; var lie = turn * Quaternion.Euler(86, 0, 0);
                    var foot = at + Vector3.up * .03f - lie * Vector3.up * length * .5f; foot.y = at.y + .03f;
                    wood.Frustum(foot, lie, .07f, .03f, length, 5, 1, new Color(.62f, .55f, .46f));
                    wood.Frustum(foot + lie * Vector3.up * length * .55f, turn * Quaternion.Euler(70, 38, 0), .035f, .012f, length * .35f, 4, 1, new Color(.62f, .55f, .46f));
                }
                else if (speed < .35f && depth > .18f && depth < 1.2f && Mathf.PerlinNoise(x / 7 + 31, z / 7 + 3) > .52f && weeds.Count < 90)
                {
                    var proto = prototypes[(int)Kind.Sedge][rng.Next(prototypes[(int)Kind.Sedge].Count)].go;
                    float s = Mathf.Min(.45f + .45f * size, depth); // stays under the surface
                    var place = Matrix4x4.TRS(at - Vector3.up * .05f, turn, new Vector3(s * 1.2f, s, s * 1.2f));
                    foreach (var f in proto.GetComponentsInChildren<MeshFilter>(true))
                        weeds.Add(new CombineInstance { mesh = f.sharedMesh, transform = place * proto.transform.worldToLocalMatrix * f.transform.localToWorldMatrix });
                }
            }
            Merged(root, "Bed stones", stones, stoneMat);
            Merged(root, "Water weed", weeds, weedMaterial);
            Part(root, wood, env.BarkMaterial);
        }

        static void Merged(Transform parent, string name, List<CombineInstance> parts, Material material)
        {
            if (parts.Count == 0) return;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static void Part(Transform parent, MeshBuilder b, Material material)
        {
            if (b.VertexCount == 0) return;
            var go = new GameObject(material.name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = b.ToMesh(material.name);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static void Discard(ref GameObject go)
        {
            if (!go) return;
            // merged meshes are ours alone; real objects share their prototypes' meshes
            if (!go.name.StartsWith("Chunk")) foreach (var f in go.GetComponentsInChildren<MeshFilter>(true)) Destroy(f.sharedMesh);
            Destroy(go); go = null;
        }
    }
}

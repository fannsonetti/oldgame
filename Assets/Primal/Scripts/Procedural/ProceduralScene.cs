using Primal.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Procedural
{
    /// <summary>
    /// Sets out a generated world's terrain, water and landmarks in the gameplay scene before anything else wakes, so that the
    /// camp, the session and every system after it find the same things they find on the handcrafted map.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public sealed class ProceduralScene : MonoBehaviour
    {
        public CampsiteEnvironment environment;
        public Transform[] spawnPoints;
        public Material ground, ocean, freshwater;
        [Tooltip("Terrain detail, as on the handcrafted map.")] public float pixelError = 5, baseMapDistance = 1000;
        [Header("Played straight from the editor, without a saved world")]
        public int seed = 1;
        [Range(WorldSettings.MinSize, WorldSettings.MaxSize)] public int sizeKm2 = 4;

        /// <summary>Landmark ids, clear of every id WorldScatter hands out.</summary>
        const int LandmarkIds = 360000000;

        public ProceduralWorld Made { get; private set; }
        public Terrain Terrain { get; private set; }
        /// <summary>Milliseconds from waking to a finished world.</summary>
        public long Took { get; private set; }
        TerrainData data; Material material; Texture2D waterTexture;

        void Awake()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); var save = SaveSystem.Current; bool saved = save != null && save.IsProcedural;
            var settings = saved ? save.world : WorldSettings.Procedural(); if (!saved) settings.sizeKm2 = sizeKm2;
            Made = ProceduralWorld.Prepare(saved ? SaveSystem.SeedToInt(save.seed) : seed, settings).Result; // the menu has usually made it already
            var g = Made.Ground; var root = new GameObject("Primal World").transform;
            MakeTerrain(g, root); MakeWater(g, root); World.Enter(Made);

            environment.seed = GenNoise.Stream(g.Plan.Seed, 7000) & 0x7FFFFFF; environment.worldTerrain = Terrain;
            environment.transform.position = new Vector3(0, Terrain.SampleHeight(Vector3.zero) + GroundMaker.Foot, 0);
            foreach (var point in spawnPoints)
                if (point) { var at = point.position; at.y = Terrain.SampleHeight(at) + GroundMaker.Foot + .1f; point.position = at; }
            Physics.SyncTransforms(); g.Uploaded(); ProceduralWorld.Forget(); Took = clock.ElapsedMilliseconds;
            Debug.Log($"[Primal] Generated world ready: seed {g.Plan.Seed}, {g.Plan.Settings.sizeKm2} km2, checksum {g.Plan.Checksum:x16}, {Took} ms in the scene, {g.features.zones.Length} zones, {g.features.landmarks.Length} landmarks.");
        }

        void MakeTerrain(GroundMaker g, Transform root)
        {
            data = new TerrainData { name = "Generated terrain", heightmapResolution = g.Res, alphamapResolution = g.Paint, baseMapResolution = 256 };
            data.size = new Vector3((float)g.Side, GroundMaker.Tall, (float)g.Side);
            const int rows = 256; // in bands: a second array for the whole ground would double the memory this takes
            for (int z = 0; z < g.Res; z += rows)
            {
                int count = Mathf.Min(rows, g.Res - z); var band = new float[count, g.Res];
                System.Buffer.BlockCopy(g.heights, z * g.Res * sizeof(float), band, 0, count * g.Res * sizeof(float)); data.SetHeightsDelayLOD(0, z, band);
            }
            data.SyncHeightmap();
            var layers = new TerrainLayer[Biomes.Count]; // the ground shader only needs their number; its colours come from the material
            for (int l = 0; l < layers.Length; l++) layers[l] = new TerrainLayer { name = Biomes.All[l].name, diffuseTexture = Texture2D.whiteTexture, tileSize = Vector2.one * 8 };
            data.terrainLayers = layers;
            material = new Material(ground) { name = "Generated ground" };
            for (int c = 0; c < data.alphamapTextureCount; c++)
            {
                var control = data.GetAlphamapTexture(c); control.SetPixels32(g.paint[c]); control.Apply(true);
                if (c > 0) material.SetTexture("_Control" + c, control);
            }
            data.SetBaseMapDirty();
            var go = new GameObject("World Terrain"); go.SetActive(false); go.transform.SetParent(root, false); go.transform.position = new Vector3((float)g.X0, GroundMaker.Foot, (float)g.Z0);
            Terrain = go.AddComponent<Terrain>(); Terrain.terrainData = data; Terrain.materialTemplate = material; Terrain.heightmapPixelError = pixelError; Terrain.basemapDistance = baseMapDistance;
            Terrain.shadowCastingMode = ShadowCastingMode.Off; Terrain.reflectionProbeUsage = ReflectionProbeUsage.Off; Terrain.drawTreesAndFoliage = false;
            go.AddComponent<TerrainCollider>().terrainData = data; go.SetActive(true);
        }

        void MakeWater(GroundMaker g, Transform root)
        {
            var water = new GameObject("Water").transform; water.SetParent(root, false);
            void Sheet(string name, SheetData sheet, Material surface)
            {
                if (sheet.triangles.Count == 0) return;
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(water, false);
                go.GetComponent<MeshFilter>().sharedMesh = sheet.ToMesh(name); var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = surface;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            // the names the map and the animals look for
            Sheet("Ocean", g.ocean, ocean); Sheet("Rivers", g.rivers, freshwater); Sheet("Lakes", g.lakes, freshwater);
            waterTexture = new Texture2D(g.water.width, g.water.height, TextureFormat.RGBA32, false, true) { name = "Generated water map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            waterTexture.SetPixels32(g.water.texels); waterTexture.Apply(false, true); g.water.texture = waterTexture;
        }

        /// <summary>After the camp has woken, whose materials the stones share, and before the session starts.</summary>
        void Start()
        {
            var parent = new GameObject("Landmarks").transform; parent.SetParent(Terrain.transform.parent, false); var marks = Made.Features.landmarks;
            parent.gameObject.AddComponent<GrasslandFeatures>().Begin(environment, Terrain);
            for (int i = 0; i < marks.Length; i++)
            {
                string kind = marks[i].kind, type = kind == "tor" ? "Tor" : kind == "arch" ? "Arch" : kind == "split" ? "Split" : kind == "erratics" ? "Erratics" : kind == "boulder" ? "Boulder" : null;
                if (type == null) continue;
                var mark = parent.GetChild(i).gameObject.AddComponent<Gameplay.Landmark>(); mark.id = LandmarkIds + i * 10; mark.type = type; mark.named = kind != "boulder";
            }
        }

        void OnDestroy()
        {
            if (World.Current == Made) World.Enter(null);
            foreach (var made in new Object[] { data, material, waterTexture }) if (made) Destroy(made);
        }
    }
}

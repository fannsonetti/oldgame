using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal
{
    /// <summary>
    /// Procedurally builds the landscape (terrain, forest, undergrowth, mountains, sky dome) around this transform.
    /// Camp props are separate placeholder prefabs (PrimalPlaceholderProps). Geometry is merged per material, so the whole forest is a handful of draw calls.
    /// Runs in edit mode too so the scene can be framed; generated objects are never saved into the scene.
    /// </summary>
    [ExecuteAlways]
    public class CampsiteEnvironment : MonoBehaviour
    {
        [Header("Layout")]
        public int seed = 1997;
        [Tooltip("Shifts the terrain noise so each scene gets its own landscape from the same generator.")]
        public Vector2 noiseOffset;
        [Tooltip("Menu: level dirt clearing and fire pit at the origin for the placeholder camp prefabs.")]
        public bool campClearing = true;
        public float tuftHeight = 1f;
        [Tooltip("Direction of the fading sun; the forest opens toward it so the mountains show through.")]
        public float sunsetAzimuth = 15f;
        public float clearingRadius = 6.5f;
        public int pineCount = 520, broadleafCount = 140, tuftCount = 1100, bushCount = 160, boulderCount = 70;
        [Tooltip("Painted ring of mountains around the camp. Off where the open-world terrain supplies real geography.")]
        public bool distantRidges = true;
        [Tooltip("Game: stand on this open-world terrain instead of the camp's own square ground mesh; the wood thins out with a natural edge. Empty in the menu.")]
        public Terrain worldTerrain;

        [Header("Look")]
        public Shader litShader;
        public Shader unlitShader;
        public Texture2D floorTex, barkTex, pineTex, leavesTex, rockTex, grassTex, mountainTex;
        public Color skyZenith = new Color(.09f, .07f, .135f);
        public Color skyHorizon = new Color(.23f, .17f, .24f);
        public Color sunsetGlow = new Color(0.46f, 0.24f, 0.16f);
        [Tooltip("Sun shadows on terrain, trees, rocks and undergrowth.")]
        public bool realShadows;
        [Header("Colour (white = texture as painted)")]
        public Color groundTint = Color.white;
        [Tooltip("Second ground colour, mixed in as broad patches.")]
        public Color groundPatch = Color.white;
        public Color pineTint = Color.white, leafTint = Color.white, grassTint = Color.white;

        /// <summary>True when the camp stands on the world's own ground rather than building some: a world terrain, or a planet's.</summary>
        bool OnWorld => worldTerrain || World.Current.Endless;
        public float GroundHeight(float x, float z) => Height(x - transform.position.x, z - transform.position.z) + transform.position.y;

        /// <summary>Gatherable sites in local space: xyz = base, w = body radius. Refilled on every Build.</summary>
        public readonly List<Vector4> TreeSites = new List<Vector4>(), BushSites = new List<Vector4>(), RockSites = new List<Vector4>();
        [Tooltip("Gameplay: every tree and bush is its own object (index-matched to TreeSites/BushSites) so it can be felled or picked bare. Bushes become pass-through leaf cards.")]
        public bool harvestable;
        public readonly List<GameObject> Trees = new List<GameObject>(), Bushes = new List<GameObject>();
        public readonly List<GameObject> Boulders = new List<GameObject>();
        /// <summary>Per bush: true when it carries berries (berry-card material).</summary>
        public readonly List<bool> BerryBushes = new List<bool>();
        Material barkMat, pineMat, leavesMat, bushMat, berryMat, growingBushMat, shrubMat;

        GameObject root;
        Transform sky;
        public MeshRenderer SkyRenderer => sky ? sky.GetComponent<MeshRenderer>() : null;
        readonly List<Object> owned = new List<Object>();

        void OnEnable()
        {
            if (litShader == null || unlitShader == null) return;
            Build();
        }

        void OnDisable() => Clear();

        void LateUpdate()
        {
            var cam = Camera.main;
            if (sky && cam) sky.position = cam.transform.position;
        }

        [ContextMenu("Rebuild")]
        public void Rebuild() { Clear(); Build(); }

        void Clear()
        {
            foreach (var o in owned) if (o) DestroyImmediate(o);
            owned.Clear();
            if (root) DestroyImmediate(root);
        }

        // ------------------------------------------------------------------ terrain
        float Height(float x, float z)
        {
            if (worldTerrain) return worldTerrain.SampleHeight(transform.position + new Vector3(x, 0, z)) + worldTerrain.transform.position.y - transform.position.y;
            if (World.Current.Endless && World.Current.GroundAt(transform.position.x + x, transform.position.z + z, out float ground)) return ground - transform.position.y;
            float r = Mathf.Sqrt(x * x + z * z);
            x += noiseOffset.x; z += noiseOffset.y;
            float hills = (Mathf.PerlinNoise(x * 0.035f + 31.7f, z * 0.035f + 11.3f) - 0.45f) * 5f
                        + (Mathf.PerlinNoise(x * 0.12f + 5.1f, z * 0.12f + 77.7f) - 0.5f) * 1.2f;
            float rise = Mathf.Max(0, r - 40f) * 0.12f;                       // land climbs toward the ridges
            float flat = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(clearingRadius * 0.6f, clearingRadius * 1.6f, r));
            float pit = campClearing ? -0.12f * Mathf.Clamp01(1 - r / 0.9f) : 0;
            // seats, characters and camp props stand at y = 0, so the camp core stays level
            float bumps = (Mathf.PerlinNoise(x * 0.6f, z * 0.6f) - 0.5f) * 0.12f * (campClearing ? Mathf.InverseLerp(4f, 5.5f, r) : 1);
            return (hills + rise) * flat + pit + bumps;
        }

        public readonly List<GameObject> LooseRocks = new List<GameObject>();

        void Build()
        {
            var rng = new System.Random(seed);
            TreeSites.Clear(); BushSites.Clear(); RockSites.Clear();
            root = new GameObject("Campsite (generated)") { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            root.transform.SetParent(transform, false);

            var ground = new MeshBuilder();
            if (!OnWorld) BuildTerrain(ground, rng);

            var bark = new MeshBuilder(); var pine = new MeshBuilder(); var leaves = new MeshBuilder();
            var rocks = new MeshBuilder(); var grass = new MeshBuilder();
            barkMat = Mat(barkTex, wind: 0.04f); pineMat = Mat(pineTex, wind: 0.10f, cull: CullMode.Off); leavesMat = Mat(leavesTex, wind: 0.10f);
            pineMat.color = pineTint; leavesMat.color = leafTint;
            Trees.Clear(); Bushes.Clear(); BerryBushes.Clear(); LooseRocks.Clear(); Boulders.Clear();
            if (harvestable)
            {
                bushMat = Mat(Own(LeafCards(false)), wind: 0.12f, cutoff: 0.5f, cull: CullMode.Off);
                berryMat = Mat(Own(LeafCards(true)), wind: 0.12f, cutoff: 0.5f, cull: CullMode.Off);
                growingBushMat = Mat(Own(LeafCards(true, true)), wind: 0.12f, cutoff: 0.5f, cull: CullMode.Off);
                bushMat.color = berryMat.color = growingBushMat.color = Color.white; // the leaf sheet carries its own meadow greens
            }
            BuildForest(bark, pine, leaves, rng);
            BuildUndergrowth(grass, leaves, rocks, rng);

            var mountains = new MeshBuilder();
            if (distantRidges) BuildMountains(mountains, rng);

            Emit("Terrain", ground, Mat(floorTex));
            Emit("Bark", bark, barkMat);
            Emit("Pine Foliage", pine, pineMat);
            Emit("Leaves", leaves, leavesMat);
            rockMat = Mat(rockTex);
            Emit("Rocks", rocks, rockMat);
            grassMat = harvestable ? Own(new Material(Resources.Load<Material>("PixelGrass"))) : Mat(grassTex, wind: 0.09f, cutoff: 0.5f, cull: CullMode.Off); grassMat.color = grassTint;
            Emit("Grass", grass, grassMat);
            Emit("Mountains", mountains, Mat(mountainTex, fogScale: 0.24f, cull: CullMode.Off));
            BuildSky();
        }

        void BuildTerrain(MeshBuilder b, System.Random rng)
        {
            const float size = 170f; const int cells = 136;
            float step = size / cells, half = size / 2;
            int row = cells + 1;
            var dirt = new Color(0.62f, 0.48f, 0.34f);
            for (int iz = 0; iz <= cells; iz++)
            for (int ix = 0; ix <= cells; ix++)
            {
                float x = ix * step - half, z = iz * step - half;
                // small jitter breaks up the grid so it reads as hand-built geometry
                if (ix > 0 && ix < cells && iz > 0 && iz < cells) { x += (float)(rng.NextDouble() - 0.5) * step * 0.4f; z += (float)(rng.NextDouble() - 0.5) * step * 0.4f; }
                float y = Height(x, z);
                var nrm = new Vector3(Height(x - 0.5f, z) - Height(x + 0.5f, z), 1f, Height(x, z - 0.5f) - Height(x, z + 0.5f)).normalized;
                float r = Mathf.Sqrt(x * x + z * z);
                float v = 0.78f + 0.3f * Mathf.PerlinNoise(x * 0.2f + 3, z * 0.2f + 9);
                var col = new Color(v, v, v * 0.95f);
                if (campClearing) col = Color.Lerp(dirt, col, Mathf.SmoothStep(0, 1, (r - 1.2f) / 3.5f));
                col *= Color.Lerp(groundTint, groundPatch, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.4f, .68f, Mathf.PerlinNoise(x * 0.075f + 41, z * 0.075f + 17))));
                b.Vert(new Vector3(x, y, z), nrm, new Vector2(x, z) * 0.3f, col);
            }
            for (int iz = 0; iz < cells; iz++)
            for (int ix = 0; ix < cells; ix++)
            {
                int i = iz * row + ix;
                b.Index(i, i + row, i + 1);
                b.Index(i + 1, i + row, i + row + 1);
            }
        }

        // On the world terrain the wood gets a ragged, noise-shaped edge that thins out instead of stopping at a ring.
        bool Woodland(Vector2 p, System.Random rng)
        {
            if (!OnWorld) return true;
            float edge = 60 + 48 * Mathf.PerlinNoise(p.x * .016f + 7.3f, p.y * .016f + 2.1f);
            return rng.NextDouble() < 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(edge - 30, edge, p.magnitude));
        }

        bool InSunsetCorridor(Vector2 p)
        {
            float ang = Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(ang, sunsetAzimuth)) < 16f && p.magnitude < 42f;
        }

        void BuildForest(MeshBuilder bark, MeshBuilder pine, MeshBuilder leaves, System.Random rng)
        {
            var placed = new List<Vector2>();
            bool Free(Vector2 p, float minDist)
            {
                foreach (var q in placed) if ((q - p).sqrMagnitude < minDist * minDist) return false;
                return true;
            }
            Vector2 Sample(float rMin, float rMax)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2;
                float r = Mathf.Sqrt(Mathf.Lerp(rMin * rMin, rMax * rMax, (float)rng.NextDouble()));
                return new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            }

            for (int i = 0, tries = 0; i < pineCount && tries < pineCount * 12; tries++)
            {
                var p = Sample(clearingRadius + 1.5f, OnWorld ? 108f : 78f);
                if ((InSunsetCorridor(p) && rng.NextDouble() < 0.9) || !Woodland(p, rng) || !Free(p, 1.7f)) continue;
                placed.Add(p); i++;
                float y = Height(p.x, p.y);
                float h = 6f + (float)rng.NextDouble() * 7f;
                var basePos = new Vector3(p.x, y - 0.2f, p.y);
                TreeSites.Add(new Vector4(p.x, y, p.y, 0.22f + h * 0.012f));
                var tint = new Color(0.85f + (float)rng.NextDouble() * 0.3f, 0.9f + (float)rng.NextDouble() * 0.2f, 0.85f + (float)rng.NextDouble() * 0.3f);
                // harvestable trees are built around their own origin, into their own meshes
                var tb = harvestable ? new MeshBuilder() : bark; var tp = harvestable ? new MeshBuilder() : pine;
                var origin = new Vector3(p.x, y, p.y); if (harvestable) basePos = Vector3.down * 0.2f;
                PineTree(tb, tp, basePos, h, tint, rng);
                if (harvestable) Tree(origin, tb, tp, "Pine Foliage", pineMat, 0.22f + h * 0.012f, h);
            }

            for (int i = 0, tries = 0; i < broadleafCount && tries < broadleafCount * 12; tries++)
            {
                var p = Sample(clearingRadius + 2f, OnWorld ? 100f : 60f);
                if (InSunsetCorridor(p) || !Woodland(p, rng) || !Free(p, 2.6f)) continue;
                placed.Add(p); i++;
                float y = Height(p.x, p.y);
                float h = 3.5f + (float)rng.NextDouble() * 3f;
                var basePos = new Vector3(p.x, y - 0.2f, p.y);
                bool dead = rng.NextDouble() < 0.12;
                TreeSites.Add(new Vector4(p.x, y, p.y, 0.3f));
                var tb = harvestable ? new MeshBuilder() : bark; var tl = harvestable ? new MeshBuilder() : leaves;
                var origin = new Vector3(p.x, y, p.y); if (harvestable) basePos = Vector3.down * 0.2f;
                Broadleaf(tb, tl, basePos, h, dead, rng);
                if (harvestable) Tree(origin, tb, tl, "Leaves", leavesMat, 0.3f, h);
            }
        }

        void PineTree(MeshBuilder tb, MeshBuilder tp, Vector3 basePos, float h, Color tint, System.Random rng)
        {
            Trunk(tb, basePos, Quaternion.identity, 0.22f + h * 0.012f, 0.06f, h, tint, 0.3f);
            lastTrunk.crownStart = h * .24f;
            int levels = 5 + rng.Next(3);
            float yaw = (float)rng.NextDouble() * 360;
            for (int t = 0; t < levels; t++)
            {
                float k = t / (float)levels;
                float ty = h * (.24f + k * .66f);
                int branches = 4 + rng.Next(3);
                for (int br = 0; br < branches; br++)
                {
                    float angle = yaw + br * 360f / branches + t * 47 + (float)rng.NextDouble() * 25;
                    var direction = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                    float length = Mathf.Lerp(2.4f, .45f, k) * (h / 10) * (.7f + (float)rng.NextDouble() * .5f);
                    var a = basePos + Vector3.up * (ty + (float)rng.NextDouble() * .3f);
                    var tip = a + direction * length - Vector3.up * length * .28f;
                    tb.Frustum(a, Quaternion.FromToRotation(Vector3.up, tip - a), .065f * (1-k) + .015f, .012f, (tip-a).magnitude, 4, 1, tint);
                    var side = Vector3.Cross(direction, Vector3.up) * length * .36f;
                    var top = a + direction * length * .28f + Vector3.up * length * .27f;
                    var low = new Color(tint.r * .55f, tint.g * .65f, tint.b * .58f, .3f + k * .6f);
                    var high = new Color(tint.r, tint.g, tint.b, .6f + k * .4f);
                    tp.Quad(a - side * .2f, top, tip + side, tip - side, Vector2.zero, new Vector2(.5f, 1), Vector2.one, new Vector2(1, 0), low, high, low, low);
                    tp.Tri(top, a + side, tip + side, new Vector2(.5f, 1), Vector2.zero, Vector2.one, high, low, low);
                }
            }
        }

        void Broadleaf(MeshBuilder tb, MeshBuilder tl, Vector3 basePos, float h, bool dead, System.Random rng)
        {
            Trunk(tb, basePos, Quaternion.Euler((float)rng.NextDouble() * 8 - 4, 0, (float)rng.NextDouble() * 8 - 4), 0.3f, 0.14f, h, Color.white, 0.4f);
            lastTrunk.crownStart = dead ? h * .55f : h - .5f;
            if (dead)
            {
                for (int br = 0; br < 3; br++)
                    tb.Frustum(basePos + Vector3.up * h * (0.55f + br * 0.12f), Quaternion.Euler(50 + br * 10, br * 120 + (float)rng.NextDouble() * 40, 0), 0.08f, 0.02f, 1.6f, 4, 1, Color.white, 0.4f, 1f);
                return;
            }
            int blobs = 2 + rng.Next(3);
            for (int k = 0; k < blobs; k++)
            {
                var off = new Vector3((float)rng.NextDouble() * 2.4f - 1.2f, h + (float)rng.NextDouble() * 1.6f - 0.4f, (float)rng.NextDouble() * 2.4f - 1.2f);
                float s = 1.4f + (float)rng.NextDouble() * 1.1f;
                tl.Blob(basePos + off, new Vector3(s, s * 0.8f, s), rng, Color.white, 0.25f, 0.8f);
            }
        }

        // ------------------------------------------------------------------ prototypes for the open world's scatter
        Material rockMat, grassMat;
        public Material BarkMaterial => barkMat;
        public Material BushMaterial => bushMat;
        public Material BushGrowthMaterial(int stage) => stage == 2 ? berryMat : stage == 1 ? growingBushMat : bushMat;
        public Material PineMaterial => pineMat;
        public Material LeavesMaterial => leavesMat;
        public Material RockMaterial => rockMat;
        public Material GrassMaterial => grassMat;

        /// <summary>A free-standing tree, bush or rock of the kind this environment builds, at the origin. Needs harvestable.</summary>
        public GameObject PinePrototype(System.Random rng, float height)
        {
            var tb = new MeshBuilder(); var tp = new MeshBuilder();
            PineTree(tb, tp, Vector3.down * .2f, height, new Color(1, 1, 1), rng);
            return Detached(Tree(Vector3.zero, tb, tp, "Pine Foliage", pineMat, .22f + height * .012f, height), Trees);
        }

        public GameObject BroadleafPrototype(System.Random rng, float height, bool dead)
        {
            var tb = new MeshBuilder(); var tl = new MeshBuilder();
            Broadleaf(tb, tl, Vector3.down * .2f, height, dead, rng);
            return Detached(Tree(Vector3.zero, tb, tl, "Leaves", leavesMat, .3f, height), Trees);
        }

        public GameObject BushPrototype(System.Random rng, float size, bool berries)
        {
            Bush(Vector3.zero, size, rng, berries);
            BerryBushes.RemoveAt(BerryBushes.Count - 1);
            return Detached(Bushes[Bushes.Count - 1], Bushes);
        }

        public GameObject RockPrototype(System.Random rng)
        {
            var b = new MeshBuilder();
            b.Blob(Vector3.up * .2f, new Vector3(1.2f, .75f, 1), rng, Color.white, .3f);
            var go = Emit("Rock", b, rockMat);
            go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            return go;
        }

        /// <summary>Savanna tree: a leaning, forking trunk under a flat umbrella crown.</summary>
        public GameObject AcaciaPrototype(System.Random rng, float height)
        {
            var tb = new MeshBuilder(); var tl = new MeshBuilder();
            Trunk(tb, Vector3.down * .2f, Quaternion.Euler((float)rng.NextDouble() * 10 - 5, 0, (float)rng.NextDouble() * 10 - 5), .26f, .12f, height * .75f, Color.white, .3f);
            lastTrunk.crownStart = height * .7f;
            for (int k = 0; k < 3; k++)
                tb.Frustum(Vector3.up * height * .6f, Quaternion.Euler(38, k * 120 + (float)rng.NextDouble() * 30, 0), .1f, .05f, height * .45f, 4, 1, Color.white, .2f, .5f);
            float w = height * .55f;
            for (int k = 0; k < 4; k++)
            {
                var off = new Vector3((float)rng.NextDouble() * w - w / 2, height + (float)rng.NextDouble() * .3f, (float)rng.NextDouble() * w - w / 2);
                tl.Blob(off, new Vector3(w * .6f, .45f, w * .6f), rng, new Color(.85f, .9f, .62f), .2f, .8f);
            }
            return Detached(Tree(Vector3.zero, tb, tl, "Leaves", leavesMat, .26f, height), Trees);
        }

        /// <summary>Rainforest emergent: a tall straight bole with buttress flare and a high, layered crown.</summary>
        public GameObject TallTreePrototype(System.Random rng, float height)
        {
            var tb = new MeshBuilder(); var tl = new MeshBuilder();
            Trunk(tb, Vector3.down * .2f, Quaternion.identity, .5f, .22f, height, Color.white, .25f);
            lastTrunk.crownStart = height * .6f;
            for (int k = 0; k < 4; k++) tb.Frustum(Vector3.down * .2f, Quaternion.Euler(0, k * 90 + 20, 0) * Quaternion.Euler(-70, 0, 0), .18f, .02f, 1.1f, 3, 1, Color.white); // buttress roots
            int blobs = 4 + rng.Next(3);
            for (int k = 0; k < blobs; k++)
            {
                float up = height * (.68f + (float)rng.NextDouble() * .32f), reach = height * .16f;
                var off = new Vector3((float)rng.NextDouble() * 2 * reach - reach, up, (float)rng.NextDouble() * 2 * reach - reach);
                float s = height * (.12f + (float)rng.NextDouble() * .07f);
                tl.Blob(off, new Vector3(s, s * .6f, s), rng, new Color(.72f, .85f, .74f), .25f, .8f);
            }
            return Detached(Tree(Vector3.zero, tb, tl, "Leaves", leavesMat, .5f, height), Trees);
        }

        /// <summary>Scenery plants (no collider, not gatherable): fronds and blades are needle-textured triangles.</summary>
        GameObject Plant(string name, MeshBuilder b, Material m) { var go = Emit(name, b, m); go.hideFlags = HideFlags.None; return go; }

        /// <summary>Reeds are modelled now (Resources/Vegetation/Reed*_PS1). This spends the draws the old procedural reed
        /// took from the shared prototype stream, so the shrubs and roots built after it keep their shapes.</summary>
        public void SkipReedDraws(System.Random rng)
        {
            int blades = 16 + rng.Next(6);
            for (int n = 0; n < blades * 8; n++) rng.NextDouble();
        }

        /// <summary>Wetland roots: a rotted stump whose arched roots stand clear of the mud and water. Scenery only.</summary>
        public GameObject RootsPrototype(System.Random rng, float size)
        {
            var b = new MeshBuilder(); var bark = new Color(.8f, .74f, .66f);
            b.Frustum(Vector3.down * .3f, Quaternion.Euler((float)rng.NextDouble() * 8 - 4, 0, (float)rng.NextDouble() * 8 - 4), .24f * size, .15f * size, (.5f + (float)rng.NextDouble() * .7f) * size, 5, 1, bark);
            int roots = 5 + rng.Next(3);
            for (int n = 0; n < roots; n++)
            {
                // each root leaves the stump, arches up and out, then dives back into the ground
                var turn = Quaternion.Euler(0, n * 360f / roots + (float)rng.NextDouble() * 30, 0);
                float reach = (.7f + (float)rng.NextDouble() * .5f) * size, thick = (.07f + (float)rng.NextDouble() * .04f) * size;
                var knee = turn * new Vector3(0, .45f * size, reach * .5f);
                b.Frustum(Vector3.up * .15f * size, turn * Quaternion.Euler(60, 0, 0), thick * 1.3f, thick, (knee - Vector3.up * .15f * size).magnitude, 4, 1, bark);
                b.Frustum(knee, turn * Quaternion.Euler(140, 0, 0), thick, thick * .5f, .65f * size, 4, 1, bark);
            }
            return Plant("Roots", b, barkMat);
        }

        public GameObject DryShrubPrototype(System.Random rng, float size)
        {
            // twigs stay inside the foliage; the foliage is three tufts of crossed leaf cards on the bush sheet, tinted dry sage
            if (!shrubMat) { shrubMat = Mat(Own(LeafCards(false)), wind: .12f, cutoff: .5f, cull: CullMode.Off); shrubMat.color = new Color(1.3f, 1.12f, 1.35f); }
            var b = new MeshBuilder();
            for (int n = 0; n < 7; n++)
                b.Frustum(Vector3.zero, Quaternion.Euler(18 + (float)rng.NextDouble() * 30, n * 51, 0), .035f, .012f, size * (.5f + (float)rng.NextDouble() * .25f), 3, 1, new Color(.62f, .55f, .44f), 0, .3f);
            var tufts = new MeshBuilder();
            var foot = new Color(.8f, .8f, .8f, 0); var crown = new Color(1, 1, 1, .4f);
            for (int n = 0; n < 3; n++)
            {
                var centre = new Vector3((float)rng.NextDouble() - .5f, .38f + (float)rng.NextDouble() * .25f, (float)rng.NextDouble() - .5f) * size;
                float w = size * .32f, h = size * .5f, yaw = (float)rng.NextDouble() * 90;
                var p0 = centre - Vector3.up * h * .45f;
                for (int q = 0; q < 3; q++)
                {
                    Vector3 r = Quaternion.Euler(0, yaw + q * 60, 0) * Vector3.right * w, u = Vector3.up * h;
                    tufts.Quad(p0 - r, p0 - r + u, p0 + r + u, p0 + r, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), foot, crown, crown, foot);
                }
            }
            var go = Plant("Dry shrub", b, barkMat);
            var leaves = Plant("Dry shrub leaves", tufts, shrubMat); leaves.transform.SetParent(go.transform, false);
            // dome normals, as on the bushes
            var mesh = leaves.GetComponent<MeshFilter>().sharedMesh; var verts = mesh.vertices; var normals = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) normals[i] = (new Vector3(verts[i].x, 0, verts[i].z) / (size * .6f) * .55f + Vector3.up).normalized;
            mesh.normals = normals;
            return go;
        }

        public GameObject CactusPrototype(System.Random rng, float height)
        {
            var b = new MeshBuilder(); var green = new Color(.55f, .8f, .6f); float r = .2f * height / 2.4f;
            b.Frustum(Vector3.down * .2f, Quaternion.identity, r, r * .85f, height, 6, 1, green);
            for (int a = 0; a < 1 + rng.Next(2); a++)
            {
                var side = Quaternion.Euler(0, a * 180 + (float)rng.NextDouble() * 60, 0) * Vector3.right;
                var at = Vector3.up * height * (.35f + (float)rng.NextDouble() * .2f);
                b.Frustum(at, Quaternion.FromToRotation(Vector3.up, side), r * .6f, r * .6f, r * 2.2f, 5, 1, green);
                b.Frustum(at + side * r * 2.2f, Quaternion.identity, r * .6f, r * .5f, height * .4f, 5, 1, green);
            }
            var go = Plant("Cactus", b, leavesMat);
            var body = go.AddComponent<CapsuleCollider>(); body.radius = r; body.height = height; body.center = Vector3.up * height * .5f;
            return go;
        }

        static GameObject Detached(GameObject go, List<GameObject> from) { from.Remove(go); return go; }

        /// <summary>Height above the trunk base (at y = -0.2) where a strike lands when nothing says otherwise: fist height.</summary>
        public const float NotchHeight = 1.15f;

        // Menu trunks stay one segment; harvestable trunks are dense through the notch band (TrunkShape) and remember their proportions.
        struct TrunkRecord { public bool set; public Vector3 basePos; public Quaternion rot; public float r0, r1, h, sway, crownStart; public int verts; }
        TrunkRecord lastTrunk;
        void Trunk(MeshBuilder b, Vector3 basePos, Quaternion rot, float r0, float r1, float h, Color tint, float sway)
        {
            if (!harvestable) { b.Frustum(basePos, rot, r0, r1, h, 6, 1, tint, 0, sway); return; }
            TrunkShape.Surface(b, null, basePos, rot, r0, r1, h, TrunkShape.StandingRings(h), null, sway, false, false);
            lastTrunk = new TrunkRecord { set = true, basePos = basePos, rot = rot, r0 = r0, r1 = r1, h = h, sway = sway, verts = b.VertexCount, crownStart = h };
        }

        GameObject Tree(Vector3 origin, MeshBuilder trunk, MeshBuilder crown, string crownName, Material crownMat, float radius, float h)
        {
            var go = new GameObject("Tree") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false); go.transform.localPosition = origin;
            Part(go.transform, "Tree Bark", trunk, barkMat);
            if (crown.VertexCount > 0) Part(go.transform, crownName, crown, crownMat);
            var body = go.AddComponent<CapsuleCollider>(); body.radius = radius; body.height = h; body.center = Vector3.up * (h * 0.5f - 0.2f);
            if (lastTrunk.set)
            {
                var shape = go.AddComponent<TrunkShape>(); var t = lastTrunk; lastTrunk = default;
                shape.basePos = t.basePos; shape.rot = t.rot; shape.r0 = t.r0; shape.r1 = t.r1; shape.height = t.h; shape.sway = t.sway; shape.trunkVerts = t.verts; shape.crownStart = t.crownStart;
            }
            Trees.Add(go);
            return go;
        }

        GameObject Part(Transform parent, string name, MeshBuilder b, Material m)
        {
            var go = Emit(name, b, m); go.transform.SetParent(parent, false); go.hideFlags = HideFlags.DontSave; return go;
        }

        void BuildUndergrowth(MeshBuilder grass, MeshBuilder leaves, MeshBuilder rocks, System.Random rng)
        {
            for (int i = 0; i < tuftCount; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, r = 2.4f + Mathf.Pow((float)rng.NextDouble(), 0.8f) * 34f;
                float x = Mathf.Sin(a) * r, z = Mathf.Cos(a) * r, y = Height(x, z);
                float size=(float)rng.NextDouble();
                float s = (harvestable && size<.28f ? Mathf.Lerp(.18f,.30f,size/.28f) : .35f+size*.45f) * tuftHeight, yaw = (float)rng.NextDouble() * 180f;
                float shade = 0.7f + (float)rng.NextDouble() * 0.45f;
                var col = new Color(shade, shade, shade*.9f, 0);
                if(!harvestable) col=new Color(shade*.72f,shade*.72f,shade*.9f*.72f,0);
                var top = new Color(shade, shade, shade * 0.9f, 1);
                for (int q = 0; q < 2; q++)
                {
                    var d = Quaternion.Euler(0, yaw + q * 90, 0) * Vector3.right * s * 0.6f;
                    var p = new Vector3(x, y - 0.03f, z);
                    grass.Quad(p - d, p - d + Vector3.up * s, p + d + Vector3.up * s, p + d,
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), col, top, top, col);
                }
            }
            for (int i = 0; i < bushCount; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, r = clearingRadius + (float)rng.NextDouble() * 30f;
                float x = Mathf.Sin(a) * r, z = Mathf.Cos(a) * r;
                if (z < -2 && Mathf.Abs(x) < 5) continue;
                float s = 0.65f + (float)rng.NextDouble() * 0.55f;
                BushSites.Add(new Vector4(x, Height(x, z), z, s * 1.3f));
                if (harvestable) { Bush(new Vector3(x, Height(x, z), z), s, rng); continue; }
                leaves.Blob(new Vector3(x, Height(x, z) + s * 0.35f, z), new Vector3(s * 1.3f, s * 0.75f, s * 1.3f), rng, new Color(0.75f, 0.8f, 0.7f), 0.3f, 0.35f);
            }
            for (int i = 0; i < boulderCount; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, r = 3.5f + Mathf.Pow((float)rng.NextDouble(), 0.7f) * 50f;
                float x = Mathf.Sin(a) * r, z = Mathf.Cos(a) * r;
                if (z < -2 && Mathf.Abs(x) < 5) continue;
                float s = 0.25f + Mathf.Pow((float)rng.NextDouble(), 2.2f) * 1.8f;
                RockSites.Add(new Vector4(x, Height(x, z), z, s * 1.2f));
                if (harvestable && s*1.2f <= .5f)
                {
                    var pebble = new MeshBuilder();
                    pebble.Blob(new Vector3(x,Height(x,z)+s*.16f,z),new Vector3(s*1.2f,s*.75f,s)*.8f,rng,Color.white,.3f);
                    LooseRocks.Add(Emit("Small rock",pebble,Mat(rockTex)));
                }
                else if (harvestable)
                {
                    var boulder = new MeshBuilder();
                    boulder.Blob(Vector3.up*s*.2f,new Vector3(s*1.2f,s*.75f,s),rng,Color.white,.3f);
                    var go = Emit("Boulder",boulder,Mat(rockTex));
                    go.transform.localPosition = new Vector3(x,Height(x,z),z);
                    go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                    Boulders.Add(go);
                }
                else rocks.Blob(new Vector3(x,Height(x,z)+s*.2f,z),new Vector3(s*1.2f,s*.75f,s),rng,Color.white,.3f);
            }
        }

        // Pass-through bush built like the grass: crossed and outward-leaning alpha-cut leaf cards, no collider.
        void Bush(Vector3 origin, float s, System.Random rng, bool? forceBerries = null)
        {
            var b = new MeshBuilder();
            float yaw = (float)rng.NextDouble() * 90, w = s * 1.1f, h = s * 1.25f;
            float shade = 0.8f + (float)rng.NextDouble() * 0.3f;
            var foot = new Color(shade * .62f, shade * .66f, shade * .58f, 0); var crown = new Color(shade, shade, shade * .92f, .55f);
            void Card(Vector3 centre, Quaternion rot, float width, float height)
            {
                Vector3 r = rot * Vector3.right * width, u = rot * Vector3.up * height;
                b.Quad(centre - r, centre - r + u, centre + r + u, centre + r, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), foot, crown, crown, foot);
            }
            for (int i = 0; i < 4; i++) Card(Vector3.down * 0.05f, Quaternion.Euler(0, yaw + i * 45, 0), w, h);
            for (int i = 0; i < 5; i++)
            {
                var around = Quaternion.Euler(0, yaw + 20 + i * 72, 0);
                Card(around * Vector3.forward * w * .35f + Vector3.down * 0.05f, around * Quaternion.Euler(-28, 0, 0), w * .8f, h * .9f);
            }
            bool berries = forceBerries ?? rng.NextDouble() < 0.3;
            var go = Emit("Bush", b, berries ? berryMat : bushMat);
            // dome normals, as the atlas plants bend theirs up: cards turned from the sun stay foliage-dark, not black
            var mesh = go.GetComponent<MeshFilter>().sharedMesh; var verts = mesh.vertices; var normals = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) normals[i] = (new Vector3(verts[i].x, 0, verts[i].z) / (w * 1.2f) * .55f + Vector3.up).normalized;
            mesh.normals = normals;
            go.transform.localPosition = origin; go.hideFlags = HideFlags.DontSave;
            Bushes.Add(go); BerryBushes.Add(berries);
        }

        // 128 px leaf sheet for bush cards, at about the grass cards' texel size: small leaves gathered in sprays inside a dome,
        // in the muted olive greens of the meadow grass (the material is untinted), optional berry clusters.
Texture2D LeafCards(bool berries, bool growing = false)
        {
            const int size = 128;
            var px = new Color32[size * size];
            var rng = new System.Random(berries ? 77 : 41);
            // bluer than the grass albedo on purpose: the warm sun on PS1 Lit eats blue, and these measured against the grass cards
            // in game at saturation ~.5 and the same light-to-dark spread
            Color[] greens = { new Color(.31f, .45f, .26f), new Color(.35f, .47f, .26f), new Color(.30f, .43f, .26f), new Color(.33f, .46f, .29f) };
            for (int s = 0; s < 120; s++)
            {
                // spray centres fill a dome: wide near the base, narrowing to the top
                float v = Mathf.Pow((float)rng.NextDouble(), .75f), half = Mathf.Sqrt(1 - v * v) * .46f;
                float sx = .5f + ((float)rng.NextDouble() * 2 - 1) * half, sy = .05f + v * .86f;
                var hue = rng.NextDouble() < .025 ? new Color(.42f, .44f, .26f) : greens[rng.Next(greens.Length)]; // the odd yellowing spray
                int count = 9 + rng.Next(8);
                for (int n = 0; n < count; n++)
                {
                    // leaves of 3-5.5 px (5-9 cm) point out of their spray; its lower side and the lower dome are a little darker
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2, rad = (float)rng.NextDouble() * 5f;
                    float cx = sx * size + Mathf.Sin(ang) * rad, cy = sy * size + Mathf.Cos(ang) * rad;
                    float la = ang + ((float)rng.NextDouble() - .5f) * 1.2f, len = 3 + (float)rng.NextDouble() * 2.5f, wid = len * .42f;
                    float light = .88f + v * .1f + Mathf.Cos(ang) * rad / 5f * .03f + ((float)rng.NextDouble() - .5f) * .06f;
                    var leaf = hue * light;
                    Vector2 dir = new Vector2(Mathf.Sin(la), Mathf.Cos(la)), side = new Vector2(dir.y, -dir.x);
                    for (int y = -6; y <= 6; y++)
                    for (int x = -6; x <= 6; x++)
                    {
                        var d = new Vector2(x, y); float along = Vector2.Dot(d, dir) / len, across = Vector2.Dot(d, side);
                        if (along < 0 || along > 1 || Mathf.Abs(across) > wid * Mathf.Sin(along * Mathf.PI)) continue;
                        int X = Mathf.RoundToInt(cx) + x, Y = Mathf.RoundToInt(cy) + y;
                        if (X < 0 || Y < 0 || X >= size || Y >= size) continue;
                        var col = Mathf.Abs(across) < .5f && along > .2f ? leaf * 1.04f : leaf; // faint midrib
                        px[Y * size + X] = new Color(col.r, col.g, col.b, 1);
                    }
                }
            }
            if (berries)
            {
                void Cluster(int X0, int Y0)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int X = X0 + rng.Next(5) - 2, Y = Y0 + rng.Next(5) - 2;
                        if (px[Y * size + X].a == 0) continue;
                        for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++) px[(Y + y) * size + X + x] = growing ? new Color32(150, 156, 60, 255) : x + y == 0 ? new Color32(204, 74, 80, 255) : new Color32(134, 30, 42, 255);
                    }
                }
                for (int n = 0; n < 14; n++) Cluster(14 + rng.Next(size - 28), 16 + rng.Next(size - 48));
                // more in the upper dome: jittered rows spread across the dome's width at each height, up to near the crown
                for (int row = 52; row <= 108; row += 14)
                {
                    float v = (row / (float)size - .05f) / .86f;
                    int half = (int)(Mathf.Sqrt(1 - v * v) * .46f * size);
                    for (int X0 = size / 2 - half + 8; X0 <= size / 2 + half - 8; X0 += 18) Cluster(X0 + rng.Next(7) - 3, row + rng.Next(7) - 3);
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = berries ? "Berry bush cards" : "Bush cards" };
            tex.SetPixels32(px); tex.Apply(false, true);
            return tex;
        }

        void BuildMountains(MeshBuilder b, System.Random rng)
        {
            foreach (var (radius, peak, segs, shade) in new[] { (150f, 34f, 44, 1f), (215f, 62f, 36, 0.8f) })
            {
                var ridge = new float[segs];
                for (int i = 0; i < segs; i++)
                {
                    float a = i / (float)segs * 360f;
                    float open = 1f + 0.6f * Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a, sunsetAzimuth + 25) / 30f, 2)); // tall peaks framing the sunset
                    ridge[i] = (0.35f + (float)rng.NextDouble() * 0.65f) * peak * open;
                }
                for (int i = 0; i < segs; i++)
                {
                    float a0 = i / (float)segs * Mathf.PI * 2, a1 = (i + 1) / (float)segs * Mathf.PI * 2, am = (a0 + a1) / 2;
                    var b0 = new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0)) * radius + Vector3.down * 4;
                    var b1 = new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * radius + Vector3.down * 4;
                    var top = new Vector3(Mathf.Sin(am), 0, Mathf.Cos(am)) * (radius + 10) + Vector3.up * ridge[i];
                    var c = new Color(shade, shade, shade);
                    var ct = new Color(shade * 1.15f, shade * 1.1f, shade * 1.2f);
                    b.Tri(b1, top, b0, new Vector2(1, 0), new Vector2(0.5f, ridge[i] / 20f), new Vector2(0, 0), c, ct, c);
                    // saddle between this peak and the next
                    float a2 = (i + 1.5f) / segs * Mathf.PI * 2;
                    var nextTop = new Vector3(Mathf.Sin(a2), 0, Mathf.Cos(a2)) * (radius + 10) + Vector3.up * ridge[(i + 1) % segs];
                    var saddle = b1 + Vector3.up * Mathf.Min(ridge[i], ridge[(i + 1) % segs]) * 0.45f;
                    b.Tri(b1, saddle, top, new Vector2(1, 0), new Vector2(1, 0.5f), new Vector2(0.5f, 1), c, c, ct);
                    b.Tri(b1, nextTop, saddle, new Vector2(1, 0), new Vector2(0.5f, 1), new Vector2(1, 0.5f), c, ct, c);
                }
            }
        }

        void BuildSky()
        {
            var b = new MeshBuilder();
            const int lon = 32, lat = 12; const float R = 320f;
            var sun = Quaternion.Euler(0, sunsetAzimuth + 25, 0) * Vector3.forward;
            Color Col(Vector3 d)
            {
                float up = Mathf.Clamp01(d.y);
                var c = Color.Lerp(skyHorizon, skyZenith, Mathf.Pow(up, 0.55f));
                float glow = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(new Vector3(d.x, 0, d.z).normalized, sun)), 3f) * Mathf.Clamp01(1 - up * 7f);
                return Color.Lerp(c, sunsetGlow, glow);
            }
            Vector3 Dir(int i, int j)
            {
                float az = i / (float)lon * Mathf.PI * 2, el = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, j / (float)lat);
                return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
            }
            for (int i = 0; i < lon; i++)
            for (int j = 0; j < lat; j++)
            {
                Vector3 d00 = Dir(i, j), d10 = Dir(i + 1, j), d01 = Dir(i, j + 1), d11 = Dir(i + 1, j + 1);
                b.Quad(d00 * R, d01 * R, d11 * R, d10 * R, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Col(d00), Col(d01), Col(d11), Col(d10));
            }
            var mat = Own(new Material(unlitShader) { name = "Sky", renderQueue = 1000 });
            mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_Cull", (float)CullMode.Off);
            var go = Emit("Sky", b, mat);
            go.transform.SetParent(null, true); // sky follows the camera, not the campsite
            go.transform.SetParent(root.transform, true);
            sky = go.transform;
        }

        // ------------------------------------------------------------------ helpers
        Vector3 LocalOf(Vector3 world) => world - transform.position;

        Material Mat(Texture2D tex, float wind = 0, float cutoff = 0, float fogScale = 1, CullMode cull = CullMode.Back)
        {
            var m = Own(new Material(litShader) { name = tex ? tex.name : "Untextured" });
            if (tex) m.mainTexture = tex;
            m.SetFloat("_Wind", wind);
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_FogScale", fogScale);
            m.SetFloat("_Cull", (float)cull);
            if (cutoff > 0) m.renderQueue = (int)RenderQueue.AlphaTest;
            return m;
        }

        GameObject Emit(string name, MeshBuilder b, Material m)
        {
            if (b.VertexCount == 0) return null; // harvestable worlds leave the merged tree meshes empty
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            go.transform.SetParent(root.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = Own(b.ToMesh(name));
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            bool shaded = realShadows && m.shader == litShader && name != "Mountains";
            r.shadowCastingMode = shaded && name != "Terrain" && name != "Grass" ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shaded || (harvestable && name == "Grass");
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        T Own<T>(T o) where T : Object { o.hideFlags = HideFlags.DontSave; owned.Add(o); return o; }
    }
}



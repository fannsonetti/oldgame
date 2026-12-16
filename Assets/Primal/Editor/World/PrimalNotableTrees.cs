using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Primal.EditorTools
{
    /// <summary>
    /// The notable oaks, each with an identity of its own, built on <see cref="TrunkShape"/> so they are chopped, notched, felled
    /// and cut into timber like any tree (only ~1,000 times harder, see LandmarkRules). The trunk is the TrunkShape surface;
    /// limbs, burls and scars follow it in the same bark mesh (they go with the crown when it falls); the root flare is its own
    /// "Stump Roots" part and stays with the stump. Every number that makes a tree itself is in <see cref="NotableOaks"/>.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        /// <summary>One tree's identity. Lean is toward <c>leanToward</c> ("away" = away from its twin, "water" = downhill to the brook).</summary>
        struct OakSpec
        {
            public string name, phrase, leanToward, canopy;
            public float r0, r1, height, crownStart, lean;
            public int limbs; public float limbElevMin, limbElevMax, limbLenMin, limbLenMax, limbRadius, bias;
            public float clump, clumpFlat, flare; public int roots;
            public bool deadLimb, hollow, scar, burls, reach;
            public Color leaf;
        }

        static readonly OakSpec[] NotableOaks =
        {
            new OakSpec { name = "Old Oak", phrase = "the patriarch: a squat, enormously thick bole, heavy limbs thrown out low and level, a broad dome, burrs, a hollow at the foot and one dead limb",
                r0 = 2.05f, r1 = 1.25f, height = 8.6f, crownStart = 4.4f, lean = 3, leanToward = "",
                limbs = 9, limbElevMin = 8, limbElevMax = 32, limbLenMin = 8.5f, limbLenMax = 12, limbRadius = .85f, bias = 0,
                canopy = "dome", clump = 1.25f, clumpFlat = .62f, flare = 3.2f, roots = 9, deadLimb = true, hollow = true, burls = true, leaf = new Color(.7f, .84f, .6f) },
            new OakSpec { name = "Twin Oaks", phrase = "the taller twin: a straight, tall bole leaning away from its sister, steep limbs and a narrow crown pushed out to its own side",
                r0 = 1.2f, r1 = .62f, height = 17, crownStart = 7.5f, lean = 9, leanToward = "away",
                limbs = 7, limbElevMin = 40, limbElevMax = 66, limbLenMin = 5, limbLenMax = 7.5f, limbRadius = .5f, bias = .55f,
                canopy = "column", clump = .95f, clumpFlat = 1, flare = 2, roots = 6, leaf = new Color(.76f, .9f, .66f) },
            new OakSpec { name = "Twin Oaks", phrase = "the shorter twin: leaning the other way, a lightning scar up its bole, a lopsided crown",
                r0 = 1.05f, r1 = .55f, height = 14.5f, crownStart = 6.2f, lean = 7, leanToward = "away",
                limbs = 6, limbElevMin = 36, limbElevMax = 60, limbLenMin = 4.5f, limbLenMax = 7, limbRadius = .45f, bias = .6f,
                canopy = "column", clump = .9f, clumpFlat = 1, flare = 1.8f, roots = 6, scar = true, leaf = new Color(.74f, .88f, .64f) },
            new OakSpec { name = "Moot Oak", phrase = "the meeting tree: a tall clear bole, then near-level limbs spreading wide under a flat umbrella crown",
                r0 = 1.5f, r1 = .95f, height = 11.5f, crownStart = 8, lean = 1.5f, leanToward = "",
                limbs = 8, limbElevMin = 2, limbElevMax = 14, limbLenMin = 9, limbLenMax = 11.5f, limbRadius = .62f, bias = 0,
                canopy = "umbrella", clump = 1.3f, clumpFlat = .42f, flare = 2.4f, roots = 8, burls = true, leaf = new Color(.8f, .9f, .6f) },
            new OakSpec { name = "Brook Oak", phrase = "the leaning oak: bowed hard toward the brook, one great limb reaching out over the water, roots bared on the bank",
                r0 = 1.1f, r1 = .58f, height = 12.5f, crownStart = 4.8f, lean = 12, leanToward = "water",
                limbs = 6, limbElevMin = 14, limbElevMax = 45, limbLenMin = 5, limbLenMax = 8, limbRadius = .5f, bias = .7f,
                canopy = "lopsided", clump = 1.05f, clumpFlat = .8f, flare = 2.6f, roots = 7, reach = true, leaf = new Color(.68f, .86f, .7f) },
        };

        static readonly Color OakBark = new Color(.92f, .86f, .8f), DeadWood = new Color(.74f, .68f, .62f), Hollow = new Color(.08f, .06f, .05f);

        static (Material bark, Material leaves) OakMaterials()
        {
            Material bark = null, leaves = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath("Assets/Primal/World/NamedGrasslandLandmarks.asset"))
                if (a is Material m) { if (m.name == "bark") bark = m; else if (m.name == "leaves") leaves = m; }
            if (!bark || !leaves) throw new System.InvalidOperationException("The notable oaks' bark and leaves materials are missing from NamedGrasslandLandmarks.asset.");
            return (bark, leaves);
        }

        /// <summary>Builds every "oak" mark as a notable tree under <paramref name="trees"/>, replacing any tree of that name there.</summary>
        static void BakeNotableOaks(Terrain terrain, Transform trees, List<GrasslandPlan.Landmark> marks)
        {
            var (barkMat, leafMat) = OakMaterials();
            var oaks = marks.FindAll(m => m.kind == "oak");
            var used = new Dictionary<string, int>();
            foreach (var mark in oaks)
            {
                used.TryGetValue(mark.name, out int nth); used[mark.name] = nth + 1;
                int specIndex = System.Array.FindIndex(NotableOaks, s => s.name == mark.name);
                if (specIndex < 0) { Debug.LogWarning("[Primal] No notable-oak identity for " + mark.name); continue; }
                int seen = 0; for (int i = 0; i < NotableOaks.Length; i++) if (NotableOaks[i].name == mark.name && seen++ == nth) specIndex = i;
                var spec = NotableOaks[specIndex];
                string objectName = oaks.FindAll(m => m.name == mark.name).Count > 1 ? mark.name + " " + (nth + 1).ToString("00") : mark.name;
                var old = trees.Find(objectName); if (old) Object.DestroyImmediate(old.gameObject);
                var tree = BuildOak(terrain, spec, mark, oaks, objectName, barkMat, leafMat);
                tree.transform.SetParent(trees, true);
            }
            EnvironmentModelIntegration.Notables(); // the authored models stand in place of the meshes built above
            EnvironmentModelIntegration.Notables(); // the authored models stand in place of the meshes built above
        }

        static GameObject BuildOak(Terrain terrain, OakSpec spec, GrasslandPlan.Landmark mark, List<GrasslandPlan.Landmark> oaks, string objectName, Material barkMat, Material leafMat)
        {
            var rng = new System.Random(mark.seed);
            float U(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var at = new Vector3(mark.x, 0, mark.z);
            // seated on the lowest ground under the bole, so the flare never floats on a slope
            float ground = Ground(terrain, at);
            for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; ground = Mathf.Min(ground, Ground(terrain, at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * spec.r0)); }
            at.y = ground;

            // which way it leans, and which side its crown favours
            var leanDir = Vector3.zero;
            if (spec.leanToward == "away")
            {
                var twin = oaks.Find(o => o.name == mark.name && (o.x != mark.x || o.z != mark.z));
                leanDir = new Vector3(mark.x - twin.x, 0, mark.z - twin.z).normalized;
            }
            else if (spec.leanToward == "water")
            {
                float low = float.MaxValue;
                for (int k = 0; k < 16; k++)
                {
                    var d = Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward; float g = Ground(terrain, at + d * 16);
                    if (g < low) { low = g; leanDir = d; }
                }
            }
            if (leanDir == Vector3.zero) leanDir = Quaternion.Euler(0, U(0, 360), 0) * Vector3.forward;
            float favourYaw = Mathf.Atan2(leanDir.x, leanDir.z) * Mathf.Rad2Deg;
            var lean = Quaternion.AngleAxis(spec.lean, Vector3.Cross(Vector3.up, leanDir));

            var root = new GameObject(objectName);
            root.transform.SetPositionAndRotation(at, lean);
            var toLocal = Quaternion.Inverse(lean);

            // ---- the trunk: the TrunkShape surface first, everything else after it
            var bark = new MeshBuilder();
            var shape = root.AddComponent<TrunkShape>();
            shape.basePos = Vector3.down * .7f; shape.r0 = spec.r0; shape.r1 = spec.r1; shape.height = spec.height + .7f; shape.crownStart = spec.crownStart + .7f;
            TrunkShape.Surface(bark, null, shape.basePos, shape.rot, shape.r0, shape.r1, shape.height, TrunkShape.StandingRings(shape.height), null, 0, false, true);
            shape.trunkVerts = bark.VertexCount;

            var leaves = new MeshBuilder();
            Vector3 Axis(float y) => new Vector3(0, y, 0);
            float RadiusAt(float y) => TrunkShape.Radius(shape.r0, shape.r1, shape.height, y - shape.basePos.y);
            void Clump(Vector3 c, float size, float flat, Color col)
            {
                var s = new Vector3(U(3.2f, 4.4f), U(2, 2.7f) * flat / Mathf.Max(spec.clumpFlat, .01f) * spec.clumpFlat, U(3.2f, 4.4f)) * size * spec.clump;
                leaves.Blob(c, s, rng, col * U(.93f, 1.05f), .24f, .12f);
            }

            // ---- limbs: two bent segments each, thinning, a fork near the end, leaves at the tips
            int limbs = spec.limbs; float startYaw = U(0, 360);
            for (int k = 0; k < limbs; k++)
            {
                float yaw = startYaw + k * 360f / limbs + U(-14, 14);
                yaw = Mathf.LerpAngle(yaw, favourYaw, spec.bias * (.5f + .5f * (float)rng.NextDouble()));
                float elev = U(spec.limbElevMin, spec.limbElevMax), length = U(spec.limbLenMin, spec.limbLenMax);
                bool reach = spec.reach && k == 0, dead = spec.deadLimb && k == limbs / 2;
                if (reach) { yaw = favourYaw; elev = 6; length = spec.limbLenMax * 1.45f; }
                float y = Mathf.Lerp(shape.crownStart, shape.height - .6f, limbs == 1 ? 0 : k / (float)(limbs - 1) * .85f + U(-.05f, .05f)) + shape.basePos.y;
                // in the tree's own (leaning) frame: the crown's directions are worked out upright, then leaned with it
                var dir = toLocal * (Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-elev, 0, 0) * Vector3.forward);
                float r = spec.limbRadius * U(.85f, 1.1f) * (reach ? 1.15f : 1); var basePoint = Axis(y) + dir * RadiusAt(y) * .45f;
                var col = dead ? DeadWood : OakBark;
                float l0 = length * U(.5f, .6f), l1 = length - l0;
                bark.Frustum(basePoint, Quaternion.FromToRotation(Vector3.up, dir), r, r * .62f, l0, 6, TrunkShape.BarkTiles(r), col);
                var elbow = basePoint + dir * l0;
                var dir2 = toLocal * (Quaternion.Euler(0, yaw + U(-18, 18), 0) * Quaternion.Euler(-(elev + U(8, 22) * (spec.canopy == "umbrella" ? .3f : 1)), 0, 0) * Vector3.forward);
                if (reach) dir2 = toLocal * (Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(4, 0, 0) * Vector3.forward); // the reaching limb dips toward the water
                bark.Frustum(elbow - dir * .15f, Quaternion.FromToRotation(Vector3.up, dir2), r * .62f, dead ? r * .3f : r * .22f, dead ? l1 * .55f : l1, 6, TrunkShape.BarkTiles(r * .62f), col);
                var tip = elbow + dir2 * (dead ? l1 * .55f : l1);
                if (dead)
                {
                    bark.Frustum(tip - dir2 * .1f, Quaternion.identity, r * .3f, r * .05f, .35f, 5, 1, new Color(1.1f, .95f, .75f)); // the snapped end
                    continue;
                }
                // a fork off the second segment, and leaves on both
                var forkDir = toLocal * (Quaternion.Euler(0, yaw + (rng.NextDouble() < .5 ? -50 : 50), 0) * Quaternion.Euler(-(elev + 25), 0, 0) * Vector3.forward);
                var forkAt = elbow + dir2 * l1 * .45f; float forkLen = l1 * U(.55f, .8f);
                bark.Frustum(forkAt, Quaternion.FromToRotation(Vector3.up, forkDir), r * .3f, r * .1f, forkLen, 5, TrunkShape.BarkTiles(r * .3f), col);
                var up = toLocal * Vector3.up;
                Clump(tip + up * 1.1f, 1, spec.clumpFlat, spec.leaf);
                Clump(forkAt + forkDir * forkLen + up * .8f, .8f, spec.clumpFlat, spec.leaf * .95f);
                if (spec.canopy != "column") Clump(elbow + up * 1.6f, .85f, spec.clumpFlat, spec.leaf * .97f);
            }
            // the crown's top: a dome, a flat umbrella or a tall column over the bole
            var top = Axis(shape.height + shape.basePos.y);
            var upright = toLocal * Vector3.up;
            if (spec.canopy == "column")
                for (int k = 0; k < 4; k++) Clump(top + upright * (k * 2.2f - 1.5f) + toLocal * (Quaternion.Euler(0, favourYaw, 0) * Vector3.forward) * (k * .5f + .8f), 1.05f - k * .14f, 1, spec.leaf * (1.02f - k * .02f));
            else if (spec.canopy == "umbrella")
                for (int k = 0; k < 6; k++) Clump(top + upright * 1.2f + toLocal * (Quaternion.Euler(0, startYaw + k * 60, 0) * Vector3.forward) * 4.5f, 1, spec.clumpFlat, spec.leaf);
            else
            {
                Clump(top + upright * 2.6f, 1.5f, spec.clumpFlat, spec.leaf * 1.03f);
                for (int k = 0; k < 3; k++) Clump(top + upright * 1.5f + toLocal * (Quaternion.Euler(0, favourYaw + k * 120 + 40, 0) * Vector3.forward) * 3.5f * (spec.bias > 0 && k > 0 ? .6f : 1), 1.1f, spec.clumpFlat, spec.leaf);
            }

            // ---- character on the bole (above any notch, so it goes with the crown)
            if (spec.burls)
                for (int k = 0; k < 4; k++)
                {
                    float y = U(2.8f, spec.crownStart) + shape.basePos.y + .7f; var d = Quaternion.Euler(0, U(0, 360), 0) * Vector3.forward;
                    float s = U(.35f, .6f) * spec.r0 / 1.5f;
                    bark.Blob(Axis(y) + d * RadiusAt(y) * .92f, new Vector3(s, s * 1.2f, s), rng, OakBark * .9f, .3f);
                }
            if (spec.scar)
            {
                var d = Quaternion.Euler(0, favourYaw + 140, 0) * Vector3.forward;
                float y0 = 2.6f, y1 = spec.crownStart + 1;
                bark.Frustum(Axis(y0) + d * RadiusAt(y0) * .88f, Quaternion.FromToRotation(Vector3.up, (Axis(y1) + d * RadiusAt(y1) * .9f - (Axis(y0) + d * RadiusAt(y0) * .88f)).normalized),
                    .28f, .1f, y1 - y0, 4, 1, new Color(.3f, .26f, .23f));
            }

            // ---- the root flare and the hollow at the foot: the stump's, worked out on level ground then put in the leaning frame
            var roots = new MeshBuilder();
            float flareYaw = U(0, 360);
            for (int k = 0; k < spec.roots; k++)
            {
                float yaw = flareYaw + k * 360f / spec.roots + U(-12, 12);
                var outward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                float exposed = spec.leanToward == "water" ? Mathf.Max(0, Vector3.Dot(outward, leanDir)) : 0; // bared roots on the bank side
                var start = outward * spec.r0 * .55f + Vector3.up * (1.1f + .4f * exposed) * Mathf.Min(1.4f, spec.r0);
                var dir = (outward * (1 + exposed) - Vector3.up * (.62f - .25f * exposed)).normalized;
                float len = spec.flare * U(.8f, 1.15f) * (1 + exposed * .6f), rr = spec.r0 * U(.36f, .46f);
                roots.Frustum(toLocal * start, toLocal * Quaternion.FromToRotation(Vector3.up, dir), rr, rr * .12f, len, 5, TrunkShape.BarkTiles(rr), OakBark * .94f);
            }
            if (spec.hollow)
            {
                var d = Quaternion.Euler(0, favourYaw + 200, 0) * Vector3.forward; var side = Vector3.Cross(Vector3.up, d);
                var c = d * spec.r0 * 1.02f + Vector3.up * .9f;
                for (int k = 0; k < 8; k++)
                {
                    float a0 = k / 8f * Mathf.PI * 2, a1 = (k + 1) / 8f * Mathf.PI * 2;
                    Vector3 e0 = c + side * Mathf.Cos(a0) * .55f + Vector3.up * Mathf.Sin(a0) * .85f, e1 = c + side * Mathf.Cos(a1) * .55f + Vector3.up * Mathf.Sin(a1) * .85f;
                    roots.Tri(toLocal * c, toLocal * e1, toLocal * e0, Vector2.zero, Vector2.zero, Vector2.zero, Hollow, Hollow, Hollow);
                }
            }

            string id = objectName.Replace(" ", "_");
            Part(root.transform, "Tree Bark", SaveFittedMesh(objectName + " bark", bark.ToMesh("Tree Bark")), barkMat);
            Part(root.transform, "Foliage", SaveFittedMesh(objectName + " foliage", leaves.ToMesh("Foliage")), leafMat);
            Part(root.transform, "Stump Roots", SaveFittedMesh(objectName + " roots", roots.ToMesh("Stump Roots")), barkMat);

            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = spec.r0 * .9f; capsule.height = shape.height; capsule.center = shape.basePos + Vector3.up * shape.height / 2;
            root.AddComponent<LandmarkTree>().sourceId = 300000000 + mark.seed;
            Tag(root, 300000000 + mark.seed, "NotableTree", true);
            return root;
        }

        static void Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Marks a baked object as a destructible landmark of a type in LandmarkRules.</summary>
        static void Tag(GameObject go, int id, string type, bool named)
        {
            var mark = go.GetComponent<Landmark>() ?? go.AddComponent<Landmark>();
            mark.id = id; mark.type = type; mark.named = named;
        }
    }
}

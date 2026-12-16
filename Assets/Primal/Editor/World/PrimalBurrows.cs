using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Primal.EditorTools
{
    /// <summary>
    /// The warrens' burrows: a low bank of dug earth with a real opening (a notch dug into the bank, a tunnel going down out of
    /// sight), a fan of thrown-out spoil spreading downhill, roots bared by the digging and tufts of grass on the bank. Every part
    /// is laid over the terrain and its edges sink just under it, so it grows out of the ground instead of sitting on it.
    /// The rabbits come from the warren zones, not from these: rebuilding them leaves the wildlife alone.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        // shape of a burrow, in metres at size 1 (+z = the way the mouth faces)
        const float BurrowBankHeight = .5f, BurrowBankHalfWidth = 1.15f, BurrowBankDepth = .95f, BurrowSpoilLength = 2.2f, BurrowSpoilHeight = .2f, BurrowCell = .28f;
        static readonly Color BurrowFresh = new Color(.62f, .54f, .46f), BurrowOld = new Color(.52f, .47f, .4f), BurrowTurf = new Color(.5f, .55f, .38f),
            TunnelMouth = new Color(.18f, .13f, .1f, 0), TunnelEnd = new Color(.03f, .025f, .02f, 0), BurrowRoot = new Color(.78f, .66f, .55f);

        static void BakeBurrows(Terrain terrain, Transform root, List<GrasslandPlan.Landmark> marks, Material soil, Material bark, Material grass)
        {
            var group = new GameObject("Burrows").transform;
            int n = 0;
            foreach (var mark in marks)
            {
                if (mark.kind != "burrow") continue;
                n++;
                var b = BuildBurrow(terrain, mark, n, soil, bark, grass);
                b.transform.SetParent(group, true);
            }
            var old = root.Find("Burrows"); if (old) Object.DestroyImmediate(old.gameObject);
            group.SetParent(root, true);
        }

        static GameObject BuildBurrow(Terrain terrain, GrasslandPlan.Landmark mark, int n, Material soilMat, Material barkMat, Material grassMat)
        {
            var rng = new System.Random(mark.seed);
            float U(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            float s = mark.size;
            var centre = new Vector3(mark.x, Ground(terrain, mark.x, mark.z), mark.z);
            // the mouth faces downhill where there is a slope (the spoil runs down it), else the plan's way
            float yaw = mark.yaw, best = 0;
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45; var d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                float drop = centre.y - Ground(terrain, centre + d * 3);
                if (drop > best + .05f) { best = drop; yaw = a; }
            }
            var turn = Quaternion.Euler(0, yaw, 0);
            var go = new GameObject("Burrow " + n.ToString("00"));
            go.transform.SetPositionAndRotation(centre, turn);
            float Local(Vector3 world) => Ground(terrain, world) - centre.y;
            Vector3 W(float x, float z) => go.transform.TransformPoint(new Vector3(x, 0, z));

            // ---- the bank and its spoil: one heightfield over the ground, the notch of the mouth dug into it
            float phase = U(0, 10), lumpy = U(.7f, 1.3f);
            float Height(float x, float z)
            {
                float bank = BurrowBankHeight * s * Mathf.Exp(-(x * x) / (BurrowBankHalfWidth * BurrowBankHalfWidth * s * s) - (z + .25f * s) * (z + .25f * s) / (BurrowBankDepth * BurrowBankDepth * s * s));
                float along = Mathf.Clamp01(z / (BurrowSpoilLength * s)), width = (.42f + .5f * along) * s;
                float fan = z > 0 ? BurrowSpoilHeight * s * Mathf.Sin(Mathf.PI * Mathf.Pow(along, .7f)) * Mathf.Exp(-(x * x) / (width * width)) : 0;
                float notch = .58f * s * Mathf.Exp(-(x * x) / (.36f * .36f * s * s) - (z - .2f * s) * (z - .2f * s) / (.5f * .5f * s * s)); // dug down to the ground at the mouth
                float clods = (Mathf.PerlinNoise(x * 2.3f + phase, z * 2.3f) - .5f) * .09f * s * lumpy * Mathf.Clamp01((bank + fan) / (.08f * s)); // only on dug earth
                return Mathf.Max(bank + fan - .04f * s, 0) - notch + clods; // the long tails of the curves stay underground
            }
            var soil = new MeshBuilder();
            float x0 = -2.2f * s, x1 = 2.2f * s, z0 = -1.9f * s, z1 = (BurrowSpoilLength + .5f) * s;
            int nx = Mathf.CeilToInt((x1 - x0) / BurrowCell), nz = Mathf.CeilToInt((z1 - z0) / BurrowCell);
            var p = new Vector3[nx + 1, nz + 1]; var col = new Color[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float x = Mathf.Lerp(x0, x1, i / (float)nx) + (i > 0 && i < nx ? U(-.06f, .06f) : 0), z = Mathf.Lerp(z0, z1, j / (float)nz) + (j > 0 && j < nz ? U(-.06f, .06f) : 0);
                float h = Height(x, z);
                bool rim = i == 0 || j == 0 || i == nx || j == nz;
                // turf on the old bank, fresh soil on the spoil and in the notch, the edges going back to turf
                float fresh = Mathf.Clamp01(h / (BurrowSpoilHeight * s * .8f)) * (z > -.2f * s ? 1 : .35f);
                var c = Color.Lerp(Color.Lerp(BurrowTurf, BurrowOld, Mathf.Clamp01(h * 6)), BurrowFresh, fresh) * U(.93f, 1.05f); c.a = 0;
                var w = W(x, z);
                bool floor = Mathf.Abs(x) < .6f * s && z > -.35f * s && z < 1f * s; // the notch floor lies just over the turf, not under it
                p[i, j] = new Vector3(x, Local(w) + (rim ? -.06f : Mathf.Max(h, floor ? .025f : -.02f)), z);
                col[i, j] = c;
            }
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                // skip cells that never rise out of the ground: no flat sheet lying on the terrain
                float top = Mathf.Max(Mathf.Max(p[i, j].y - Local(W(p[i, j].x, p[i, j].z)), p[i + 1, j].y - Local(W(p[i + 1, j].x, p[i + 1, j].z))),
                                      Mathf.Max(p[i, j + 1].y - Local(W(p[i, j + 1].x, p[i, j + 1].z)), p[i + 1, j + 1].y - Local(W(p[i + 1, j + 1].x, p[i + 1, j + 1].z))));
                bool dug = Mathf.Abs(p[i, j].x) < .6f * s && p[i, j].z > -.35f * s && p[i, j].z < 1f * s; // the notch floor is soil even at ground level
                if (top < .03f && !dug) continue;
                Vector2 T(Vector3 q) { var wq = go.transform.TransformPoint(q); return new Vector2(wq.x, wq.z) * .25f; } // the terrain's own 4 m tiling
                soil.Quad(p[i, j], p[i, j + 1], p[i + 1, j + 1], p[i + 1, j], T(p[i, j]), T(p[i, j + 1]), T(p[i + 1, j + 1]), T(p[i + 1, j]),
                    col[i, j], col[i, j + 1], col[i + 1, j + 1], col[i + 1, j]);
            }

            // ---- the opening: a ring of soil lip at the back of the notch, then a tunnel going in and down, darkening to nothing
            var mouth = new Vector3(0, Local(W(0, .02f * s)) - .03f * s, .02f * s); // at the foot of the notch's back wall
            float mw = .24f * s * U(.95f, 1.15f), mh = .17f * s * U(.95f, 1.1f);
            var rings = new[] { (z: 0f, drop: 0f, k: 1f, c: TunnelMouth), (z: -.35f, drop: .12f, k: .9f, c: TunnelMouth * .55f), (z: -.75f, drop: .3f, k: .8f, c: TunnelEnd) };
            Vector3 Ring(int r, int k)
            {
                float a = k / 8f * Mathf.PI * 2; var ring = rings[r];
                return mouth + new Vector3(Mathf.Cos(a) * mw * ring.k, (Mathf.Sin(a) * .5f + .5f) * mh * 2 * ring.k - ring.drop * s, ring.z * s);
            }
            for (int r = 0; r < rings.Length - 1; r++)
                for (int k = 0; k < 8; k++)
                {
                    Vector3 a = Ring(r, k), b2 = Ring(r, k + 1), c2 = Ring(r + 1, k + 1), d = Ring(r + 1, k);
                    soil.Quad(a, d, c2, b2, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, rings[r].c, rings[r + 1].c, rings[r + 1].c, rings[r].c);
                }
            var end = mouth + new Vector3(0, mh * .8f - .3f * s, -.75f * s);
            for (int k = 0; k < 8; k++) soil.Tri(end, Ring(2, k + 1), Ring(2, k), Vector2.zero, Vector2.zero, Vector2.zero, TunnelEnd, TunnelEnd, TunnelEnd);
            for (int k = 0; k < 8; k++) // the lip: a lumpy collar of loose earth round the hole
            {
                Vector3 a = Ring(0, k), b2 = Ring(0, k + 1), oa = a + (a - mouth - Vector3.up * mh).normalized * .09f * s + Vector3.forward * .04f * s;
                Vector3 ob = b2 + (b2 - mouth - Vector3.up * mh).normalized * .09f * s + Vector3.forward * .04f * s;
                soil.Quad(a, b2, ob, oa, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, TunnelMouth, TunnelMouth, BurrowOld, BurrowOld);
            }

            // ---- roots the digging bared: out of the notch walls and the bank, bending down
            var roots = new MeshBuilder();
            for (int k = 0, count = 2 + rng.Next(3); k < count; k++)
            {
                float x = U(-.5f, .5f) * s, z = U(-.1f, .3f) * s; var at = new Vector3(x, Local(W(x, z)) + Height(x, z) * .6f, z);
                var dir = new Vector3(Mathf.Sign(x) * U(.2f, .8f), U(-.5f, .1f), U(.4f, 1)).normalized;
                float r = U(.018f, .04f) * s, len = U(.35f, .8f) * s;
                roots.Frustum(at, Quaternion.FromToRotation(Vector3.up, dir), r, r * .35f, len, 4, 1, BurrowRoot);
                var bend = (dir + Vector3.down * .9f).normalized;
                roots.Frustum(at + dir * len * .95f, Quaternion.FromToRotation(Vector3.up, bend), r * .4f, r * .1f, len * .5f, 3, 1, BurrowRoot * .95f);
            }

            // ---- grass on the old bank (never on the fresh spoil or in the notch)
            // the vegetation pass's own grass and sedge models, as the meadow around grows them
            var plants = new[] { AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Primal/Resources/Vegetation/Seeding Meadow Grass.fbx"),
                                 AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Primal/Resources/Vegetation/Seeding Meadow Grass.fbx") };
            var meadow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Primal/Resources/Vegetation/Meadow Grass.mat"); // as GrasslandFeatures.TallGrass dresses it
            var grassParent = new GameObject("Grass").transform; grassParent.SetParent(go.transform, false);
            for (int k = 0, count = 4 + rng.Next(4); k < count; k++)
            {
                float a = U(0, Mathf.PI * 2), d = U(.6f, 1.25f); float x = Mathf.Cos(a) * d * BurrowBankHalfWidth * s, z = Mathf.Sin(a) * d * BurrowBankDepth * s - .3f * s;
                if (z > -.1f * s && Mathf.Abs(x) < .7f * s) continue; // not on the spoil or in the mouth
                var plant = plants[rng.NextDouble() < .75 ? 0 : 1]; if (!plant) continue;
                var tuft = (GameObject)PrefabUtility.InstantiatePrefab(plant, grassParent);
                tuft.transform.localPosition = new Vector3(x, Local(W(x, z)) + Mathf.Max(0, Height(x, z)) - .04f, z);
                tuft.transform.rotation = Quaternion.Euler(0, U(0, 360), 0); tuft.transform.localScale *= U(.7f, 1.05f);
                foreach (var c in tuft.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                foreach (var r in tuft.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = meadow;
            }

            string name = "Burrow " + mark.seed;
            var soilMesh = SaveFittedMesh(name + " soil", soil.ToMesh("Burrow soil"));
            BurrowPart(go.transform, "Soil", soilMesh, soilMat, true);
            BurrowPart(go.transform, "Roots", SaveFittedMesh(name + " roots", roots.ToMesh("Burrow roots")), barkMat, false);
            return go;
        }

        static void BurrowPart(Transform parent, string name, Mesh mesh, Material material, bool solid)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = part.GetComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (solid) part.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
    }
}

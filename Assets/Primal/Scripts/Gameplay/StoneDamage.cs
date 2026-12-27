using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Dents a private copy of the rock inward where each blow lands and paints cracks round it (PS1 Lit, _Crack*).
    /// Shared scatter prototypes and materials stay untouched.
    /// </summary>
    public sealed class StoneDamage : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) => rest += by;

        const int MaxCracks = 4; // crack sites; later blows nearby lengthen one instead of laying another over it
        // the rock texture runs 64 texels to a mesh unit, and the cracks are drawn on the same grid
        const float RockTexels = 64, CrackReach = 1;
        Vector3 rest, kick;
        float kicked;
        Mesh original, chipped;
        MeshFilter filter;
        MeshCollider solid;
        Renderer look;
        MaterialPropertyBlock block;
        readonly Vector4[] crackAt = new Vector4[MaxCracks], crackNormal = new Vector4[MaxCracks];
        readonly int[] siteHits = new int[MaxCracks];
        int dents, sites;
        static Texture2D crackTexture;

        /// <summary>Where a blow from <paramref name="from"/> aimed at <paramref name="point"/> meets the rock's surface.</summary>
        public static Vector3 Surface(GameObject rock, Vector3 from, Vector3 point)
        {
            var bounds = rock.GetComponent<Renderer>().bounds;
            var aim = point - bounds.center;
            // no point, or one on the rock's axis (a near miss): the side facing the striker
            if (point == default || new Vector2(aim.x, aim.z).sqrMagnitude < .04f) aim = from + Vector3.up - bounds.center;
            aim.Normalize();
            var solid = rock.GetComponent<Collider>();
            return solid && solid.Raycast(new Ray(bounds.center + aim * 20, -aim), out var hit, 20) ? hit.point
                : bounds.center + Vector3.Scale(aim, bounds.extents);
        }

        /// <summary>Brings the rock to <paramref name="hits"/> of <paramref name="total"/> blows, the newest at <paramref name="at"/> (world).</summary>
        public void Apply(int hits, int total, Vector3 at = default)
        {
            if (!filter)
            {
                filter = GetComponent<MeshFilter>(); solid = GetComponent<MeshCollider>(); look = GetComponent<Renderer>();
                original = filter.sharedMesh; block = new MaterialPropertyBlock(); rest = transform.position;
            }
            if (hits <= 0)
            {
                dents = sites = 0; look.SetPropertyBlock(null); kicked = 0; transform.position = rest;
                filter.sharedMesh = original;
                if (solid) solid.sharedMesh = original;
                if (chipped) Destroy(chipped);
                chipped = null;
                return;
            }
            if (dents >= hits) return;
            if (!chipped) chipped = Subdivide(Subdivide(original)); // the 32 faces are too coarse to dent locally

            var vertices = chipped.vertices; var colors = chipped.colors;
            var b = original.bounds; var e = b.extents;
            float size = Mathf.Min(e.x, e.y, e.z);
            while (dents < hits)
            {
                // blows nobody saw (a chunk streaming back in) are spread round the rock
                var local = at != default && hits - dents <= 2 ? transform.InverseTransformPoint(at) // a stone axe blow counts twice
                    : b.center + Vector3.Scale(Quaternion.Euler(0, dents * 137.5f, 0) * new Vector3(.92f, .35f, 0), e);
                var d = local - b.center;
                var normal = new Vector3(d.x / (e.x * e.x), d.y / (e.y * e.y), d.z / (e.z * e.z)).normalized;
                float radius = size * .75f, depth = size * Mathf.Clamp(.7f / total, .015f, .06f); // tougher rock, shallower bite
                for (int i = 0; i < vertices.Length; i++)
                {
                    float k = 1 - Vector3.Distance(vertices[i], local) / radius;
                    if (k <= 0) continue;
                    // position-based jag keeps the duplicated vertices of faceted seams together
                    float jag = .7f + .6f * Mathf.PerlinNoise(vertices[i].x * 7.3f + dents, vertices[i].z * 6.1f + vertices[i].y * 4.7f);
                    var moved = vertices[i] - normal * (depth * Mathf.Sqrt(k) * jag);
                    var core = b.center + (vertices[i] - b.center) * .45f; // never punched through to the far side
                    vertices[i] = Vector3.Dot(moved - core, normal) < 0 ? core : moved;
                    if (i < colors.Length) colors[i] = Color.Lerp(colors[i], new Color(1, .96f, .9f, colors[i].a), k * .15f); // fresh pale stone
                }
                // lengthen the crack already there; open a new one only well clear of the others
                int near = -1; float gap = float.MaxValue;
                for (int s = 0; s < sites; s++)
                {
                    float away = Vector3.Distance(local, crackAt[s]);
                    if (away < gap) { gap = away; near = s; }
                }
                if (near < 0 || gap > size * 1.8f && sites < MaxCracks) near = Open(local, normal, size);
                siteHits[near]++;
                dents++;
            }
            // close to breaking, the splits show up round the sides too
            while (sites < 3 && hits >= total * .7f)
            {
                var turned = Quaternion.Euler(0, sites == 1 ? 100 : -100, 0);
                Open(b.center + turned * ((Vector3)crackAt[0] - b.center), turned * (Vector3)crackNormal[0], size);
            }
            // how far every crack has run: small at first, extensive only as the rock is about to give
            float severity = Mathf.Lerp(.14f, 1, Mathf.Pow(hits / (float)total, 1.6f));
            for (int s = 0; s < sites; s++) // a struck spot follows its own blows; every site spreads late on
                crackNormal[s].w = Mathf.Max(Mathf.Min(severity, siteHits[s] > 0 ? .08f + siteHits[s] * .08f : 0), severity - .3f);
            chipped.vertices = vertices; chipped.colors = colors;
            chipped.RecalculateNormals(); chipped.RecalculateBounds();
            filter.sharedMesh = chipped;
            if (solid) { solid.sharedMesh = null; solid.sharedMesh = chipped; }

            block.SetTexture("_CrackTex", CrackTexture());
            block.SetFloat("_CrackCount", sites);
            block.SetVectorArray("_CrackAt", crackAt); block.SetVectorArray("_CrackN", crackNormal);
            look.SetPropertyBlock(block);
        }

        /// <summary>The stone jars away from a blow at <paramref name="at"/> and settles back.</summary>
        public void Jolt(Vector3 at)
        {
            var away = rest - at; away.y = 0;
            kick = away.normalized * .06f; kicked = 1;
        }

        void Update()
        {
            if (kicked <= 0) return;
            kicked = Mathf.Max(0, kicked - Time.deltaTime * 4);
            transform.position = rest + kick * (kicked * Mathf.Cos(kicked * 20));
        }

        internal static IEnumerator PlayerDebris(Vector3 at, float size, CampsiteEnvironment environment, Transform parent)
        {
            // Use the same fragments and bounce as the stone harvest, starting with a hand-sized stone.
            var stone = new GameObject("Petrification debris source", typeof(MeshFilter), typeof(MeshRenderer));
            stone.transform.SetPositionAndRotation(at, Quaternion.identity);
            stone.transform.localScale = Vector3.one * (size * .55f);
            var mesh = ItemModels.Build(ItemId.Stone, new System.Random(18));
            stone.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = stone.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ItemModels.HeldMaterial(ItemId.Stone);
            renderer.enabled = false;
            var fragments = Shatter(stone, parent, environment);
            try
            {
                bool moving = fragments.MoveNext();
                Destroy(stone);
                Destroy(mesh);
                while (moving)
                {
                    yield return fragments.Current;
                    moving = fragments.MoveNext();
                }
            }
            finally
            {
                if (stone) Destroy(stone);
                if (mesh) Destroy(mesh);
                (fragments as System.IDisposable)?.Dispose();
            }
        }

        /// <summary>The spent boulder comes apart into wedges that tumble, lie a moment and sink into the ground.</summary>
        /// <param name="floor">Height of the floor where that is not the land's surface: in a cave.</param>
        /// <param name="inside">What the broken faces show, for a rock whose own texture does not tile. The picture covers 5 m, as on cave walls.</param>
        public static IEnumerator Shatter(GameObject rock, Transform parent, CampsiteEnvironment environment, float? floor = null, Material inside = null)
        {
            const int count = 9;
            var mesh = rock.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices; var uv = mesh.uv; var c = mesh.colors; var t = mesh.triangles;
            var material = rock.GetComponent<Renderer>().sharedMaterial;
            var b = mesh.bounds; var space = rock.transform;
            var seeds = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float y = 1 - 2 * (i + .5f) / count, a = i * 2.4f, ring = Mathf.Sqrt(1 - y * y);
                seeds[i] = b.center + Vector3.Scale(new Vector3(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring), b.extents);
            }
            var groups = new List<int>[count];
            for (int i = 0; i < count; i++) groups[i] = new List<int>();
            for (int i = 0; i < t.Length; i += 3)
            {
                var mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3;
                int best = 0;
                for (int k = 1; k < count; k++) if ((mid - seeds[k]).sqrMagnitude < (mid - seeds[best]).sqrMagnitude) best = k;
                groups[best].Add(i);
            }

            var shards = new List<Transform>(); var velocity = new List<Vector3>(); var spin = new List<Vector3>(); var lift = new List<float>();
            var heart = space.TransformPoint(b.center);
            var fresh = new Color(1, .96f, .9f, 1); // the broken faces are paler than the weathered skin
            foreach (var group in groups)
            {
                if (group.Count == 0) continue;
                var middle = Vector3.zero;
                foreach (int i in group) middle += (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3;
                var pivot = Vector3.Lerp(middle / group.Count, b.center, .35f);
                var at = space.TransformPoint(pivot);
                var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var colors = new List<Color>();
                var skin = new List<int>(); var broken = inside ? new List<int>() : skin;
                void Add(Vector3 p, Vector2 map, Color colour) { verts.Add(space.TransformPoint(p) - at); uvs.Add(map); colors.Add(colour); }
                void Face(int i, int j, int k)
                {
                    foreach (int n in new[] { i, j, k }) { skin.Add(verts.Count); Add(v[n], n < uv.Length ? uv[n] : Vector2.zero, n < c.Length ? c[n] : Color.white); }
                }
                void Wall(int i, int j)
                {
                    foreach (var p in new[] { v[i], v[j], b.center }) { broken.Add(verts.Count); Add(p, new Vector2(p.x + p.z, p.y) * (inside ? .2f : 1), fresh); }
                }
                foreach (int i in group)
                {
                    Face(t[i], t[i + 1], t[i + 2]);
                    Wall(t[i + 1], t[i]); Wall(t[i + 2], t[i + 1]); Wall(t[i], t[i + 2]);
                }
                var piece = new Mesh { name = "Stone shard" };
                piece.SetVertices(verts); piece.SetUVs(0, uvs); piece.SetColors(colors); piece.subMeshCount = inside ? 2 : 1; piece.SetTriangles(skin, 0); if (inside) piece.SetTriangles(broken, 1);
                piece.RecalculateNormals(); piece.RecalculateBounds();
                var go = new GameObject("Stone shard", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false); go.transform.position = at;
                go.GetComponent<MeshFilter>().sharedMesh = piece; go.GetComponent<MeshRenderer>().sharedMaterials = inside ? new[] { material, inside } : new[] { material };
                shards.Add(go.transform);
                var away = (at - heart).normalized;
                velocity.Add(away * Random.Range(2.2f, 4.2f) + Vector3.up * Random.Range(1.5f, 3.5f));
                spin.Add(Vector3.Cross(Vector3.up, away) * Random.Range(90f, 260f));
                lift.Add(Mathf.Min(piece.bounds.extents.x, piece.bounds.extents.y, piece.bounds.extents.z));
            }

            const float lie = 3.5f, sink = 1.2f;
            for (float age = 0; age < lie + sink; age += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                for (int i = 0; i < shards.Count; i++)
                {
                    var shard = shards[i];
                    if (!shard) continue;
                    if (age > lie) { shard.position += Vector3.down * dt * .6f; continue; }
                    velocity[i] += Physics.gravity * dt;
                    var p = shard.position + velocity[i] * dt;
                    float low = (floor ?? environment.GroundHeight(p.x, p.z)) + lift[i];
                    if (p.y < low)
                    {
                        p.y = low;
                        var bounce = velocity[i]; velocity[i] = new Vector3(bounce.x * .55f, -bounce.y * .25f, bounce.z * .55f);
                        spin[i] *= .5f;
                    }
                    shard.position = p;
                    shard.Rotate(spin[i] * dt, Space.World);
                }
                yield return null;
            }
            foreach (var shard in shards)
                if (shard) { Destroy(shard.GetComponent<MeshFilter>().sharedMesh); Destroy(shard.gameObject); }
        }

        int Open(Vector3 at, Vector3 normal, float size)
        {
            siteHits[sites] = 0;
            crackAt[sites] = new Vector4(at.x, at.y, at.z, CrackReach);
            crackNormal[sites] = normal;
            return sites++;
        }

        /// <summary>Splits every triangle in four; faces stay unshared, so the facets stay flat.</summary>
        static Mesh Subdivide(Mesh source)
        {
            var v = source.vertices; var uv = source.uv; var c = source.colors; var t = source.triangles;
            var verts = new List<Vector3>(t.Length * 4); var uvs = new List<Vector2>(t.Length * 4); var cols = new List<Color>(t.Length * 4);
            void Corner(int a, int b)
            {
                verts.Add((v[a] + v[b]) * .5f);
                uvs.Add(uv.Length == v.Length ? (uv[a] + uv[b]) * .5f : Vector2.zero);
                cols.Add(c.Length == v.Length ? (c[a] + c[b]) * .5f : Color.white);
            }
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = t[i], b = t[i + 1], d = t[i + 2];
                Corner(a, a); Corner(a, b); Corner(d, a);
                Corner(a, b); Corner(b, b); Corner(b, d);
                Corner(d, a); Corner(b, d); Corner(d, d);
                Corner(a, b); Corner(b, d); Corner(d, a);
            }
            var tris = new int[verts.Count];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            var mesh = new Mesh { name = "Chipped stone" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (source.name == "Chipped stone") Destroy(source); // the intermediate pass
            return mesh;
        }

        /// <summary>
        /// Jagged, branching fissures running out from the middle. Alpha marks a crack pixel; red is the severity at which
        /// it opens, so one texture lengthens and then branches as the damage grows.
        /// </summary>
        internal static Texture2D CrackTexture()
        {
            if (crackTexture) return crackTexture;
            const int size = (int)(CrackReach * 2 * RockTexels); var px = new Color32[size * size]; var rng = new System.Random(5);
            float R() => (float)rng.NextDouble();
            void Dot(int x, int y, float opens)
            {
                byte at = (byte)(255 * Mathf.Clamp01(opens)); int i = y * size + x;
                if (x < size && (px[i].a == 0 || at < px[i].r)) px[i] = new Color32(at, 0, 0, 255);
            }
            void Line(Vector2 p, float angle, int length, float opens, bool trunk)
            {
                for (int i = 0; i < length; i++)
                {
                    if (i % 5 == 0) angle += (R() - .5f) * 1.3f;
                    p += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
                    if (x < 0 || y < 0 || x >= size || y >= size) return;
                    float when = opens + i / 68f;
                    Dot(x, y, when);
                    if (trunk && i < length / 2) Dot(x + 1, y, when + .15f); // widens near the blow as it worsens
                    if (trunk && (i == length / 3 || i == length * 2 / 3))
                        Line(p, angle + (R() < .5f ? .9f : -.9f), length / 3, when + .3f, false);
                }
            }
            // three short splits first; the other three join once the stone is well hurt
            for (int n = 0; n < 6; n++) Line(Vector2.one * (size / 2), n * 2.094f + (n / 3) * 1.047f + (R() - .5f) * .6f, 40 + rng.Next(20), n < 3 ? 0 : .45f, true);
            crackTexture = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = "Stone cracks", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            crackTexture.SetPixels32(px); crackTexture.Apply(false, true);
            return crackTexture;
        }

        void OnDestroy() { if (chipped) Destroy(chipped); }
    }
}

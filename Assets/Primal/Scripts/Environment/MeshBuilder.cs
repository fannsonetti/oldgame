using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal
{
    /// <summary>Accumulates flat-shaded low-poly geometry. One builder per material, baked into one mesh.</summary>
    public class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> c = new List<Color>();
        readonly List<int> t = new List<int>();

        public int VertexCount => v.Count;

        /// <summary>Triangle with its own vertices (faceted). Colours are sRGB; alpha = wind sway weight.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 d, Vector2 ua, Vector2 ub, Vector2 ud, Color ca, Color cb, Color cd)
        {
            var nr = Vector3.Cross(b - a, d - a).normalized;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(d);
            n.Add(nr); n.Add(nr); n.Add(nr);
            uv.Add(ua); uv.Add(ub); uv.Add(ud);
            c.Add(Lin(ca)); c.Add(Lin(cb)); c.Add(Lin(cd));
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Color ca, Color cb, Color c2, Color cd)
        {
            Tri(a, b, cc, ua, ub, uc, ca, cb, c2);
            Tri(a, cc, d, ua, uc, ud, ca, c2, cd);
        }

        /// <summary>Smooth-normal vertex for grids (terrain). Returns index.</summary>
        public int Vert(Vector3 p, Vector3 normal, Vector2 tex, Color col)
        {
            v.Add(p); n.Add(normal); uv.Add(tex); c.Add(Lin(col));
            return v.Count - 1;
        }

        public void Index(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }

        /// <summary>Open cone/frustum around an axis. r0 at y0, r1 at y1 (r1 = 0 → cone).</summary>
        public void Frustum(Vector3 basePos, Quaternion rot, float r0, float r1, float h, int sides, float uvScale, Color col, float sway0 = 0, float sway1 = 0, float twist = 0)
        {
            var c0 = new Color(col.r, col.g, col.b, sway0);
            var c1 = new Color(col.r * 1.15f, col.g * 1.15f, col.b * 1.15f, sway1);
            for (int s = 0; s < sides; s++)
            {
                float a0 = (s + twist) / sides * Mathf.PI * 2, a1 = (s + 1 + twist) / sides * Mathf.PI * 2;
                Vector3 p00 = basePos + rot * new Vector3(Mathf.Cos(a0) * r0, 0, Mathf.Sin(a0) * r0);
                Vector3 p01 = basePos + rot * new Vector3(Mathf.Cos(a1) * r0, 0, Mathf.Sin(a1) * r0);
                Vector3 p10 = basePos + rot * new Vector3(Mathf.Cos(a0) * r1, h, Mathf.Sin(a0) * r1);
                Vector3 p11 = basePos + rot * new Vector3(Mathf.Cos(a1) * r1, h, Mathf.Sin(a1) * r1);
                float u0 = (float)s / sides * uvScale, u1 = (float)(s + 1) / sides * uvScale;
                if (r1 <= 0.0001f) Tri(p00, p10, p01, new Vector2(u0, 0), new Vector2((u0 + u1) / 2, h), new Vector2(u1, 0), c0, c1, c0);
                else Quad(p00, p10, p11, p01, new Vector2(u0, 0), new Vector2(u0, h), new Vector2(u1, h), new Vector2(u1, 0), c0, c1, c1, c0);
            }
        }

        /// <summary>Lumpy low-poly blob (octahedron subdivided once, jittered).</summary>
        public void Blob(Vector3 center, Vector3 size, System.Random rng, Color col, float jitter = 0.25f, float sway = 0)
        {
            var dirs = new List<Vector3>
            {
                Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
            };
            int[] faces = { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };
            var cache = new Dictionary<long, int>();
            var tris = new List<int>();
            for (int f = 0; f < faces.Length; f += 3)
            {
                int a = faces[f], b = faces[f + 1], d = faces[f + 2];
                int ab = Mid(dirs, cache, a, b), bd = Mid(dirs, cache, b, d), da = Mid(dirs, cache, d, a);
                tris.AddRange(new[] { a, ab, da, ab, b, bd, da, bd, d, ab, bd, da });
            }
            var pts = new Vector3[dirs.Count];
            for (int i = 0; i < dirs.Count; i++)
            {
                float k = 1 + ((float)rng.NextDouble() * 2 - 1) * jitter;
                pts[i] = center + Vector3.Scale(dirs[i] * k, size);
            }
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = pts[tris[i]], b = pts[tris[i + 1]], d = pts[tris[i + 2]];
                float shade = 0.85f + 0.3f * (float)rng.NextDouble();
                var cc = new Color(col.r * shade, col.g * shade, col.b * shade, sway);
                Tri(a, b, d, new Vector2(a.x + a.z, a.y), new Vector2(b.x + b.z, b.y), new Vector2(d.x + d.z, d.y), cc, cc, cc);
            }
        }

        static int Mid(List<Vector3> dirs, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out var i)) return i;
            dirs.Add(((dirs[a] + dirs[b]) * 0.5f).normalized);
            return cache[key] = dirs.Count - 1;
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>One mesh with a submesh for each part, in order, even an empty one, so the materials always line up with them
        /// (Mesh.CombineMeshes leaves an empty mesh out and shifts the parts after it onto the wrong material).</summary>
        public static Mesh Join(string name, params MeshBuilder[] parts)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>();
            foreach (var p in parts) { v.AddRange(p.v); n.AddRange(p.n); uv.AddRange(p.uv); c.AddRange(p.c); }
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.subMeshCount = parts.Length;
            int start = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                var t = new List<int>(parts[i].t.Count); foreach (int k in parts[i].t) t.Add(k + start);
                m.SetTriangles(t, i); start += parts[i].v.Count;
            }
            m.RecalculateBounds();
            return m;
        }

        // Mesh colours are not colour-space converted by Unity, so convert here and author in sRGB.
        static Color Lin(Color col) => QualitySettings.activeColorSpace == ColorSpace.Linear
            ? new Color(Mathf.GammaToLinearSpace(col.r), Mathf.GammaToLinearSpace(col.g), Mathf.GammaToLinearSpace(col.b), col.a)
            : col;
    }
}

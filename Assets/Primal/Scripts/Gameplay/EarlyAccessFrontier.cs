using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// The Early Access frontier: a see-through wall of painted ochre hatching and banners traced along the edge of the developed biomes
    /// (WorldRegions.Developed), and a notice when the local player walks out of them. It is a disclaimer, not a limit:
    /// no collider, no damage, nothing slows the player. The wall only appears up close (Primal/Frontier Wall fades it by distance).
    /// </summary>
    public sealed class EarlyAccessFrontier : MonoBehaviour
    {
        public const string Notice = "PRIMAL is currently in Early Access. The world beyond this point is still under development.";
        const float Below = 25, Above = 320; // metres under and over the ground: nobody on foot sees over it
        PlayerMotor motor; GameObject wall; Text label; CanvasGroup fade;
        bool inside = true; float shownAt = -100, nextCheck;

        public void Bind(LocalPlayerInput input)
        {
            motor = input.GetComponent<PlayerMotor>();
            label = UIFactory.Label(transform, Notice, Theme.Sans, 30, Theme.Text, TextAnchor.MiddleCenter);
            var r = label.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = new Vector2(0, 120); r.sizeDelta = new Vector2(900, 110);
            label.raycastTarget = false; label.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .9f);
            fade = label.gameObject.AddComponent<CanvasGroup>(); fade.alpha = 0; fade.blocksRaycasts = false;
            StartCoroutine(Build());
        }

        System.Collections.IEnumerator Build()
        {
            while (!Terrain.activeTerrain) yield return null;
            if (!World.Current.Frontier) { enabled = false; yield break; } // a generated world is open to its edges
            var terrain = Terrain.activeTerrain;
            if (WorldRegions.Map == null) { Debug.LogWarning("[Primal] Resources/World/Regions.bytes is missing: no Early Access frontier."); yield break; }
            var material = Resources.Load<Material>("FrontierWall");
            if (!material) { Debug.LogWarning("[Primal] Resources/FrontierWall.mat is missing: no frontier wall."); yield break; }
            wall = new GameObject("Early Access Frontier", typeof(MeshFilter), typeof(MeshRenderer));
            wall.GetComponent<MeshFilter>().sharedMesh = Trace(terrain);
            var renderer = wall.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (motor) inside = !Outside(terrain, motor.transform.position, inside);
        }

        void Update()
        {
            var terrain = Terrain.activeTerrain;
            if (motor && terrain && Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + .2f;
                bool outside = Outside(terrain, motor.transform.position, !inside);
                if (outside && inside) shownAt = Time.unscaledTime; // only on the way out, from developed into undeveloped land
                inside = !outside;
            }
            // fade in over a second, hold, fade out over two
            float t = Time.unscaledTime - shownAt;
            fade.alpha = t < 1 ? Mathf.SmoothStep(0, 1, t) : t < 6 ? 1 : 1 - Mathf.SmoothStep(0, 1, (t - 6) / 2);
        }

        /// <summary>Whether a position lies in undeveloped land. The sea belongs to neither side, so swimming keeps the last answer.</summary>
        static bool Outside(Terrain terrain, Vector3 at, bool previous)
        {
            int r = WorldRegions.At(terrain, at);
            return r == WorldRegions.Sea ? previous : !WorldRegions.IsDeveloped(r);
        }

        /// <summary>
        /// The wall follows the developed land's edge: marching squares over the smoothed developed mask, chained into strips.
        /// Stretches where the outside is sea are left open, since the coast is no frontier.
        /// </summary>
        static Mesh Trace(Terrain terrain)
        {
            const int N = WorldRegions.Res; var regions = WorldRegions.Map; var data = terrain.terrainData;
            var field = new float[N * N];
            for (int k = 0; k < field.Length; k++) field[k] = WorldRegions.IsDeveloped(regions[k]) ? 1 : 0;
            Blur(field, N, 2); Blur(field, N, 2); // rounds off the grid's stair steps
            float cell = data.size.x / N; var origin = terrain.transform.position;

            // segments between points on cell edges; an edge point is keyed by its edge, so neighbouring squares share it exactly
            var points = new Dictionary<long, Vector2>(); var links = new Dictionary<long, List<long>>();
            long Edge(int i0, int j0, int i1, int j1)
            {
                long a = (long)j0 * N + i0, b = (long)j1 * N + i1; if (a > b) (a, b) = (b, a);
                long key = a * N * N + b;
                if (!points.ContainsKey(key))
                {
                    float f0 = field[a], f1 = field[b], t = Mathf.Clamp01((.5f - f0) / (f1 - f0));
                    points[key] = Vector2.Lerp(new Vector2(a % N, a / N), new Vector2(b % N, b / N), t);
                }
                return key;
            }
            void Link(long a, long b)
            {
                // the outer side of the edge: sea there means coast, not frontier
                var mid = (points[a] + points[b]) / 2; var along = points[b] - points[a]; var normal = new Vector2(-along.y, along.x).normalized;
                var probe = mid + normal * 2.5f; var other = mid - normal * 2.5f;
                if (Sample(field, N, probe) > Sample(field, N, other)) probe = other;
                int pi = Mathf.Clamp(Mathf.RoundToInt(probe.x), 0, N - 1), pj = Mathf.Clamp(Mathf.RoundToInt(probe.y), 0, N - 1);
                if (regions[pj * N + pi] == WorldRegions.Sea) return;
                if (!links.TryGetValue(a, out var la)) links[a] = la = new List<long>(2); la.Add(b);
                if (!links.TryGetValue(b, out var lb)) links[b] = lb = new List<long>(2); lb.Add(a);
            }
            for (int j = 0; j < N - 1; j++)
            for (int i = 0; i < N - 1; i++)
            {
                int k = j * N + i;
                int code = (field[k] > .5f ? 1 : 0) | (field[k + 1] > .5f ? 2 : 0) | (field[k + N + 1] > .5f ? 4 : 0) | (field[k + N] > .5f ? 8 : 0);
                if (code == 0 || code == 15) continue;
                long bottom = 0, right = 0, top = 0, left = 0;
                bool B = (code & 1) != (code >> 1 & 1), R = (code >> 1 & 1) != (code >> 2 & 1), T = (code >> 2 & 1) != (code >> 3 & 1), L = (code >> 3 & 1) != (code & 1);
                if (B) bottom = Edge(i, j, i + 1, j); if (R) right = Edge(i + 1, j, i + 1, j + 1); if (T) top = Edge(i, j + 1, i + 1, j + 1); if (L) left = Edge(i, j, i, j + 1);
                if (code == 5 || code == 10) { if (code == 5) { Link(bottom, right); Link(top, left); } else { Link(bottom, left); Link(top, right); } continue; } // saddles
                var ends = new List<long>(2); if (B) ends.Add(bottom); if (R) ends.Add(right); if (T) ends.Add(top); if (L) ends.Add(left);
                Link(ends[0], ends[1]);
            }

            // walk the links into strips and stand a wall on each
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>(); var used = new HashSet<long>();
            foreach (var start in links.Keys)
            {
                if (used.Contains(start)) continue;
                // begin at a loose end when the strip has one, so open strips are walked whole
                long head = start, from = -1;
                for (int guard = 0; guard < 100000; guard++)
                {
                    var l = links[head]; if (l.Count != 2) break;
                    long next = l[0] == from ? l[1] : l[0]; if (next == start) break; from = head; head = next;
                }
                var strip = new List<long>(); long at = head; from = -1;
                while (true)
                {
                    strip.Add(at); used.Add(at);
                    long next = -1; foreach (var n in links[at]) if (n != from && !used.Contains(n)) { next = n; break; }
                    if (next < 0) { foreach (var n in links[at]) if (n == head && strip.Count > 2) strip.Add(head); break; } // close loops
                    from = at; at = next;
                }
                if (strip.Count < 2) continue;
                float run = 0; Vector3 last = Vector3.zero;
                for (int s = 0; s < strip.Count; s++)
                {
                    var p = points[strip[s]];
                    var world = new Vector3(origin.x + (p.x + .5f) * cell, 0, origin.z + (p.y + .5f) * cell);
                    world.y = terrain.SampleHeight(world) + origin.y;
                    if (s > 0) run += Vector2.Distance(new Vector2(world.x, world.z), new Vector2(last.x, last.z));
                    last = world;
                    int v = verts.Count;
                    verts.Add(world + Vector3.down * Below); uvs.Add(new Vector2(run, -Below));
                    verts.Add(world + Vector3.up * Above); uvs.Add(new Vector2(run, Above));
                    if (s > 0) { tris.Add(v - 2); tris.Add(v - 1); tris.Add(v + 1); tris.Add(v - 2); tris.Add(v + 1); tris.Add(v); }
                }
            }
            var mesh = new Mesh { name = "Frontier wall", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }

        static float Sample(float[] f, int n, Vector2 p)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(p.x), 0, n - 1), j = Mathf.Clamp(Mathf.RoundToInt(p.y), 0, n - 1);
            return f[j * n + i];
        }

        static void Blur(float[] f, int n, int r)
        {
            var t = new float[f.Length];
            for (int j = 0; j < n; j++) { float s = 0; for (int i = -r; i <= r; i++) s += f[j * n + Mathf.Clamp(i, 0, n - 1)]; for (int i = 0; i < n; i++) { t[j * n + i] = s / (2 * r + 1); s += f[j * n + Mathf.Min(i + r + 1, n - 1)] - f[j * n + Mathf.Max(i - r, 0)]; } }
            for (int i = 0; i < n; i++) { float s = 0; for (int j = -r; j <= r; j++) s += t[Mathf.Clamp(j, 0, n - 1) * n + i]; for (int j = 0; j < n; j++) { f[j * n + i] = s / (2 * r + 1); s += t[Mathf.Min(j + r + 1, n - 1) * n + i] - t[Mathf.Max(j - r, 0) * n + i]; } }
        }

        void OnDestroy() { if (wall) { Destroy(wall.GetComponent<MeshFilter>().sharedMesh); Destroy(wall); } }
    }
}

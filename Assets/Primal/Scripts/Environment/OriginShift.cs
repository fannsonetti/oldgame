using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal
{
    /// <summary>
    /// A component that remembers world positions from one frame to the next: where a projectile flies from, the last samples of a swing,
    /// where a foot is planted. When a planet moves its origin, everything in the scene jumps by a whole amount, and this moves what it
    /// remembers by the same amount, so nothing streaks, sweeps or snaps back across the jump.
    /// </summary>
    public interface IOriginShift
    {
        void OriginMoved(Vector3 by);
    }

    /// <summary>
    /// Moves a whole scene when a planet moves its origin. The handcrafted map never calls it. Rare (once in about a kilometre of travel), so
    /// it simply walks every root.
    /// </summary>
    public static class OriginShift
    {
        static readonly List<GameObject> roots = new List<GameObject>(), buffer = new List<GameObject>();
        static ParticleSystem.Particle[] particles = new ParticleSystem.Particle[256];
        static Vector3[] points = new Vector3[64];

        /// <summary>
        /// Moves every root of the loaded scenes by <paramref name="by"/>, except <paramref name="untouched"/> (left alone and not told) and
        /// <paramref name="carried"/> (moved already by their owner, but told). Then moves what draws in world space: particles, trails and lines.
        /// Last, tells every <see cref="IOriginShift"/>.
        /// </summary>
        public static void Apply(Vector3 by, ICollection<Transform> carried, Transform untouched)
        {
            roots.Clear();
            for (int s = 0; s < SceneManager.sceneCount; s++) { var scene = SceneManager.GetSceneAt(s); if (!scene.isLoaded) continue; scene.GetRootGameObjects(buffer); roots.AddRange(buffer); }
            foreach (var root in roots) if (root && root.transform != untouched && !carried.Contains(root.transform)) root.transform.position += by;
            Physics.SyncTransforms();
            foreach (var root in roots)
            {
                if (!root || root.transform == untouched) continue;
                foreach (var system in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (system.main.simulationSpace != ParticleSystemSimulationSpace.World || system.particleCount == 0) continue;
                    if (particles.Length < system.particleCount) particles = new ParticleSystem.Particle[system.particleCount];
                    int n = system.GetParticles(particles); for (int i = 0; i < n; i++) particles[i].position += by; system.SetParticles(particles, n);
                }
                foreach (var trail in root.GetComponentsInChildren<TrailRenderer>(true)) { int n = Points(trail.positionCount); trail.GetPositions(points); Add(n, by); trail.SetPositions(Slice(n)); }
                foreach (var line in root.GetComponentsInChildren<LineRenderer>(true)) { if (!line.useWorldSpace) continue; int n = Points(line.positionCount); line.GetPositions(points); Add(n, by); line.SetPositions(Slice(n)); }
                foreach (var heard in root.GetComponentsInChildren<IOriginShift>(true)) heard.OriginMoved(by);
            }
        }

        static int Points(int n) { if (points.Length < n) points = new Vector3[n]; return n; }
        static void Add(int n, Vector3 by) { for (int i = 0; i < n; i++) points[i] += by; }
        static Vector3[] Slice(int n) { if (points.Length == n) return points; var exact = new Vector3[n]; System.Array.Copy(points, exact, n); return exact; }
    }
}

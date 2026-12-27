using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Primal.Planet;
using Primal.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal.Caves.EditorTools
{
    /// <summary>
    /// Walks a character controller of the player's size into the caves of a planet and out again, over the real terrain
    /// with its holes, in a physics scene of its own. Also drops rays all over the mouth to find places to fall through.
    /// The report goes to Logs/cave_mouth_walk.txt.
    /// </summary>
    public static class CaveMouthWalk
    {
        const float Stride = 0.08f, Pull = 0.1f;

        [MenuItem("PRIMAL/Caves/Walk Cave Mouths (planet 2)")]
        public static void Planet2() => Run(2, 16, int.MaxValue);

        /// <summary>Returns the number of problems. Searching goes on in the background, but this waits for it.</summary>
        public static int Run(int seed, int sizeKm2, int most)
        {
            var settings = WorldSettings.ProceduralPlanet();
            settings.sizeKm2 = sizeKm2;
            var ground = new PlanetGround(WorldGenerator.Build(seed, settings));
            var sites = new CaveSites(new PlanetCaveGround(ground), seed);
            var views = new CaveSiteView[sites.Cells];
            Parallel.For(0, sites.Cells, cell => { var site = sites.Find(cell); if (site != null) views[cell] = new CaveSiteView(site, ground); });

            var text = new StringBuilder();
            int walked = 0, bad = 0;
            foreach (var view in views)
            {
                if (view == null || walked >= most) continue;
                walked++;
                var problems = Walk(view, out string story);
                bad += problems.Count;
                text.AppendLine("cell " + view.Site.Cell + ": " + story + (problems.Count == 0 ? "ok" : string.Join(" | ", problems)));
            }
            text.AppendLine("planet " + seed + ": " + walked + " mouths, " + bad + " problems");
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/cave_mouth_walk.txt")), text.ToString());
            if (bad == 0) Debug.Log(text); else Debug.LogError(text);
            return bad;
        }

        static List<string> Walk(CaveSiteView view, out string story)
        {
            var problems = new List<string>();
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("Site");
                SceneManager.MoveGameObjectToScene(root, scene);
                view.Raise(root.transform, null, CaveStone.GreyStone);
                var physics = PhysicsSceneExtensions.GetPhysicsScene(scene);
                Physics.SyncTransforms();
                var site = view.Site;
                var layout = site.Cave.Layout;
                var room = layout.Modules[layout.EntranceModule];
                var e = room.Sockets[layout.EntranceSocket];
                CaveVec2 outward = CaveVec2.FromHeading(site.Facing), side = CaveVec2.FromHeading(site.Facing + 90.0);

                // Nothing to fall through, from 8 m before the mouth to 18 m behind it.
                int rays = 0, lost = 0;
                for (double t = -8; t <= 18; t += 0.13)
                    for (double u = -7; u <= 7; u += 0.13)
                    {
                        rays++;
                        var from = view.At(site.Mouth - outward * t + side * u, site.MouthHeight + 30);
                        if (!physics.Raycast(from, Vector3.down, out var hit, 60f) || hit.normal.y <= 0) lost++;
                    }
                if (lost > 0) problems.Add(lost + " of " + rays + " rays fell through");

                var body = new GameObject("Walker").AddComponent<CharacterController>();
                SceneManager.MoveGameObjectToScene(body.gameObject, scene);
                body.radius = 0.28f; body.height = 1.8f; body.center = Vector3.up * 0.92f; body.skinWidth = 0.025f; body.stepOffset = 0.32f; body.slopeLimit = 48f; body.minMoveDistance = 0f;
                double half = CaveSpec.WidthMetres(e.Width) * 0.5 - 0.6;
                int trips = 0;
                foreach (double lane in new[] { 0.0, -half, half })
                {
                    // Before the mouth, on the threshold, at the foot of the tunnel, and inside the first room.
                    Vector3 before = view.At(site.Mouth + outward * 5.0, site.MouthHeight), sill = view.At(site.Mouth + side * lane, site.MouthHeight);
                    Vector3 foot = view.InCave(e.Position + CaveVec2.FromHeading(e.Heading + 90.0) * lane, e.Floor), inside = view.InCave(e.Position - CaveVec2.FromHeading(e.Heading) * 1.2, e.Floor);
                    if (!physics.Raycast(before + Vector3.up * 20f, Vector3.down, out var ground, 40f)) { problems.Add("no ground before the mouth"); break; }
                    before = ground.point;
                    foreach (var way in new[] { new[] { before, sill, foot, inside }, new[] { inside, foot, sill, before } })
                        if (Follow(body, way, out var stuck)) trips++;
                        else problems.Add((way[0] == before ? "in" : "out") + " along " + lane.ToString("0.0") + " m stopped " + Vector3.Distance(stuck, way[way.Length - 1]).ToString("0.0") + " m short");
                }
                // The other way round it must fail: over the rocks beside the mouth nobody gets into the cave.
                Vector3 beside = view.At(site.Mouth + side * 7.0, site.MouthHeight);
                if (physics.Raycast(beside + Vector3.up * 20f, Vector3.down, out var there, 40f) && Follow(body, new[] { there.point, view.InCave(e.Position, e.Floor) }, out _)) problems.Add("the rocks let a walker through");
                story = site.Cave.Size.Name + ", " + trips + " walks, " + rays + " rays, ";
                return problems;
            }
            finally
            {
                view.Dispose();
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>Walks from the first place to the last. It must end near the last one's height.</summary>
        internal static bool Follow(CharacterController body, Vector3[] way, out Vector3 stuck, float height = 0.5f)
        {
            body.enabled = false;
            body.transform.position = way[0] + Vector3.up * 0.1f;
            body.enabled = true;
            foreach (var corner in way)
            {
                float best = float.MaxValue;
                for (int idle = 0; ;)
                {
                    var to = corner - body.transform.position;
                    to.y = 0f;
                    float left = to.magnitude;
                    if (left < 0.1f) break;
                    if (left < best - 0.005f) { best = left; idle = 0; }
                    else if (++idle > 25) { stuck = body.transform.position; return false; }
                    body.Move(to / left * Mathf.Min(Stride, left) + Vector3.down * Pull);
                }
            }
            stuck = body.transform.position;
            return Mathf.Abs(stuck.y - way[way.Length - 1].y) < height;
        }
    }
}

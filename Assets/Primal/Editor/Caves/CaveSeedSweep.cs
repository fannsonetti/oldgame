using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using NavMeshBuilder = UnityEngine.AI.NavMeshBuilder;

namespace Primal.Caves.EditorTools
{
    /// <summary>
    /// Cave checks for the editor. The sweep tests the layouts of many seeds. The fit check makes sure that the rock of a
    /// cave forms one closed surface. The walk test builds the rock's colliders in a physics scene of their own, sends a
    /// player-sized capsule through every opening, paths from the entrance to every module on a baked navigation mesh, and
    /// walks a character controller to every room and back. Reports go to Logs/.
    /// </summary>
    public static class CaveSeedSweep
    {
        // The player's CharacterController, from PrimalGameplayBuilder.
        const float Radius = 0.28f, Height = 1.8f, Step = 0.32f, Slope = 48f;
        /// <summary>One move of the walker, and the pull towards the floor that goes with it.</summary>
        const float Stride = 0.08f, Pull = 0.1f;

        [MenuItem("PRIMAL/Caves/Seed Sweep (500 per size)")]
        public static void Sweep500() => Sweep(1, 500);

        [MenuItem("PRIMAL/Caves/Walk Test (40 per size)")]
        public static void Walk40() => Walk(1, 40);

        static CaveSizeSettings[] Sizes => new[] { CaveSizeSettings.Small(), CaveSizeSettings.Medium(), CaveSizeSettings.Large() };

        public static int Sweep(int firstSeed, int seeds)
        {
            var sb = new StringBuilder("Cave seed sweep, seeds " + firstSeed + " to " + (firstSeed + seeds - 1) + "\n\n");
            int failed = 0;
            foreach (var size in Sizes)
            {
                sb.AppendLine(CaveSweepReport.Run(firstSeed, seeds, size, out int bad));
                failed += bad;
            }
            Write("cave_seed_sweep.txt", sb, failed);
            return failed;
        }

        [MenuItem("PRIMAL/Caves/Rock Fit Check (100 per size)")]
        public static void Fit100() => Fit(1, 100);

        public static int Fit(int firstSeed, int seeds)
        {
            var sb = new StringBuilder("Cave rock fit check, seeds " + firstSeed + " to " + (firstSeed + seeds - 1) + "\n\n");
            int failed = 0;
            foreach (var size in Sizes)
            {
                int joints = 0, triangles = 0;
                var problems = new List<string>();
                for (int seed = firstSeed; seed < firstSeed + seeds; seed++)
                {
                    var cave = CaveGenerator.Generate(seed, size);
                    if (!cave.Ok) { problems.Add("seed " + seed + ": no cave"); continue; }
                    var r = CaveFitCheck.Run(cave.Layout);
                    joints += r.Joints;
                    triangles += r.Triangles;
                    foreach (var p in r.Problems) problems.Add("seed " + seed + ": " + p);
                }
                sb.AppendLine("== " + size.Name + ": " + seeds + " caves, " + joints + " joints, " + triangles / seeds + " triangles each, " + problems.Count + " problems");
                for (int i = 0; i < problems.Count && i < 12; i++) sb.AppendLine("  " + problems[i]);
                failed += problems.Count;
            }
            Write("cave_fit_check.txt", sb, failed);
            return failed;
        }

        public static int Walk(int firstSeed, int seeds)
        {
            var sb = new StringBuilder("Cave walk test, seeds " + firstSeed + " to " + (firstSeed + seeds - 1) + "\n\n");
            int failed = 0;
            foreach (var size in Sizes)
            {
                var problems = new List<string>();
                int openings = 0, walls = 0, paths = 0, walks = 0;
                for (int seed = firstSeed; seed < firstSeed + seeds; seed++)
                {
                    var cave = CaveGenerator.Generate(seed, size);
                    if (!cave.Ok) { problems.Add("seed " + seed + ": no cave"); continue; }
                    WalkCave(cave, problems, ref openings, ref walls, ref paths, ref walks);
                }
                sb.AppendLine("== " + size.Name + ": " + seeds + " caves, " + openings + " openings walked, " + walls + " walls pushed, " + paths + " paths from the entrance, " + walks + " walks to a room and back, " + problems.Count + " problems");
                for (int i = 0; i < problems.Count && i < 12; i++) sb.AppendLine("  " + problems[i]);
                failed += problems.Count;
            }
            Write("cave_walk_test.txt", sb, failed);
            return failed;
        }

        static void WalkCave(CaveGenerationResult cave, List<string> problems, ref int openings, ref int walls, ref int paths, ref int walks)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var physics = PhysicsSceneExtensions.GetPhysicsScene(scene);
            var meshes = new List<Mesh>();
            var sources = new List<NavMeshBuildSource>();
            var baked = default(NavMeshDataInstance);
            string name = "seed " + cave.Seed + ": ";
            try
            {
                var layout = cave.Layout;
                var bounds = new Bounds(Vector3.zero, Vector3.one);
                foreach (var m in layout.Modules)
                {
                    var mesh = CaveRock.Build(layout, m.Index).ToMesh();
                    meshes.Add(mesh);
                    var go = new GameObject(m.Def.Id);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mesh, transform = Matrix4x4.identity, area = 0 });
                    bounds.Encapsulate(mesh.bounds);
                }
                // With its ores, so that they are walked round as well. Every stone gets its turn.
                foreach (var ore in CaveOres.Place(layout, cave.Seed, 0, (CaveStone)(cave.Seed % 6)))
                {
                    var hits = new RaycastHit[1];
                    if (physics.Raycast(World(ore.At + CaveVec2.FromHeading(ore.Facing) * 0.4, (float)ore.Floor + 1f), Vector3.down, hits, 2f) == 0 || Mathf.Abs(hits[0].point.y - (float)ore.Floor) > 0.15f) problems.Add(name + ore.Model + " does not stand on the floor");
                    var go = CaveOres.Create(ore, null);
                    if (go == null) { problems.Add(name + "no model " + ore.Model); continue; }
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
                    var part = go.GetComponentInChildren<MeshFilter>();
                    if (!part.sharedMesh.isReadable) problems.Add(name + ore.Model + " is not imported as readable, so it cannot be broken");
                    // Paths see a deposit a fifth wider than it is: there has to be a way round it with room to spare. Area 1 is not walkable: round it, not over it.
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = part.sharedMesh, transform = part.transform.localToWorldMatrix * Matrix4x4.Scale(new Vector3(1.2f, 1f, 1.2f)), area = 1 });
                }
                Physics.SyncTransforms();

                foreach (var m in layout.Modules)
                    foreach (var s in m.Sockets)
                    {
                        // Out through every opening, from inside this module to inside the next.
                        var outward = World(CaveVec2.FromHeading(s.Heading), 0f);
                        var at = World(s.Position, (float)s.Floor);
                        bool wayIn = layout.IsEntrance(m.Index, s.Index);
                        openings++;
                        if (!Feet(physics, at - outward * 0.8f, out var inside)) { problems.Add(name + "no floor inside an opening of " + m.Def.Id); continue; }
                        var outside = at + outward * 0.8f;
                        if (!wayIn && !Feet(physics, outside, out outside)) { problems.Add(name + "no floor past an opening of " + m.Def.Id); continue; }
                        if (Capsule(physics, inside, at, out var hit) || Capsule(physics, at, outside, out hit)) problems.Add(name + "opening " + s.Index + " of " + m.Def.Id + " is blocked by " + hit.collider.name);
                    }

                foreach (var m in layout.Modules)
                    for (int i = 0; i < m.Outline.Length; i++)
                    {
                        // Into every wall that is not an opening, from well inside: the rock may stand a little either side of the outline.
                        CaveVec2 a = m.Outline[i], b = m.Outline[(i + 1) % m.Outline.Length], along = b - a;
                        bool mouth = false;
                        foreach (var s in m.Sockets) mouth |= CaveOutline.MouthEdge(m.Outline, s.Position, s.Heading, s.Width) == i;
                        if (mouth || along.Length < 0.3) continue;
                        var middle = World((a + b) * 0.5, (float)(m.Floor[i] + m.Floor[(i + 1) % m.Outline.Length]) * 0.5f + 1f);
                        var outward = World(new CaveVec2(along.Y, -along.X) * (1.0 / along.Length), 0f);
                        walls++;
                        if (!physics.Raycast(middle - outward * 0.5f, outward, 1f)) problems.Add(name + "wall " + i + " of " + m.Def.Id + " is not solid");
                    }

                var settings = NavMesh.GetSettingsByIndex(0);
                settings.agentRadius = Radius;
                settings.agentHeight = Height;
                settings.agentClimb = Step;
                settings.agentSlope = Slope;
                settings.overrideVoxelSize = true;
                settings.voxelSize = Radius / 4f;
                bounds.Expand(2f);
                // Baked far from the origin, clear of any navigation mesh that is already loaded.
                var away = new Vector3(0f, -5000f, 0f);
                for (int i = 0; i < sources.Count; i++) { var s = sources[i]; s.transform = Matrix4x4.Translate(away) * s.transform; sources[i] = s; }
                bounds.center += away;
                var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                baked = NavMesh.AddNavMeshData(data);

                var entrance = layout.Modules[layout.EntranceModule].Sockets[layout.EntranceSocket];
                if (!Ground(physics, entrance, away, out var start)) { problems.Add(name + "no ground at the entrance"); return; }
                var path = new NavMeshPath();
                var walker = new GameObject("Walker");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(walker, scene);
                var body = walker.AddComponent<CharacterController>();
                body.radius = Radius;
                body.height = Height;
                body.center = Vector3.up * 0.92f;
                body.skinWidth = 0.025f;
                body.minMoveDistance = 0f;
                body.stepOffset = Step;
                body.slopeLimit = Slope;
                foreach (var m in layout.Modules)
                    foreach (var s in m.Sockets)
                    {
                        paths++;
                        if (!Ground(physics, s, away, out var goal)) { problems.Add(name + "no ground in " + m.Def.Id); continue; }
                        NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, path);
                        if (path.status != NavMeshPathStatus.PathComplete) { problems.Add(name + "no way to walk to " + m.Def.Id + " (" + m.Index + ")"); continue; }
                        if (m.PlanNode < 0 || s.Index > 0 || path.corners.Length < 2) continue;

                        // There and back, so that every slope is also climbed.
                        walks++;
                        var corners = Array.ConvertAll(path.corners, c => c - away);
                        if (!Follow(body, corners, out var stuck)) { problems.Add(name + "walker stuck at " + stuck + " on the way to " + m.Def.Id); continue; }
                        Array.Reverse(corners);
                        if (!Follow(body, corners, out stuck)) problems.Add(name + "walker stuck at " + stuck + " on the way back from " + m.Def.Id);
                    }
            }
            finally
            {
                if (baked.valid) baked.Remove();
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
                foreach (var mesh in meshes) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>The navigation mesh just inside an opening.</summary>
        static bool Ground(PhysicsScene physics, CaveSocketInstance s, Vector3 away, out Vector3 point)
        {
            point = default(Vector3);
            if (!Feet(physics, World(s.Position - CaveVec2.FromHeading(s.Heading) * 0.8, (float)s.Floor), out var floor)) return false;
            bool found = NavMesh.SamplePosition(floor + away, out var hit, 0.5f, NavMesh.AllAreas);
            point = hit.position;
            return found;
        }

        /// <summary>The floor under a point that is within a metre of it.</summary>
        static bool Feet(PhysicsScene physics, Vector3 near, out Vector3 floor)
        {
            bool found = physics.Raycast(near + Vector3.up, Vector3.down, out var hit, 2f);
            floor = hit.point;
            return found;
        }

        /// <summary>A standing player moved in a straight line along the floor. The feet are half a step up, to clear a change of slope.</summary>
        static bool Capsule(PhysicsScene physics, Vector3 from, Vector3 to, out RaycastHit hit)
        {
            const float lift = Step * 0.5f;
            return physics.CapsuleCast(from + Vector3.up * (Radius + lift), from + Vector3.up * (Height - Radius + lift), Radius, (to - from).normalized, out hit, (to - from).magnitude);
        }

        /// <summary>Walks a character controller along a path. False when it stops getting closer to the next corner.</summary>
        static bool Follow(CharacterController body, Vector3[] corners, out Vector3 stuck)
        {
            body.enabled = false;
            body.transform.position = corners[0] + Vector3.up * 0.1f;
            body.enabled = true;
            foreach (var corner in corners)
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
            // It must have stayed on the floor all the way, not dropped through it.
            return Mathf.Abs(stuck.y - corners[corners.Length - 1].y) < 0.4f;
        }

        static Vector3 World(CaveVec2 p, float y) => new Vector3((float)p.X, y, (float)p.Y);

        static void Write(string file, StringBuilder text, int failed)
        {
            text.AppendLine(failed == 0 ? "PASSED" : "FAILED: " + failed + " problems");
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/" + file));
            File.WriteAllText(path, text.ToString());
            if (failed == 0) Debug.Log(text + path);
            else Debug.LogError(text + path);
        }
    }
}

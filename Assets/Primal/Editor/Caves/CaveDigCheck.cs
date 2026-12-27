using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Primal.Gameplay;
using Primal.Planet;
using Primal.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal.Caves.EditorTools
{
    /// <summary>
    /// Digs in the caves of a planet, in a physics scene of its own, and looks for faults. It bores through walls, floor and
    /// roof, takes a pillar away, breaks through a joint between two modules, widens the tunnel inside the crag, and digs in through the crag and the hill.
    /// From inside every dig it looks round for places where one sees through the rock, or meets a wall where there is none.
    /// It also walks a new tunnel, saves and restores the digs, and fills them again. The report goes to Logs/cave_dig_check.txt.
    /// </summary>
    public static class CaveDigCheck
    {
        [MenuItem("PRIMAL/Caves/Dig Check (planet 2)")]
        public static void Planet2() => Run(2, 16, 6);

        /// <summary>How far the shown rock may be off from the field.</summary>
        const float Slack = 0.3f;
        /// <summary>Along the rim of a dig at the surface the blocks round the edge off by this much, in caves as elsewhere.</summary>
        const float Rounded = 0.45f;

        /// <param name="control">Takes the rock of the digs away before looking round, which must be reported.</param>
        public static int Run(int seed, int sizeKm2, int most, bool control = false)
        {
            var settings = WorldSettings.ProceduralPlanet();
            settings.sizeKm2 = sizeKm2;
            var ground = new PlanetGround(WorldGenerator.Build(seed, settings));
            var sites = new CaveSites(new PlanetCaveGround(ground), seed);
            var found = new CaveSite[sites.Cells];
            Parallel.For(0, sites.Cells, cell => found[cell] = sites.Find(cell));
            var text = new StringBuilder();
            int bad = 0, done = 0;
            foreach (var site in found)
            {
                if (site == null || done >= most) continue;
                done++;
                var problems = Check(site, ground, control, out string story);
                bad += problems.Count;
                text.AppendLine("cell " + site.Cell + " (" + site.Cave.Size.Name + "): " + story + (problems.Count == 0 ? "ok" : "\n    " + string.Join("\n    ", problems)));
            }
            text.AppendLine("planet " + seed + ": " + done + " caves, " + bad + " problems");
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/cave_dig_check" + (control ? "_control" : "") + ".txt")), text.ToString());
            if (bad == 0) Debug.Log(text); else Debug.LogError(text);
            return bad;
        }

        sealed class Bench : IDisposable
        {
            public readonly CaveSiteView View;
            public readonly PhysicsScene Physics;
            public readonly Scene Scene;
            public readonly GameObject Root;
            public Bench(CaveSite site, PlanetGround ground)
            {
                View = new CaveSiteView(site, ground);
                Scene = EditorSceneManager.NewPreviewScene();
                Physics = Scene.GetPhysicsScene();
                Root = new GameObject("Site");
                SceneManager.MoveGameObjectToScene(Root, Scene);
                View.Raise(Root.transform, null, CaveStone.GreyStone);
                // Loose boulders cannot be dug, and the fields know nothing of them.
                foreach (var c in Root.GetComponentsInChildren<MeshCollider>()) if (c.name == "Boulders") c.enabled = false;
                UnityEngine.Physics.SyncTransforms();
            }
            public void Dispose() { View.Dispose(); EditorSceneManager.ClosePreviewScene(Scene); }
        }

        static List<string> Check(CaveSite site, PlanetGround ground, bool control, out string story)
        {
            var problems = new List<string>();
            using (var b = new Bench(site, ground))
            {
                var view = b.View;
                var layout = site.Cave.Layout;
                var room = layout.Modules[layout.EntranceModule];
                var e = room.Sockets[layout.EntranceSocket];
                int blows = 0, looks = 0;
                var every = new List<Vector3>();
                string stopped = "";
                double slowest = 0, all = 0;
                var untouched = Shape(b.Root);

                // One blow after another along a line, from where one stands, as a player would.
                List<Vector3> Bore(Vector3 from, Vector3 way, float metres, int limit)
                {
                    way.Normalize();
                    var middles = new List<Vector3>();
                    stopped = "met nothing from " + from.ToString("0.00") + ", rock " + view.Rock(from).ToString("0.00");
                    for (float went = 0; went < metres && middles.Count < limit;)
                    {
                        var eye = from + way * went;
                        if (!b.Physics.Raycast(eye, way, out var hit, 2.2f)) { went += 0.5f; continue; }
                        if (!view.Dig(hit.point, way, out var middle)) { stopped = "refused at " + middle.ToString("0.00") + " on " + hit.collider.name + ", rock " + view.Rock(middle).ToString("0.00"); break; }
                        blows++;
                        all += view.LastBlow;
                        slowest = Math.Max(slowest, view.LastBlow);
                        middles.Add(middle);
                        every.Add(middle);
                        if ((middles.Count > 1 ? Vector3.Distance(middle, middles[middles.Count - 2]) : 1f) < 0.02f) break;
                    }
                    return middles;
                }
                void Look(string what, List<Vector3> from)
                {
                    int through = 0, stray = 0;
                    string first = "";
                    if (control) foreach (var c in b.Root.GetComponentsInChildren<MeshCollider>()) if (c.name.StartsWith("Mine ")) c.enabled = false;
                    foreach (var at in from)
                    {
                        looks += Around(b, at, out int t, out int s, out var where);
                        if (first == "" && t + s > 0) first = where;
                        through += t;
                        stray += s;
                    }
                    if (control) foreach (var c in b.Root.GetComponentsInChildren<MeshCollider>()) c.enabled = true;
                    if (from.Count == 0) problems.Add(what + ": nothing was dug, " + stopped);
                    if (through + stray > 0) problems.Add(what + ": " + through + " looks through the rock, " + stray + " at walls that should not be there, first " + first);
                }

                Vector3 Dir(double heading, float up = 0) { var h = CaveVec2.FromHeading(heading); return new Vector3((float)h.X, up, (float)h.Y); }
                Vector3 inside = view.InCave(room.Centre, e.Floor + 1.1);
                for (int i = 0; i < room.PillarCentres.Length; i++) if (CaveVec2.Distance(room.Centre, room.PillarCentres[i]) < room.PillarRadii[i] + 0.4) inside = view.InCave(e.Position - CaveVec2.FromHeading(e.Heading) * 1.5, e.Floor + 1.1);

                // A tunnel through the wall, tall enough to walk in, away from every opening.
                double side = 0, best = -1;
                for (int a = 0; a < 360; a += 15)
                {
                    double near = 360;
                    foreach (var s in room.Sockets) near = Math.Min(near, CaveHeading.Error(Math.Atan2(view.InCave(s.Position, 0).x - inside.x, view.InCave(s.Position, 0).z - inside.z) * 180 / Math.PI, a));
                    if (near > best) { best = near; side = a; }
                }
                var tunnel = Bore(inside, Dir(side), 9f, 60);
                var low = Bore(inside + Vector3.down * 0.95f, Dir(side), 9f, 60);
                var high = Bore(inside + Vector3.up * 1f, Dir(side), 9f, 60);
                Look("tunnel", tunnel.Concat(low).Concat(high).ToList());
                var body = new GameObject("Walker").AddComponent<CharacterController>();
                SceneManager.MoveGameObjectToScene(body.gameObject, b.Scene);
                body.radius = 0.28f; body.height = 1.8f; body.center = Vector3.up * 0.92f; body.skinWidth = 0.025f; body.stepOffset = 0.32f; body.slopeLimit = 48f; body.minMoveDistance = 0f;
                if (tunnel.Count > 2 && !CaveMouthWalk.Follow(body, new[] { inside + Vector3.down * 1.1f, tunnel[tunnel.Count - 2] }, out var stuck, 2.2f)) problems.Add("the walker stopped " + Vector3.Distance(stuck, tunnel[tunnel.Count - 2]).ToString("0.0") + " m short in the new tunnel, at " + stuck.ToString("0.00") + ", rock " + view.Rock(stuck + Vector3.up).ToString("0.00") + ", going from " + inside.ToString("0.00") + " to " + tunnel[tunnel.Count - 2].ToString("0.00") + ", first blow " + tunnel[0].ToString("0.00"));
                UnityEngine.Object.DestroyImmediate(body.gameObject);

                Look("pit", Bore(inside - Dir(side) * 0.4f, Vector3.down + Dir(side) * 0.05f, 4f, 12));
                Look("roof", Bore(inside, Vector3.up + Dir(side + 40) * 0.2f, 6f, 14));
                foreach (var m in layout.Modules)
                {
                    if (m.PillarCentres.Length == 0) continue;
                    var c = m.PillarCentres[0];
                    var mid = view.InCave(c, m.Floor[0] + 1.2);
                    var away = Dir(site.Facing + 70);
                    Look("pillar", Bore(mid - away * ((float)m.PillarRadii[0] + 1f), away, (float)m.PillarRadii[0] * 2 + 1.4f, 14));
                    break;
                }
                // Through the ring where two modules meet.
                var link = room.Sockets.FirstOrDefault(s => s.Linked);
                if (link != null) Look("joint", Bore(view.InCave(link.Position, link.Floor + 1.0), Dir(link.Heading + site.Turn + 90, 0.15f), 3.5f, 8));
                // The wall of the tunnel inside the crag, where the rock stands above the land.
                var sill = view.At(site.Mouth - CaveVec2.FromHeading(site.Facing) * 1.6, site.MouthHeight + 1.0);
                Look("porch", Bore(sill, Dir(site.Facing + 90), 4f, 9));
                // Into the crag from outside: its face beside the opening, and down from its top.
                var before = view.At(site.Mouth + CaveVec2.FromHeading(site.Facing) * 2.5 + CaveVec2.FromHeading(site.Facing + 90) * 3.2, site.MouthHeight + 1.6);
                Look("face", Bore(before, Dir(site.Facing + 180), 7f, 12));
                var over = view.At(site.Mouth - CaveVec2.FromHeading(site.Facing) * 2.2, site.MouthHeight + 9);
                Look("crag", Bore(over, Vector3.down, 7f, 12));
                // From the hillside straight down into the tunnel behind the mouth.
                var top = view.At(site.Mouth - CaveVec2.FromHeading(site.Facing) * 9.5, 0);
                if (b.Physics.Raycast(new Vector3(top.x, 500, top.z), Vector3.down, out var sky, 1000f))
                {
                    var shaft = Bore(sky.point + Vector3.up * 1.5f, Vector3.down, (float)(sky.point.y - view.InCave(e.Position, e.Floor).y) + 1.5f, 40);
                    Look("shaft", shaft);
                    if (b.Physics.Raycast(sky.point + Vector3.up, Vector3.down, out var deep, 60f) && deep.point.y > view.InCave(e.Position, e.Floor).y + 2.0f) problems.Add("the shaft did not open the tunnel: " + shaft.Count + " blows from " + sky.point.ToString("0.0") + ", bottom " + deep.point.ToString("0.0") + ", tunnel floor " + view.InCave(e.Position, e.Floor).y.ToString("0.0") + ", " + stopped);
                }

                // Saved and read back, everything must look the same.
                var records = view.Mines.Capture();
                int bytes = records.Sum(r => r.data.Length);
                using (var again = new Bench(site, ground))
                {
                    again.View.Restore(records);
                    string one = Shape(b.Root), two = Shape(again.Root);
                    if (one != two) problems.Add("the digs look different after they were restored: " + one + " and " + two);
                }

                // Filled again, the cave must be whole.
                foreach (var at in every) { var p = view.Place(at); view.Apply(MineChange.At(p.x, p.y, p.z, 3f, true)); }
                string filled = Shape(b.Root);
                if (filled != untouched) problems.Add("the cave is not whole again after it was filled: " + untouched + " and " + filled + ", left: " + string.Join(", ", b.Root.GetComponentsInChildren<MeshCollider>().Where(c => c.name.StartsWith("Mine") && c.sharedMesh != null).Select(c => c.name + " " + c.sharedMesh.triangles.Length / 3 + " at " + c.bounds.center.ToString("0.0") + " size " + c.bounds.size.ToString("0.0") + " above land " + view.Above(c.bounds.center).ToString("0.0"))));
                story = blows + " blows (" + (all / Math.Max(1, blows)).ToString("0") + " ms each, slowest " + slowest.ToString("0") + "), " + looks + " looks, " + bytes + " bytes saved, ";
            }
            return problems;
        }

        /// <summary>What a site looks like, in numbers: its triangles and where their middle lies.</summary>
        static string Shape(GameObject root)
        {
            long triangles = 0;
            Vector3 sum = Vector3.zero;
            foreach (var c in root.GetComponentsInChildren<MeshCollider>())
            {
                if (c.sharedMesh == null) continue;
                triangles += c.sharedMesh.triangles.Length / 3;
                sum += c.sharedMesh.bounds.center;
            }
            return triangles + " triangles " + sum.ToString("0.00");
        }

        /// <summary>Looks from a place in every direction.</summary>
        static int Around(Bench b, Vector3 from, out int through, out int stray, out string where)
        {
            through = stray = 0;
            where = "";
            if (b.View.Rock(from) > -0.25f) return 0;
            const int looks = 260;
            for (int n = 0; n < looks; n++)
            {
                float y = 1f - 2f * (n + 0.5f) / looks, r = Mathf.Sqrt(1f - y * y), turn = n * 2.39996f;
                var way = new Vector3(Mathf.Cos(turn) * r, y, Mathf.Sin(turn) * r);
                bool met = b.Physics.Raycast(from, way, out var hit, 25f);
                float end = met ? hit.distance : 25f;
                for (float t = 0.1f; t < end; t += 0.1f)
                {
                    var p = from + way * t;
                    if (!b.View.InRock(p, Slack)) continue;
                    if (b.View.Above(p) > -Rounded) { end = -1; break; } // out in the open
                    through++;
                    if (where == "") where = p.ToString("0.00") + " from " + from.ToString("0.00") + ", rock " + b.View.Rock(p).ToString("0.00") + ", above land " + b.View.Above(p).ToString("0.00") + ", met " + (met ? hit.collider.name + " after " + hit.distance.ToString("0.0") : "nothing");
                    end = -1;
                    break;
                }
                if (end >= 0 && met && b.View.Rock(hit.point) < -Slack && b.View.Above(hit.point) < -0.3f)
                {
                    stray++;
                    if (where == "") where = hit.collider.name + " " + hit.point.ToString("0.00");
                }
            }
            return looks;
        }
    }
}

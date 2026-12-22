using System;
using System.Collections;
using System.Collections.Generic;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>The jump button at the water's edge: blocks set over deep sea give exact gaps, depths and heights; then real shores, lakes and rivers.</summary>
    public sealed partial class PlanetSwimTrial
    {
        public static bool Dives = true;
        readonly List<GameObject> blocks = new List<GameObject>();

        sealed class Leap { public bool dived, swam, jumped; public float roughest, deepest, air, under, entry, speedIn, hurt; public Vector3 from; }

        GameObject Block(Vector3 top, Vector3 size, float yaw)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = "Dive trial block"; box.transform.localScale = size; box.transform.SetPositionAndRotation(top + Vector3.down * size.y * .5f, Quaternion.Euler(0, yaw, 0)); blocks.Add(box); return box;
        }
        void Clear() { foreach (var b in blocks) Destroy(b); blocks.Clear(); }

        /// <summary>Stands at a spot, runs up for a while, presses jump at the edge and follows the body until it swims or stands again.</summary>
        IEnumerator Try(Leap r, Vector3 stand, float yaw, Vector2 move, bool sprint, Func<bool> when, string pictures = null)
        {
            var health = Motor.GetComponent<AnatomicalHealth>(); health.ResetHealth(); Motor.GetComponent<PlayerStamina>().SetValue(1000); Motor.Teleport(stand + Vector3.up * .05f, Quaternion.Euler(0, yaw, 0)); input.view.Face(yaw, 12); Physics.SyncTransforms();
            var run = new PlayerCommand { move = move, sprint = sprint, cameraYaw = yaw, cameraPitch = 12 }; yield return Drive(new PlayerCommand { cameraYaw = yaw, cameraPitch = 12 }, .4f);
            for (float end = Time.time + 5; Time.time < end && !when();) { Motor.Simulate(run, Time.deltaTime); yield return null; }
            float whole = health.GetNormalized(BodyPart.LeftLeg), clock = 0, shot = 0; int taken = 0; bool pressed = false; var last = Motor.ActualVelocity; bool off = false; r.from = Me; r.speedIn = Motor.Speed; var eye = Camera.main.transform; var side = Quaternion.Euler(0, yaw, 0) * new Vector3(4.2f, 0, 1.6f);
            if (pictures != null) { input.view.enabled = false; Time.captureDeltaTime = 1 / 30f; } // the pictures take time of their own
            while (clock < 7)
            {
                var c = run; c.jump = !pressed; pressed = true; float dt = Mathf.Min(Time.deltaTime, .05f); var was = Me; Motor.Simulate(c, dt); clock += dt;
                var now = Motor.ActualVelocity; if (Motor.Diving && r.air > .04f) r.roughest = Mathf.Max(r.roughest, (now - last).magnitude); last = now;
                off |= !Motor.Grounded && Motor.VerticalSpeed > 1; r.jumped |= off && !Motor.Diving && !Motor.Swimming; r.dived |= Motor.Diving; r.swam |= Motor.Swimming;
                if (Motor.Diving && !Motor.Swimming) r.air += dt; if (Motor.Diving && Motor.Swimming) { if (r.under == 0) r.entry = Vector3.ProjectOnPlane(Me - r.from, Vector3.up).magnitude; r.under += dt; } if (Motor.Swimming) r.deepest = Mathf.Max(r.deepest, Depth);
                if (pictures != null)
                {
                    eye.position = Vector3.Lerp(r.from, Me, .8f) + side + Vector3.up * .9f; if (blocks.Count == 0 && World.Current.GroundAt(eye.position.x, eye.position.z, out float under)) eye.position = new Vector3(eye.position.x, Mathf.Max(eye.position.y, under + .8f), eye.position.z); eye.LookAt(Me + Vector3.up * .6f);
                    if (clock >= shot && taken < 12) { shot += .13f; yield return Shot(pictures + taken++); }
                }
                yield return null;
                if (r.dived && !Motor.Diving && clock > 1 || off && Motor.Grounded) break;
            }
            input.view.enabled = true; Time.captureDeltaTime = 0; r.hurt = whole - health.GetNormalized(BodyPart.LeftLeg); yield return Drive(new PlayerCommand { cameraYaw = yaw, cameraPitch = 12 }, r.dived ? 3 : .3f);
        }

        string Told(Leap r) => $"dived {r.dived}, {Motor.DiveVerdict}; in at {r.speedIn:0.0} m/s, {r.air:0.00} s in the air, enters {r.entry:0.0} m out, {r.under:0.00} s under, feet to {r.deepest:0.0} m, roughest change {r.roughest:0.0} m/s";

        IEnumerator FromTheEdge()
        {
            if (!Shore(.1, .9, out _, out var deep)) { Note("No deep sea found"); yield break; }
            session.clock.SetPhase(.2); input.enabled = false; bool first = GameSettings.Data.firstPerson; GameSettings.Data.firstPerson = false;
            // deep open sea: from that first place on to one with no ground above -9 m round it
            var plan = planet.Plan; int best = -1; double near = double.MaxValue;
            for (int c = 0; c < plan.Cells; c++) if (plan.IsSea(c) && plan.Metres(c) < -14 && (plan.ice == null || plan.ice[c] == 0)) { var q = plan.Centre(c); double d = planet.Surface.Distance(q.x, q.z, deep.x, deep.z); if (d < near) { near = d; best = c; } }
            var open = plan.Centre(best); yield return Go(open.x, open.z, "Went out over deep sea"); World.Current.SurfaceAt(Me, out float sea, out _, out _); float yaw = 0; var centre = Me; centre.y = sea;
            // a block to stand on whose edge is at z = 0 of "centre", and things put ahead of it
            Vector3 Edge(float height, float back) => centre + new Vector3(0, height, -back);
            void Deck(float height) { Clear(); if (World.Current.SurfaceAt(centre, out float tide, out _, out _)) centre.y = tide; /* the tide runs while this does */ Block(centre + new Vector3(0, height, -10), new Vector3(8, 4, 20), 0); }
            bool AtEdge() => Me.z > centre.z - .7f;
            Leap r;

            foreach (var (name, back, move, sprint) in new[] { ("idle", .4f, Vector2.zero, false), ("walk", 4f, Vector2.up, false), ("sprint", 9f, Vector2.up, true) })
            {
                Deck(1); r = new Leap(); yield return Try(r, Edge(1, back), yaw, move, sprint, () => move == Vector2.zero || AtEdge(), "dive-" + name);
                Check(r.dived && r.swam && !r.jumped && !Motor.Diving && Motor.Swimming && r.hurt < .2f, $"From {name}: {Told(r)}"); Check(r.deepest > 1.6f && r.deepest < 5 && Mathf.Abs(Depth - 1.38f) < .3f, $"From {name}: it comes up again, feet {Depth:0.00} m down");
            }
            foreach (var (gap, dive) in new[] { (2f, false), (4.2f, false), (5.8f, true), (9f, true) })
            {
                Deck(.8f); Block(centre + new Vector3(0, .8f, gap + 6), new Vector3(8, 4, 12), 0); r = new Leap(); yield return Try(r, Edge(.8f, 5), yaw, Vector2.up, gap < 3, AtEdge);
                Check(r.dived == dive && (dive || r.jumped), $"Water {gap:0.0} m wide: {Told(r)}"); if (gap < 3) Check(!Motor.Swimming && Me.z > centre.z + gap - .4f, "It lands on the other bank");
            }
            foreach (var (under, dive) in new[] { (.4f, false), (.7f, false), (2f, true), (3f, true) })
            {
                Deck(.6f); Block(centre + new Vector3(0, -under, 8), new Vector3(16, 1, 16), 0); r = new Leap(); yield return Try(r, Edge(.6f, 4), yaw, Vector2.up, false, AtEdge); Check(r.dived == dive && (dive || r.jumped), $"Water {under:0.0} m deep: {Told(r)}");
                if (dive) Check(r.deepest < under + .1f, $"It does not touch the bed, {under - r.deepest:0.0} m over it");
            }
            Deck(.8f); Block(centre + new Vector3(0, 4, 1.6f), new Vector3(8, 14, .6f), 0); r = new Leap(); yield return Try(r, Edge(.8f, .5f), yaw, Vector2.zero, false, () => true); Check(!r.dived, $"A rock face ahead: {Told(r)}");
            Deck(.8f); r = new Leap(); yield return Try(r, Edge(.8f, 10), 180, Vector2.zero, false, () => true); Check(!r.dived && r.jumped, $"Facing the land: {Told(r)}");
            foreach (float height in new[] { 6f, 16f }) { Deck(height); r = new Leap(); yield return Try(r, Edge(height, 6), yaw, Vector2.up, height > 10, AtEdge, height < 10 ? "dive-cliff" : null); Check(r.dived && r.hurt < .2f && Motor.Swimming, $"A cliff of {height:0} m: {Told(r)}"); }

            // walks off without jumping; then jump while afloat
            Deck(1); Motor.Teleport(Edge(1, 2), Quaternion.identity); bool ever = false; yield return Drive(new PlayerCommand { move = Vector2.up }, 4, () => { ever |= Motor.Diving; return false; }); Check(Motor.Swimming && !ever, "Walking off the edge it falls in without a dive");
            ever = false; Clear(); yield return Drive(new PlayerCommand { jump = true, move = Vector2.up }, 2, () => { ever |= Motor.Diving; return false; }); Check(!ever && Motor.Swimming, "Jump while swimming never dives");
            // first person, and the debug view
            GameSettings.Data.firstPerson = true; Deck(1); Motor.gameObject.AddComponent<DiveDebug>(); Motor.Teleport(Edge(1, .5f), Quaternion.identity); yield return Drive(new PlayerCommand { cameraPitch = 25 }, 1); yield return Shot("debug-first"); GameSettings.Data.firstPerson = false;
            Block(centre + new Vector3(0, .8f, 4 + 6), new Vector3(8, 4, 12), 0); yield return Drive(new PlayerCommand { cameraPitch = 30 }, 1.5f); yield return Shot("debug-bank"); Destroy(Motor.GetComponent<DiveDebug>());
            GameSettings.Data.firstPerson = true; Deck(1); for (int i = 0; i < 4; i++) { if (i == 0) { Motor.Teleport(Edge(1, .5f), Quaternion.identity); yield return Drive(new PlayerCommand { cameraPitch = 12, faceView = true }, .8f); yield return Drive(new PlayerCommand { jump = true, cameraPitch = 12, faceView = true }, .02f); } yield return Drive(new PlayerCommand { cameraPitch = 12, faceView = true }, .28f); yield return Shot("first" + i); }
            GameSettings.Data.firstPerson = false; Clear();

            yield return Shores("beach", (p, c) => Math.Abs(p.Metres(c)) < 1.5 && p.river[c] == 0 && !p.IsLake(c) && Near(p, c, n => p.IsSea(n)));
            yield return Shores("lake", (p, c) => !p.IsSea(c) && !p.IsLake(c) && Near(p, c, n => p.IsLake(n)));
            yield return Shores("river", (p, c) => !p.IsSea(c) && !p.IsLake(c) && p.river[c] > 0);
            input.enabled = true; GameSettings.Data.firstPerson = first;
        }

        static bool Near(WorldPlan p, int c, Func<int, bool> what) { var at = p.Centre(c); for (int i = 0; i < 8; i++) if (what(p.Index(at.x + Math.Cos(i * Math.PI / 4) * WorldPlan.Cell, at.z + Math.Sin(i * Math.PI / 4) * WorldPlan.Cell))) return true; return false; }

        static float Lowest(WorldPlan p, int c) { var at = p.Centre(c); float low = 999; for (int i = 0; i < 8; i++) low = Mathf.Min(low, (float)p.Metres(p.Index(at.x + Math.Cos(i * Math.PI / 4) * WorldPlan.Cell, at.z + Math.Sin(i * Math.PI / 4) * WorldPlan.Cell))); return low - (float)p.Metres(c); }

        /// <summary>Real banks: from many dry spots beside the water, eight ways each, the verdict against the bare ground along the way; then one leap of each kind.</summary>
        IEnumerator Shores(string name, Func<WorldPlan, int, bool> like)
        {
            var plan = planet.Plan; var best = new List<(float score, int cell)>(); for (int c = 0; c < plan.Cells; c++) if (like(plan, c)) best.Add((plan.river[c] > 0 ? -plan.river[c] : Lowest(plan, c), c)); best.Sort(); int places = 0, dives = 0, waded = 0, jumps = 0, wrong = 0; string sample = ""; bool leapt = false; int liked = 0; var rays = new System.Diagnostics.Stopwatch();
            var been = new List<Vector2>(); for (int k = 0; k < best.Count && places < 6; k++)
            {
                int c = best[places < 3 ? k : (int)(k * 7919L % best.Count)].cell; var p = plan.Centre(c); bool any = false; if (been.Exists(b => planet.Surface.Distance(b.x, b.y, p.x, p.z) < 400)) continue; been.Add(new Vector2((float)p.x, (float)p.z)); // three of the deepest, three of any
                planet.Send(planet.Local, p.x, p.z); yield return null; for (float end = Time.realtimeSinceStartup + 30; Time.realtimeSinceStartup < end && !(Motor.controlsReady && planet.Missing == 0);) yield return null; yield return Rest(1); places++;
                liked = 0; var middle = Me; Vector3 stand = default; Vector3 way = default; bool found = false;
                for (int i = 0; i < 10000; i++)
                {
                    var at = middle + new Vector3(i % 100 * 3 - 150, 0, i / 100 * 3 - 150); if (!World.Current.GroundAt(at.x, at.z, out float g)) continue; at.y = g + .05f; if (World.Current.DepthAt(at) > .55f) continue; // the waves may add some
                    bool steep = false; for (int a = 0; a < 8; a++) { var q = at + Quaternion.Euler(0, a * 45, 0) * Vector3.forward; steep |= World.Current.GroundAt(q.x, q.z, out float beside) && Mathf.Abs(beside - g) > .65f; } if (steep) continue; // it would slide before it could jump
                    bool pit = false; for (int a = 0; a < 4; a++) pit |= World.Current.SurfaceAt(at + Quaternion.Euler(0, a * 90, 0) * Vector3.forward * 2, out float beside, out _, out _) && beside > at.y + 1.2f; if (pit) continue; // a dry pocket inside a river
                    float stood = Mathf.Max(0, World.Current.DepthAt(at));
                    for (int a = 0; a < 8; a++)
                    {
                        var d = Quaternion.Euler(0, a * 45, 0) * Vector3.forward; bool wet = false, bank = false; for (float s = .3f; s <= 5; s += .1f) { var q = at + d * s; World.Current.GroundAt(q.x, q.z, out float h); q.y = h; if (World.Current.DepthAt(q) > .02f) wet = true; else if (wet) bank = true; }
                        if (!wet) continue; any = true; rays.Start(); bool dive = Motor.CanDive(at, d); rays.Stop(); if (dive) { dives++; if (stood > 0) waded++; if (bank) { wrong++; sample += $" [{at.x - middle.x:0},{at.z - middle.z:0} way {a * 45}: {Motor.DiveVerdict}]"; } int like2 = 1 + (stood == 0 ? 1 : 0) + (Motor.DiveVerdict.Contains("over") ? 2 : 0); if (dive && !Motor.CanDive(at - d * .4f, d)) like2 = 1; /* a spot with some depth to spare */ if (like2 > liked) { liked = like2; found = true; stand = at; way = d; } } else jumps++;
                    }
                }
                if (found && !leapt) { leapt = true; session.clock.SetPhase(.25); var r = new Leap(); string bankline = ""; for (float s = -4; s <= 8; s += 1) { var q = stand + way * s; World.Current.GroundAt(q.x, q.z, out float h); bool w = World.Current.SurfaceAt(q, out float l, out _, out _); bankline += $" {h - stand.y:0.0}/{(w ? (l - stand.y).ToString("0.0") : "-")}"; } Note($"{name} ground/water along the way, 4 m behind to 8 m ahead:{bankline}"); yield return Try(r, stand, Quaternion.LookRotation(way).eulerAngles.y, Vector2.zero, false, () => true, "real-" + name); Check(r.dived && r.swam, $"A real {name}: {Told(r)}"); }
                if (!any) places--;
            }
            Check(wrong == 0, $"{name}: {places} places, {dives} ways dive ({waded} of them while wading), {jumps} jump, {wrong} dives at a bank within 5 m{(sample.Length > 300 ? sample.Substring(0, 300) : sample)}; {(dives + jumps > 0 ? rays.Elapsed.TotalMilliseconds / (dives + jumps) : 0):0.000} ms a look"); if (!leapt) Note($"No {name} here is deep enough to dive into");
        }
    }
}

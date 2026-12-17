using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Drives the game's own player movement around a planet and measures every frame. Results go to the prototype's folder.</summary>
    public sealed class PlanetTrials : MonoBehaviour
    {
        PlanetPrototype proto; PlanetWorld world; StringBuilder report = new StringBuilder(); int checks, failures; string trial; Vector3 carried;
        void Check(bool ok, string what) { checks++; if (!ok) failures++; report.AppendLine((ok ? "PASS " : "FAIL ") + what); Save(); }
        void Note(string what) { report.AppendLine("     " + what); Save(); }
        void Save() => File.WriteAllText(Path.Combine(PlanetPrototype.Folder, trial + ".txt"), report.ToString());

        public void Begin(PlanetPrototype owner, string name) { Application.targetFrameRate = 60; proto = owner; world = owner.World; trial = name + "-" + world.Plan.Settings.sizeKm2 + "km2" + (world.Plan.Settings.Hybrid ? "-procedural" : ""); world.Shifted += (r, by) => { if (world.Local != null && r == world.Local.Region) carried += by; }; StartCoroutine(Run(name)); }

        IEnumerator Run(string name)
        {
            var steps = name == "walk" ? Walk() : name == "perf" ? Perf() : name == "look" ? Photograph() : name == "group" ? Group() : null; if (steps == null) { Note("No trial named " + name); yield break; }
            var stack = new Stack<IEnumerator>(); stack.Push(steps);
            while (stack.Count > 0)
            {
                bool more; try { more = stack.Peek().MoveNext(); } catch (Exception e) { Check(false, "Finished without an exception: " + e); break; }
                if (!more) { stack.Pop(); continue; }
                if (stack.Peek().Current is IEnumerator inner) stack.Push(inner); else yield return stack.Peek().Current;
            }
            report.AppendLine($"{checks} checks; failures: {failures}"); Save(); Debug.Log("[Planet trial] " + trial + ": " + checks + " checks; failures: " + failures);
            if (Application.isEditor) { }
            else Application.Quit(failures);
        }

        // ------------------------------------------------------------------ routes
        /// <summary>Finds a straight line all the way round that a person can walk. Returns where it crosses the other axis.</summary>
        double Route(bool north, out double steepest)
        {
            double best = 0; steepest = 1e9; int t = world.Surface.Period; if (!north) goto Any;
            for (int k = -8; k <= 8; k++) { double across = t / 4 + k * t * .01, worst = Steepest(across, true); if (worst < steepest) { steepest = worst; best = across; } }
            return best;
        Any:
            for (int k = 0; k < 48; k++)
            {
                double across = (k + .5) * t / 48, worst = Steepest(across, false);
                if (worst < steepest) { steepest = worst; best = across; }
            }
            return best;
        }

        double Steepest(double across, bool north)
        {
            double worst = 0, last = double.NaN; int t = world.Surface.Period; for (int s = 0; s <= t; s += 2) { double h = north ? world.Ground.Height(across, s, out _) : world.Ground.Height(s, across, out _); if (s > 0) worst = Math.Max(worst, Math.Abs(h - last) / 2); last = h; }
            return worst;
        }

        IEnumerator Settle() { float until = Time.realtimeSinceStartup + 30; while ((!world.Local.Motor.controlsReady || world.Missing > 0) && Time.realtimeSinceStartup < until) yield return null; for (int i = 0; i < 20; i++) { Simulate(Vector3.zero, false, 1); yield return null; } }

        /// <summary>
        /// This frame's time in whole sixtieths of a second. The motor divides time into such steps and measures its speed over the last one;
        /// a leftover of some microseconds there gives a meaningless speed, which a side contact turns into a real one.
        /// </summary>
        static float Whole() => Mathf.Clamp(Mathf.RoundToInt(Time.deltaTime * 60), 1, 3) / 60f;

        void Simulate(Vector3 towards, bool sprint, float scale)
        {
            var m = world.Local.Motor; m.speedScale = scale; float yaw = towards == Vector3.zero ? m.transform.eulerAngles.y : Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg; proto.Yaw = yaw; m.GetComponent<PlayerStamina>().SetValue(100); m.GetComponent<AnatomicalHealth>().ResetHealth();
            m.Simulate(new PlayerCommand { move = towards == Vector3.zero ? Vector2.zero : Vector2.up, cameraYaw = yaw, sprint = sprint }, Whole());
        }

        sealed class Trip { public double cameraSeam; public string worstCamera = ""; public float slowest; public double added; public List<string> odd = new List<string>(); public string worst = "", worstSeam = "none over"; public double walked, jump, seam, drift, camera; public int folds; public Vector3 start, off; public float yawFrom = -1, yawTo; public int frames, stuck, grounded, holes, shifts; public float seconds, turn; public bool pole; public double top = -2, bottom = 2; }

        string Worst(Vector3 step, float dt, bool moved)
        {
            var me = world.Local; var m = me.Motor; var patch = me.Region.Under(me.At); float tree = -1; if (patch != null && patch.Nearest(me.At, out var at) >= 0) tree = new Vector2(at.x - me.At.x, at.z - me.At.z).magnitude;
            return $"step {step.x:0.000} {step.y:0.000} {step.z:0.000} in {dt * 1000:0.0} ms (frame {Time.deltaTime * 1000:0.0}), motor says {m.ActualVelocity}, grounded {m.Grounded}, slope {Vector3.Angle(m.GroundNormal, Vector3.up):0}, nearest tree {tree:0.0} m, origin moved {moved}, frame {Time.frameCount}";
        }

        /// <summary>Walks straight on for some metres with the game's movement and records what a player would notice.</summary>
        IEnumerator Go(Vector3 way, double metres, float scale, Trip trip)
        {
            var me = world.Local; Vector3 side = new Vector3(way.z, 0, -way.x), start = me.At; carried = Vector3.zero; int shifts = world.Shifts; float began = Time.time; Vector3 last = me.At; var place = me.Place; float slow = 0; Vector3 eye = proto.Pivot - me.At; trip.start = start; double stillAt = 0; float stillSince = Time.time;
            while (trip.walked < metres)
            {
                var off = me.At - start - carried; float aside = Vector3.Dot(off, side); double along = Vector3.Dot(off, way); trip.walked = along; var kept = carried;
                // a carrot a little way ahead on the line, so trees and slopes do not turn the walk for good
                var towards = way * 14 - side * Mathf.Clamp(aside, -12, 12); if (Time.time - stillSince > 1.5f) { towards = way * 4 + side * (((int)(Time.time / 2) & 1) == 0 ? 10 : -10); }
                Simulate(towards.normalized, true, scale); float dt = Whole(); yield return null;
                if (along > stillAt + 1) { stillAt = along; stillSince = Time.time; } else if (Time.time - stillSince > 1.5f) trip.stuck++;
                if (Time.time - stillSince > 25) { Note($"stuck at {along:0} m, {world.Local.Place.x:0}, {world.Local.Place.z:0}"); yield break; }
                // What a player sees: the body may only move as far as its speed allows, the moved origin taken out.
                var step = me.At - last - (carried - kept); trip.slowest = Math.Max(trip.slowest, Time.deltaTime); double may = 6.4 * scale * 1.05 * dt + .05; double over = new Vector2(step.x, step.z).magnitude - may; if (dt < .02f) { var legs = me.Motor.ActualVelocity * dt; double extra = new Vector2(step.x - legs.x, step.z - legs.z).magnitude; if (extra > .01) trip.odd.Add($"{trip.frames}: {extra * 1000:0} mm at {along:0} m; " + Worst(step, dt, carried != kept)); trip.added = Math.Max(trip.added, extra); } if (over > trip.jump) { trip.jump = over; trip.worst = Worst(step, dt, carried != kept); } last = me.At;
                // The canonical place must follow the body step for step, folds or not.
                var now = me.Region.Frame.Canonical(me.At, me.Body.eulerAngles.y); trip.drift = Math.Max(trip.drift, Math.Abs(world.Surface.Distance(place.x, place.z, now.x, now.z) - new Vector2(step.x, step.z).magnitude)); bool folded = Math.Abs(place.x - now.x) > 100 || Mathf.Abs(Mathf.DeltaAngle(place.yaw, now.yaw)) > 120; if (folded) trip.folds++; if ((folded || carried != kept) && over > trip.seam) { trip.seam = over; trip.worstSeam = Worst(step, dt, carried != kept) + ", folded " + folded; } place = now; if (along > 4 && trip.yawFrom < 0) trip.yawFrom = now.yaw; trip.yawTo = now.yaw;
                { var seen = proto.Pivot - me.At; double slip = (seen - eye).magnitude - step.magnitude; if (trip.frames > 10) { if (folded || carried != kept) trip.cameraSeam = Math.Max(trip.cameraSeam, slip); if (slip > trip.camera) { trip.camera = slip; trip.worstCamera = $"after frames of {slow * 1000:0} and {Time.deltaTime * 1000:0} ms, folded {folded}, origin moved {carried != kept}"; } } eye = seen; slow = Time.deltaTime; }
                var d = world.Surface.Direction(now.x, now.z); trip.top = Math.Max(trip.top, d.z); trip.bottom = Math.Min(trip.bottom, d.z); trip.frames++; if (me.Motor.Grounded) trip.grounded++; if (me.At.y < WorldPlan.SeaLevel + PlanetGround.Lowest + 4) trip.holes++;
            }
            trip.shifts = world.Shifts - shifts; trip.seconds = Time.time - began;
        }

        // ------------------------------------------------------------------ trials
        IEnumerator Walk()
        {
            yield return Settle(); var me = world.Local; int t = world.Surface.Period; float scale = t > 8000 ? 14 : 8;
            Check(me.Motor.Grounded, "The player stands on the ground at the start"); Note($"period {t} m, movement speed x{scale}");
            foreach (bool north in new[] { false, true })
            {
                string name = north ? "North over both poles" : "East round the planet"; double across = Route(north, out double steep); Note($"{name}: route at {across:0} m, steepest {Mathf.Atan((float)steep) * Mathf.Rad2Deg:0} degrees");
                world.Send(me, north ? across : 40, north ? 40 : across); yield return Settle();
                // Something to come back to: a tree felled nearby, and a block beside the start.
                int tree = me.Region.NearestTree(me.At, out var trunk); if (tree >= 0) { world.Fell(tree); yield return null; Check(!me.Region.Under(trunk).Has(tree), $"{name}: a tree {(trunk - me.At).magnitude:0} m from the start is felled"); } else Note(name + ": no tree within sight of the start to fell");
                var first = me.Place; var block = world.Put(ThingKind.Block, me.Region.Frame.Canonical(me.At + new Vector3(3, .5f, 3), 30)); yield return null; yield return new WaitForSeconds(.5f);
                Check(block.View, name + ": the placed block is there"); var blockAt = block.View ? block.View.transform.position - me.At : Vector3.zero; var trip = new Trip(); bool unloaded = false; var watch = StartCoroutine(Watch(() => { if (!block.View && !world.Local.Region.Solid(world.Local.Region.Frame.Local(block.Place, world.Local.At, out _), 1)) unloaded = true; }));
                yield return Go(north ? Vector3.forward : Vector3.right, t, scale, trip); StopCoroutine(watch); Note("largest step: " + trip.worst); Note(trip.odd.Count + $" odd frames; slowest frame {trip.slowest * 1000:0} ms"); foreach (var odd in trip.odd.GetRange(0, Math.Min(12, trip.odd.Count))) Note("  " + odd); Note("largest step in a seam frame: " + trip.worstSeam);
                for (int i = 0; i < 40; i++) { Simulate(Vector3.zero, false, 1); yield return null; }
                double home = world.Surface.Distance(first.x, first.z, me.Place.x, me.Place.z); bool done = trip.walked >= t;
                Check(done, $"{name}: {trip.walked:0} m on foot in {trip.seconds:0} s, {trip.shifts} origin moves, {trip.stuck} frames slowed by obstacles"); if (!done) continue;
                var past = me.At - trip.start - carried - (north ? Vector3.forward : Vector3.right) * t; double off = Math.Abs(home - new Vector2(past.x, past.z).magnitude);
                Check(off < .02, $"{name}: one period on is exactly the starting place (stopped {home:0.0} m past it; off by {off * 1000:0.0} mm)"); Check(trip.seam < .02 && trip.folds > 0, $"{name}: {trip.folds} folds and {trip.shifts} origin moves caused no jump (worst excess in such a frame {Math.Max(0, trip.seam):0.000} m)"); Check(trip.added < .01, $"{name}: no frame of {trip.frames} moves the player other than their own legs did (at most {trip.added * 1000:0.00} mm)"); Note($"largest step beyond the top speed of {6.4 * scale:0} m/s, by the movement code itself: {Math.Max(0, trip.jump):0.00} m");
                Check(trip.drift < .01, $"{name}: the place on the planet follows every step (worst {trip.drift * 1000:0.00} mm)"); Check(trip.holes == 0, $"{name}: there was always ground underfoot ({trip.holes} frames without; grounded in {100 * trip.grounded / Math.Max(1, trip.frames)} %)");
                Check(trip.cameraSeam < .05, $"{name}: the camera does not jump at a fold or when the origin moves ({Math.Max(0, trip.cameraSeam):0.000} m)"); Note($"largest slip of the smoothed camera anywhere: {Math.Max(0, trip.camera):0.000} m {trip.worstCamera}");
                if (north) Check(trip.top > .9 && trip.bottom < -.9, $"{name}: reached latitude {Math.Asin(trip.top) * 57.3:0} and {Math.Asin(trip.bottom) * 57.3:0}");
                Check(unloaded, name + ": the start was unloaded on the way"); yield return new WaitForSeconds(.5f);
                int blocks = 0; foreach (var r in FindObjectsOfType<Renderer>()) if (r.name == "Block " + block.Id) blocks++; var again = me.Region.Frame.Local(block.Place, me.At, out float turned);
                Check(blocks == 1 && (block.View.transform.position - again).magnitude < .01f, $"{name}: the placed block is there again, once ({blocks})"); if (tree >= 0) { var ground = me.Region.Under(me.Region.Frame.Local(world.TreePlace(tree), me.At, out _)); Check(ground != null && !ground.Has(tree), name + ": the felled tree is still gone from the ground loaded again"); }
            }
            yield return Poles(); yield return Seams();
        }

        IEnumerator Watch(Action each) { while (true) { each(); yield return null; } }

        /// <summary>Straight over each pole itself, at walking speed for the last stretch.</summary>
        IEnumerator Poles()
        {
            var me = world.Local; int t = world.Surface.Period;
            foreach (bool south in new[] { false, true })
            {
                string name = south ? "South pole" : "North pole"; double z = south ? 0 : t / 2, px = t / 4.0, least = 1e9, angle = 0;
                for (int k = 0; k < 24; k++) { double a = k * Math.PI / 12, cx = Math.Sin(a), cz = Math.Cos(a), worst = 0, last = 0; if (Math.Abs(cz) < .3) continue; /* along the fold line nothing turns */ for (int s = -60; s <= 64; s += 2) { double h = world.Ground.Height(px + cx * s, z + cz * s, out _); if (s > -60) worst = Math.Max(worst, Math.Abs(h - last) / 2); last = h; } if (worst < least) { least = worst; angle = a; } }
                var way = new Vector3((float)Math.Sin(angle), 0, (float)Math.Cos(angle)); world.Send(me, px - way.x * 60, z - way.z * 60); yield return Settle(); var trip = new Trip(); if (world.Surface.Fold(px - way.x * 60, z - way.z * 60).turned) way = -way;
                yield return Go(way, 120, 1, trip); double pole = south ? -trip.bottom : trip.top;
                Check(trip.walked >= 120, $"{name}: crossed at running speed"); if (trip.walked < 120) { Note($"steepest way over it {Math.Atan(least) * 57.3:0} degrees"); continue; }
                Check(Math.Acos(Math.Min(1, pole)) * world.Surface.Radius < 5, $"{name}: passed within {Math.Acos(Math.Min(1, pole)) * world.Surface.Radius:0.0} m of it on the globe"); Check(trip.jump < .05 && trip.drift < .01 && trip.camera < .5, $"{name}: no jump ({trip.jump:0.000} m), drift ({trip.drift * 1000:0.00} mm) or camera cut ({trip.camera:0.00} m)");
                Check(Mathf.Abs(Mathf.DeltaAngle(trip.yawFrom, trip.yawTo)) > 150, $"{name}: the canonical heading went from {trip.yawFrom:0} to {trip.yawTo:0} while the player kept straight on");
            }
        }

        /// <summary>A ball rolls over the fold, the east-west seam and a moved origin; Unity's physics must not notice.</summary>
        IEnumerator Seams()
        {
            var me = world.Local; int t = world.Surface.Period; double best = 1e9, flat = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                bool east = pass == 0; best = 1e9; for (int k = 8; k < t / 2; k += 4) { double h = east ? Level(t - 12, k, 1, 0) : Level(k, t / 2 - 12, 0, 1); if (h < best) { best = h; flat = k; } }
                string name = east ? "Over the east-west seam" : "Over the fold"; world.Send(me, east ? t - 7 : flat, east ? flat : t / 2 - 7); /* close by, since water slows a ball */ yield return Settle();
                var way = east ? Vector3.right : Vector3.forward; var from = me.At + way * 2 + Vector3.up * 1.2f; var ball = world.Put(ThingKind.Ball, me.Region.Frame.Canonical(from, 0)); ball.Velocity = me.Region.Frame.ToCanonical(way * 12, from); ball.Place = me.Region.Frame.Canonical(from, 0);
                float until = Time.time + 1; while (!ball.View && Time.time < until) yield return null; if (!ball.View) { Check(false, name + ": the ball appears"); continue; }
                double drift = 0, snapAway = 0; var old = ball.Region.Frame.Canonical(ball.View.transform.position, 0); Vector3 last = ball.View.transform.position, speed = ball.Body.velocity; bool crossed = false; carried = Vector3.zero; bool shifted = false; float end = Time.time + 2.5f;
                while (Time.time < end && ball.View)
                {
                    var kept = carried; if (!shifted && Time.time > end - 1.4f) { shifted = true; world.ForceShift(); } yield return null; if (!ball.View) break; var at = ball.View.transform.position; var step = at - last - (carried - kept); last = at; var now = ball.Region.Frame.Canonical(at, 0);
                    drift = Math.Max(drift, Math.Abs(world.Surface.Distance(old.x, old.z, now.x, now.z) - new Vector2(step.x, step.z).magnitude)); if (Math.Abs(old.x - now.x) > 100 || Mathf.Abs(Mathf.DeltaAngle(old.yaw, now.yaw)) > 120) crossed = true; old = now;
                    snapAway = Math.Max(snapAway, step.magnitude - Math.Max(speed.magnitude, ball.Body.velocity.magnitude) * Math.Max(Time.deltaTime, Time.fixedDeltaTime) * 1.5 - .1); speed = ball.Body.velocity;
                }
                Check(crossed, $"{name}: the ball rolled across"); Check(drift < .01 && snapAway < .05, $"{name}: its motion is smooth, also while the origin moves (drift {drift * 1000:0.00} mm, jump {Math.Max(0, snapAway):0.000} m)"); Check(shifted && world.Local.Motor.Grounded, $"{name}: the player still stands after the origin moved");
                int balls = 0; foreach (var r in FindObjectsOfType<Rigidbody>()) if (r.name == "Ball " + ball.Id) balls++; Check(balls == 1, $"{name}: there is one ball ({balls})"); world.Take(ball);
            }
        }

        double Level(double x, double z, int dx, int dz) { double least = 1e9, most = -1e9; for (int s = 0; s <= 40; s += 4) { double h = world.Ground.Height(x + dx * s, z + dz * s, out double w); least = Math.Min(least, h); most = Math.Max(most, h); } return most - least + (least < .5 ? 50 : 0); }

        // ------------------------------------------------------------------ other players
        /// <summary>Host: a player who comes to stand beside the local one is shown there, however they came.</summary>
        IEnumerator Group()
        {
            var me = world.Local; var c = world.Plan.Centre(world.Plan.start); double step = world.Meet * .92, h = world.Surface.Half; yield return Settle(); var others = new List<PlanetPlayer>();
            Place Spot(double x, double z) { var f = world.Surface.Fold(x, z); return new Place { x = f.x, z = f.z, y = world.HeightAt(x, z) + .1f }; }
            for (int i = 1; i <= 4; i++) others.Add(world.Add("guest" + i, false, Spot(c.x + i * step, c.z)));
            IEnumerator Stay(float seconds, Func<bool> until) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end && !until()) { foreach (var p in others) world.Hear(p, p.Place, Vector3.zero); Simulate(Vector3.zero, false, 1); yield return null; } }
            yield return Stay(40, () => world.Regions.Count == 1); Check(world.Regions.Count == 1, $"Five players in a row, {step:0} m apart, share one region ({world.Regions.Count})");
            for (int i = 4; i >= 1; i--)
            {
                var p = others[i - 1]; world.Hear(p, Spot(c.x + 3 * i, c.z), Vector3.zero); yield return Stay(2, () => false); float gap = (p.At - me.At).magnitude;
                Check(gap < 3 * i + 5, $"{p.Id}, {i * step:0} m along the row, comes to the host at once and is shown beside them ({gap:0} m away, {world.Surface.Distance(p.Place.x, p.Place.z, me.Place.x, me.Place.z):0} m on the planet)");
            }
            while (others.Count > 1) { world.Remove(others[1]); others.RemoveAt(1); }
            world.Send(me, h + 60, h); yield return Settle(); world.Hear(others[0], Spot(h + 64, h), Vector3.zero); yield return Stay(10, () => world.Regions.Count == 1 && (others[0].At - me.At).magnitude < 12); double far = 0;
            for (double a = 0; a < Math.PI; a += .01) { world.Hear(others[0], Spot(h + 64 * Math.Cos(a), h + 64 * Math.Sin(a)), Vector3.zero); Simulate(Vector3.zero, false, 1); yield return null; far = Math.Max(far, world.Surface.Distance(others[0].Place.x, others[0].Place.z, me.Place.x, me.Place.z)); }
            world.Hear(others[0], Spot(h - 64, h), Vector3.zero); yield return Stay(2, () => false); float near = (others[0].At - me.At).magnitude; double real = world.Surface.Distance(others[0].Place.x, others[0].Place.z, me.Place.x, me.Place.z);
            Check(Math.Abs(near - real) < 5, $"A player who went round a fold point, up to {far:0} m away, is shown beside the host again ({near:0} m away, {real:0} m on the planet)");
        }

        // ------------------------------------------------------------------ pictures
        /// <summary>Photographs the places where the world is joined to itself, from a player's height and from above.</summary>
        IEnumerator Photograph()
        {
            var me = world.Local; int t = world.Surface.Period; double h = t / 2.0; var c = world.Plan.Centre(world.Plan.start); double row = h / 2, column = t / 4.0, best = 1e9, other = 1e9;
            for (int k = (int)(h * .15); k < h * .85; k += 8) { double l = Land(t, k); if (l < best) { best = l; row = k; } l = Land(k, h); if (l < other) { other = l; column = k; } }
            var shots = new (string name, double x, double z, float yaw)[] { ("start", c.x, c.z, 0), ("east-west-seam", t, row, 90), ("along-east-west-seam", t, row, 0), ("fold", column, h, 0), ("along-fold", column, h, 90), ("north-pole", t / 4.0, h, 0), ("south-pole", t / 4.0, 0, 0), ("fold-point", h, h, 45) };
            var target = new RenderTexture(960, 540, 24); var image = new Texture2D(960, 540, TextureFormat.RGB24, false); Directory.CreateDirectory(Path.Combine(PlanetPrototype.Folder, "look"));
            foreach (var s in shots)
            {
                world.Send(me, s.x, s.z); yield return Settle(); for (int i = 0; i < 60; i++) { Simulate(Vector3.zero, false, 1); yield return null; }
                for (int high = 0; high < 2; high++)
                {
                    var turn = Quaternion.Euler(high == 0 ? 10 : 38, s.yaw, 0); var to = me.At + Vector3.up * (high == 0 ? 1.6f : 0); if (high == 0) to.y = Mathf.Max(to.y, (float)WorldPlan.SeaLevel + 3); proto.eye.transform.SetPositionAndRotation(to - turn * Vector3.forward * (high == 0 ? 6 : 190), turn);
                    var was = proto.eye.targetTexture; proto.eye.targetTexture = target; proto.eye.Render(); proto.eye.targetTexture = was; RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); image.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(PlanetPrototype.Folder, "look", $"{world.Plan.Settings.sizeKm2}-{s.name}-{(high == 0 ? "ground" : "air")}.png"), image.EncodeToPNG());
                }
            }
            Check(true, "photographed " + shots.Length + " places");
        }

        double Land(double x, double z) { double rough = 0, last = world.Ground.Height(x, z, out _); for (int s = -40; s <= 40; s += 8) { double h = world.Ground.Height(x + s, z + s / 2, out _); if (h < 1) rough += 10; rough += Math.Abs(h - last) * .1; last = h; } return rough; }

        // ------------------------------------------------------------------ cost
        IEnumerator Perf()
        {
            yield return Settle(); var me = world.Local; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; var frames = new List<float>(); int t = world.Surface.Period;
            for (int pass = 0; pass < 3; pass++)
            {
                string name = pass == 0 ? "standing" : pass == 1 ? "sprinting (6.4 m/s)" : "at 51 m/s"; frames.Clear(); float until = Time.realtimeSinceStartup + 15; int built = world.Tiles.Built; long memory = GC.GetTotalMemory(false);
                while (Time.realtimeSinceStartup < until) { Simulate(pass == 0 ? Vector3.zero : Vector3.right, pass > 0, pass == 2 ? 8 : 1); yield return null; frames.Add(Time.unscaledDeltaTime * 1000); }
                frames.Sort(); Note($"{name}: median {frames[frames.Count / 2]:0.0} ms, 99 % {frames[(int)(frames.Count * .99)]:0.0} ms, worst {frames[frames.Count - 1]:0.0} ms; {world.Tiles.Built - built} tiles built, {world.Local.Region.Patches} patches, {world.Tiles.Kept} kept");
            }
            Check(true, "measured"); Note($"{SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, {Screen.width} x {Screen.height}, {(Application.isEditor ? "editor" : "player")}; managed memory {GC.GetTotalMemory(false) / 1048576} MB");
        }
    }
}

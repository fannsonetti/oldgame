using System;
using System.Collections;
using System.IO;
using System.Text;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Once round the planet to the east and once over both poles, on foot and swimming, with the game's own player (GamePlanet in play mode).
    /// The player takes several steps a frame and never tires; the land streams in on the way as it does in the game. Writes to <see cref="Out"/>.</summary>
    public sealed class PlanetRoundTrial : MonoBehaviour
    {
        public static string Out; public static string Part; // "ice" or "east" alone; anything else is all of it
        const int Steps = 5; // ordinary steps of the player in one frame, to save time: a faster player would swing wide at every bend
        readonly StringBuilder report = new StringBuilder(); int checks, failures; PlanetWorld planet; Vector3 carried;
        void Check(bool good, string what) { checks++; if (!good) failures++; Say((good ? "PASS " : "FAIL ") + what); }
        void Say(string what) { report.AppendLine(what); if (!string.IsNullOrEmpty(Out)) File.WriteAllText(Path.Combine(Out, "round.txt"), report.ToString()); }

        IEnumerator Start()
        {
            GameplaySession session = null;
            while (!(session && session.Ready && planet && planet.Local != null && planet.Local.Motor && planet.Local.Motor.controlsReady)) { session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>(); yield return null; }
            planet.Shifted += (region, by) => { if (region == planet.Local.Region) carried += by; };
            Say($"     Scene {gameObject.scene.name}, revision {planet.Plan.Settings.environmentRevision}, {planet.Plan.Settings.sizeKm2} km2, period {planet.Surface.Period} m");
            planet.Local.Body.GetComponent<LocalPlayerInput>().enabled = false;
            if (Part != "east") yield return Squeeze(); if (Part != "ice" && Part != "east") yield return Round(true); if (Part != "ice") yield return Round(false);
            Say($"{checks} checks; failures: {failures}");
        }

        /// <summary>The line round the planet with the least sea, steep ground and mountains on it.</summary>
        double Route(bool north)
        {
            var plan = planet.Plan; int t = planet.Surface.Period; double best = 0; int least = int.MaxValue;
            for (int k = 0; k < 48; k++)
            {
                double across = north ? t / 4.0 + (k - 24) * t * .002 : (k + .5) * t / 48; int bad = 0;
                for (double s = 0; s < t; s += 16) { var p = planet.Surface.Fold(north ? across : s, north ? s : across); int c = plan.Index(p.x, p.z); if (plan.IsSea(c)) bad++; else bad += (plan.Slope(c) > 25 ? 4 : 0) + (plan.Metres(c) > 45 ? 4 : 0); }
                if (bad < least) { least = bad; best = across; }
            }
            return best;
        }

        /// <summary>Into water about 1.6 m deep under the edge of the sea ice, forward until it goes no further, then back out the way it came.</summary>
        IEnumerator Squeeze()
        {
            var plan = planet.Plan; var g = planet.Ground; var motor = planet.Local.Motor; int tried = 0, trapped = 0, sent = 0, burst = 0;
            bool Under() { var at = planet.Local.At; return motor.Swimming && at.y < World.Current.SeaAt(at) - .3f && World.Current.IceOver(at); } // not on top of it
            bool Ice(double x, double z, out double h) { h = g.Height(x, z, out double w); return h < 0 && double.IsNaN(w) && g.UnderIce(x, z); }
            for (int k = 0; k < plan.Cells * 40 && tried < 6 && sent < 24; k++)
            {
                int c = (int)(k * 7919L % plan.Cells); if (!plan.IsSea(c) || plan.ice == null || plan.ice[c] == 0) continue; var p = plan.Centre(c); double x = p.x + (k * 31 % 41 - 20) * .5, z = p.z + (k * 17 % 41 - 20) * .5, h = g.Height(x, z, out double fresh);
                if (h > -1.8 || h < -4 || !double.IsNaN(fresh) || Ice(x, z, out _)) continue; int way = -1; for (int a = 0; a < 8 && way < 0; a++) { double u = Math.Sin(a * Math.PI / 4), v = Math.Cos(a * Math.PI / 4); if (Ice(x + u * 3, z + v * 3, out _) && Ice(x + u * 5, z + v * 5, out double d) && d > -1.9 && d < -1.2) way = a * 45; }
                if (way < 0) continue; sent++; planet.Send(planet.Local, x, z); yield return null; while (!motor.controlsReady || planet.Missing > 0) yield return null; yield return new WaitForSecondsRealtime(1.5f);
                planet.Ground.Height(x, z, out _); var to = planet.Local.Region.Frame.Canonical(planet.Local.At + Vector3.forward, 0); var here = planet.Local.Place; if (to.z < here.z) way += 180; // the frame may lie half-turned
                var start = planet.Local.At; string trace = ""; bool was = false, through = false; float last = Time.time - 1; motor.GetComponent<AnatomicalHealth>().ResetHealth();
                for (float end = Time.time + 6; Time.time < end;) { motor.GetComponent<PlayerStamina>().SetValue(100); motor.Simulate(new PlayerCommand { move = Vector2.up, sprint = true, cameraYaw = way }, Mathf.Min(Time.deltaTime, .034f)); var a = planet.Local.At; if (was && !Under() && World.Current.IceOver(a)) through = true; if (Under() != was || Time.time > last + 1) { was = Under(); last = Time.time; World.Current.GroundAt(a.x, a.z, out float bed); float sea = World.Current.SeaAt(a); trace += $" [{Vector3.Distance(start, a):0.0}m y{a.y - sea:0.00} bed{bed - sea:0.00} h{planet.Local.Body.GetComponent<CharacterController>().height:0.0}{(motor.Swimming ? " swim" : "")}{(World.Current.IceOver(a) ? " iced" : "")}{(was ? " UNDER" : "")}]"; } yield return null; }
                var far = planet.Local.At; float went = Vector3.Distance(start, far); if (!Under()) { if (through) burst++; Say($"       at {x:0}, {z:0} way {way}: did not end under the ice, not counted{trace}"); continue; } tried++;
                for (float end = Time.time + 15; Time.time < end && Under();) { motor.GetComponent<AnatomicalHealth>().ResetHealth(); motor.GetComponent<PlayerStamina>().SetValue(100); motor.Simulate(new PlayerCommand { move = Vector2.up, sprint = true, cameraYaw = way + 180 }, Mathf.Min(Time.deltaTime, .034f)); yield return null; }
                bool still = Under(); if (through) burst++; if (still) trapped++; Say($"       ice at {x:0}, {z:0} way {way}: {went:0.0} m in, {(still ? "TRAPPED, moved " + Vector3.Distance(far, planet.Local.At).ToString("0.00") + " m back" : "out again")}, bed {h:0.0} m, there {far.y - World.Current.SeaAt(far):0.00} m from the surface, body {planet.Local.Body.GetComponent<CharacterController>().height:0.00} m");
            }
            Check(burst == 0, $"Nobody comes up through the ice ({burst} of {sent} did)");
            Check(tried > 2 && trapped == 0, $"One who swims under the edge of the ice in the shallows can turn back ({trapped} of {tried} trapped)");
        }

        const int Step = 4, Wide = 100; // metres between the points of the path, and points to each side of the line
        /// <summary>The easiest way once round, on slopes a player can climb: how far aside it lies at every Step along, or null if there is none.</summary>
        int[] Plan(bool north, double sx, double sz, int turned)
        {
            int length = planet.Surface.Period / Step + 1, wide = Wide * 2 + 1; var high = new float[length * wide]; var sea = new bool[length * wide];
            System.Threading.Tasks.Parallel.For(0, length, a =>
            {
                for (int s = 0; s < wide; s++)
                {
                    double along = a * Step * turned, aside = (s - Wide) * Step * turned; var p = planet.Surface.Fold(north ? sx + aside : sx + along, north ? sz + along : sz + aside);
                    double h = planet.Ground.Height(p.x, p.z, out double w); int k = a * wide + s; bool ice = planet.Ground.Frozen(p.x, p.z, w) > 0; float top = (float)(double.IsNaN(w) ? 0 : w); bool wet = top > h; sea[k] = wet && !ice; high[k] = wet ? top - (ice ? 0 : 1.3f) : (float)h;
                }
            });
            var steep = new bool[high.Length]; // also across the way: one slides off a bank as well as down a wall
            for (int a = 1; a < length - 1; a++) for (int s = 1; s < wide - 1; s++) { int k = a * wide + s; float u = high[k + wide] - high[k - wide], v = high[k + 1] - high[k - 1]; steep[k] = !sea[k] && Mathf.Sqrt(u * u + v * v) > .8f * 2 * Step; }
            // Dial's buckets: every step costs 1 to 60
            var cost = new int[high.Length]; var from = new int[high.Length]; for (int i = 0; i < cost.Length; i++) cost[i] = int.MaxValue; var buckets = new System.Collections.Generic.List<int>[64]; for (int i = 0; i < 64; i++) buckets[i] = new System.Collections.Generic.List<int>();
            cost[Wide] = 0; from[Wide] = -1; buckets[0].Add(Wide); int end = -1, empty = 0;
            for (int c = 0; end < 0 && empty < 64; c++)
            {
                var b = buckets[c & 63]; if (b.Count == 0) { empty++; continue; } empty = 0;
                for (int n = 0; n < b.Count && end < 0; n++)
                {
                    int k = b[n]; if (cost[k] != c) continue; int a = k / wide, s = k % wide; if (a == length - 1) { end = k; break; }
                    for (int da = 0; da <= 1; da++) for (int ds = -1; ds <= 1; ds++)
                    {
                        if (da == 0 && ds == 0 || s + ds < 0 || s + ds >= wide) continue; int e = (a + da) * wide + s + ds; if (steep[e]) continue; float run = Step * (da != 0 && ds != 0 ? 1.41f : 1), rise = (high[e] - high[k]) / run; if (rise > .75f || rise < -1.2f) continue;
                        int next = c + (int)(run * .75f) + (int)(Mathf.Abs(rise) * 25) + (sea[e] ? 6 : 0); if (next >= cost[e]) continue; cost[e] = next; from[e] = k; buckets[next & 63].Add(e);
                    }
                }
                b.Clear();
            }
            if (end < 0) return null; var path = new System.Collections.Generic.List<int>(); for (int k = end; k >= 0; k = from[k]) path.Add(k); path.Reverse(); return path.ToArray();
        }

        IEnumerator Round(bool north)
        {
            string name = north ? "Over both poles" : "East round the planet"; var me = planet.Local; var motor = me.Motor; int t = planet.Surface.Period; double across = Route(north); var way = north ? Vector3.forward : Vector3.right;
            planet.Send(me, north ? across : 40, north ? 40 : across); yield return null; while (!motor.controlsReady || planet.Missing > 0) yield return null; yield return new WaitForSecondsRealtime(3);
            var home = me.Place; var place = home; var start = me.At; var last = start; carried = Vector3.zero; double walked = 0, drift = 0, top = 0, bottom = 0, stillAt = 0; float still = Time.time, began = Time.time, slowest = 0; int shifts = planet.Shifts, falls = 0, bare = 0, swum = 0, frames = 0; string where = ""; int next = 0, furthest = 0; float reached = Time.time;
            // the frame can lie half-turned on the planet: then the way on runs down the canonical axis
            var ahead = planet.Local.Region.Frame.Canonical(start + way * 2, 0); double gone = north ? ahead.z - home.z : ahead.x - home.x; int turned = gone < 0 ? -1 : 1, wide = Wide * 2 + 1;
            var path = Plan(north, home.x, home.z, turned); Check(path != null, $"{name}: there is a way on foot and swimming, within {Wide * Step} m of the line"); if (path == null) yield break; var right = north ? Vector3.right : Vector3.forward;
            // the frame may turn half round at a pole or a fold without moving the body: the way on stays the same in the player's own frame
            while (walked < t)
            {
                var off = me.At - start - carried; walked = Vector3.Dot(off, way); Vector3 Point(int i) => way * (path[i] / wide * Step) + right * ((path[i] % wide - Wide) * Step);
                Vector3 Flat(Vector3 v) { v.y = 0; return v; }
                int near = next; float least = float.MaxValue; for (int i = Math.Max(0, next - 10); i < Math.Min(path.Length, next + 8); i++) { float d = Flat(Point(i) - off).magnitude; if (d < least) { least = d; near = i; } }
                if (near > furthest) { furthest = near; reached = Time.time; } next = near;
                var towards = Flat(Point(Math.Min(path.Length - 1, next + 3)) - off); if (next >= path.Length - 3) towards = way;
                bool climb = motor.Swimming; // out of the water onto ice, a rock or a bank, as a player does
                if (Time.time - reached > (motor.Swimming ? 3 : 1)) towards = Quaternion.Euler(0, ((int)(Time.time * .8f) & 1) == 0 ? 75 : -75, 0) * towards; // round a trunk or boulder on the path
                if (climb && World.Current.IceOver(me.At) && (Time.time - reached) % 5 > 2) towards = off.sqrMagnitude > 1 ? Flat(Point(Math.Max(0, furthest - 6)) - off) : -way; // back from under the ice
                if (walked > stillAt + 1) stillAt = walked; if (furthest > 0 && Time.time - reached < .5f) still = Time.time;
                if (Time.time - still > 30) { foreach (var c in Physics.OverlapSphere(me.At + Vector3.up, 2.5f)) if (!c.transform.IsChildOf(me.Body)) Say($"       near: {(c.transform.parent ? c.transform.parent.name + "/" : "")}{c.name} {c.bounds.size}"); Say($"       heading {towards}, slope {Vector3.Angle(motor.Capture().groundNormal, Vector3.up):0}, speed {motor.Capture().speed:0.0}, swimming {motor.Swimming}, next point {Point(Math.Min(path.Length - 1, next + 3)) - off}, on {next} of {path.Length}"); ScreenCapture.CaptureScreenshot(Path.Combine(Out, north ? "round-north.png" : "round-east.png")); yield return new WaitForSecondsRealtime(1); where = $"stuck at {walked:0} m, place {me.Place.x:0}, {me.Place.z:0}"; break; }
                if (towards == Vector3.zero) towards = way; float yaw = Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg; motor.GetComponent<PlayerStamina>().SetValue(100); motor.GetComponent<AnatomicalHealth>().ResetHealth(); var kept = carried; float dt = Mathf.Min(Time.deltaTime, .034f);
                for (int i = 0; i < Steps; i++) motor.Simulate(new PlayerCommand { move = Vector2.up, sprint = true, jump = climb, cameraYaw = yaw }, dt);
                Physics.SyncTransforms(); yield return null;
                var step = me.At - last - (carried - kept); step.y = 0; var now = me.Place; drift = Math.Max(drift, Math.Abs(planet.Surface.Distance(place.x, place.z, now.x, now.z) - step.magnitude)); place = now; last = me.At;
                if (!World.Current.GroundAt(me.At.x, me.At.z, out float ground)) bare++; else if (me.At.y < ground - 1.5f && !motor.Swimming) falls++;
                double lat = planet.Surface.Direction(now.x, now.z).z; top = Math.Max(top, lat); bottom = Math.Min(bottom, lat); slowest = Mathf.Max(slowest, Time.unscaledDeltaTime); frames++; if (motor.Swimming) swum++;
            }
            Check(walked >= t, $"{name}: {walked:0} of {t} m in {Time.time - began:0} s, {100 * swum / Math.Max(1, frames)}% swimming, {planet.Shifts - shifts} origin moves {where}"); if (walked < t) yield break;
            var past = me.At - start - carried - way * t; past.y = 0; double left = planet.Surface.Distance(home.x, home.z, me.Place.x, me.Place.z);
            Check(Math.Abs(left - past.magnitude) < .05, $"{name}: one period on is the starting place (off by {Math.Abs(left - past.magnitude) * 1000:0} mm)");
            Check(drift < .05, $"{name}: the place follows every step, folds and origin moves too (worst {drift * 1000:0} mm)");
            Check(bare == 0 && falls == 0, $"{name}: there is always ground ({bare} frames without, {falls} under it, of {frames})"); Say($"     Slowest frame {slowest * 1000:0} ms");
            if (north) Check(top > .9 && bottom < -.9, $"{name}: reached latitude {Math.Asin(top) * 57.3:0} and {Math.Asin(bottom) * 57.3:0}");
        }
    }
}

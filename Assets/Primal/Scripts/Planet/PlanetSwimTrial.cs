using System;
using System.Collections;
using System.IO;
using System.Text;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The check of tides and swimming, alone on a planet (GamePlanet in play mode). Runs the clock through a day at a coast: the sea there against the
    /// formula, a shore that floods and falls dry, a river's mouth and a lake, with pictures of high and low water. Writes to <see cref="Out"/>.
    /// </summary>
    public sealed partial class PlanetSwimTrial : MonoBehaviour
    {
        public static string Out; public static bool Sea = true, Swim = true;
        public bool Done;
        readonly StringBuilder report = new StringBuilder(); int checks, failures;
        GameplaySession session; PlanetWorld planet; LocalPlayerInput input;

        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); Write(); }
        void Note(string what) { report.AppendLine("     " + what); Write(); }
        void Write() { if (!string.IsNullOrEmpty(Out)) { Directory.CreateDirectory(Out); File.WriteAllText(Path.Combine(Out, "swim.txt"), report + (Done ? $"{checks} checks; failures: {failures}\n" : "")); } }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; Check(done(), what); }
        static IEnumerator Rest(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(Out, name + ".png")); yield return null; yield return null; }
        Vector3 Me => planet.Local.At;
        IEnumerator Go(double x, double z, string what) { planet.Send(planet.Local, x, z); yield return null; yield return Until(() => planet.Local.Motor.controlsReady && planet.Missing == 0, 40, what); yield return Rest(3); }
        Vector3 Here(double x, double z) => World.Current.Local(new Place { x = x, z = z }, Me, out _);
        void Look(Vector3 at, float pitch) { var d = at - Me; input.view.Face(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, pitch); }

        IEnumerator Start()
        {
            session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>();
            yield return Until(() => session && session.Ready && planet && planet.Local != null && planet.Local.Motor, 60, "The planet game is running");
            if (failures > 0) { Finish(); yield break; }
            input = planet.Local.Body.GetComponent<LocalPlayerInput>(); yield return Rest(3);
            if (Sea) yield return TheTide();
            if (Swim) yield return InTheWater();
            if (Dives) yield return FromTheEdge();
            Finish();
        }
        void Finish() { Done = true; Write(); }

        /// <summary>A place on a sea shore whose ground lies between two heights, with open water deeper than 4 m within 90 m of it.</summary>
        bool Shore(double low, double high, out (double x, double z) at, out (double x, double z) deep)
        {
            var plan = planet.Plan; at = deep = default;
            for (int k = 0; k < plan.Cells; k++)
            {
                int c = (int)((k * 7919L) % plan.Cells); if (plan.river[c] > 0 || plan.temperature[c] < 90 || Math.Abs(plan.Metres(c)) > 2) continue; var p = plan.Centre(c); bool found = false;
                for (int n = 0; n < 64 && !found; n++)
                {
                    var q = (x: p.x + n % 8 * 2 - 7, z: p.z + n / 8 * 2 - 7); double h = planet.Ground.Height(q.x, q.z, out double lake);
                    if (h >= low && h <= high && double.IsNaN(lake) && planet.Tides.Share(q.x, q.z) > .99) { p = q; found = true; }
                }
                if (!found) continue; double water;
                for (int r = 24; r < 90; r += 12) for (int a = 0; a < 12; a++)
                {
                    double x = p.x + r * Math.Cos(a * Math.PI / 6), z = p.z + r * Math.Sin(a * Math.PI / 6);
                    if (planet.Ground.Height(x, z, out water) < -4 && double.IsNaN(water)) { at = p; deep = (x, z); return true; }
                }
            }
            return false;
        }

        IEnumerator TheTide()
        {
            var plan = planet.Plan; var tides = planet.Tides; Note($"Seed {plan.Seed}, {plan.Settings.sizeKm2} km2, tide {session.clock.Tide}%");
            if (!Shore(.1, .35, out var shore, out var deep)) { Note("No low shore found"); yield break; }
            yield return Go(shore.x, shore.z, "Stood on a low shore"); double bed = planet.Ground.Height(shore.x, shore.z, out _);
            double high = 0, low = 0, highAt = 0, lowAt = 0, worst = 0; bool flooded = false, dry = false; float was = 0, quickest = 0;
            for (int i = 0; i < 240; i++)
            {
                session.clock.SetPhase(i / 240.0); yield return null; yield return null; float h = tides.At(shore.x, shore.z); var at = Here(shore.x, shore.z); at.y = (float)(bed + WorldPlan.SeaLevel) + .02f;
                if (h > high) { high = h; highAt = i / 240.0; } if (h < low) { low = h; lowAt = i / 240.0; } if (i > 0) quickest = Mathf.Max(quickest, Mathf.Abs(h - was)); was = h;
                float waves = planet.Waves == null ? 0 : World.Current.SeaAt(at) - (float)WorldPlan.SeaLevel - h; worst = Math.Max(worst, Math.Abs(waves));
                bool wet = World.Current.DepthAt(at) > 0; flooded |= wet; dry |= !wet && h < bed - .3;
            }
            Check(high > .1 && low < -.05, $"Over a day the sea runs from {low:0.00} to {high:0.00} m here, at most {quickest * 1000:0} mm in a 240th of a day");
            Check(worst < .6, $"The waves on top of it stay under {worst:0.00} m"); Check(flooded && dry, $"Ground {bed:0.00} m above mean sea floods and falls dry");
            var sea = Here(deep.x, deep.z); Look(sea, 12);
            foreach (int percent in new[] { 100, 300 }) foreach (var (name, phase) in new[] { ("high", highAt), ("low", lowAt) })
            {
                session.clock.Tide = percent; session.clock.SetPhase(phase); yield return Rest(1.5f); var buoy = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(buoy.GetComponent<Collider>());
                sea = Here(deep.x, deep.z); input.view.enabled = false; var eye = Camera.main.transform; var back = Here(shore.x, shore.z) - sea; back.y = 0; float height = (float)(WorldPlan.SeaLevel) + 5;
                eye.position = new Vector3(sea.x, height, sea.z) + back.normalized * (back.magnitude + 14); eye.LookAt(new Vector3(sea.x, (float)WorldPlan.SeaLevel, sea.z) + back * .6f);
                for (float end = Time.realtimeSinceStartup + .5f; Time.realtimeSinceStartup < end;) { var b = sea + back * .6f; buoy.transform.position = new Vector3(b.x, World.Current.SeaAt(b), b.z); yield return null; }
                yield return Shot($"tide-{percent}-{name}"); Destroy(buoy); input.view.enabled = true;
            }
            // a river's mouth fills with the flood, a lake never moves
            session.clock.Tide = 100; session.clock.SetPhase(highAt); yield return null; yield return null; int mouths = 0, filled = 0, lakes = 0, moved = 0, upstream = 0, stirred = 0;
            for (int c = 0; c < plan.Cells; c++)
            {
                if (plan.IsSea(c) || double.IsNaN(0)) continue; var p = plan.Centre(c); planet.Ground.Height(p.x, p.z, out double water); if (double.IsNaN(water)) continue; float tide = tides.At(p.x, p.z), now = Tides.Fresh((float)water, tide, tides.Drains(p.x, p.z, (float)water));
                if (plan.IsLake(c)) { lakes++; if (Math.Abs(now - water) > .001) moved++; } else if (water < .3 && tide > .3) { mouths++; if (now > water + .05) filled++; } else if (water > 2) { upstream++; if (Math.Abs(now - water) > .001) stirred++; }
            }
            Check(moved == 0, $"{lakes} lake cells keep their level"); Check(stirred == 0, $"{upstream} river cells above 2 m keep theirs"); Check(mouths == 0 || filled > 0, $"{filled} of {mouths} river-mouth cells fill at this high water");
            var rows = FindObjectOfType<OrbitalView>(); Check(rows, "The globe is there to show the same tide");
        }
    }
}

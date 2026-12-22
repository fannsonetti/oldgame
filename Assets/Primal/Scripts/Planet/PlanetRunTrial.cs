using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Primal.Gameplay;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Frame times while sprinting through the densest stand of each forest and over open ground (GamePlanet in play mode): the land and its plants
    /// stream in the whole way. It turns aside when something stops it. Writes to <see cref="Out"/>.</summary>
    public sealed class PlanetRunTrial : MonoBehaviour
    {
        public static string Out;
        readonly StringBuilder report = new StringBuilder();
        void Say(string what) { report.AppendLine(what); if (!string.IsNullOrEmpty(Out)) File.WriteAllText(Path.Combine(Out, "run.txt"), report.ToString()); }

        IEnumerator Start()
        {
            GameplaySession session = null; PlanetWorld planet = null;
            while (!(session && session.Ready && planet && planet.Local != null && planet.Local.Motor && planet.Local.Motor.controlsReady)) { session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>(); yield return null; }
            var plan = planet.Plan; var input = planet.Local.Body.GetComponent<LocalPlayerInput>(); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; int failures = 0;
            foreach (int region in new[] { Biomes.Rainforest, Biomes.Woodland, Biomes.Taiga, Biomes.Grassland })
            {
                int best = -1; for (int c = 0; c < plan.Cells; c++) if (!plan.IsSea(c) && plan.region[c] == region && plan.Slope(c) < 10 && (best < 0 || plan.canopy[c] > plan.canopy[best])) best = c;
                if (best < 0) { Say($"     No {Biomes.All[region].name}"); continue; }
                var p = plan.Centre(best); var motor = planet.Local.Motor; planet.Send(planet.Local, p.x, p.z); yield return null; while (!motor.controlsReady || planet.Missing > 0) yield return null; yield return new WaitForSecondsRealtime(4);
                session.clock.SetPhase(.25 + session.clock.Phase - session.clock.LocalPhase); input.enabled = false; var times = new List<float>(); float yaw = 0, ran = 0, stuck = 0; int turns = 0;
                for (float end = Time.time + 25; Time.time < end;)
                {
                    var from = planet.Local.At; motor.Simulate(new PlayerCommand { move = Vector2.up, sprint = true, cameraYaw = yaw }, Time.deltaTime); input.view.Face(yaw, 5); yield return null;
                    // Sprinting ends in exhaustion after some 100 m; the player then makes 1.4 m a second.
                    float step = Vector3.Distance(from, planet.Local.At); if (step < 20) ran += step; times.Add(Time.unscaledDeltaTime * 1000);
                    stuck = step < Time.deltaTime ? stuck + Time.deltaTime : 0; if (stuck > .3f)
                    {
                        turns++; if (turns <= 8) Say($"       {Biomes.All[region].name} {ran:0} m: speed {motor.Capture().speed:0.0}, grounded {motor.Grounded}, swimming {motor.Swimming}, by " + string.Join(", ", Physics.OverlapCapsule(planet.Local.At + Vector3.up * .4f, planet.Local.At + Vector3.up * 1.5f, .7f).Where(c => !c.transform.IsChildOf(planet.Local.Body.transform)).Select(c => (c.transform.parent ? c.transform.parent.name + "/" : "") + c.name)));
                        yaw += 70; stuck = 0;
                    }
                }
                input.enabled = true; times.Sort(); float At(double share) => times[(int)((times.Count - 1) * share)]; bool good = At(.95) < 33.4f; if (!good) failures++;
                Say($"{(good ? "PASS" : "FAIL")} {Biomes.All[region].name}: {ran:0} m, {turns} turns, median {At(.5):0.0}, 95% {At(.95):0.0}, 99% {At(.99):0.0}, worst {At(1):0.0} ms; {times.Count(t => t > 50)} of {times.Count} frames over 50 ms");
            }
            Say($"4 checks; failures: {failures}");
        }
    }
}

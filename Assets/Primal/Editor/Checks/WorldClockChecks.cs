using System.IO;
using UnityEditor;
using UnityEngine;
using Primal.Gameplay;

namespace Primal.EditorTools
{
    public static class WorldClockChecks
    {
        [MenuItem("PRIMAL/Validate Day and Night")]
        public static void Run()
        {
            var clock = new WorldClock { dayMinutes = 16, nightMinutes = 8, maximumSleepSpeed = 21 };
            clock.Begin(null);
            Require(clock.Phase == WorldClock.Afternoon, "A new world opens in the authored afternoon");
            clock.SetPhase(0);
            clock.Tick(16 * 60, 0, 5);
            Require(clock.Phase == .5 && clock.Speed == 1, "Configured daylight ends at dusk");
            Require(clock.Tick(1, 1, 5) == 5 && clock.Speed == 5, "One of five contributes twenty percent of the extra speed");
            Require(clock.Tick(1, 1, 4) == 6 && clock.Speed == 6, "A departure or death changes the living denominator");
            Require(clock.Tick(1, 1, 5) == 5, "A joining living player changes the denominator");
            long before = clock.GrowthTicks;
            clock.Tick(1, 1, 5);
            Require(clock.GrowthTicks - before == 5 * System.TimeSpan.TicksPerSecond, "Growth receives accelerated world seconds");
            Require(clock.Tick(1, 0, 5) == 0 && clock.Delta == 1 && clock.Speed == 1, "Waking the last sleeper restores normal time");

            Require(clock.Tick(1, 5, 5) == 5 && clock.Speed == 5, "Time accelerates gradually when everyone sleeps");
            clock.Tick(4, 5, 5);
            Require(clock.Speed == 21, "Time reaches the maximum after five seconds");
            clock.Tick(0, 0, 5);

            clock.SetPhase(1 - 2.0 / (8 * 60 * 2));
            float asleep = clock.Tick(1, 5, 5);
            Require(Mathf.Approximately(asleep, 2) && clock.Day == 1 && !clock.IsNight
                && Mathf.Approximately(clock.Delta, 2 + 1 - 2 / 5f), "Dawn caps sleep and the remainder of the frame uses normal time");
            clock.SetPhase(.5);
            clock.Tick(5, 2, 5);
            var guest = new WorldClock();
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            clock.Write(writer); writer.Flush(); stream.Position = 0;
            using var reader = new BinaryReader(stream);
            guest.Read(reader);
            Require(clock.Phase == guest.Phase && clock.Speed == guest.Speed && clock.Elapsed == guest.Elapsed,
                "A guest adopts the authority's phase, speed and world elapsed time");
            clock.Tick(.1f, 2, 5); guest.Predict(.1f);
            Require(System.Math.Abs(clock.Phase - guest.Phase) < .000001, "Guest prediction uses the host's configured durations");

            var bed = BuildingDefinition.Find("bed"); var lean = BuildingDefinition.Find("lean_to");
            Require(bed && bed.sleepQuality > 0, "The bed is a sleeping spot");
            Require(lean && lean.sleepQuality == 0 && lean.shelter >= SleepSpots.CoverNeeded, "The lean-to is shelter, not a bed, and covers a bed beneath it");
            SleepSpots.Rainfall = 0;
            var spots = new SleepSpots();
            Require(spots.Wetness(1) == 0, "Beds start dry and nothing rains yet");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Primal/Shaders/WorldSky.shader");
            Require(shader && !ShaderUtil.ShaderHasError(shader), "Gameplay sky shader imports cleanly");
            Debug.Log("[Primal] Day and night checks passed.");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new System.InvalidOperationException(message);
        }
    }
}

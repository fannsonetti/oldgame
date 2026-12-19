using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// Step 7's check, alone on a planet (GamePlanet in play mode): animals stock the tiles round a player, sleep when everyone has
    /// gone and come back as they were (same ids, places, wounds, fleece), and a herd crosses the z = Period/2 seam and is found again
    /// from the other copy. Writes its report to <see cref="Out"/>.
    /// </summary>
    public sealed class PlanetAnimalTrial : MonoBehaviour
    {
        public static string Out;
        public bool Done;
        readonly StringBuilder report = new StringBuilder(); int checks, failures;
        GameplaySession session; PlanetWorld planet; AnimalField field;

        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); Write(); }
        void Note(string what) { report.AppendLine("     " + what); Write(); }
        void Write() { if (!string.IsNullOrEmpty(Out)) File.WriteAllText(Out, report + (Done ? $"{checks} checks; failures: {failures}\n" : "")); }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; Check(done(), what); }
        static IEnumerator Rest(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }

        Vector3 Me => planet.Local.Motor.transform.position;
        IEnumerator Go(double x, double z, string what) { planet.Send(planet.Local, x, z); yield return null; yield return Until(() => planet.Local.Motor.controlsReady, 30, what); yield return Rest(3.5f); }
        Place Canon(Vector3 local, float yaw = 0) { World.Current.Canonical(local, yaw, out var p); return p; }
        double Apart(Place a, Place b) => planet.Surface.Distance(a.x, a.z, b.x, b.z);
        List<Animal> Living(float reach) => field.animals.Where(a => a && !a.dead && Flat(a.transform.position, Me) <= reach).ToList();
        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        /// <summary>Dry ground of the same region as (x, z), at least 1.5 km from it along the planet.</summary>
        (double x, double z) Away(double x, double z)
        {
            var plan = planet.Plan; int region = plan.region[plan.Index(x, z)]; int period = planet.Surface.Period;
            for (int k = 1; k < 256; k++)
            {
                double ax = x + period * (k % 16) / 16.0, az = (z + period * .5 * (k / 16) / 16.0) % (period * .5);
                if (planet.Surface.Distance(ax, az, x, z) < 1500 || planet.HeightAt(ax, az) < WorldPlan.SeaLevel + 2 || plan.region[plan.Index(ax, az)] != region) continue;
                return (ax, az);
            }
            Note("No dry ground of the same region far away"); return (x + period / 2.0, z);
        }
        static string Regions(Animal a) => JsonUtility.ToJson(new AnimalRecord { regions = a.anatomy.Save() });

        IEnumerator Start()
        {
            session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>();
            yield return Until(() => session && session.Ready && session.Animals && planet && planet.Local != null && planet.Local.Motor, 60, "The planet game is running");
            if (failures > 0) { Finish(); yield break; }
            field = session.Animals; int period = planet.Surface.Period;
            var home = Canon(Me);
            yield return Rest(4);

            // 1. the tiles round one player are stocked about as the preset map stocks the ground round one
            var round = Living(AnimalField.SleepReach);
            foreach (var kind in field.species) Note($"{kind.displayName}: {round.Count(a => a.species == kind)} here (count on the preset map {kind.population.count})");
            Check(round.Count > 0, $"Animals live round the player: {round.Count}, {field.Sleeping} asleep");
            Check(field.animals.All(a => !a || a.dead || Flat(a.transform.position, Me) <= AnimalField.SleepReach), "Every living animal is within reach of the player");

            // 2. remembered: away and back
            var hurt = round.FirstOrDefault(a => a.species.anatomy.wounds) ?? round.FirstOrDefault();
            if (hurt) { field.Strike(hurt.id, ItemId.None, 6); Note($"Hurt {hurt.species.displayName} {hurt.id}"); }
            yield return null;
            var before = round.Where(a => a && !a.dead).ToDictionary(a => a.id, a => (kind: a.species, regions: Regions(a), wool: a.wool));
            var far = Away(home.x, home.z);
            yield return Go(far.x, far.z, $"Went {planet.Surface.Distance(far.x, far.z, home.x, home.z):0} m away");
            int asleep = before.Keys.Count(id => field.IsAsleep(id)), died = before.Keys.Count(id => field.Find(id) && field.Find(id).dead);
            Check(asleep + died == before.Count, $"Everything left behind sleeps: {asleep} of {before.Count} ({died} died first)");
            // those asleep within waking reach of the spot the player returns to must all come back
            var records = new Dictionary<int, AnimalRecord>(); int further = 0;
            foreach (var id in before.Keys) if (field.TryAsleep(id, out var r)) { if (Apart(r.place, home) < AnimalField.WakeReach - 2) records[id] = r; else further++; }
            Note($"{records.Count} sleep within {AnimalField.WakeReach} m of the spot, {further} further"); 
            var there = Living(AnimalField.SleepReach);
            Check(there.Count > 0 && there.All(a => !before.ContainsKey(a.id)), $"Other animals live over there: {there.Count}");
            // each is compared with its sleeping record on the frame it wakes, before it has bled or grown any more
            planet.Send(planet.Local, home.x, home.z); int back = 0, placed = 0, same = 0; var seen = new HashSet<int>();
            for (float until = Time.realtimeSinceStartup + 15; Time.realtimeSinceStartup < until && seen.Count < records.Count; )
            {
                yield return null;
                foreach (var pair in records)
                {
                    if (seen.Contains(pair.Key)) continue; var a = field.Find(pair.Key); if (!a) continue; seen.Add(pair.Key); back++;
                    if (Apart(Canon(a.transform.position), pair.Value.place) < .05) placed++;
                    if (Regions(a) == JsonUtility.ToJson(new AnimalRecord { regions = pair.Value.regions }) && Mathf.Abs(a.wool - pair.Value.wool) < .001f) same++;
                }
            }
            yield return Until(() => planet.Local.Motor.controlsReady, 30, "Came back"); yield return Rest(2);
            Check(back == records.Count, $"All {records.Count} came back ({back})");
            Check(placed == back, $"Each came back where it fell asleep ({placed} of {back} within 5 cm)");
            Check(same == back, $"Each came back with its wounds and fleece ({same} of {back})");
            if (hurt && records.ContainsKey(hurt.id)) Check(records[hurt.id].regions != null && JsonUtility.ToJson(new AnimalRecord { regions = records[hurt.id].regions }) != JsonUtility.ToJson(new AnimalRecord { regions = new AnimalAnatomy(hurt.species).Save() }), "The hurt one slept with its wounds");
            var extra = Living(AnimalField.SleepReach).Where(a => !before.ContainsKey(a.id)).ToList();
            Check(extra.Count == 0, $"No new animals were stocked over the old ones ({extra.Count} new)");

            // 3. a herd crosses the seam, sleeps, and is found again from the other copy
            double seamZ = period / 2.0, seamX = period / 4.0;
            for (int k = 0; k < 64; k++)
            {
                double x = period * (.125 + .25 * k / 64); bool dry = true;
                for (int d = -60; d <= 60 && dry; d += 10) for (int s = -10; s <= 10 && dry; s += 10) dry = planet.HeightAt(x + s, seamZ + d) > WorldPlan.SeaLevel + 1.5;
                if (dry) { seamX = x; break; }
            }
            Note($"Seam at x {seamX:0}, z {seamZ:0}");
            yield return Go(seamX, seamZ - 40, "Stood 40 m before the seam");
            var sheep = field.Species("Sheep");
            var start = World.Current.Local(new Place { x = seamX, z = seamZ - 14 }, Me, out _);
            var edge = World.Current.Local(new Place { x = seamX, z = seamZ - 1 }, Me, out _);
            var across = edge - start; across.y = 0; across.Normalize();
            var herd = new List<Animal>();
            for (int i = 0; i < 4; i++)
            {
                var at = start + new Vector3((i % 2) * 2.5f, 0, (i / 2) * 2.5f); World.Current.GroundAt(at.x, at.z, out at.y);
                var a = field.Spawn(sheep, at, Mathf.Atan2(across.x, across.z) * Mathf.Rad2Deg); a.pack = 900000; a.home = at; herd.Add(a);
            }
            var was = herd.Select(a => a.transform.position).ToArray(); float worst = 0; float end = Time.realtimeSinceStartup + 40, nextPush = 0;
            World.Current.Send(start, out bool startTurned);
            bool Crossed(Animal a) { World.Current.Send(a.transform.position, out bool turned); return turned != startTurned && Vector3.Dot(a.transform.position - edge, across) > 12; }
            while (Time.realtimeSinceStartup < end && !herd.All(a => a && Crossed(a)))
            {
                for (int i = 0; i < herd.Count; i++) { var a = herd[i]; if (!a) continue; worst = Mathf.Max(worst, Flat(a.transform.position, was[i])); was[i] = a.transform.position; }
                if (Time.realtimeSinceStartup >= nextPush)
                {
                    nextPush = Time.realtimeSinceStartup + .5f;
                    foreach (var a in herd) if (a && !Crossed(a)) a.brain.Flee(a.transform.position, a.transform.position - across * 8);
                }
                yield return null;
            }
            Check(herd.All(a => a && !a.dead), "The herd is whole");
            Check(herd.All(a => a && Crossed(a)), $"Every sheep crossed onto the half-turned copy ({herd.Count(a => a && Crossed(a))} of {herd.Count})");
            Check(worst < 1, $"No sheep jumped on the way ({worst:0.00} m in one frame at most)");
            var middle = Vector3.zero; foreach (var a in herd) middle += a.transform.position; middle /= herd.Count;
            Check(herd.All(a => Flat(a.transform.position, middle) < 15), "The herd kept together");
            var ids = herd.Select(a => a.id).ToList(); var heads = herd.ToDictionary(a => a.id, a => Canon(a.transform.position));
            var gone = Away(seamX, seamZ - 20);
            yield return Go(gone.x, gone.z, $"Went {planet.Surface.Distance(gone.x, gone.z, seamX, seamZ):0} m away from the herd");
            Check(ids.All(field.IsAsleep), "The herd sleeps");
            var slept = new Dictionary<int, Place>(); foreach (var id in ids) if (field.TryAsleep(id, out var r)) slept[id] = r.place;
            planet.Send(planet.Local, seamX, seamZ + 40); var off = new Dictionary<int, double>();
            for (float until = Time.realtimeSinceStartup + 15; Time.realtimeSinceStartup < until && off.Count < ids.Count; )
            {
                yield return null; // measured on the frame each wakes
                foreach (var id in ids) { var a = field.Find(id); if (a && !off.ContainsKey(id)) off[id] = slept.ContainsKey(id) ? Apart(Canon(a.transform.position), slept[id]) : -1; }
            }
            yield return Until(() => planet.Local.Motor.controlsReady, 30, "Came back on the far side of the seam"); yield return Rest(1);
            var woke = ids.Select(field.Find).Where(a => a).ToList();
            Check(woke.Count == ids.Count, $"The herd woke ({woke.Count} of {ids.Count})");
            Check(off.Count == ids.Count && off.Values.All(d => d >= 0 && d < .05), $"Each sheep woke where it fell asleep ({string.Join(", ", off.Values.Select(d => d.ToString("0.000")))} m)");
            Check(woke.All(a => Flat(a.transform.position, Me) < 80), "They woke at the copy beside the player");
            Check(woke.All(a => a.pack == 900000), "Still one herd");
            Finish();
        }

        void Finish() { Done = true; Write(); Debug.Log($"[Primal] Planet animal trial: {checks} checks, {failures} failures"); }
    }
}

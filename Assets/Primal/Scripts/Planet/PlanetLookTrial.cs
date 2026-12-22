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
    /// <summary>
    /// The check of steps 8 and 9, alone on a planet (GamePlanet in play mode). Ground and water: the heights the water shader reads against the planet's
    /// own, before and after the origin moves, ice that can be stood on, and pictures of a coast, a river, under water and ice. The map: the marker on
    /// every page against the plan's cell under that pixel, its heading, page turning, and the explored map growing on a walk. Writes to <see cref="Out"/>.
    /// </summary>
    public sealed class PlanetLookTrial : MonoBehaviour
    {
        public static string Out; public static bool Water = true, Map = true;
        public bool Done;
        readonly StringBuilder report = new StringBuilder(); int checks, failures;
        GameplaySession session; PlanetWorld planet; LocalPlayerInput input; MapPanel map;

        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); Write(); }
        void Note(string what) { report.AppendLine("     " + what); Write(); }
        void Write() { if (!string.IsNullOrEmpty(Out)) File.WriteAllText(Path.Combine(Out, "look.txt"), report + (Done ? $"{checks} checks; failures: {failures}\n" : "")); }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; Check(done(), what); }
        static IEnumerator Rest(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(Out, name + ".png")); yield return null; yield return null; }
        Vector3 Me => planet.Local.At;
        IEnumerator Go(double x, double z, string what) { planet.Send(planet.Local, x, z); yield return null; yield return Until(() => planet.Local.Motor.controlsReady && planet.Missing == 0, 40, what); yield return Rest(3); }
        void Look(Vector3 at, float pitch) { var d = at - Me; input.view.Face(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, pitch); }

        IEnumerator Start()
        {
            session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>();
            yield return Until(() => session && session.Ready && planet && planet.Local != null && planet.Local.Motor && FindObjectOfType<MapPanel>(), 60, "The planet game is running");
            if (failures > 0) { Finish(); yield break; }
            input = planet.Local.Body.GetComponent<LocalPlayerInput>(); map = FindObjectOfType<MapPanel>(); yield return Rest(3);
            if (Water) yield return GroundAndWater();
            if (Map) yield return TheMap();
            Finish();
        }
        void Finish() { Done = true; Write(); }

        // ------------------------------------------------------------------ step 8
        /// <summary>A cell that fits, and the nearest dry standing place within 120 m of it.</summary>
        bool Spot(Func<int, bool> fits, out (double x, double z) there, out (double x, double z) stand)
        {
            var plan = planet.Plan; there = stand = default;
            for (int k = 0; k < plan.Cells; k++)
            {
                int c = (int)((k * 7919L) % plan.Cells); if (!fits(c)) continue; there = plan.Centre(c);
                for (int r = 8; r < 120; r += 8) for (int a = 0; a < 16; a++)
                {
                    double x = there.x + r * Math.Cos(a * Math.PI / 8), z = there.z + r * Math.Sin(a * Math.PI / 8), h = planet.Ground.Height(x, z, out double water);
                    if (h > .8 && h < 12 && (double.IsNaN(water) || h > water + .3)) { stand = (x, z); return true; }
                }
            }
            return false;
        }

        IEnumerator Heights(string when)
        {
            yield return new WaitForEndOfFrame();
            var t = Shader.GetGlobalTexture("_PlanetGround") as RenderTexture; var place = Shader.GetGlobalVector("_PlanetGroundPlace"); var scale = Shader.GetGlobalVector("_PlanetGroundScale");
            var copy = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear); Graphics.Blit(t, copy); RenderTexture.active = copy;
            var read = new Texture2D(t.width, t.height, TextureFormat.RFloat, false, true); read.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); read.Apply(); RenderTexture.active = null; RenderTexture.ReleaseTemporary(copy);
            float worst = 0; int n = 0;
            for (int j = -150; j <= 150; j += 25) for (int i = -150; i <= 150; i += 25)
            {
                var at = new Vector3(Mathf.Round(Me.x) + i, 0, Mathf.Round(Me.z) + j); int size = t.width, u = ((Mathf.RoundToInt(at.x - place.x) % size) + size) % size, v = ((Mathf.RoundToInt(at.z - place.y) % size) + size) % size;
                float drawn = read.GetPixel(u, v).r * scale.x + scale.y; World.Current.GroundAt(at.x, at.z, out float real); worst = Mathf.Max(worst, Mathf.Abs(drawn - real)); n++;
            }
            Destroy(read); Check(worst < .06f, $"The water shader's heights match the ground {when}: {worst:0.000} m off at most over {n} points");
        }

        IEnumerator GroundAndWater()
        {
            var plan = planet.Plan; Note($"Seed {plan.Seed}, {plan.Settings.sizeKm2} km2"); yield return Shot("ground"); yield return Heights("at the start");
            if (Spot(c => plan.IsSea(c) && plan.ice[c] == 0 && plan.Metres(c) < -2 && plan.Metres(c) > -8 && plan.temperature[c] > 90, out var there, out var stand))
            {
                yield return Go(stand.x, stand.z, "Stood at a coast"); var sea = World.Current.Local(new Place { x = there.x, z = there.z }, Me, out _);
                Look(sea, 15); yield return Rest(1.5f); yield return Shot("coast"); yield return Heights("at the coast");
                planet.ForceShift(); yield return null; yield return null; yield return Heights("after the origin moved"); yield return Shot("coast-after-shift");
                // a float at the height gameplay gives the sea
                sea = World.Current.Local(new Place { x = there.x, z = there.z }, Me, out _); var buoy = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(buoy.GetComponent<Collider>());
                for (float end = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < end;) { buoy.transform.position = new Vector3(sea.x, World.Current.SeaAt(sea), sea.z); yield return null; }
                var eye = Camera.main; input.view.enabled = false; eye.transform.position = sea + new Vector3(4, 0, 4); eye.transform.position = new Vector3(eye.transform.position.x, World.Current.SeaAt(sea) + 1.5f, eye.transform.position.z); eye.transform.LookAt(buoy.transform); yield return null; yield return Shot("buoy");
                eye.transform.position = new Vector3(sea.x + 3, (float)WorldPlan.SeaLevel - 1.3f, sea.z + 3); eye.transform.rotation = Quaternion.LookRotation(new Vector3(-1, -.1f, -1)); yield return null; yield return Shot("under-the-sea"); input.view.enabled = true; Destroy(buoy);
            }
            else Note("No coast found");
            if (Spot(c => plan.river[c] > 4 && plan.temperature[c] > 80, out there, out stand)) { yield return Go(stand.x, stand.z, "Stood by a river"); Look(World.Current.Local(new Place { x = there.x, z = there.z }, Me, out _), 25); yield return Rest(1.5f); yield return Shot("river"); } else Note("No river found");
            yield return OnIce("sea", c => plan.IsSea(c) && plan.ice[c] > 110 && plan.Metres(c) < -3, double.NaN);
            yield return OnIce("river", c => plan.river[c] > 4 && plan.temperature[c] < 30, 0);
        }

        IEnumerator OnIce(string what, Func<int, bool> fits, double fresh)
        {
            var plan = planet.Plan;
            for (int c = 0; c < plan.Cells; c++)
            {
                if (!fits(c)) continue; var p = plan.Centre(c); double h = planet.Ground.Height(p.x, p.z, out double water); if (double.IsNaN(fresh) != double.IsNaN(water) || planet.Ground.Frozen(p.x, p.z, water) < .1) continue;
                yield return Go(p.x, p.z, $"Went to frozen {what}"); float top = double.IsNaN(water) ? World.Current.SeaAt(Me) + .1f : (float)(water + WorldPlan.SeaLevel) + .1f; // the tide lifts the ice of the sea
                Check(Mathf.Abs(Me.y - top) < .3f, $"The player stands on the {what} ice: feet {Me.y - top:0.00} m from its top, {top - (float)(h + WorldPlan.SeaLevel):0.0} m over the bed");
                Check(!PlayerSurvival.WaterAt(Me, out _, out _), $"Feet on {what} ice are dry"); input.view.Face(0, 18); yield return Rest(1); yield return Shot("ice-" + what); yield break;
            }
            Note($"No frozen {what} on this planet");
        }

        // ------------------------------------------------------------------ step 9
        IEnumerator TheMap()
        {
            yield return Until(() => map.PagesReady, 60, "The map's pages are drawn"); if (!map.PagesReady) yield break;
            var plan = planet.Plan; int period = planet.Surface.Period; var places = new List<(double x, double z, string name)> { (planet.Local.Place.x, planet.Local.Place.z, "where the player is") };
            // dry ground nearest to each pole, to longitude 180 and beyond the fold
            foreach (var (name, want) in new (string, Func<(double x, double y, double z), double>)[] { ("the north pole", d => d.z), ("the south pole", d => -d.z), ("longitude 180", d => -d.x), ("longitude 0", d => d.x) })
            {
                int best = -1; double most = double.MinValue; for (int c = 0; c < plan.Cells; c++) { if (plan.IsSea(c)) continue; var p = plan.Centre(c); double v = want(planet.Surface.Direction(p.x, p.z)); if (v > most) { most = v; best = c; } }
                if (best >= 0) { var p = plan.Centre(best); places.Add((p.x, p.z, name)); }
            }
            foreach (var (x, z, name) in places)
            {
                yield return Go(x, z, "Went to " + name); map.SetOpen(true); yield return null; yield return null;
                foreach (float yaw in new[] { 0f, 90f })
                {
                    input.view.Face(yaw, 10); yield return null; yield return null; var mark = map.MarkerNow(); var at = planet.Local.Place;
                    double off = mark.cell < 0 ? -1 : planet.Surface.Distance(at.x, at.z, plan.Centre(mark.cell).x, plan.Centre(mark.cell).z), allowed = mark.metresPerPixel * 1.5 + WorldPlan.Cell;
                    Check(off >= 0 && off <= allowed, $"{name}: the mark on {mark.page} lies on the land under the player, {off:0} m off (allowed {allowed:0})");
                    // walk the heading on the page: the pixel ahead must be ground ahead of the player
                    // (a metre on the plane is not quite one on the globe, so the nearest of several distances is taken: what is left is the error of direction)
                    int cell = map.CellAhead(8); double stray = double.MaxValue, wrong = double.MaxValue, reach = mark.metresPerPixel * 8; if (cell < 0) { Note(name + ": too near the page's edge to check the arrow"); continue; }
                    for (float s = .5f; s <= 2; s += .05f)
                        foreach (float turn in new[] { 0f, 90f, 180f, 270f })
                        {
                            World.Current.Canonical(Me + Quaternion.Euler(0, yaw + turn, 0) * Vector3.forward * (float)(reach * s), 0, out var front); double d = planet.Surface.Distance(front.x, front.z, plan.Centre(cell).x, plan.Centre(cell).z);
                            if (turn == 0) stray = Math.Min(stray, d); else wrong = Math.Min(wrong, d);
                        }
                    Check(stray < reach * .25 + WorldPlan.Cell && stray < wrong * .5, $"{name}: the arrow at yaw {yaw:0} points where the player looks, {stray:0} m beside the line after {reach:0} m");
                }
                yield return Shot("map-" + name.Replace(' ', '-'));
                map.SetOpen(false); yield return null;
            }
            // a walk with the game's movement: the explored map grows
            yield return Go(places[0].x, places[0].z, "Back for a walk"); int before = map.CellsExplored; var from = planet.Local.Place; input.enabled = false; float walked = 0; var last = Me;
            for (float end = Time.realtimeSinceStartup + 40; Time.realtimeSinceStartup < end && walked < 120;)
            {
                float yaw = 0, best = -1; for (int k = 0; k < 8; k++) { float a = 0; for (int s = 4; s <= 40; s += 4) { var q = Me + Quaternion.Euler(0, k * 45, 0) * Vector3.forward * s; if (World.Current.GroundAt(q.x, q.z, out float h) && h > WorldPlan.SeaLevel + 1) a += 1; else break; } if (k == 0) a += .5f; if (a > best) { best = a; yaw = k * 45; } }
                planet.Local.Motor.Simulate(new PlayerCommand { move = Vector2.up, cameraYaw = yaw, sprint = true }, Time.deltaTime); yield return null; var step = Me - last; step.y = 0; if (step.magnitude < 5) walked += step.magnitude; last = Me;
            }
            input.enabled = true; yield return null;
            Check(map.CellsExplored > before, $"Walking {walked:0} m ({planet.Surface.Distance(from.x, from.z, planet.Local.Place.x, planet.Local.Place.z):0} m as the crow flies) explored {map.CellsExplored - before} more cells (had {before})");
            map.RevealRegion(-1); map.SetOpen(true); yield return null;
            for (int k = 0; k < 3; k++) { yield return null; yield return Shot("map-page-" + map.MarkerNow().page); string was = map.MarkerNow().page; map.Turn(1); yield return null; Check(map.MarkerNow().page != was, $"The page turned from {was} to {map.MarkerNow().page}"); }
            map.SetOpen(false);
        }
    }
}

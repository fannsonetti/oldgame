#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// Pictures of a planet from chosen places in the real game (GamePlanet in play mode). Reads Temp/PlanetViews/request.json, goes to each
    /// view, waits for ground and plants, and saves name.png there with the milliseconds a frame took. PRIMAL/World/Take Planet Views starts it.
    /// </summary>
    public sealed class PlanetViewTrial : MonoBehaviour
    {
        const string Folder = "Temp/PlanetViews", Asked = "Primal.PlanetViews";
        /// <summary>One picture: a plan cell (or -1 for the arrival), metres east and north of it, a heading, a pitch (down is positive) and the eye's height.</summary>
        [Serializable] public sealed class Shot { public string name; public int cell = -1; public float east, north, yaw, pitch, eye = 1.7f, hour = 10; public bool under; }
        [Serializable] public sealed class Request { public int seed = 1; public WorldSettings world; public string weather = "clear"; public Shot[] shots; public bool stay; }

        static Request Read() => JsonUtility.FromJson<Request>(File.ReadAllText(Folder + "/request.json"));

        [MenuItem("PRIMAL/World/Take Planet Views")]
        static void Take()
        {
            if (EditorApplication.isPlaying || !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetBool(Asked, true); UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/GamePlanet.unity"); EditorApplication.EnterPlaymode();
        }

        /// <summary>The planet that the pictures are of, in place of the scene's own.</summary>
        internal static void Choose(ref int seed, ref WorldSettings settings)
        {
            if (!SessionState.GetBool(Asked, false)) return; SessionState.SetBool(Asked, false);
            var r = Read(); seed = r.seed; if (r.world != null && r.world.sizeKm2 > 0) settings = r.world; new GameObject("Planet views").AddComponent<PlanetViewTrial>().request = r;
        }

        Request request;

        IEnumerator Start()
        {
            var log = new StringWriter(CultureInfo.InvariantCulture); string done = Folder + "/done.txt"; File.Delete(done); Application.runInBackground = true;
            var session = FindObjectOfType<GameplaySession>(); float give = Time.realtimeSinceStartup + 90; PlanetWorld planet = null;
            while (Time.realtimeSinceStartup < give) { planet = planet ? planet : FindObjectOfType<PlanetWorld>(); if (session && session.Ready && planet && planet.Local != null && planet.Local.Motor && planet.Local.Motor.controlsReady) break; yield return null; }
            if (!planet || planet.Local == null) { File.WriteAllText(done, "FAIL the planet did not start"); yield break; }
            var input = planet.Local.Body.GetComponent<LocalPlayerInput>(); if (session.Weather) session.Weather.SetWeather(new[] { request.weather, "1" }, planet.Local.At, true);
            foreach (var r in planet.Local.Body.GetComponentsInChildren<Renderer>()) r.enabled = false;
            var scatter = FindObjectOfType<WorldScatter>(); foreach (var c in FindObjectsOfType<Canvas>()) if (c.renderMode == RenderMode.ScreenSpaceOverlay && c.GetComponent<GameplayHud>()) c.enabled = false;
            foreach (var shot in request.shots)
            {
                var place = planet.Plan.Centre(shot.cell < 0 ? planet.Plan.start : shot.cell); double x = place.x + shot.east, z = place.z + shot.north;
                input.view.enabled = true; planet.Send(planet.Local, x, z); yield return null; float began = Time.realtimeSinceStartup, end = began + 40; while (Time.realtimeSinceStartup < began + 1.5f) yield return null; // the streams notice the move
                session.SetHour(shot.hour); // by the sun where the player stands now
                while ((!planet.Local.Motor.controlsReady || planet.Missing > 0) && Time.realtimeSinceStartup < end) yield return null;
                int chunks = -1; for (float since = Time.realtimeSinceStartup; Time.realtimeSinceStartup < Mathf.Min(since + 1.5f, end);) { int now = scatter ? scatter.LoadedChunks + scatter.Waiting * 1000 : 0; if (now != chunks) since = Time.realtimeSinceStartup; chunks = now; yield return null; } // it plans every 0.4 s
                foreach (var r in planet.Local.Body.GetComponentsInChildren<Renderer>()) r.enabled = false;
                var eye = Camera.main; input.view.enabled = false; double h = planet.Ground.Height(x, z, out double water), top = shot.under ? h : Math.Max(h, double.IsNaN(water) ? 0 : water);
                var at = World.Current.Local(new Place { x = x, z = z }, planet.Local.At, out float turn); at.y = (float)(top + WorldPlan.SeaLevel) + shot.eye;
                for (int k = 0; k < 12; k++) { eye.transform.SetPositionAndRotation(at, Quaternion.Euler(shot.pitch, shot.yaw + turn, 0)); yield return null; }
                float from = Time.realtimeSinceStartup; for (int k = 0; k < 20; k++) { eye.transform.SetPositionAndRotation(at, Quaternion.Euler(shot.pitch, shot.yaw + turn, 0)); yield return null; }
                float ms = (Time.realtimeSinceStartup - from) * 50; yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Folder + "/" + shot.name + ".png"); yield return null; yield return null;
                int cell = planet.Plan.Index(x, z); log.WriteLine($"{shot.name}: cell {cell}, {h:0.0} m, {(planet.Plan.IsSea(cell) ? "sea" : Biomes.All[planet.Plan.region[cell]].name)}, {ms:0.0} ms a frame, ready after {from - began:0.0} s");
            }
            input.view.enabled = true; File.WriteAllText(done, log.ToString()); if (!request.stay) EditorApplication.ExitPlaymode();
        }
    }
}
#endif

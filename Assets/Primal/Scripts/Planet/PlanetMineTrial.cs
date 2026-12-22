using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal.Planet
{
    /// <summary>
    /// The check of earthworks, in play mode, on a saved planet of its own that it deletes afterwards. Digs a shaft, a tunnel, a chamber and a
    /// slope, walks them, and looks at them again after the origin moved, after the tiles were let go, and after the world was read back from
    /// its file. Then a seam, a building undermined, the hoe's work, and what a guest would be told (in this process: not a network trial).
    /// Writes to <see cref="Out"/>.
    /// </summary>
    public sealed class PlanetMineTrial : MonoBehaviour
    {
        public static string Out; public static bool OnlyRims; public bool Done;
        const string World1 = "Mine trial (safe to delete)";
        readonly StringBuilder report = new StringBuilder(); int checks, failures;
        GameplaySession session; PlanetWorld planet; LocalPlayerInput input; SaveData save;
        readonly List<double> show = new List<double>(), whole = new List<double>();
        struct Spot { public double x, y, z; public bool roofed; }
        readonly List<Spot> spots = new List<Spot>(); // the middle of what was dug, metres above the sea

        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); Write(); }
        void Note(string what) { report.AppendLine("     " + what); Write(); }
        void Write() { if (string.IsNullOrEmpty(Out)) return; Directory.CreateDirectory(Out); File.WriteAllText(Path.Combine(Out, "mine.txt"), report + (Done ? $"{checks} checks; failures: {failures}\n" : "")); }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; Check(done(), what); }
        static IEnumerator Rest(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(Out, name + ".png")); yield return null; yield return null; }
        IEnumerator Picture(string name, Vector3 eye, Vector3 at) { session.clock.SetPhase(.2 + session.clock.Phase - session.clock.LocalPhase); yield return Rest(.3f); input.view.enabled = false; var c = Camera.main.transform; c.position = eye; c.LookAt(at); yield return null; c.position = eye; c.LookAt(at); yield return Shot(name); input.view.enabled = true; }

        Vector3 Me => planet.Local.At; PlayerMotor Motor => planet.Local.Motor; PlanetMines Mines => planet.Mines;
        const float Sea = (float)WorldPlan.SeaLevel;
        Vector3 Here(double x, double y, double z) { var p = World.Current.Receive(new Vector3((float)x, 0, (float)z), Me, out _); p.y = (float)y + Sea; return p; }
        IEnumerator Go(double x, double z, string what) { planet.Send(planet.Local, x, z); yield return null; yield return Until(() => Motor.controlsReady && planet.Missing == 0, 60, what); yield return Rest(2); }

        void OnEnable() => Application.logMessageReceived += Logged;
        void OnDisable() => Application.logMessageReceived -= Logged;
        void Logged(string text, string stack, LogType type) { if ((type == LogType.Exception || type == LogType.Error) && !text.StartsWith("Invalid editor window")) Check(false, "No errors: " + text.Split('\n')[0] + " | " + string.Join(" < ", stack.Split('\n').Take(4))); }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); var settings = WorldSettings.ProceduralPlanet(); settings.sizeKm2 = 4; save = SaveSystem.Create(World1, "3", 1, settings); string id = save.id;
            yield return Enter("The planet opens from a new save"); if (failures > 0) { Finish(); yield break; }
            if (OnlyRims) { yield return Rims(); Finish(); yield break; }
            double ox = 0, oz = 0, top = 0; bool found = false;
            for (int k = 0; k < planet.Plan.Cells && !found; k++)
            {
                int c = (int)((k * 7919L) % planet.Plan.Cells); (ox, oz) = planet.Plan.Centre(c); ox = Math.Round(ox); oz = Math.Round(oz); if (oz < 80 || oz > planet.Surface.Half - 80) continue; found = true;
                for (int i = -8; i <= 8 && found; i++) for (int j = -4; j <= 8 && found; j++) { double h = planet.Ground.Height(ox + i * 3, oz + j * 3, out double w); if (h < 6 || h > 40 || !double.IsNaN(w) || Math.Abs(h - planet.Ground.Height(ox, oz, out _)) > 2.5) found = false; }
            }
            Check(found, $"Found dry, fairly level ground at {ox:0}, {oz:0}"); if (!found) { Finish(); yield break; }
            yield return Go(ox - 4, oz, "Stood beside the place to dig"); top = planet.Ground.Height(ox, oz, out _); Note($"Ground {top:0.0} m above the sea");

            yield return DigMine(ox, oz, top); Census("as dug");
            yield return Walk(ox, oz, top);
            yield return Pictures(ox, oz, top, "dug");
            planet.ForceShift(); yield return Rest(1.5f); Census("after the origin moved");
            string before = Print(); int blocks = planet.MineBlocks;
            yield return Go(ox + planet.Surface.Period * .4, oz, "Went far away"); yield return Rest(1);
            Check(planet.MineBlocks == 0, $"No mine block stands while nobody is near ({blocks} stood before, {planet.MineBlocks} now)"); Mines.Rest(-1); Check(Mines.Loaded == 0, $"The excavation is packed away ({Mines.Loaded} blocks in memory)"); Check(Print() == before, "What was packed is what was dug");
            yield return Go(ox - 4, oz, "Came back"); yield return Rest(2); Census("after its tiles were let go and made again"); Wound();

            yield return Hands(ox, oz); yield return Surface(ox, oz); yield return Undermine(ox, oz); yield return Seam(); Guest();
            Times();

            before = Print(); string ground = string.Join(";", planet.Ground.Edits.Capture().Select(r => r.tile + r.data)); session.MarkDirty(); session.SaveWorld();
            var clock = System.Diagnostics.Stopwatch.StartNew(); save = SaveSystem.ListSaves().Find(s => s.id == id); Check(save != null && save.planet != null && save.planet.mines.Count == Mines.Tiles, $"The file holds the dug tiles ({save?.planet?.mines?.Count})");
            Note($"Mines in the file: {save.planet.mines.Sum(m => m.data.Length)} characters for {Mines.Tiles} tiles; heights {save.planet.ground.Sum(m => m.data.Length)}; a world of {JsonUtility.ToJson(save).Length} characters read in {clock.Elapsed.TotalMilliseconds:0} ms");
            yield return Enter("The world opens again from its file"); Check(Print() == before, "The same rock is missing"); Check(string.Join(";", planet.Ground.Edits.Capture().Select(r => r.tile + r.data)) == ground, "The same ground was moved");
            yield return Go(ox - 4, oz, "Back at the mine"); yield return Rest(2); Census("after the world was read from its file"); Wounds(); yield return Pictures(ox, oz, top, "reopened");
            Finish();
        }

        void Finish() { var mine = SaveSystem.ListSaves().Find(s => s.worldName == World1 && save != null && s.id == save.id); SaveSystem.Current = null; if (mine != null) SaveSystem.Delete(mine); Done = true; Write(); }
        string Print() => string.Join(";", Mines.Capture().Select(r => r.tile + ":" + r.data));

        IEnumerator Enter(string what)
        {
            SaveSystem.Current = save; SceneManager.LoadScene("GamePlanet"); yield return null; yield return null;
            session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>();
            yield return Until(() => session && session.Ready && planet && planet.Local != null && planet.Local.Motor && Motor.controlsReady, 120, what); if (!session || !session.Ready) yield break;
            input = planet.Local.Body.GetComponent<LocalPlayerInput>(); yield return Rest(2); Check(session.Groundwork, "Earthworks are ready");
        }

        // ------------------------------------------------------------------ part-worked trees and boulders
        readonly List<(int id, string what, int left, int whole, Vector3 canonical)> wounds = new List<(int, string, int, int, Vector3)>();
        /// <summary>Chops into the nearest tree and breaks into the nearest boulder, without finishing either.</summary>
        void Wound()
        {
            var field = session.ResourceNodes; var me = Motor.transform.position;
            foreach (bool tree in new[] { true, false })
            {
                var s = field.sources.Where(x => WorldScatter.Owns(x) && x.visual && x.landmark == null && !x.timber && x.remaining == x.yield && x.yield > 2 && (tree ? x.punch && x.label == "Tree" : x.IsStone && !x.IsPickup)).OrderBy(x => (x.position - me).sqrMagnitude).FirstOrDefault();
                Check(s != null, "There is a " + (tree ? "tree" : "boulder") + " to work on"); if (s == null) continue;
                for (int i = 0; i < 20 && s.remaining == s.yield; i++) field.Use(s, s.position + Vector3.back * 1.5f, out _, ItemId.HandAxe, s.position + Vector3.up);
                Check(s.remaining > 0 && s.remaining < s.yield, $"The {s.label} is part worked ({s.remaining} of {s.yield} left)"); wounds.Add((s.id, s.label, s.remaining, s.yield, World.Current.Send(s.position, out _)));
            }
        }

        void Wounds()
        {
            foreach (var w in wounds)
            {
                var at = World.Current.Receive(w.canonical, Motor.transform.position, out _); var s = session.ResourceNodes.Get(w.id) ?? session.Scatter.LoadSource(w.id, at);
                Check(s != null && s.remaining == w.left, $"The {w.what} is still part worked after the file was read ({(s == null ? -1 : s.remaining)} of {w.whole} left, {w.left} before)");
            }
        }

        // ------------------------------------------------------------------ the rim
        /// <summary>Pits on a hillside, looked out of from just under their edge on every side: no sky may show between the terrain and the dug ground.</summary>
        IEnumerator Rims()
        {
            double x = 0, z = 0; bool found = false;
            for (int k = 0; k < planet.Plan.Cells && !found; k++)
            {
                (x, z) = planet.Plan.Centre((int)((k * 7919L) % planet.Plan.Cells)); x = Math.Round(x) + .4; z = Math.Round(z) + .4; if (z < 80 || z > planet.Surface.Half - 80) continue;
                double h = planet.Ground.Height(x, z, out double w), up = Math.Max(Math.Abs(planet.Ground.Height(x + 6, z, out _) - h), Math.Abs(planet.Ground.Height(x, z + 6, out _) - h)) / 6; found = h > 6 && double.IsNaN(w) && up > .3 && up < .6;
            }
            Check(found, $"Found a hillside at {x:0}, {z:0}"); if (!found) yield break; yield return Go(x - 5, z, "Stood on the hillside");
            for (int i = 0; i < 4; i++) Blow(x + i * .6, planet.Ground.Height(x + i * .6, z, out _) - .3, z); yield return Rest(1); Check(Holes() > 0, $"{Holes()} m2 of terrain left out");
            for (int n = 0; n < 12; n++)
            {
                double a = n * Math.PI / 6, dx = Math.Cos(a), dz = Math.Sin(a), cx = x + .9, up = planet.Ground.Height(cx + dx * 2, z + dz * 2, out _);
                if (n < 8) yield return Picture("rim" + (n + 12).ToString("00"), Here(cx - dx * .5, up - .12, z - dz * .5), Here(cx + dx * 2, up, z + dz * 2)); // level with the edge
                yield return Picture("rim" + n.ToString("00"), Here(cx - dx * .5, planet.Ground.Height(cx - dx * .5, z - dz * .5, out _) - .25, z - dz * .5), Here(cx + dx * 2, up, z + dz * 2));
            }
        }

        // ------------------------------------------------------------------ digging
        bool Blow(double x, double y, double z, GroundWork work = GroundWork.Dig)
        {
            var at = Here(x, y, z); var op = new GroundOp { work = work, position = at, tool = GroundRules.Tool(work) }; var clock = System.Diagnostics.Stopwatch.StartNew();
            bool done = session.Groundwork.Execute(op, at - Vector3.up * 1.2f); if (done) { whole.Add(clock.Elapsed.TotalMilliseconds); show.Add(planet.LastChange); } return done;
        }

        /// <summary>Digs a way as high as a person from one point to another, its middle as given.</summary>
        IEnumerator Way(Vector3 from, Vector3 to, bool tall, bool roofed)
        {
            int n = Mathf.CeilToInt(Vector3.Distance(from, to) / .45f), made = 0;
            for (int i = 0; i <= n; i++)
            {
                var p = Vector3.Lerp(from, to, i / (float)n); if (Blow(p.x, p.y, p.z)) made++; if (tall) { Blow(p.x, p.y + .7f, p.z); }
                if (i % 4 == 2) spots.Add(new Spot { x = p.x, y = p.y, z = p.z, roofed = roofed && Math.Max(Math.Abs(p.x - from.x), Math.Abs(p.z - from.z)) > 2.2 }); yield return null;
            }
            Check(made > n * .8f, $"{made} of {n + 1} blows told from {from} to {to}");
        }

        IEnumerator DigMine(double ox, double oz, double top)
        {
            float x = (float)ox, z = (float)oz, y = (float)top; var foot = new Vector3(x, y - 8, z);
            Check(!Blow(x, y - 8, z), "Rock that nobody can reach from the open cannot be dug");
            yield return Way(new Vector3(x, y, z), foot, false, false);                                         // straight down
            yield return Way(foot, foot + new Vector3(14, 0, 0), true, true);                                    // level
            var far = foot + new Vector3(14, 0, 0); for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) for (int k = 0; k <= 2; k++) { Blow(far.x + 2 + i * .8, far.y + k * .8, far.z + j * .8); if (k == 2) yield return null; } // a chamber
            spots.Add(new Spot { x = far.x + 2, y = far.y, z = far.z, roofed = true });
            yield return Way(far + new Vector3(2, 0, 1.5f), far + new Vector3(2, 8, 13.5f), true, false);          // a slope up to the day
            yield return Way(foot, foot + new Vector3(-3, -3, -3), true, true);                                  // and down at an angle
            Check(planet.MineBlocks > 0, $"{Mines.Loaded} blocks hold it, {planet.MineBlocks} shown, {Holes()} m2 of terrain left out");
        }
        int Holes() => planet.Regions.Sum(r => r.All.Sum(p => p.Holes));

        /// <summary>Everything dug is still open, with a solid floor where the records say and rock over it where there should be.</summary>
        void Census(string when)
        {
            Physics.SyncTransforms(); int open = 0, floors = 0, roofs = 0, shafts = 0, roofed = 0; float worst = 0;
            foreach (var s in spots)
            {
                if (Mines.Solid(s.x, s.y, s.z) < 0) open++; var at = Here(s.x, s.y, s.z); double floor = Mines.Floor(s.x, s.y, s.z) + Sea;
                if (Ray(at, Vector3.down, 12, out var hit)) { float off = Mathf.Abs(hit.point.y - (float)floor); worst = Mathf.Max(worst, off); if (off < .35f) floors++; }
                if (s.roofed) { roofed++; if (Ray(at, Vector3.up, 12, out _) && Mines.Roofed(s.x, s.y, s.z)) roofs++; } else if (!Mines.Roofed(s.x, s.y, s.z)) shafts++;
            }
            Check(open == spots.Count, $"[{when}] {open} of {spots.Count} places are open"); Check(floors == spots.Count, $"[{when}] {floors} of {spots.Count} stand over a solid floor where it should be ({worst:0.00} m off at most)"); Check(roofs == roofed, $"[{when}] {roofs} of {roofed} have rock overhead");
        }
        bool Ray(Vector3 from, Vector3 way, float far, out RaycastHit hit)
        {
            hit = default; float best = far; bool any = false;
            foreach (var h in Physics.RaycastAll(from, way, far, ~0, QueryTriggerInteraction.Ignore)) if (h.distance < best && (h.collider is TerrainCollider || h.collider.transform.parent && h.collider.transform.parent.name.StartsWith("Mine "))) { best = h.distance; hit = h; any = true; }
            return any;
        }

        IEnumerator Walk(double ox, double oz, double top)
        {
            input.enabled = false; planet.Local.Body.GetComponent<AnatomicalHealth>().creative = true; /* or the fall breaks the legs it walks on */ Motor.Teleport(Here(ox, top + .3, oz), Quaternion.identity); var still = new PlayerCommand();
            for (float end = Time.time + 4; Time.time < end;) { Motor.Simulate(still, Time.deltaTime); yield return null; }
            Check(Mathf.Abs(Me.y - Sea - (float)Mines.Floor(ox, top - 8, oz)) < .6f, $"A player falls down the shaft and lands on its floor: {top + Sea - Me.y:0.0} m down");
            var toward = Here(ox + 16, top - 8, oz) - Here(ox, top - 8, oz); var go = new PlayerCommand { move = Vector2.up, cameraYaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg }; float low = float.MaxValue, high = float.MinValue; var goal = Here(ox + 15, top - 8, oz);
            for (float end = Time.time + 16; Time.time < end && Flat(Me - goal) > 1;) { Motor.Simulate(go, Time.deltaTime); low = Mathf.Min(low, Me.y); high = Mathf.Max(high, Me.y); yield return null; }
            Check(Flat(Me - goal) <= 1, $"Walked the tunnel to its chamber; feet between {low - Sea - top:0.0} and {high - Sea - top:0.0} m"); Check(high < top + Sea - 5, "Nothing lifted the player to the surface"); Check( !World.Current.SurfaceAt(Me, out _, out _, out _), "The tunnel is dry");
            var mouth = Here(ox + 16, top + .5, oz + 14); goal = Here(ox + 16, top - 8, oz + 1.5);
            float told = 0; for (int leg = 0; leg < 2; leg++)
            {
                for (float end = Time.time + 18; Time.time < end && Flat(Me - goal) > .7f;) { var d = goal - Me; go.cameraYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; Motor.Simulate(go, Time.deltaTime); if (Time.time > told) { told = Time.time + 1.5f; var local = Me - Here(ox, top, oz); Physics.Raycast(Me + Vector3.up * .5f, Vector3.down, out var under, 3); Note($"  leg {leg}: {local.x:0.0}, {local.y:0.0}, {local.z:0.0}; slope {Vector3.Angle(under.normal, Vector3.up):0}; {(Motor.Crouching ? "crouching" : "upright")}; speed {Motor.Speed:0.0}; on {(under.collider ? under.collider.name : "nothing")}"); } yield return null; }
                goal = mouth;
            }
            Check(Me.y > top + Sea - 2.5f, $"Walked up the slope into the open: now {Me.y - Sea - top:0.0} m from the surface"); input.enabled = true;
        }
        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        IEnumerator Pictures(double ox, double oz, double top, string name)
        {
            yield return Picture(name + "-above", Here(ox - 5, top + 5, oz - 5), Here(ox, top, oz)); yield return Picture(name + "-shaft", Here(ox, top + 1.5, oz - .3), Here(ox, top - 8, oz));
            yield return Picture(name + "-tunnel", Here(ox + 1, top - 7.4, oz), Here(ox + 14, top - 7.6, oz)); yield return Picture(name + "-chamber", Here(ox + 13.5, top - 7, oz), Here(ox + 17, top - 7, oz + 3));
            yield return Picture(name + "-slope", Here(ox + 16, top + 4, oz + 22), Here(ox + 16, top - 2, oz + 11));
        }

        // ------------------------------------------------------------------ the rest
        /// <summary>The player's own hands: the tool held, the view turned, the mouse pressed.</summary>
        IEnumerator Hands(double ox, double oz)
        {
            double x = ox - 20, z = oz + 12; yield return Go(x, z, "Stood on open ground, tool in hand");
            for (int k = 0; k < 8 && Physics.OverlapSphere(Me, 2.5f).Any(c => c.transform.parent && c.transform.parent.name.StartsWith("Chunk ")); k++) { z -= 3; yield return Go(x, z, "Moved clear of a rock or tree"); }
            var farmer = planet.Local.Body.GetComponent<PlayerFarmer>(); var pack = planet.Local.Body.GetComponent<Inventory>(); var hud = FindObjectOfType<GameplayHud>();
            input.enabled = false; typeof(LocalPlayerInput).GetField("active", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(input, true); input.view.enabled = false; var eye = Camera.main.transform;
            void Hold(ItemId item) { hud.SelectSlot(0); pack.slots[0] = new ItemStack { item = item, count = 1 }; pack.Touch(); }
            IEnumerator Press(Vector3 way, Func<bool> until, float most)
            {
                for (float end = Time.time + most; Time.time < end && !until();) { Motor.Simulate(new PlayerCommand(), Time.deltaTime); eye.position = Me + Vector3.up * 1.55f; eye.rotation = Quaternion.LookRotation(way, Mathf.Abs(way.y) > .9f ? Vector3.forward : Vector3.up); PlayerFarmer.PressMouse = true; yield return null; }
                PlayerFarmer.PressMouse = false; yield return Rest(.8f);
            }
            Hold(ItemId.AntlerPick); yield return Rest(1); double top = planet.Ground.Height(x, z, out _);
            yield return Press(Vector3.down, () => Me.y - Sea < top - 3, 40); Check(Me.y - Sea < top - 3, $"Digging at one's feet sinks one into a shaft: {top + Sea - Me.y:0.0} m");
            if (Me.y - Sea >= top - 3) Note($"Below: {Names(Physics.RaycastAll(eye.position, Vector3.down, 5).Select(r => r.collider))}; touching: {Names(Physics.OverlapCapsule(Me + Vector3.up * .2f, Me + Vector3.up * 1.5f, .6f))}");
            foreach (var (way, name) in new[] { (Vector3.forward, "ahead"), (new Vector3(1, -.7f, 0).normalized, "down at a slant"), (new Vector3(-1, .6f, 0).normalized, "up at a slant") })
            {
                var from = Me + Vector3.up * 1.4f; bool Open() { var p = World.Current.Send(from + way * 2, out _); return Mines.Solid(p.x, p.y - Sea, p.z) < 0; }
                bool closed = !Open(); yield return Press(way, Open, 12); Check(closed && Open(), $"Digging {name} opens the rock 2 m that way");
            }
            yield return Picture("hands", Me + new Vector3(-.2f, 1.5f, -.6f), Me + new Vector3(0, 1.2f, 2)); input.view.enabled = false;
            yield return Go(x + 5, z + 5, "Stood beside it with a hoe"); input.enabled = false; input.view.enabled = false; Hold(ItemId.StoneHoe); planet.Local.Body.GetComponent<AnatomicalHealth>().creative = false; yield return Rest(1); var ahead = new Vector3(0, -1, .55f).normalized; double h;
            yield return Go(x + 10, z + 5, "Stood on fresh ground"); input.enabled = false; input.view.enabled = false; farmer.hoeing = GroundWork.Raise; pack.Add(ItemId.Stone, 5); int stones = pack.Available(ItemId.Stone); h = planet.Ground.Edits.Capture().Count; yield return Press(ahead, () => { return pack.Available(ItemId.Stone) < stones; }, 8); yield return Rest(1);
            Check(pack.Available(ItemId.Stone) == stones - 1 && planet.Ground.Edits.Capture().Count > h, $"Raising the ground costs a stone ({stones} before, {pack.Available(ItemId.Stone)} after)"); farmer.hoeing = GroundWork.Level; input.enabled = true; input.view.enabled = true;
        }

        IEnumerator Surface(double ox, double oz)
        {
            double x = ox - 10, z = oz - 8, h = planet.Ground.Height(x, z, out _); bool did = false; for (int i = 0; i < 4; i++) did |= Blow(x, planet.Ground.Height(x, z, out _), z, GroundWork.Raise); yield return null;
            double up = planet.Ground.Height(x, z, out _) - h; Check(did && up > .6, $"Raised the ground by {up:0.00} m"); Check(Ray(Here(x, h + 6, z), Vector3.down, 12, out var hit) && Mathf.Abs(hit.point.y - Sea - (float)(h + up)) < .12f, "One stands on the raised ground");
            Check(Math.Abs(planet.Ground.Generated(x, z, out _, out _) - h) < .01, "The generated ground is what it was");
            double lump = Math.Abs(planet.Ground.Height(x, z, out _) - planet.Ground.Height(x + 2, z, out _)); for (int i = 0; i < 5; i++) Blow(x, planet.Ground.Height(x, z, out _), z, GroundWork.Smooth); double after = Math.Abs(planet.Ground.Height(x, z, out _) - planet.Ground.Height(x + 2, z, out _)); Check(after < lump, $"Smoothing eases the slope from {lump:0.00} to {after:0.00} m over 2 m");
            var s = spots[8]; Check(!Mines.Would(MineChange.At(s.x, s.y + 30, s.z, .8f, true)), "Nothing is filled in the open air"); double fx = ox - 10, fz = oz + 4, f = planet.Ground.Height(fx, fz, out _); Blow(fx, f, fz); double hole = f - Mines.Ground(fx, fz); for (int i = 0; i < 4; i++) Blow(fx, f - .6 + i * .3, fz, GroundWork.Fill);
            Check(hole > .5 && f - Mines.Ground(fx, fz) < .15, $"A hole of {hole:0.00} m is filled to within {f - Mines.Ground(fx, fz):0.00} m");
        }

        static string Names(IEnumerable<Collider> all) => string.Join(", ", all.Select(c => (c.transform.parent ? c.transform.parent.name + "/" : "") + c.name + " " + c.bounds.min.y.ToString("0.0") + ".." + c.bounds.max.y.ToString("0.0")));
        IEnumerator Undermine(double ox, double oz)
        {
            double x = ox - 14, z = oz - 2, h = planet.Ground.Height(x, z, out _); var def = BuildingDefinition.Find("foundation"); int parts = def.Components.Length; var at = Here(x, h, z);
            var piece = session.Buildings.SpawnSeeded(new BuildingRecord { id = 990001, def = "foundation", position = at, rotation = Quaternion.identity, placed = parts, seated = parts, health = 100 }); yield return null;
            Check(piece && piece.grounded, "A foundation stands on the ground"); if (!piece) yield break; var size = def.LocalBounds.extents;
            var tops = new Dictionary<(double, double), double>(); for (double i = -size.x - .6; i <= size.x + .6; i += .6) for (double j = -size.z - .6; j <= size.z + .6; j += .6) tops[(i, j)] = planet.Ground.Height(x + i, z + j, out _);
            int blows = 0; for (int deep = 0; deep < 3 && piece; deep++) for (double i = -size.x - .6; i <= size.x + .6 && piece; i += .6) for (double j = -size.z - .6; j <= size.z + .6 && piece; j += .6) { if (Blow(x + i, tops[(i, j)] - .7 - deep * .6, z + j)) blows++; if (blows % 8 == 0) yield return null; }
            yield return Rest(.5f); if (session.Buildings.pieces.ContainsKey(990001)) Note($"At {at.y:0.0}, near it: {Names(Physics.OverlapBox(at, size + Vector3.up * 2))}"); Check(!session.Buildings.pieces.ContainsKey(990001), $"It falls once the ground under it is dug away ({blows} blows)");
        }

        IEnumerator Seam()
        {
            int period = planet.Surface.Period; double seam = period / 2.0, sx = 0; bool found = false;
            for (int k = 0; k < 400 && !found; k++) { sx = Math.Round(period * (.02 + .46 * k / 400)); found = true; for (int j = -6; j <= 6 && found; j++) if (planet.Ground.Height(sx, seam + j, out double w) < 3 || !double.IsNaN(w)) found = false; }
            if (!found) { Note("No dry stretch of the seam: not tried there"); yield break; }
            yield return Go(sx - 3, seam - 3, $"Stood at the seam, {sx:0}, {seam:0}"); double top = planet.Ground.Height(sx, seam, out _);
            for (double d = 0; d <= 5; d += .45) Blow(sx, top - d, seam); yield return null;
            for (double d = .45; d <= 5; d += .45) { Blow(sx, top - 5, seam - d); Blow(sx, top - 5, seam + d); yield return null; }
            bool Turned(double z) => planet.Surface.Fold(sx, z).turned; Check(Turned(seam + 3) != Turned(seam - 3), "The ground's copy turns there");
            var keep = new List<Spot>(spots); spots.Clear(); for (int d = -4; d <= 4; d += 2) spots.Add(new Spot { x = sx, y = top - 5, z = seam + d, roofed = d != 0 }); Census("across the seam"); yield return null;

            Check(!Ray(Here(sx, top - 5, seam - 4), Here(sx, top - 5, seam + 4) - Here(sx, top - 5, seam - 4), 7.5f, out _), "No wall stands across the tunnel at the seam");
            yield return Picture("seam", Here(sx, top - 4.8, seam - 4.5), Here(sx, top - 5, seam + 4)); spots.Clear(); spots.AddRange(keep);
        }

        /// <summary>The host's messages, written and read back into another copy of the rock. In this process: no network took part.</summary>
        void Guest()
        {
            var surface = planet.Surface; var other = new PlanetMines(surface, (i, j) => (float)planet.Ground.Height(i, j, out _)); other.Restore(Mines.Capture()); Check(Same(other), "Someone who joins is handed the same rock");
            var s = spots[6]; var change = MineChange.At(s.x, s.y, s.z + .8, .9f, false); using var stream = new MemoryStream(); change.Write(new BinaryWriter(stream)); stream.Position = 0; var heard = MineChange.Read(new BinaryReader(stream));
            planet.Mine(change); other.Apply(heard); other.Apply(heard); Check(Same(other), $"A blow told in {stream.Length} bytes does the same there, even when heard twice");
        }
        bool Same(PlanetMines other) => string.Join(";", other.Capture().Select(r => r.tile + ":" + r.data)) == Print();

        void Times()
        {
            show.Sort(); whole.Sort(); string Say(List<double> l) => $"median {l[l.Count / 2]:0.0}, 95% {l[(int)(l.Count * .95)]:0.0}, worst {l[l.Count - 1]:0.0} ms";
            Note($"{whole.Count} blows. Ground and meshes: {Say(show)}. With all that rests on it: {Say(whole)}. {Mines.Loaded} blocks in memory ({Mines.Loaded * 4} kB), {planet.MineBlocks} shown.");
        }
    }
}

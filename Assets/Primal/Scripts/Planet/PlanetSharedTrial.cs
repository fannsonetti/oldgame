using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Primal.Gameplay;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Planet
{
    /// <summary>
    /// Five players share a planet in the game's own scene, on both sides of a seam where the ground's copy lies half-turned
    /// ("-locallobby NAME -sharedtrial RUN -out FOLDER"; NAME is host, p1, p2, p3 or p4). Each machine checks where it sees the others and
    /// the things they drop, by canonical place and heading; then everyone crosses the seam and it checks again. Writes shared-NAME.txt.
    /// </summary>
    public sealed class PlanetSharedTrial : MonoBehaviour
    {
        static readonly Vector2[] Offsets = { new Vector2(0, -6), new Vector2(5, -3), new Vector2(-5, 3), new Vector2(4, 7), new Vector2(-3, -9) };
        const int Crowd = 5;
        LocalLobby lobby; string me, folder, run; readonly StringBuilder report = new StringBuilder(); int checks, failures;
        MenuController Menu => FindObjectOfType<MenuController>();
        PlanetScene Scene => FindObjectOfType<PlanetScene>();
        GameplaySession Session => FindObjectOfType<GameplaySession>();
        PlanetWorld Planet => Scene ? Scene.Planet : null;
        bool InWorld => Scene && Planet != null && Planet.Local != null && Planet.Local.Motor && Planet.Local.Motor.controlsReady && Session && Session.Ready;
        string[] Party => NetworkLobbyService.Instance ? NetworkLobbyService.Instance.Party : null;
        int Slot => Party == null ? -1 : Array.IndexOf(Party, me);
        double seamX, seamZ;

        public void Begin(LocalLobby service, string id)
        {
            lobby = service; me = id; run = PlanetPrototype.Option("sharedtrial"); folder = PlanetPrototype.Option("out", PlanetPrototype.Folder); Directory.CreateDirectory(folder);
            File.Delete(Spot("shared-" + me + ".txt")); Application.targetFrameRate = 60;
            Application.logMessageReceived += (text, stack, type) => { if (type == LogType.Exception || type == LogType.Error) Check(false, "No errors: " + text.Split('\n')[0] + " " + stack.Split('\n')[0]); };
            StartCoroutine(Run());
        }

        string Spot(string name) => Path.Combine(folder, name);
        string Flag(string stage, string id) => Spot($"flag-{run}-{stage}-{id}.txt");
        void Raise(string stage, string text = "") => File.WriteAllText(Flag(stage, me), text);
        bool AllRaised(string stage) => Party != null && Party.All(id => string.IsNullOrEmpty(id) || File.Exists(Flag(stage, id)));
        void Write() => File.WriteAllText(Spot("shared-" + me + ".txt"), report.ToString());
        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); Write(); }
        void Note(string what) { report.AppendLine("     " + what); Write(); }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; Check(done(), what); }
        static IEnumerator Rest(float seconds) { yield return new WaitForSecondsRealtime(seconds); }
        static void Press(string name) => FindObjectsOfType<MenuButton>().First(b => b.name == name && b.isActiveAndEnabled).OnSubmit(null);

        bool eyes; // the saved view; in first person a body faces its camera, not the way it was sent
        IEnumerator Run()
        {
            eyes = GameSettings.Data.firstPerson; GameSettings.Data.firstPerson = false;
            yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 60, "The main menu opens");
            SaveData save = null;
            if (me == "host")
            {
                Menu.Open<NewGamePage>(); yield return Until(() => Menu.Current is NewGamePage && !Menu.Busy, 10, "Create World opens"); Menu.Page<NewGamePage>().ChooseLand(WorldMode.Planet);
                Menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "World name").text = "Shared trial"; Menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "Seed").text = "3"; yield return Rest(1);
                Press("Create World"); yield return Until(() => Menu.Current is LobbyPage && !Menu.Busy, 10, "The world's lobby opens"); save = lobby.World; Check(save != null && save.IsPlanet, "The world is a looping planet");
                int km2 = save.world.sizeKm2; save.world = WorldSettings.ProceduralPlanet(); save.world.sizeKm2 = km2; save.land = ""; Check(save.world.Overworld, $"It is an overworld planet of {km2} km2"); // the page above still makes the older kind
                yield return Until(() => lobby.Members.Count == Crowd, 120, "Four guests join the lobby"); yield return Rest(2);
                Press("Enter World");
            }
            yield return Until(() => InWorld, 240, "Entered the planet in the game's scene"); if (!InWorld) { Finish(); yield break; }
            Check(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == MenuController.PlanetScene, "The shared planet opens in " + MenuController.PlanetScene);
            yield return Until(() => Session.Players.Count == Crowd && Session.Players.Values.All(m => m), 60, "Sees all five players");
            Check(Planet.Shared && Planet.Authority == (me == "host"), "The planet is shared, and the host decides");
            FindSeam(); Note($"Seam at x {seamX:0}, z {seamZ:0} of period {Planet.Surface.Period}");

            yield return Stage("a", false);
            yield return Census("a");
            yield return PickUp();
            yield return HerdAcross();
            yield return MapMarks();
            // things: the host drops a stone on its own side, p2 one on the half-turned side; everyone finds both by canonical place
            if (me == "host" || me == "p2")
            {
                var at = Planet.Local.At + new Vector3(1.5f, 0, 0); Session.ResourceNodes.DropStack(new ItemStack { item = ItemId.Stone, count = 1 }, at, 30);
                var sent = World.Current.Send(at, out bool turned); Raise("drop", $"{sent.x:R} {sent.z:R} {HalfTurn.Yaw(30, turned):R}");
            }
            yield return Until(() => File.Exists(Flag("drop", "host")) && File.Exists(Flag("drop", "p2")), 60, "Both stones are dropped"); yield return Rest(3);
            FindDrop("host"); FindDrop("p2");

            yield return Stage("c", true);
            FindDrop("host"); FindDrop("p2");
            // the origin moves on every machine, each its own way; places stay
            int shifts = Planet.Shifts; Planet.ForceShift(); Check(Planet.Shifts == shifts + 1, "The origin moved"); yield return Rest(3);
            FindDrop("host"); FindDrop("p2");
            foreach (var pair in Session.Players)
            {
                if (pair.Key == Slot || !pair.Value) continue; var raw = Raw(pair.Key, true); var theirs = Planet.Surface.Fold(raw.x, raw.z); var sent = World.Current.Send(pair.Value.transform.position, out _);
                Check(Planet.Surface.Distance(sent.x, sent.z, theirs.x, theirs.z) < 1.5, $"After the move {Party[pair.Key]} is still where they stand");
            }
            yield return Diggers();
            yield return Swimmer();
            yield return Returner();
            Raise("done");
            if (me == "host")
            {
                yield return Until(() => AllRaised("done"), 120, "Everyone has finished");
                lobby.Leave(); UnityEngine.SceneManagement.SceneManager.LoadScene(0); yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 40, "Back at the menu");
                var found = SaveSystem.ListSaves().Find(s => s.worldName == "Shared trial"); if (found != null) SaveSystem.Delete(found);
            }
            else yield return Until(() => Menu && Menu.Current is MainMenuPage, 120, "Returned to the menu when the host left");
            Finish();
        }

        void Finish() { GameSettings.Data.firstPerson = eyes; report.AppendLine($"{checks} checks; failures: {failures}"); Write(); Application.Quit(failures); }

        /// <summary>A stretch of the z = Period/2 seam where all five stand on land, the same on every machine.</summary>
        void FindSeam()
        {
            int period = Planet.Surface.Period; seamZ = period / 2.0; seamX = period / 4.0;
            for (int k = 0; k < 64; k++)
            {
                double x = period * (.125 + .25 * k / 64);
                if (Offsets.All(o => Planet.HeightAt(x + o.x, seamZ + o.y) > WorldPlan.SeaLevel + 1) && Offsets.All(o => Planet.HeightAt(x + o.x, seamZ - o.y) > WorldPlan.SeaLevel + 1)) { seamX = x; return; }
            }
            Note("No dry stretch of the seam: some stand in the sea");
        }

        (double x, double z) Raw(int slot, bool crossed) { var o = Offsets[slot]; return (seamX + o.x, seamZ + (crossed ? -o.y : o.y)); }

        IEnumerator Stage(string stage, bool crossed)
        {
            var raw = Raw(Slot, crossed); Planet.Send(Planet.Local, raw.x, raw.z);
            yield return Until(() => Planet.Local.Motor.controlsReady, 30, $"[{stage}] Stood at the seam, {(crossed ? "crossed" : "first side")}");
            Raise(stage); yield return Until(() => AllRaised(stage), 90, $"[{stage}] Everyone stands at the seam"); yield return Rest(4);
            var world = World.Current; var surface = Planet.Surface; var mine = surface.Fold(raw.x, raw.z);
            foreach (var pair in Session.Players)
            {
                if (pair.Key == Slot || !pair.Value) continue;
                string who = Party[pair.Key]; var theirRaw = Raw(pair.Key, crossed); var theirs = surface.Fold(theirRaw.x, theirRaw.z);
                var body = pair.Value.transform; var sent = world.Send(body.position, out bool turned);
                double off = surface.Distance(sent.x, sent.z, theirs.x, theirs.z), apart = surface.Distance(mine.x, mine.z, theirs.x, theirs.z);
                float seen = Vector3.Distance(Flatten(body.position), Flatten(Planet.Local.At));
                float heading = Mathf.Abs(Mathf.DeltaAngle(HalfTurn.Yaw(body.eulerAngles.y, turned), 0));
                Check(off < 1.5, $"[{stage}] {who} is where they stand ({off:0.00} m off{(turned ? ", on the half-turned copy" : "")})");
                Check(Mathf.Abs(seen - (float)apart) < 1.5f, $"[{stage}] {who} is beside me: {seen:0.0} m, on the ground {apart:0.0} m");
                Check(heading < 20, $"[{stage}] {who} faces canonical north ({heading:0} degrees off)");
                if (me == "host") Check(Physics.Raycast(body.position + Vector3.up * 3, Vector3.down, 10, 1, QueryTriggerInteraction.Ignore), $"[{stage}] The host has ground under {who}");
            }
        }

        void FindDrop(string by)
        {
            var parts = File.ReadAllText(Flag("drop", by)).Split(' '); double x = double.Parse(parts[0]), z = double.Parse(parts[1]); float yaw = float.Parse(parts[2]);
            var surface = Planet.Surface; double best = double.MaxValue; float heading = 999;
            foreach (var l in Session.ResourceNodes.CaptureLoose())
            {
                if (l.stack.item != ItemId.Stone) continue;
                var sent = World.Current.Send(l.at, out bool turned); double d = surface.Distance(sent.x, sent.z, x, z);
                if (d < best) { best = d; heading = Mathf.Abs(Mathf.DeltaAngle(HalfTurn.Yaw(l.yaw, turned), yaw)); }
            }
            Check(best < .5, $"The stone {by} dropped lies where they dropped it ({best:0.00} m off)");
            Check(heading < 5, $"The stone {by} dropped keeps its heading ({heading:0.0} degrees off)");
        }

        static Vector3 Flatten(Vector3 v) { v.y = 0; return v; }

        // ------------------------------------------------------------------ the scatter (step 6)
        const float CensusReach = 90; // plants are real within 85 m of any player, and everyone stands within 13 m of the seam point
        /// <summary>Every machine lists the scattered sources near the seam by id and canonical place; the host compares them all.</summary>
        IEnumerator Census(string stage)
        {
            if (me != "host") yield return Until(() => Session.Scatter.PendingMushrooms == 0, 20, $"[{stage}] The host's mushroom strains have arrived ({Session.Scatter.PendingMushrooms} chunks waiting)");
            var text = new StringBuilder(); int count = 0;
            foreach (var s in Session.ResourceNodes.sources)
            {
                if (!WorldScatter.Owns(s)) continue; var c = World.Current.Send(s.position, out _);
                if (Planet.Surface.Distance(c.x, c.z, seamX, seamZ) > CensusReach) continue;
                text.AppendLine($"{s.id} {c.x:R} {c.z:R} {s.item}"); count++;
            }
            Note($"[{stage}] {count} scattered sources within {CensusReach} m of the seam"); Check(count > 0, $"[{stage}] Plants grow at the seam");
            Raise("census-" + stage, text.ToString()); File.WriteAllText(Spot($"mushrooms-{stage}-{me}.txt"), Session.Scatter.MushroomReport());
            yield return Until(() => AllRaised("census-" + stage), 60, $"[{stage}] Everyone has listed their plants");
            if (me != "host") yield break;
            var mine = Read(Flag("census-" + stage, "host"));
            foreach (var id in Party)
            {
                if (string.IsNullOrEmpty(id) || id == "host") continue;
                var theirs = Read(Flag("census-" + stage, id)); int shared = 0, moved = 0, other = 0;
                foreach (var pair in theirs)
                {
                    if (!mine.TryGetValue(pair.Key, out var here)) continue; shared++;
                    if (Planet.Surface.Distance(here.x, here.z, pair.Value.x, pair.Value.z) > .05) moved++;
                    if (here.item != pair.Value.item) other++;
                }
                // what lies well inside both machines' reach must be on both lists
                int missing = 0;
                foreach (var pair in mine) if (Planet.Surface.Distance(pair.Value.x, pair.Value.z, seamX, seamZ) < CensusReach - 25 && !theirs.ContainsKey(pair.Key)) missing++;
                Check(shared > 0 && moved == 0 && other == 0, $"[{stage}] {id} grows the same plants with the same ids: {shared} shared, {moved} elsewhere, {other} different");
                Check(missing == 0, $"[{stage}] {id} has every plant the host has near the seam ({missing} missing)");
            }
        }

        static Dictionary<int, (double x, double z, string item)> Read(string file)
        {
            var list = new Dictionary<int, (double, double, string)>();
            foreach (var line in File.ReadAllLines(file)) { var p = line.Split(' '); if (p.Length == 4) list[int.Parse(p[0])] = (double.Parse(p[1]), double.Parse(p[2]), p[3]); }
            return list;
        }

        // ------------------------------------------------------------------ animals (step 7)
        /// <summary>The host drives a herd of sheep across the seam, 45 m along it from where everyone stands; then every machine says
        /// where it sees each sheep, by canonical place, and the host compares.</summary>
        IEnumerator HerdAcross()
        {
            if (me == "host")
            {
                var field = Session.Animals; var sheep = field.Species("Sheep"); var by = Planet.Local.Motor.transform.position;
                var start = World.Current.Local(new Place { x = seamX + 45, z = seamZ - 14 }, by, out _);
                var edge = World.Current.Local(new Place { x = seamX + 45, z = seamZ - 1 }, by, out _);
                var across = edge - start; across.y = 0; across.Normalize(); World.Current.Send(start, out bool startTurned);
                var herd = new List<Animal>();
                for (int i = 0; i < 4; i++)
                {
                    var at = start + new Vector3((i % 2) * 2.5f, 0, (i / 2) * 2.5f); World.Current.GroundAt(at.x, at.z, out at.y);
                    var a = field.Spawn(sheep, at, Mathf.Atan2(across.x, across.z) * Mathf.Rad2Deg); a.pack = 900001; a.home = at; herd.Add(a);
                }
                bool Crossed(Animal a) { World.Current.Send(a.transform.position, out bool t); return t != startTurned && Vector3.Dot(a.transform.position - edge, across) > 12; }
                for (float end = Time.realtimeSinceStartup + 40, push = 0; Time.realtimeSinceStartup < end && !herd.All(a => a && Crossed(a)); )
                {
                    if (Time.realtimeSinceStartup >= push) { push = Time.realtimeSinceStartup + .5f; foreach (var a in herd) if (a && !Crossed(a)) a.brain.Flee(a.transform.position, a.transform.position - across * 8); }
                    yield return null;
                }
                Check(herd.All(a => a && Crossed(a)), $"The herd crossed the seam on the host ({herd.Count(a => a && Crossed(a))} of {herd.Count})");
                foreach (var a in herd) if (a) a.brain.Hold(); // standing still while everyone looks
                Raise("herd", string.Join(" ", herd.Where(a => a).Select(a => a.id)));
            }
            yield return Until(() => File.Exists(Flag("herd", "host")), 90, "The host's herd has crossed");
            var ids = File.ReadAllText(Flag("herd", "host")).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
            yield return Rest(2);
            var seen = new StringBuilder();
            foreach (var id in ids) { var a = Session.Animals.Find(id); if (!a) continue; var c = World.Current.Send(a.transform.position, out _); seen.AppendLine($"{id} {c.x:R} {c.z:R} Sheep"); }
            Raise("herdseen", seen.ToString());
            yield return Until(() => AllRaised("herdseen"), 30, "Everyone has said where they see the herd");
            if (me != "host") yield break;
            var mine = Read(Flag("herdseen", "host"));
            foreach (var id in Party)
            {
                if (string.IsNullOrEmpty(id) || id == "host") continue;
                var theirs = Read(Flag("herdseen", id)); double worst = 0; int found = 0;
                foreach (var pair in mine) if (theirs.TryGetValue(pair.Key, out var t)) { found++; worst = Math.Max(worst, Planet.Surface.Distance(pair.Value.x, pair.Value.z, t.x, t.z)); }
                Check(found == mine.Count && found > 0 && worst < 1.5, $"{id} sees the herd across the seam where the host has it: {found} of {mine.Count}, {worst:0.00} m apart at most");
            }
        }

        /// <summary>Step 9 on a shared planet: every machine's own map marks its own player on the right land, also on the half-turned side.
        /// With -mapkeys the host then waits for someone to press the map's real keys and reports what they did.</summary>
        IEnumerator MapMarks()
        {
            var map = FindObjectOfType<MapPanel>(); yield return Until(() => map && map.PagesReady, 60, "The map's pages are drawn"); if (!map || !map.PagesReady) yield break;
            map.SetOpen(true); yield return null; yield return null; var mark = map.MarkerNow(); var at = Planet.Local.Place; var plan = Planet.Plan;
            double off = mark.cell < 0 ? -1 : Planet.Surface.Distance(at.x, at.z, plan.Centre(mark.cell).x, plan.Centre(mark.cell).z);
            Check(off >= 0 && off <= mark.metresPerPixel * 1.5 + WorldPlan.Cell, $"The map marks this player on its own land ({mark.page}, {off:0} m off, {map.CellsExplored} cells explored)");
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Spot($"map-{me}.png")); yield return Rest(1); map.SetOpen(false); yield return null;
            if (me == "host" && Array.IndexOf(Environment.GetCommandLineArgs(), "-mapkeys") >= 0)
            {
                string State() => map.Open ? map.MarkerNow().page : "closed"; string last = State(), all = last; Raise("keys-ready");
                for (float end = Time.realtimeSinceStartup + 60; Time.realtimeSinceStartup < end && !File.Exists(Flag("keys-sent", "host"));) { if (State() != last) { last = State(); all += " > " + last; } yield return null; }
                yield return Rest(1); if (State() != last) all += " > " + State();
                Check(all == "closed > Mercator > North > Mercator > South > Mercator > closed", "M, Right, Left, Q, E, M on a keyboard: " + all);
            }
            Raise("mapped"); yield return Until(() => AllRaised("mapped"), 90, "Everyone has looked at the map");
        }

        /// <summary>The host turns the tides up and p2 dives in the nearest deep sea: every machine has the same water, and sees p2 stretched out under it.</summary>
        string Rock() => string.Join(";", Planet.Mines.Capture().Concat(Planet.Ground.Edits.Capture()).Select(r => r.tile + ":" + r.data));

        /// <summary>p2 asks the host to dig, first with empty hands and then with a pick; then the host digs. Everyone ends with the same rock missing.</summary>
        IEnumerator Diggers()
        {
            foreach (var who in new[] { "p2", "host" })
            {
                if (me == who)
                {
                    var body = Planet.Local.Body; var pack = body.GetComponent<Inventory>(); string before = Rock(); int made = 0; var side = who == "p2" ? -1.3f : 1.3f;
                    IEnumerator Ask(int blows) { for (int i = 0; i < blows; i++) { var at = Planet.Local.At + new Vector3(side, -.2f - i * .45f, 0); if (World.Current.GroundAt(at.x, at.z, out float y) && i == 0) at.y = y - .2f; string was = Rock(); Session.Groundwork.Submit(new GroundOp { work = GroundWork.Dig, position = at, tool = ItemId.AntlerPick }, Planet.Local.At, false); yield return Rest(1.6f); if (Rock() != was) made++; } }
                    if (who == "p2") { yield return Ask(1); Check(Rock() == before, "The host refuses to dig for someone with empty hands"); }
                    FindObjectOfType<GameplayHud>().SelectSlot(0); pack.slots[0] = new ItemStack { item = ItemId.AntlerPick, count = 1 }; pack.Touch(); yield return Rest(3); made = 0; yield return Ask(4); Check(made >= 3, $"{made} of 4 blows by {who} took rock away");
                    if (who == "host") { string was = Rock(); var at = Planet.Local.At + new Vector3(0, 0, -2); World.Current.GroundAt(at.x, at.z, out at.y); Session.Groundwork.Submit(new GroundOp { work = GroundWork.Raise, position = at, tool = ItemId.StoneHoe }, Planet.Local.At, false); Check(Rock() != was, "The host raised some ground"); }
                    Raise("dug", Rock());
                }
                yield return Until(() => File.Exists(Flag("dug", who)), 60, who + " has dug"); yield return Rest(2);
                Check(Rock().Length > 0 && Rock() == File.ReadAllText(Flag("dug", who)), $"The same rock is missing here as where {who} dug ({Planet.Mines.Tiles} tiles)"); Raise("saw" + who); yield return Until(() => AllRaised("saw" + who), 60, "Everyone has looked at it");
            }
        }

        /// <summary>p4 leaves for the menu and joins the running world again: what was dug meanwhile and before is dug there too.</summary>
        IEnumerator Returner()
        {
            string was = Rock();
            if (me == "p4")
            {
                lobby.Leave(); UnityEngine.SceneManagement.SceneManager.LoadScene(0); yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 40, "p4 is back at the menu"); yield return Rest(1);
                lobby.Join(me); yield return Until(() => InWorld, 240, "p4 joins the running world again"); yield return Rest(3); Check(InWorld && Rock() == was, $"p4 finds the same ground as before ({(InWorld ? Planet.Mines.Tiles : 0)} dug tiles)"); Raise("returned");
            }
            yield return Until(() => File.Exists(Flag("returned", "p4")), 300, "p4 has returned"); if (me != "p4") Check(Rock() == was, "Nothing about the ground changed here for it");
        }

        IEnumerator Swimmer()
        {
            if (me == "host") { Session.clock.Tide = 250; Raise("tides"); }
            yield return Until(() => File.Exists(Flag("tides", "host")) && Session.clock.Tide == 250, 30, "The host's tides reach here");
            int slot = Array.IndexOf(Party, "p2"); if (me == "p2")
            {
                var plan = Planet.Plan; int best = -1; double least = double.MaxValue;
                for (int c = 0; c < plan.Cells; c++) if (plan.IsSea(c) && (plan.ice == null || plan.ice[c] == 0) && plan.Metres(c) < -6) { var q = plan.Centre(c); double d = Planet.Surface.Distance(q.x, q.z, seamX, seamZ); if (d < least) { least = d; best = c; } }
                var at = plan.Centre(best); var motor = Planet.Local.Motor; motor.GetComponent<LocalPlayerInput>().enabled = false; Planet.Send(Planet.Local, at.x, at.z); yield return Until(() => motor.controlsReady, 30, $"p2 stands {least:0} m off, over deep sea");
                for (float end = Time.time + 4; Time.time < end;) { motor.Simulate(new PlayerCommand { crouch = motor.Dive < .95f, move = Vector2.zero }, Time.deltaTime); yield return null; }
                World.Current.SurfaceAt(motor.transform.position, out float level, out _, out _); Raise("dived", $"{at.x:R} {at.z:R} {level - motor.transform.position.y:R} {Planet.Tides.At(at.x, at.z):R}");
                for (float end = Time.time + 12; Time.time < end;) { motor.Simulate(new PlayerCommand(), Time.deltaTime); yield return null; }
            }
            else
            {
                yield return Until(() => File.Exists(Flag("dived", "p2")), 90, "p2 has dived"); yield return Rest(2); var told = File.ReadAllText(Flag("dived", "p2")).Split(' ').Select(double.Parse).ToArray(); var body = Session.Players[slot];
                Check(body && body.Swimming && body.Dive > .8f, $"p2 is seen swimming under water (dive {(body ? body.Dive : -1):0.00})");
                Check(Mathf.Abs(Planet.Tides.At(told[0], told[1]) - (float)told[3]) < .1f, $"The tide there is the same here: {Planet.Tides.At(told[0], told[1]):0.00} and {told[3]:0.00} m");
                if (body) { World.Current.SurfaceAt(body.transform.position, out float level, out _, out _); Check(Math.Abs(level - body.transform.position.y - told[2]) < .8, $"And p2 is as deep here: {level - body.transform.position.y:0.0} and {told[2]:0.0} m"); }
            }
            Raise("swam"); yield return Until(() => AllRaised("swam"), 60, "Everyone has seen the swimmer");
        }

        /// <summary>p2, on the half-turned side, picks up the scattered stick, flint or stone nearest it; nobody sees it there afterwards.</summary>
        IEnumerator PickUp()
        {
            if (me == "p2")
            {
                ResourceField.Source best = null; float least = float.MaxValue; var at = Planet.Local.At;
                foreach (var s in Session.ResourceNodes.sources)
                    if (WorldScatter.Owns(s) && s.IsPickup && s.remaining > 0 && (s.item == ItemId.Stick || s.item == ItemId.Flint || s.item == ItemId.Stone) && (s.position - at).sqrMagnitude < least) { least = (s.position - at).sqrMagnitude; best = s; }
                Check(best != null, "p2 finds a stick, flint or stone to pick up");
                if (best != null)
                {
                    var c = World.Current.Send(best.position, out _); Planet.Send(Planet.Local, c.x + .8, c.z);
                    yield return Until(() => Planet.Local.Motor.controlsReady, 20, "p2 walks over to it"); yield return Rest(1.5f); // the host hears where p2 now stands
                    Session.ResourceNodes.Request(best, best.position, 1); Raise("picked", best.id.ToString());
                }
                else Raise("picked", "-1");
            }
            yield return Until(() => File.Exists(Flag("picked", "p2")), 60, "p2 has picked something up"); yield return Rest(3);
            int picked = int.Parse(File.ReadAllText(Flag("picked", "p2"))); if (picked < 0) yield break;
            var left = Session.ResourceNodes.Get(picked);
            Check(left == null || left.remaining <= 0 || left.visual && !left.visual.activeSelf, $"The plant p2 picked up ({picked}) is gone here");
            if (me == "p2") { var bag = Planet.Local.Motor.GetComponent<Inventory>(); Check(bag.Count(ItemId.Stick) + bag.Count(ItemId.Flint) + bag.Count(ItemId.Stone) > 0, "p2 holds what it picked up"); }
        }
    }
}

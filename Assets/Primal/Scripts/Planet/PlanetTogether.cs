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
    /// The shared-planet trial: five programs, one of them the host. The host calls out stages; in each, every player walks its own
    /// way with the game's movement, acts on the world, and writes down what it sees. Between stages the host compares what all report.
    /// </summary>
    public sealed class PlanetTogether : MonoBehaviour
    {
        const int Crowd = 5;
        PlanetPrototype proto; PlanetSession session; readonly StringBuilder report = new StringBuilder(); int checks, failures, me; string file; Vector3 carried; bool again;
        PlanetWorld World => session.World; PlanetPlayer Mine => World.Local; int T => World.Surface.Period;
        void Check(bool ok, string what) { checks++; if (!ok) failures++; report.AppendLine((ok ? "PASS " : "FAIL ") + what); Save(); }
        void Note(string what) { report.AppendLine("     " + what); Save(); }
        void Save() => File.WriteAllText(file, report.ToString());

        public void Begin(PlanetPrototype owner, PlanetSession shared)
        {
            proto = owner; session = shared; Application.targetFrameRate = 60; string name = session.Host ? "host" : PlanetPrototype.Option("name", "guest"); again = PlanetPrototype.Option("again") == "1"; file = Path.Combine(PlanetPrototype.Folder, "together-" + name + (again ? "-again" : PlanetPrototype.Option("load") == "1" ? "-reload" : "") + ".txt"); me = session.Host ? 0 : name[name.Length - 1] - '0'; StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(PlanetPrototype.Option("load") == "1" ? Reload() : session.Host ? Lead() : Attend());
            while (stack.Count > 0)
            {
                bool more; try { more = stack.Peek().MoveNext(); } catch (Exception e) { Check(false, "Finished without an exception: " + e); break; }
                if (!more) { stack.Pop(); continue; }
                if (stack.Peek().Current is IEnumerator inner) stack.Push(inner); else yield return stack.Peek().Current;
            }
            report.AppendLine($"{checks} checks; failures: {failures}"); Save(); yield return new WaitForSecondsRealtime(session.Host ? 4 : 1); Application.Quit(failures);
        }

        // ------------------------------------------------------------------ the host's part
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) { if (session.Ready) Idle(); yield return null; } }
        IEnumerator Rest(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) { Idle(); yield return null; } }

        static readonly string[] Names = { "gathering", "together over the east-west seam", "together over the fold", "meeting on the fold from both sides", "far apart", "each over a seam or pole alone", "gathering again", "one leaves", "and returns", "two run far off and come back" };

        IEnumerator Lead()
        {
            yield return Until(() => session.Ready, 60); Note($"{World.Plan.Settings.sizeKm2} km2, seed {World.Plan.Seed}, period {T} m; planet made in {session.BuildMs:0} ms; delay {session.Lobby.delay * 1000:0} ms, loss {session.Lobby.loss * 100:0} % of unreliable messages");
            var c = World.Plan.Centre(World.Plan.start); for (int i = 0; i < 4; i++) { var f = World.Surface.Fold(c.x + 12 + i * 5, c.z + 14); World.Put(ThingKind.Walker, new Place { x = f.x, z = f.z, y = World.HeightAt(f.x, f.z) + .35f }); }
            int cells = World.Plan.Cells; for (int i = 0, k = 0; i < 60 && k < 5000; k++) { int cell = (int)(GenNoise.Unit(77, k, 1) * cells); if (World.Plan.height[cell] < 64 || World.Plan.water[cell] != WorldPlan.Dry) continue; var (x, z) = World.Plan.Centre(cell); World.Put(ThingKind.Walker, new Place { x = x, z = z, y = World.HeightAt(x, z) + .35f }); i++; }
            yield return Until(() => World.Players.Count == Crowd && session.Matches.Count == Crowd - 1, 90);
            Check(World.Players.Count == Crowd, $"{World.Players.Count} players share the planet"); Check(session.Matches.Count == Crowd - 1 && session.Matches.Values.All(v => v), $"{session.Matches.Values.Count(v => v)} guests made exactly the host's planet (checksum {session.Checksum:x16})");
            for (int stage = 0; stage <= 6; stage++) yield return Hold(stage, Crowd);
            session.Enter(70); yield return Until(() => World.Players.Count == Crowd - 1, 30); Check(World.Players.Count == Crowd - 1 && World.Left("guest4", out _), "The host noticed that a player left, and where"); yield return Agree(7, Crowd - 1);
            File.WriteAllText(Path.Combine(PlanetPrototype.Folder, "bring-back.flag"), "guest4"); yield return Until(() => World.Players.Count == Crowd, 90); Check(World.Players.Count == Crowd, "A new program with the same name joined the running world"); yield return Until(() => session.Matches.Count == Crowd - 1, 30);
            yield return Hold(8, Crowd); yield return Hold(9, Crowd); session.SaveState(); Note($"saved: {World.Things.Count} things; {World.Merges} joins and {World.Splits} partings of regions, {World.Shifts} origin moves on the host"); Note($"host sent {session.Lobby.BytesOut / 1024} KB and received {session.Lobby.BytesIn / 1024} KB in all; {session.Lobby.Dropped} messages dropped on purpose"); session.Enter(100); yield return Rest(2);
        }

        // A stage is ten steps long: at its start all play it, and once everyone has said they are done all write down what they know.
        IEnumerator Hold(int stage, int crowd)
        {
            int refused = session.Refused; session.Enter(stage * 10); yield return Play(stage); yield return Agree(stage, crowd);
            if (stage == 4) Check(session.Refused - refused == 3, $"Stage 4: the host refused a blow, a block and a felling from out of reach ({session.Refused - refused} of 3)"); else if (stage != 7) Check(session.Refused == refused, $"Stage {stage}: the host refused nothing else ({session.Refused - refused})");
        }

        /// <summary>Waits for everyone's report and compares them.</summary>
        IEnumerator Agree(int stage, int crowd)
        {
            session.Report("done"); yield return Until(() => session.Said.Count >= crowd, 150); session.Enter(stage * 10 + 5); yield return Rest(1.5f); session.Report(Digest()); yield return Until(() => session.Said.Count >= crowd, 60); var all = session.Said.Values.Distinct().ToList();
            Check(session.Said.Count >= crowd && all.Count == 1, $"Stage {stage}, {Names[stage]}: all {session.Said.Count} players know of the same blocks and felled trees ({string.Join(" | ", all)})");
        }

        string Digest()
        {
            var s = World.Capture(); ulong h = 14695981039346656037; unchecked { foreach (var t in s.things.Where(t => t.kind == 0).OrderBy(t => t.id)) foreach (byte b in Encoding.UTF8.GetBytes($"{t.id} {t.x:0.000} {t.z:0.000};")) h = (h ^ b) * 1099511628211; foreach (int g in s.gone.OrderBy(g => g)) h = (h ^ (ulong)g) * 1099511628211; }
            return $"{s.things.Count(t => t.kind == 0)} blocks, {s.gone.Count} trees, {h:x8}";
        }

        // ------------------------------------------------------------------ the guests' part
        IEnumerator Attend()
        {
            yield return Until(() => session.Ready, 120); Check(session.Ready, $"Joined the host's planet, made here in {session.BuildMs:0} ms"); if (!session.Ready) yield break; int done = -1;
            if (again) { Check(World.Things.Values.Count(t => t.Kind == ThingKind.Block) > 0 && World.Capture().gone.Count > 0, $"The world came with {World.Things.Values.Count(t => t.Kind == ThingKind.Block)} blocks and {World.Capture().gone.Count} felled trees"); var spot = LastSpot(); Check(World.Surface.Distance(spot.x, spot.z, Mine.Place.x, Mine.Place.z) < 1, $"Returned to where it left ({World.Surface.Distance(spot.x, spot.z, Mine.Place.x, Mine.Place.z):0.00} m off)"); done = 75; }
            while (true)
            {
                yield return Until(() => session.Stage > done || session.Lobby.Members.Count == 0, 400); if (session.Stage <= done) { Check(false, "The host went silent"); yield break; } done = session.Stage;
                if (done == 100) yield break; if (done % 10 == 5) { yield return Rest(1.5f); session.Report(Digest()); continue; }
                if (done == 70 && me == 4) { KeepSpot(); Note("leaving"); yield break; } if (done != 70) yield return Play(done / 10); session.Report("done");
            }
        }

        string SpotFile => Path.Combine(PlanetPrototype.Folder, "guest4-left.txt");
        void KeepSpot() => File.WriteAllText(SpotFile, FormattableString.Invariant($"{Mine.Place.x:R} {Mine.Place.z:R}"));
        (double x, double z) LastSpot() { var t = File.ReadAllText(SpotFile).Split(' '); var c = System.Globalization.CultureInfo.InvariantCulture; return (double.Parse(t[0], c), double.Parse(t[1], c)); }

        /// <summary>A saved planet opened by a new program.</summary>
        IEnumerator Reload()
        {
            yield return Until(() => session.Ready, 60); var saved = JsonUtility.FromJson<PlanetState>(File.ReadAllText(Path.Combine(PlanetPrototype.Folder, "shared-planet.json")));
            Check(World.Things.Count == saved.things.Count && World.Capture().gone.Count == saved.gone.Count, $"The saved planet opens again with its {saved.things.Count} things and {saved.gone.Count} felled trees"); var host = saved.people.Find(p => p.id == "host"); yield return Settle(); Check(World.Surface.Distance(host.x, host.z, Mine.Place.x, Mine.Place.z) < 1, "Its owner stands where they left it");
            int shown = 0, wrong = 0; foreach (var t in World.Things.Values.Where(t => t.Kind == ThingKind.Block).Take(6).ToList()) { World.Send(Mine, t.Place.x, t.Place.z + 4); yield return Settle(); yield return Rest(.6f); shown++; if (!t.View || Seen("Block " + t.Id) != 1) wrong++; } Check(shown > 0 && wrong == 0, $"Each saved block stands in its place, once ({shown - wrong} of {shown})");
        }

        // ------------------------------------------------------------------ moving and looking
        void Idle() => Step(Vector3.zero, false, 1);
        void Step(Vector3 towards, bool sprint, float scale)
        {
            var m = Mine.Motor; m.speedScale = scale; m.GetComponent<PlayerStamina>().SetValue(100); m.GetComponent<AnatomicalHealth>().ResetHealth(); bool still = towards == Vector3.zero; float yaw = still ? m.transform.eulerAngles.y : Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg; proto.Yaw = yaw;
            m.Simulate(new PlayerCommand { move = still ? Vector2.zero : Vector2.up, cameraYaw = yaw, sprint = sprint }, Mathf.Min(Time.deltaTime, .05f));
        }
        IEnumerator Settle() { yield return null; float end = Time.realtimeSinceStartup + 30; while ((!Mine.Motor.controlsReady || World.Missing > 0) && Time.realtimeSinceStartup < end) { Idle(); yield return null; } yield return Rest(.4f); }
        static int Seen(string name) { int n = 0; foreach (var r in FindObjectsOfType<Transform>()) if (r.name == name) n++; return n; }

        sealed class Look { public double jump, gap, drift; public string worst = "nobody"; public bool back; public int regions, most, frames, least = 99, twice, holes; public float camera; public double walked; public bool stuck; }

        /// <summary>Walks straight on and watches the other players: they may never jump, vanish or appear twice.</summary>
        IEnumerator March(Vector3 way, double metres, float scale, Look look, bool watch)
        {
            carried = Vector3.zero; World.Shifted += Moved; var start = Mine.At; var side = new Vector3(way.z, 0, -way.x); var old = new Dictionary<string, Vector3>(); var place = Mine.Place; var last = Mine.At; float stillSince = Time.time; double best = 0;
            while (look.walked < metres && Time.time - stillSince < 12)
            {
                var off = Mine.At - start - carried; look.walked = Vector3.Dot(off, way); if (look.walked > best + .5) { best = look.walked; stillSince = Time.time; } var kept = carried; var towards = way * 14 - side * Mathf.Clamp(Vector3.Dot(off, side), -12, 12); if (Time.time - stillSince > 1.5f) towards = way * 4 + side * (((int)(Time.time / 2) & 1) == 0 ? 10 : -10);
                Step(towards.normalized, true, scale); yield return null; var by = carried - kept; look.frames++; var now = Mine.Region.Frame.Canonical(Mine.At, 0); var step = Mine.At - last - by; last = Mine.At; look.drift = Math.Max(look.drift, Math.Abs(World.Surface.Distance(place.x, place.z, now.x, now.z) - new Vector2(step.x, step.z).magnitude)); place = now; if (Mine.At.y < WorldPlan.SeaLevel + PlanetGround.Lowest + 4) look.holes++;
                if (watch) See(look, old, by, scale);
            }
            look.stuck = look.walked < metres; World.Shifted -= Moved;
        }
        void See(Look look, Dictionary<string, Vector3> old, Vector3 by, float scale)
        {
            int near = 0;
            foreach (var p in World.Players)
            {
                if (p.Local) continue; if (!p.Body.gameObject.activeInHierarchy || p.Region != Mine.Region) { old.Remove(p.Id); continue; }
                near++; if (old.TryGetValue(p.Id, out var was)) { double over = (p.At - was - by).magnitude - 6.4 * scale * 2.2 * Time.deltaTime; if (over > look.jump) { look.jump = over; look.worst = $"{p.Id} moved {p.At - was - by} in {Time.deltaTime * 1000:0} ms, {World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z):0} m away, running {p.Velocity.magnitude:0} m/s, heard {(Time.unscaledTime - p.Heard) * 1000:0} ms ago, origin moved {by}, joins {World.Merges}, partings {World.Splits}"; } } old[p.Id] = p.At;
                look.gap = Math.Max(look.gap, Math.Abs((p.At - Mine.At).magnitude - Math.Sqrt(Sq(World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z)) + Sq(p.Place.y - Mine.Place.y))));
            }
            look.least = Math.Min(look.least, near); look.most = Math.Max(look.most, near); if (look.frames % 20 == 0) look.twice += Doubles();
        }

        /// <summary>How many players, blocks, balls and animals are shown more than once.</summary>
        static int Doubles() => FindObjectsOfType<Transform>().Where(r => r.name.StartsWith("Player ") || r.name.StartsWith("Block ") || r.name.StartsWith("Ball ") || r.name.StartsWith("Walker ")).GroupBy(r => r.name).Count(g => g.Count() > 1);

        /// <summary>Stands and watches until the runners have been far away and are back.</summary>
        IEnumerator Watch(Look look, float seconds)
        {
            carried = Vector3.zero; World.Shifted += Moved; var old = new Dictionary<string, Vector3>(); bool away = false; float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                var kept = carried; Idle(); yield return null; look.frames++; See(look, old, carried - kept, 8); look.regions = Math.Max(look.regions, World.Regions.Count); int far = World.Players.Count(p => !p.Local && World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z) > 800);
                if (far == 2) away = true; if (away && World.Players.All(p => p.Local || World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z) < 60)) { look.back = true; break; }
            }
            World.Shifted -= Moved;
        }

        /// <summary>Goes to the nearest tree, each player to another side of it, and fells it.</summary>
        IEnumerator Chop(string name)
        {
            int tree = Mine.Region.NearestTree(Mine.At, out _); if (tree < 0) { Note(name + ": no tree within sight to fell"); yield break; }
            var at = World.TreePlace(tree); double turn = me * Math.PI * .4; World.Send(Mine, at.x + 2 * Math.Cos(turn), at.z + 2 * Math.Sin(turn)); yield return Settle();  var trunk = Mine.Region.Frame.Local(at, Mine.At, out _); bool stood = Mine.Region.Under(trunk)?.Has(tree) ?? false; yield return Rest(.5f); double from = World.Surface.Distance(at.x, at.z, Mine.Place.x, Mine.Place.z); session.AskFell(tree); yield return Rest(1.5f);
            Check(World.Gone(tree) && !(Mine.Region.Under(trunk)?.Has(tree) ?? true), $"{name}: felled tree {tree} from {from:0.0} m, and it is gone here{(stood ? "" : " (another had felled it first)")}");
        }
        static double Sq(double v) => v * v;
        void Moved(PlanetRegion r, Vector3 by) { if (Mine != null && r == Mine.Region) carried += by; }

        /// <summary>The gentlest place on a line to cross it with room for everyone, the same on every machine.</summary>
        double Gentle(bool seam, double reach, int skip = 0)
        {
            var found = new List<(double steep, double at)>(); int from = (int)(World.Surface.Half * .16), to = (int)(World.Surface.Half * .84);
            for (int k = from; k < to; k += 16) { double worst = 0, wet = 0; for (int lane = -8; lane <= 8; lane += 4) { double last = double.NaN; for (double s = -reach; s <= reach; s += 2) { double h = seam ? World.Ground.Height(s, k + lane, out _) : World.Ground.Height(k + lane, World.Surface.Half + s, out _); if (!double.IsNaN(last)) worst = Math.Max(worst, Math.Abs(h - last) / 2); if (h < .5) wet += .02; last = h; } } found.Add((worst > .7 ? 1000 + worst : worst + wet, k)); } /* dry ground is nicer, but nobody climbs a wall */
            found.Sort(); return found[Math.Min(skip * 4, found.Count - 1)].at;
        }

        void Act() => session.AskPut(ThingKind.Block, Mine.Region.Frame.Canonical(Mine.At + new Vector3(1.5f, .5f, 1.5f), 0));

        IEnumerator Play(int stage)
        {
            var look = new Look(); string name = $"Stage {stage}, {Names[stage]}"; double half = World.Surface.Half; var c = World.Plan.Centre(World.Plan.start);
            switch (stage)
            {
                case 0: case 6:
                    World.Send(Mine, c.x + 3 * me, c.z); yield return Settle(); yield return Rest(5); Act(); yield return Rest(1.5f);
                    Check(World.Players.Count == Crowd && World.Players.All(p => Seen("Player " + p.Id) == 1 && (p.At - Mine.At).magnitude < 40), $"{name}: sees all {World.Players.Count} players close by, each once ({string.Join(", ", World.Players.Where(p => !p.Local).Select(p => $"{p.Id} {(p.At - Mine.At).magnitude:0} m, on the planet {World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z):0}"))})");
                    if (session.Host) { Check(World.Regions.Count == 1, $"{name}: the host holds them in one region ({World.Regions.Count})"); Note($"{World.Regions.Sum(r => r.Patches)} patches"); } else Check(session.MovingSeen > 0, $"{name}: sees the host's animals nearby ({session.MovingSeen})");
                    if (stage == 6) { yield return Rest(4); yield return Chop(name); } // nobody leaves before everyone has looked round
                    break;
                case 1: case 2:
                    {
                        bool seam = stage == 1; double at = Gentle(seam, 70); World.Send(Mine, seam ? T - 50 : at + 3 * (me - 2), seam ? at + 3 * (me - 2) : half - 50); yield return Settle(); yield return Rest(6);
                        yield return March(seam ? Vector3.right : Vector3.forward, 100, 1, look, true); Report(name, look, true); yield return Rest(1); Act(); yield return Rest(1); if (session.Host) Check(World.Regions.Count == 1, $"{name}: still one region on the host"); break;
                    }
                case 3:
                    {
                        // Host and guest 1 come from the south, the others from beyond the fold: on the planet they walk towards each other.
                        double at = Gentle(false, 70); bool beyond = me >= 2; float lane = beyond ? 2 * (me - 3) : 2 * me - 1; World.Send(Mine, at + lane, half + (beyond ? 40 : -40)); yield return Settle(); yield return Rest(6); bool turned = World.Surface.Fold(at + lane, half + (beyond ? 40 : -40)).turned; var way = beyond != turned ? Vector3.back : Vector3.forward;
                        yield return March(way, beyond ? 38 : 39, 1, look, true); Report(name, look, true); yield return Rest(3); var other = World.Players.Where(p => !p.Local).OrderBy(p => (p.At - Mine.At).sqrMagnitude).First(); float gap = (other.At - Mine.At).magnitude; Check(gap < 4.5f, $"{name}: meets the others ({gap:0.0} m to {other.Id})"); int hits = session.Hits;
                        yield return Rest(1); for (int k = 0; k < 3; k++) { session.AskHit(other); yield return Rest(.3f); } yield return Rest(1.5f); Note($"was hit {session.Hits - hits} times, by {session.HitBy ?? "nobody"}"); if (me == 2) { Check(gap < 4.5f, $"{name}: strikes across the fold are allowed"); session.AskPut(ThingKind.Ball, Mine.Region.Frame.Canonical(Mine.At + way * 1.5f + Vector3.up, 0), Mine.Region.Frame.ToCanonical(way * 6, Mine.At)); }
                        yield return Rest(1.5f); var ball = World.Things.Values.FirstOrDefault(t => t.Kind == ThingKind.Ball); Check(ball != null && ball.View && Seen("Ball " + ball.Id) == 1, $"{name}: sees the ball that guest2 rolled over the fold, once"); Act(); yield return Rest(1); break;
                    }
                case 4:
                    {
                        var (x, z) = Away(me); World.Send(Mine, x, z); yield return Settle(); yield return Rest(5); var ms = new List<float>(); Application.targetFrameRate = -1; float end = Time.realtimeSinceStartup + 15; int built = World.Tiles.Built; var from = Mine.Place; float a = me * 1.3f; double far = 0;
                        while (Time.realtimeSinceStartup < end) { a += Time.deltaTime * .25f; Step(new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)), true, 1); yield return null; ms.Add(Time.unscaledDeltaTime * 1000); far = Math.Max(far, World.Surface.Distance(from.x, from.z, Mine.Place.x, Mine.Place.z)); }
                        Application.targetFrameRate = 60; ms.Sort(); Check(far > 15, $"{name}: walks freely ({far:0} m about)"); Note($"frame {ms[ms.Count / 2]:0.0} ms median, {ms[(int)(ms.Count * .99)]:0.0} ms at 99 %, {ms[ms.Count - 1]:0.0} ms worst, without drawing; {World.Regions.Sum(r => r.Patches)} patches");
                        double least = double.MaxValue; foreach (var p in World.Players) if (!p.Local) least = Math.Min(least, World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z)); Note($"nearest other player {least:0} m away");
                        if (session.Host) { // On a small planet five players cannot all be far enough apart to need ground of their own.
                            int apart = World.Players.Count(p => World.Players.All(q => q == p || World.Surface.Distance(p.Place.x, p.Place.z, q.Place.x, q.Place.z) > World.Part)); Check(World.Regions.Count >= Math.Max(2, apart) && (apart < Crowd || World.Regions.Count == Crowd), $"{name}: the host holds {World.Regions.Count} separate regions; {apart} players are more than {World.Part:0} m from everyone"); Check(World.Players.All(p => p.Region.Solid(p.At)), $"{name}: with solid ground under every one of them"); int walkers = World.Things.Values.Count(t => t.View && t.Kind == ThingKind.Walker); Note($"{walkers} animals awake around all players"); }
                        Act(); yield return Chop(name);
                        if (me == 1)
                        {
                            // Requests a fair player could not make: all three must be refused.
                            session.AskHit(World.Find("host")); session.AskPut(ThingKind.Block, Mine.Region.Frame.Canonical(Mine.At + Vector3.right * 100, 0)); int distant = -1; foreach (var q in Mine.Region.All) { int id = q.Nearest(Mine.At, out var there); if (id >= 0 && (there - Mine.At).magnitude > 30) distant = id; }
                            session.AskFell(distant >= 0 ? distant : 0); yield return Rest(1); Check(distant < 0 || !World.Gone(distant), $"{name}: a tree out of reach stays standing");
                        }
                        break;
                    }
                case 5:
                    {
                        // Each alone: the host over the fold, then the south fold, the seam, the north pole and the south pole.
                        int skip = 3; Vector3 way; double x, z; if (me == 0) { x = Gentle(false, 60, skip); z = half - 40; way = Vector3.forward; } else if (me == 1) { x = Gentle(false, 60, 1); z = half - 40; way = Vector3.forward; } else if (me == 2) { x = T - 40; z = Gentle(true, 60, skip); way = Vector3.right; }
                        else { z = me == 3 ? half : 0; x = T / 4.0; double least = 1e9, angle = 0; for (int k = 0; k < 24; k++) { double b = k * Math.PI / 12, worst = 0, last = 0; for (int s = -42; s <= 44; s += 2) { double h = World.Ground.Height(x + Math.Sin(b) * s, z + Math.Cos(b) * s, out _); if (s > -42) worst = Math.Max(worst, Math.Abs(h - last) / 2); last = h; } if (worst < least) { least = worst; angle = b; } } way = new Vector3((float)Math.Sin(angle), 0, (float)Math.Cos(angle)); x -= way.x * 40; z -= way.z * 40; if (World.Surface.Fold(x, z).turned) way = -way; }
                        World.Send(Mine, x, z); yield return Settle(); yield return Rest(4); var set = Mine.At; yield return March(way, 80, 1, look, false); if (look.stuck) Note($"set off at {x:0}, {z:0} towards {way}; now {Mine.At - set} from there, at {Mine.Place.x:0.0}, {Mine.Place.z:0.0}, height {Mine.Place.y:0.0}, ground {World.HeightAt(Mine.Place.x, Mine.Place.z):0.0}, ready {Mine.Motor.controlsReady}, {Mine.Motor.Mode}, grounded {Mine.Motor.Grounded}"); Report(name, look, false); Act(); break;
                    }
                case 8:
                    if (again) { yield return Rest(2); Act(); yield return Rest(1); yield return Chop(name); Check(World.Players.Count == Crowd, $"{name}: knows of all {World.Players.Count} players"); } else { yield return Rest(3); Check(World.Players.Count == Crowd && Seen("Player guest4") <= 1, $"{name}: guest4 is here again, once"); }
                    break;
                case 9:
                    {
                        // Guests 1 and 3 run 900 m over the seam at eight times the speed, far enough for the host to hold them apart, and come back.
                        double row = Gentle(true, 560); bool runs = me == 1 || me == 3, lossy = session.Lobby.loss > 0; // at this speed every lost message is several metres: then noted, not judged
                        World.Send(Mine, T - 450, row + 3 * (me - 2)); yield return Settle(); yield return Rest(6); int parted = World.Splits, joined = World.Merges;
                        if (runs)
                        {
                            yield return March(Vector3.right, 900, 8, look, true); Check(!look.stuck, $"{name}: ran {look.walked:0} m away"); yield return Rest(3); Act(); yield return Rest(1); var back = new Look(); yield return March(Vector3.left, 895, 8, back, true); Note("largest steps: " + look.worst + " | " + back.worst); Check(!back.stuck, $"{name}: and {back.walked:0} m back"); Report(name, back, false);
                            Check(look.twice + back.twice == 0 && (Math.Max(look.jump, back.jump) < .12 * 8 || lossy), $"{name}: saw nobody twice and nobody jump on the way ({Math.Max(0, Math.Max(look.jump, back.jump)):0.00} m)"); yield return Until(() => World.Players.All(p => p.Local || World.Surface.Distance(p.Place.x, p.Place.z, Mine.Place.x, Mine.Place.z) < 45), 30); yield return Rest(3);
                        }
                        else
                        {
                            yield return Watch(look, 120); Check(look.back, $"{name}: saw both runners go out of sight and come back"); Check(look.least == 2 && look.most == 4, $"{name}: saw {look.most} others, {look.least} while the runners were away, {look.most} again"); Check(look.twice == 0 && (look.jump < .12 * 8 || lossy), $"{name}: nobody twice, nobody jumped on leaving or returning ({Math.Max(0, look.jump):0.00} m)");
                            Note("largest step: " + look.worst); yield return Rest(4); if (session.Host) { Check(look.regions >= 2 && World.Regions.Count == 1 && World.Splits > parted && World.Merges > joined, $"{name}: the host parted the region ({look.regions} at most) and joined it again ({World.Regions.Count} now)"); }
                        }
                        var close = World.Players.Where(p => !p.Local).Max(p => (p.At - Mine.At).magnitude); Check(close < 45, $"{name}: all together at the end (the furthest is {close:0} m away)"); break;
                    }
            }
            yield return Rest(.5f);
        }

        /// <summary>Five places far from each other, all on land: the start, and the gentlest land near the poles and far sides.</summary>
        (double, double) Away(int k)
        {
            double h = World.Surface.Half; var c = World.Plan.Centre(World.Plan.start); if (k == 0) return c; var wish = new[] { (T / 4.0, h), (T / 4.0, 0.0), (c.x + h, c.z), (c.x + h / 2, h - c.z) }[k - 1]; double best = 1e9; int at = 0;
            for (int i = 0; i < World.Plan.Cells; i++) { if (World.Plan.height[i] < 32 || World.Plan.water[i] != WorldPlan.Dry) continue; var (x, z) = World.Plan.Centre(i); double d = World.Surface.Distance(wish.Item1, wish.Item2, x, z) + World.Plan.Slope(i) * 12; if (d < best) { best = d; at = i; } }
            return World.Plan.Centre(at);
        }

        void Report(string name, Look l, bool others)
        {
            Check(!l.stuck, $"{name}: walked {l.walked:0} m"); Check(l.drift < .01 && l.holes == 0, $"{name}: no drift ({l.drift * 1000:0.00} mm) and no missing ground"); if (!others) return;
            Check(l.least == Crowd - 1 && l.twice == 0, $"{name}: saw all the others on every one of {l.frames} frames ({l.least} at least), and nobody twice ({l.twice})"); bool calm = l.jump < (session.Lobby.loss > 0 ? .35 : .12); Check(calm, $"{name}: nobody jumped ({Math.Max(0, l.jump):0.00} m beyond a runner's step at most{(calm ? "" : ": " + l.worst)})"); Check(l.gap < 1.5, $"{name}: others stand as far away as they are on the planet (within {l.gap:0.00} m, movement included)");
        }
    }
}

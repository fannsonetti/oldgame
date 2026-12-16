using System.Linq;
using System.Text;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Play-mode checks of destructible landmarks, run by hand (execute these from the editor while playing):
    /// <see cref="Phase1"/> breaks a stepping stone, damages Split Rock and fells the Old Oak, then keeps the captured save across the
    /// play-mode domain reload; <see cref="Phase2"/>, in the next play session, checks it all came back and lets the stone regrow.
    /// The test world is never written to the saves folder (see <see cref="Cleanup"/>).
    /// </summary>
    [InitializeOnLoad]
    public static class LandmarkPlayTest
    {
        const string Key = "PrimalLandmarkTestSave";
        public static int StoneId, OakId, SplitId, SplitDamage;

        static LandmarkPlayTest()
        {
            var json = SessionState.GetString(Key, "");
            if (json != "" && EditorApplication.isPlayingOrWillChangePlaymode) { SaveSystem.Current = JsonUtility.FromJson<SaveData>(json); SessionState.EraseString(Key); }
        }

        static ResourceField Field => Object.FindObjectOfType<ResourceField>();

        public static string Phase1()
        {
            var f = Field; var w = f.Landmarks; var log = new StringBuilder();
            log.AppendFormat("landmarks registered: {0} ({1})\n", w.All.Count(), string.Join(", ", w.All.GroupBy(e => e.type.key).Select(g => g.Key + " " + g.Count())));
            int spawned = 0; f.ItemSpawned += (id, stack, at, t) => spawned += stack.count;

            // a stepping stone, broken with a stone axe
            var stone = w.All.First(e => e.type.key == "SteppingStone"); StoneId = stone.id;
            int hits = 0; var from = stone.source.position + Vector3.back * 1.2f;
            while (stone.source.remaining > 0 && hits < 500) { f.Use(stone.source, from, out _, ItemId.StoneAxe); hits++; }
            log.AppendFormat("stepping stone {0}: yield {1}, broken in {2} stone-axe blows, {3} items thrown out, destroyed={4}, visible={5}, regrows on day {6:0.0} (now {7})\n",
                stone.id, stone.source.yield, hits, spawned, stone.state.destroyed, stone.source.visual.activeSelf, stone.state.regrowDay, stone.state.destroyedDay);

            // Split Rock: twenty blows of damage
            var split = w.All.First(e => e.type.key == "Split"); SplitId = split.id; spawned = 0;
            for (int k = 0; k < 20; k++) f.Use(split.source, split.source.position + Vector3.back * (split.radius + 1), out _, ItemId.StoneAxe);
            SplitDamage = split.state.damage;
            log.AppendFormat("Split Rock: yield {0} blows ({1} per stone-axe swing), 20 blows -> damage {2}, {3} items, still standing={4}\n",
                split.source.yield, 1, split.state.damage, spawned, !split.state.destroyed);

            // the Old Oak: real chops first, then the rest of the effort taken off as if a party had been at it for days
            var oak = w.All.First(e => e.name == "Old Oak"); OakId = oak.id; var s = oak.source; int power = TimberRules.Power(ItemId.StoneAxe);
            log.AppendFormat("Old Oak: effort {0} = {1} x an average tree ({2}); stone axe {3} a chop -> {4:0} chops\n", s.yield, s.yield / (float)TimberRules.AverageEffort, TimberRules.AverageEffort, power, s.yield / (float)power);
            var chopFrom = s.position + Vector3.forward * (s.radius + 1);
            for (int k = 0; k < 3; k++) f.Use(s, chopFrom, out _, ItemId.StoneAxe);
            log.AppendFormat("  after 3 chops: remaining {0}, notch {1}, saved damage {2}\n", s.remaining, oak.state.hasNotch, oak.state.damage);
            s.remaining = power * 2;
            for (int k = 0; k < 4 && s.remaining > 0; k++) f.Use(s, chopFrom, out _, ItemId.StoneAxe);
            f.Timber.pieces.TryGetValue(LandmarkWorld.StumpId(oak.id), out var stump); f.Timber.pieces.TryGetValue(LandmarkWorld.TopId(oak.id), out var top);
            var stumpSource = f.Get(oak.id);
            log.AppendFormat("  felled={0}; stump piece {1} giant={2} roots kept={3}; top piece {4} giant={5} length {6:0.0} m r {7:0.00} m; stump source '{8}' {9} blows\n",
                oak.state.felled, stump ? stump.name : "MISSING", stump && stump.giant, stump && stump.GetComponentsInChildren<Transform>().Any(t => t.name == "Stump Roots"),
                top ? top.name : "MISSING", top && top.giant, top ? top.Data.Length : 0, top ? top.Data.r0 * top.Data.scale : 0, stumpSource?.label, stumpSource?.yield);

            var captured = w.Capture();
            log.AppendFormat("captured {0} changed landmarks: {1}\n", captured.Count, string.Join("; ", captured.Select(c => c.id + (c.destroyed ? " destroyed" : "") + (c.felled ? " felled" : "") + (c.damage > 0 ? " dmg " + c.damage : ""))));
            var save = SaveSystem.Current != null ? JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Current)) : new SaveData { id = System.Guid.NewGuid().ToString("N"), worldName = "Landmark test", seed = "1", version = 2, difficulty = 1 };
            save.landmarks = captured; save.remote = false;
            SessionState.SetString(Key, JsonUtility.ToJson(save));
            log.Append("save kept for the next play session (stop and play again, then run Phase2)");
            return log.ToString();
        }

        public static string Phase2()
        {
            var f = Field; var w = f.Landmarks; var log = new StringBuilder();
            var stone = w.All.First(e => e.id == StoneId || e.type.key == "SteppingStone" && e.state.destroyed);
            var split = w.All.First(e => e.type.key == "Split"); var oak = w.All.First(e => e.name == "Old Oak");
            f.Timber.pieces.TryGetValue(LandmarkWorld.StumpId(oak.id), out var stump); f.Timber.pieces.TryGetValue(LandmarkWorld.TopId(oak.id), out var top);
            log.AppendFormat("restored: stone destroyed={0} hidden={1}; Split Rock damage {2} remaining {3}/{4}; Old Oak felled={5} live tree gone={6} stump={7} top={8} stump source={9}\n",
                stone.state.destroyed, !stone.source.visual.activeSelf, split.state.damage, split.source.remaining, split.source.yield,
                oak.state.felled, oak.live == null, stump != null, top != null, f.Get(oak.id)?.label);
            stone.state.regrowDay = 0; // due now: the next check (every few seconds) grows it back if nobody is near
            log.Append("stone " + stone.id + " made due to regrow; run Phase3 in a few seconds");
            return log.ToString();
        }

        public static string Phase3()
        {
            var w = Field.Landmarks; var stone = w.All.First(e => e.type.key == "SteppingStone" && (e.id == StoneId || e.state.regrowths > 0));
            var player = Object.FindObjectOfType<PlayerMotor>();
            return string.Format("stone {0}: destroyed={1} regrowths={2} visible={3} remaining {4}/{5}; nearest player {6:0} m away (needs {7})",
                stone.id, stone.state.destroyed, stone.state.regrowths, stone.source.visual.activeSelf, stone.source.remaining, stone.source.yield,
                player ? Vector3.Distance(player.transform.position, stone.home) : -1, stone.type.playerDistance);
        }


        // ---- walking across: the local player is driven along each log bridge and line of stepping stones like someone walking
        // at 1.6 m/s, with gravity, through the real colliders; a crossing passes if they arrive without dropping into the stream
        public static string WalkLog = "";
        public static string Walk()
        {
            var motor = Object.FindObjectOfType<PlayerMotor>(); var cc = motor.GetComponent<CharacterController>();
            var routes = new System.Collections.Generic.List<(string name, Vector3 a, Vector3 b, float floor)>();
            foreach (var m in Object.FindObjectsOfType<Landmark>())
                if (m.type == "LogBridge")
                {
                    var log = m.GetComponent<LandmarkLog>(); Vector3 a = m.transform.TransformPoint(log.start), b = m.transform.TransformPoint(log.end), d = (b - a).normalized;
                    routes.Add((m.name, a - d * 2.5f, b + d * 2.5f, Mathf.Min(a.y, b.y) - 1.2f));
                }
            foreach (Transform set in GameObject.Find("Grassland Landmarks/Stepping Stones").transform)
            {
                Vector3 a = set.GetChild(0).position, b = set.GetChild(set.childCount - 1).position, d = b - a; d.y = 0; d.Normalize();
                float top = set.GetChild(0).GetComponentInChildren<Renderer>().bounds.max.y;
                routes.Add((set.name, a - d * 2.2f, b + d * 2.2f, top - .5f));
            }
            WalkLog = "walking " + routes.Count + " crossings...\n";
            motor.StartCoroutine(WalkAll(motor, cc, routes));
            return WalkLog;
        }

        static System.Collections.IEnumerator WalkAll(PlayerMotor motor, CharacterController cc, System.Collections.Generic.List<(string name, Vector3 a, Vector3 b, float floor)> routes)
        {
            motor.enabled = false;
            foreach (var r in routes)
            {
                var start = r.a; RaycastHit hit;
                if (Physics.Raycast(start + Vector3.up * 5, Vector3.down, out hit, 20, ~0, QueryTriggerInteraction.Ignore)) start.y = hit.point.y;
                cc.enabled = false; motor.transform.position = start + Vector3.up * .1f; cc.enabled = true;
                float vy = 0, lowest = float.MaxValue, t = 0; bool fell = false;
                var flat = r.b - r.a; flat.y = 0; float total = flat.magnitude; flat.Normalize();
                while (t < total / 1.6f + 6)
                {
                    float dt = Mathf.Min(Time.deltaTime, .05f); t += dt;
                    vy = cc.isGrounded ? -2 : vy - 9.81f * dt;
                    var pos = motor.transform.position; var toGo = r.b - pos; toGo.y = 0;
                    if (toGo.magnitude < .4f) break;
                    cc.Move((toGo.normalized * 1.6f + Vector3.up * vy) * dt);
                    lowest = Mathf.Min(lowest, cc.bounds.min.y);
                    if (cc.bounds.min.y < r.floor) { fell = true; break; }
                    yield return null;
                }
                var left = r.b - motor.transform.position; left.y = 0;
                WalkLog += string.Format("{0}: {1} ({2:0.0} m of {3:0.0} m, feet never below {4:0.00} m; the drop line is {5:0.00} m)\n",
                    r.name, fell ? "FELL IN" : left.magnitude < .6f ? "crossed" : "STUCK", total - left.magnitude, total, lowest, r.floor);
            }
            motor.enabled = true;
            WalkLog += "done";
        }
        /// <summary>Nothing the test played is kept: a world that only existed for it is removed from the saves folder.</summary>
        public static string Cleanup()
        {
            var save = SaveSystem.Current; if (save == null || save.worldName != "Landmark test") return "nothing to clean";
            SaveSystem.Delete(save); return "removed test world " + save.id;
        }
    }
}

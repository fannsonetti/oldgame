#if UNITY_EDITOR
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
    /// <summary>
    /// Smoke test of the animals that do not appear by themselves (fox, ibex, monitor, ostrich, rattlesnake), alone on a planet (GamePlanet in
    /// play mode): each is spawned near the player, looked over (material, size, facing, feet on the ground, hurtboxes), sent through its
    /// activities, made to bite if it bites, struck and killed. Report and pictures go to <see cref="Out"/>/newcomers.
    /// </summary>
    public sealed class PlanetNewcomerTrial : MonoBehaviour
    {
        public static string Out;
        /// <summary>Only the deaths: each killed standing and on the move, watched until it lies still.</summary>
        public static bool DeathsOnly;
        static readonly (string name, float height, float length)[] Kinds = { ("Fox", .53f, .99f), ("Ibex", 1.40f, 1.55f), ("Monitor", .13f, 1.16f), ("Ostrich", 2.47f, 2.10f), ("Rattlesnake", .205f, .28f) };
        /// <summary>A later lot of animals instead of the first.</summary>
        public static bool Land, Shore;
        static readonly (string name, float height, float length)[] LandKinds = { ("Brown Bear", 1.18f, 2.03f), ("Boar", .99f, 1.65f), ("Bison", 1.81f, 3.07f), ("Moose", 2.48f, 2.83f), ("Lynx", .9f, 1.02f) };
        static readonly (string name, float height, float length)[] ShoreKinds = { ("Beaver", .42f, 1.19f), ("Camel", 2.15f, 2.92f), ("Alligator", .45f, 3.61f), ("Frog", .049f, .084f), ("Scorpion", .052f, .113f) };
        static readonly (string name, float height)[] Older = { ("Wolf", 1.2f), ("Doe", 1.29f), ("Stag", 1.47f), ("Horse", 2), ("Sheep", 1.03f), ("Ram", 1.11f), ("Chicken", .59f), ("Rabbit", .36f) };
        readonly StringBuilder report = new StringBuilder(); int checks, failures; string folder;
        GameplaySession session; PlanetWorld planet; AnimalField field; Camera shot; PlayerMotor me; AnatomicalHealth health;

        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); File.WriteAllText(folder + ".txt", report.ToString()); }
        void Logged(string text, string trace, LogType type) { if (type == LogType.Exception || type == LogType.Error) Check(false, "Console: " + text.Split('\n')[0]); }
        void OnEnable() => Application.logMessageReceived += Logged;
        void OnDisable() => Application.logMessageReceived -= Logged;

        float Ground(Vector3 p) { World.Current.GroundAt(p.x, p.z, out float y); return y; }
        Vector3 On(Vector3 p) { p.y = Ground(p); return p; }
        static Vector3[] Skin(Animal a)
        {
            var r = a.GetComponentInChildren<SkinnedMeshRenderer>(); var m = new Mesh(); r.BakeMesh(m, true);
            var v = m.vertices.Select(r.transform.TransformPoint).ToArray(); Destroy(m); return v;
        }
        /// <summary>How far the lowest point of the skin is above the ground beneath it.</summary>
        float Gap(Animal a) => Skin(a).Min(p => p.y - Ground(p));
        static string State(Animal a)
        {
            var anim = a.GetComponentInChildren<Animator>(); var s = anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
            return new[] { "Locomotion", "Idle", "Walk", "Uncoil", "Coil", "Eat", "Alert", "Attack", "Hit", "Death", "DeathStretched", "AttackStretched", "HitStretched", "Downed" }.FirstOrDefault(s.IsName) ?? "?";
        }

        void Picture(string name, Animal a, float distance, Vector3 from)
        {
            if (!shot) { shot = new GameObject("Trial camera").AddComponent<Camera>(); shot.enabled = false; shot.fieldOfView = 40; shot.nearClipPlane = .02f; }
            var v = Skin(a); var middle = v.Aggregate(Vector3.zero, (s, p) => s + p) / v.Length;
            shot.transform.position = middle + a.transform.TransformDirection(from.normalized) * distance; shot.transform.LookAt(middle);
            var p0 = shot.transform.position; p0.y = Mathf.Max(p0.y, Ground(p0) + .08f); shot.transform.position = p0; shot.transform.LookAt(middle);
            var rt = RenderTexture.GetTemporary(720, 480, 24); shot.targetTexture = rt; shot.Render();
            var old = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(720, 480, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 720, 480), 0, 0); t.Apply();
            File.WriteAllBytes(folder + "/" + name + ".png", t.EncodeToPNG());
            RenderTexture.active = old; shot.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Destroy(t);
        }

        /// <summary>The flattest dry spot a given way off.</summary>
        Vector3 Spot(float distance)
        {
            var best = me.transform.position; float least = 99;
            for (int i = 0; i < 48; i++)
            {
                var at = On(me.transform.position + Quaternion.Euler(0, i * 7.5f, 0) * Vector3.forward * distance);
                if (World.Current.SurfaceAt(at + Vector3.up * .1f, out float sea, out _, out _) && sea > at.y - .5f) continue;
                float steep = 0; for (int k = 0; k < 8; k++) steep = Mathf.Max(steep, Mathf.Abs(Ground(at + Quaternion.Euler(0, k * 45, 0) * Vector3.forward * 1.5f) - at.y));
                if (Physics.CheckSphere(at + Vector3.up * 1.6f, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) steep += 1;
                if (steep < least) { least = steep; best = at; }
            }
            return best;
        }
        /// <summary>Holds an activity for a time, whatever the brain would rather do.</summary>
        IEnumerator Keep(Animal a, AnimalActivity activity, float seconds, Action each = null)
        {
            for (float t = 0; t < seconds && a; t += Time.deltaTime) { a.brain.Activity = activity; a.brain.Timer = 3; a.home = a.transform.position; each?.Invoke(); yield return null; }
        }

        IEnumerator Start()
        {
            folder = (Out ?? "Temp/Trials") + (Shore ? DeathsOnly ? "/shoredeaths" : "/shore" : Land ? DeathsOnly ? "/landdeaths" : "/land" : DeathsOnly ? "/deaths" : "/newcomers"); Directory.CreateDirectory(folder); foreach (var f in Directory.GetFiles(folder)) File.Delete(f);
            session = FindObjectOfType<GameplaySession>(); planet = FindObjectOfType<PlanetWorld>();
            for (float end = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < end && !(session && session.Ready && session.Animals && planet && planet.Local != null && planet.Local.Motor && planet.Local.Motor.controlsReady); ) yield return null;
            Check(session && session.Animals && planet && planet.Local != null && planet.Local.Motor, "The planet game is running"); if (failures > 0) yield break;
            SaveSystem.Current = null;                                       // nothing from here reaches a world file
            field = session.Animals; me = planet.Local.Motor; health = me.GetComponent<AnatomicalHealth>();
            yield return new WaitForSeconds(4);
            Check(field.species.Select(s => s.networkId).Distinct().Count() == field.species.Length, "Every species has its own network id");
            foreach (var kind in Shore ? ShoreKinds : Land ? LandKinds : Kinds) { session.SetHour(11); if (DeathsOnly) { yield return Fall(kind.name, kind.height, false); yield return Fall(kind.name, kind.height, true); } else yield return Try(kind.name, kind.height, kind.length); }
            if (DeathsOnly && !Land && !Shore) foreach (var kind in Older) { session.SetHour(11); yield return Fall(kind.name, kind.height, false); yield return Fall(kind.name, kind.height, true); }
            report.AppendLine($"{checks} checks; failures: {failures}"); File.WriteAllText(folder + ".txt", report.ToString());
        }

        Vector3? stage;   // every fall is on the same ground
        IEnumerator Fall(string name, float height, bool moving)
        {
            var kind = field.species.First(s => s.displayName == name); string what = name + (moving ? " on the move" : " standing"), file = name + (moving ? "_moving_" : "_standing_");
            foreach (var other in field.animals.Where(a => a && Vector3.Distance(a.transform.position, me.transform.position) < 80).ToArray()) field.Remove(other);
            if (stage == null) stage = Spot(16);
            var a1 = field.Spawn(kind, On(stage.Value), 40); me.Teleport(On(a1.transform.position - a1.transform.forward * 30) + Vector3.up * .1f, Quaternion.identity);
            yield return Keep(a1, moving ? name == "Rattlesnake" ? AnimalActivity.Wander : AnimalActivity.Flee : AnimalActivity.Idle, moving ? name == "Rattlesnake" ? 4 : 1.5f : 1);
            float tall = Skin(a1).Max(p => p.y - Ground(p)), near = Mathf.Max(height, name == "Rattlesnake" ? moving ? .9f : .4f : name == "Monitor" ? .9f : height) * 2.3f, down = -1, deepest = 9, fastest = 0; var at = a1.transform.position;
            // each leg joint's fold, forward positive, from how it stood when it was made: must stay in its limits
            var boxes = kind.body.hitboxes; var low = new float[boxes.Length]; var high = new float[boxes.Length];
            var stood = Instantiate(kind.prefab); var stand = stood.GetComponentsInChildren<Transform>().GroupBy(b => b.name).ToDictionary(g => g.Key, g => g.First()); var mine = a1.GetComponentsInChildren<Transform>().GroupBy(b => b.name).ToDictionary(g => g.Key, g => g.First());
            var rest = new Quaternion[boxes.Length]; var side = new Vector3[boxes.Length]; var above = new string[boxes.Length];
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].bend == Vector2.zero) continue;
                for (var up = stand[boxes[i].bone].parent; above[i] == null; up = up.parent) if (boxes.Any(b => b.bone == up.name)) above[i] = up.name;
                rest[i] = Quaternion.Inverse(stand[above[i]].rotation) * stand[boxes[i].bone].rotation; side[i] = stand[above[i]].InverseTransformDirection(stood.transform.right);
            }
            Destroy(stood);
            float hip = a1.PartBody(0).worldCenterOfMass.y - Ground(a1.PartBody(0).worldCenterOfMass);
            var living = Skin(a1); var worn = a1.GetComponentInChildren<SkinnedMeshRenderer>(); var weights = worn.sharedMesh.isReadable ? worn.sharedMesh.boneWeights : null; var trunk = new[] { "Pelvis", "Spine", "Spine1", "Spine2", "Chest" };
            float belly = height < .3f ? 0 : Enumerable.Range(0, living.Length).Where(i => trunk.Contains(worn.bones[weights[i].boneIndex0].name)).Min(i => living[i].y - Ground(living[i])), highest = 0;
            // how each part pitches (nose up positive) from how it was at death, and when each leg folds farthest: says what a bad fall came from
            var across = a1.transform.right; var was = Enumerable.Range(0, boxes.Length).Select(i => a1.PartBody(i).transform.rotation).ToArray(); var trace = new System.Text.StringBuilder(); var lowAt = new float[boxes.Length]; var highAt = new float[boxes.Length]; var first = new float[boxes.Length];
            float Pitch(int i) { var q = a1.PartBody(i).transform.rotation * Quaternion.Inverse(was[i]); if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w); return -2 * Mathf.Atan2(Vector3.Dot(new Vector3(q.x, q.y, q.z), across), q.w) * Mathf.Rad2Deg; }
            Time.captureDeltaTime = 1 / 20f;                                         // even steps: a slow editor must not blur when it was down
            field.Kill(a1.id); Check(a1.dead && a1.Ragdolled, what + ": goes limp at once");
            var shots = new Queue<float>(new[] { 0, .1f, .2f, .35f, .6f, 1.2f }); float t = 0; int frames = 0;
            for (; t < 14 && !a1.Settled; t += Time.deltaTime)
            {
                if (shots.Count > 0 && t >= shots.Peek()) Picture($"{file}{shots.Dequeue() * 100:000}", a1, near, new Vector3(1, .35f, .5f));
                if (++frames % 2 == 0) { var v = Skin(a1); float top = v.Max(p => p.y - Ground(p)); deepest = Mathf.Min(deepest, v.Min(p => p.y - Ground(p))); float now = a1.PartBody(0).worldCenterOfMass.y - Ground(a1.PartBody(0).worldCenterOfMass); if (down < 0 && now < hip - belly * .6f) down = t; if (t > .3f) highest = Mathf.Max(highest, now); }
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (above[i] == null) continue;
                    var turn = Quaternion.Inverse(mine[above[i]].rotation) * mine[boxes[i].bone].rotation * Quaternion.Inverse(rest[i]); if (turn.w < 0) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
                    float fold = -2 * Mathf.Atan2(Vector3.Dot(new Vector3(turn.x, turn.y, turn.z), side[i]), turn.w) * Mathf.Rad2Deg; float middle = (boxes[i].bend.x + boxes[i].bend.y) / 2; fold = middle + Mathf.DeltaAngle(middle, fold); if (frames <= 1) first[i] = fold; if (fold < low[i]) { low[i] = fold; lowAt[i] = t; } if (fold > high[i]) { high[i] = fold; highAt[i] = t; }
                }
                for (int i = 0; i < kind.body.hitboxes.Length; i++) fastest = Mathf.Max(fastest, a1.PartBody(i).velocity.magnitude);
                if (t < .7f) trace.Append($" | {t:F2}s" + string.Concat(Enumerable.Range(0, boxes.Length).Where(i => !boxes[i].bone.EndsWith(".R") && !boxes[i].bone.EndsWith(".L")).Select(i => $" {boxes[i].bone} {Pitch(i):F0} ({-Vector3.Dot(a1.PartBody(i).angularVelocity, across):F1})")));
                yield return null;
            }
            Time.captureDeltaTime = 0;
            if (moving && name != "Rattlesnake") report.AppendLine("     pitch, degrees (rad/s):" + trace);
            var end = Skin(a1); float lying = end.Max(p => p.y - Ground(p)), sunk = end.Min(p => p.y - Ground(p)); Picture(file + "end", a1, near, new Vector3(1, .6f, .5f));
            report.AppendLine($"     {what}: {tall * 100:F0} cm tall, down after {down:F2} s, still after {t:F1} s, lies {sunk * 100:F0} to {lying * 100:F0} cm, deepest {deepest * 100:F0} cm, fastest part {fastest:F1} m/s, moved {Vector3.Distance(at, a1.Centre):F1} m");
            var skinned = a1.GetComponentInChildren<SkinnedMeshRenderer>(); int deep = Enumerable.Range(0, end.Length).OrderBy(i => end[i].y - Ground(end[i])).First();
            report.AppendLine($"     lowest: {(weights == null ? "?" : skinned.bones[weights[deep].boneIndex0].name)}; hip from {hip * 100:F0} cm, belly {belly * 100:F0} cm, hip at most {highest * 100:F0} cm later; {frames / Mathf.Max(t, .01f):F0} frames/s; folds: " + string.Join(", ", Enumerable.Range(0, boxes.Length).Where(i => above[i] != null).Select(i => $"{boxes[i].bone} {low[i]:F0}..{high[i]:F0} of {boxes[i].bend.x:F0}..{boxes[i].bend.y:F0}")));
            for (int i = 0; i < boxes.Length; i++) if (above[i] != null && (low[i] < boxes[i].bend.x - 20 || high[i] > boxes[i].bend.y + 20)) Check(false, $"{what}: {boxes[i].bone} folds {low[i]:F0} ({lowAt[i]:F2} s)..{high[i]:F0} ({highAt[i]:F2} s), past {boxes[i].bend}, began at {first[i]:F0}");
            Check(a1.Settled, what + ": comes to rest"); Check(sunk > -Mathf.Max(.04f, height * (a1.GetComponentInChildren<AnimalCoat>() ? .1f : .06f)), what + ": lies on the ground, not in it");
            Check(height < .3f || down >= 0 && down < Mathf.Sqrt(2 * belly / 9.81f) + .3f, what + ": drops at once"); field.Remove(a1); yield return null;
        }

        IEnumerator Try(string name, float height, float length)
        {
            var kind = field.species.FirstOrDefault(s => s.displayName == name); Check(kind, name + ": the species loads"); if (!kind) yield break;
            Check(!field.animals.Any(a => a && a.species == kind) && kind.population.count == 0, name + ": none appear by themselves");
            foreach (var other in field.animals.Where(a => a && !a.dead && Vector3.Distance(a.transform.position, me.transform.position) < 80).ToArray()) field.Remove(other);   // no wolves in the way
            var a1 = field.Spawn(kind, Spot(22), 40); var animator = a1.GetComponentInChildren<Animator>(); bool snake = name == "Rattlesnake";
            yield return Keep(a1, AnimalActivity.Idle, 1.2f);

            // ---- as it stands
            var skin = a1.GetComponentInChildren<SkinnedMeshRenderer>(); var v = Skin(a1).Select(a1.transform.InverseTransformPoint).ToArray();
            float tall = v.Max(p => p.y) - v.Min(p => p.y), lengthwise = v.Max(p => p.z) - v.Min(p => p.z); float gap = Gap(a1);
            Check(skin.sharedMaterial.shader.name == "Primal/PS1 Lit" && skin.sharedMaterial.mainTexture && skin.sharedMaterial.mainTexture.filterMode == FilterMode.Point, name + ": PS1 material with its own point-filtered texture");
            Check(Mathf.Abs(tall / height - 1) < .08f && Mathf.Abs(lengthwise / length - 1) < .08f, $"{name}: {tall:F2} m tall and {lengthwise:F2} m long (model {height:F2}, {length:F2})");
            var head = a1.GetComponentsInChildren<Transform>().First(t => t.name == "Head"); var nose = head.GetComponentsInChildren<Transform>().First(t => t.name == "HeadTip");
            Check(a1.transform.InverseTransformPoint(nose.position).z > a1.transform.InverseTransformPoint(head.position).z, name + ": faces forward");
            Check(gap > -.06f && gap < .05f, $"{name}: stands on the ground ({gap * 100:F1} cm)");
            int boxes = a1.GetComponentsInChildren<BodyPartHitbox>().Length; Check(boxes == (kind.body.LocalHits ? kind.body.hitboxes.Length : 0), $"{name}: {boxes} hurtboxes");
            if (kind.body.LocalHits)
            {
                Physics.SyncTransforms(); var chest = a1.PartCollider(1); var side = a1.transform.right; var struck = field.Struck(chest.bounds.center + side, chest.bounds.center - side);
                bool ray = Physics.RaycastAll(chest.bounds.center + side * 2, -side, 4, ~0, QueryTriggerInteraction.Collide).Any(h => h.collider == chest); Check(ray, name + ": a ray from the side meets its trunk");
            }
            float near = Mathf.Max(height, length) * 2.1f; if (snake) near = .9f;
            Picture(name + "_idle", a1, near, new Vector3(1, .45f, .9f)); Picture(name + "_face", a1, near * .75f, new Vector3(.25f, .2f, 1));

            // ---- activities
            me.Teleport(On(a1.transform.position - a1.transform.forward * 40) + Vector3.up * .1f, Quaternion.identity);   // out of its sight and behind, so running does not bring it back to a person
            var from = a1.transform.position; float way = 0; var seen = new List<string>(); float low = 9, high = -9, pace = 0; int frames = 0;
            void Watch() { var s = State(a1); if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s); if (++frames % 4 == 0) { float g = Gap(a1); low = Mathf.Min(low, g); high = Mathf.Max(high, g); } }
            void Travel() { Watch(); way += Vector3.Distance(from, a1.transform.position); from = a1.transform.position; }
            yield return Keep(a1, AnimalActivity.Wander, snake ? 4.5f : 3, Travel);
            pace = animator.speed * kind.animation.walkClipSpeed; Picture(name + "_walk", a1, snake ? 2 : near, new Vector3(1, .5f, .3f));
            Check(way > kind.movement.walkSpeed * 1.5f && Mathf.Abs(pace - a1.motion.speed) < .08f, $"{name}: walks {way:F1} m, clip pace {pace:F2} for {a1.motion.speed:F2} m/s, {string.Join(">", seen)}");
            Check(low > -.12f && high < .12f, $"{name}: keeps to the ground walking ({low * 100:F0} to {high * 100:F0} cm)");
            if (snake) Check(string.Join(">", seen).EndsWith("Uncoil>Walk"), "Rattlesnake: uncoils, then slithers");
            way = 0; low = 9; high = -9; from = a1.transform.position;
            yield return Keep(a1, AnimalActivity.Flee, 1.6f, Travel); pace = animator.speed * kind.animation.runClipSpeed; Picture(name + "_run", a1, snake ? 2 : near, new Vector3(1, .3f, .3f));
            Check(a1.motion.run && way > kind.movement.runSpeed * .7f && Mathf.Abs(pace - a1.motion.speed) < .1f, $"{name}: runs {way:F1} m in 1.6 s, clip pace {pace:F2} for {a1.motion.speed:F2} m/s");
            Check(low > -.2f && high < .3f, $"{name}: keeps to the ground running ({low * 100:F0} to {high * 100:F0} cm)");
            seen.Clear(); yield return Keep(a1, AnimalActivity.Idle, snake ? 6 : 1, Watch);
            Check(State(a1) == (snake ? "Idle" : "Locomotion"), $"{name}: comes to rest, {string.Join(">", seen)}");
            if (snake) { Check(string.Join(">", seen).Contains("Coil>Idle"), "Rattlesnake: coils up again"); Picture("Rattlesnake_recoiled", a1, near, new Vector3(1, .45f, .9f)); }
            if (animator.parameters.Any(p => p.name == "Grazing")) { yield return Keep(a1, AnimalActivity.Eat, 1.2f); Check(State(a1) == "Eat", name + ": feeds"); Picture(name + "_eat", a1, near, new Vector3(1, .3f, .4f)); }
            if (kind.behaviour.aggroRadius <= 0)                             // shy: it watches from outside its flight distance, and bolts from inside
            {
                a1.brain.ResetEncounter(); me.Teleport(On(a1.transform.position + a1.transform.forward * kind.behaviour.still * 1.35f) + Vector3.up * .1f, Quaternion.identity);
                yield return new WaitForSeconds(1.3f); Check(State(a1) == "Alert", $"{name}: watches someone {kind.behaviour.still * 1.35f:F0} m off ({a1.brain.Activity}, {State(a1)})"); Picture(name + "_alert", a1, near, new Vector3(.8f, .35f, 1));
                me.Teleport(On(a1.transform.position + a1.transform.forward * kind.behaviour.still * .6f) + Vector3.up * .1f, Quaternion.identity); yield return new WaitForSeconds(.4f);
                Check(a1.brain.Activity == AnimalActivity.Flee, name + ": bolts from someone nearer"); yield return new WaitForSeconds(2);
                me.Teleport(On(a1.transform.position - a1.transform.forward * 24) + Vector3.up * .1f, Quaternion.identity);
            }

            // ---- a person beside it
            if (kind.behaviour.aggroRadius > 0)
            {
                float warned = snake ? 3.5f : Mathf.Min(3.5f, kind.behaviour.aggroRadius * .7f), reach = snake ? .55f : kind.behaviour.biteReach * .85f; health.ResetHealth(); a1.brain.ResetEncounter();
                me.Teleport(On(a1.transform.position + a1.transform.forward * warned) + Vector3.up * .1f, Quaternion.identity); yield return new WaitForSeconds(1.2f);
                Check(a1.brain.Activity == AnimalActivity.Alert && State(a1) == "Alert", $"{name}: warns someone {warned:F1} m off ({a1.brain.Activity}, {State(a1)})"); Picture(name + "_alert", a1, near, new Vector3(1, .35f, .6f));
                float whole = Hurts(); me.Teleport(On(a1.transform.position + a1.transform.forward * reach) + Vector3.up * .05f, Quaternion.identity);
                yield return new WaitForSeconds(.4f); if (!snake) { Check(a1.brain.Activity != AnimalActivity.Attack, name + ": does not bite unprovoked"); a1.brain.Hurt(a1.transform.position, me.transform.position); }
                seen.Clear(); bool pictured = false;
                for (float t = 0; t < 3.5f && !(Hurts() < whole && State(a1) != "Attack"); t += Time.deltaTime)
                { Watch(); if (!pictured && State(a1) == "Attack" && animator.GetCurrentAnimatorStateInfo(0).IsName("Attack") && animator.GetCurrentAnimatorStateInfo(0).normalizedTime > .47f) { pictured = true; Picture(name + "_bite", a1, snake ? 1.1f : near, new Vector3(1, .3f, .5f)); } yield return null; }
                Check(Hurts() < whole && seen.Contains("Attack"), $"{name}: bites ({whole:F0} to {Hurts():F0}), {string.Join(">", seen)}");
                me.Teleport(On(a1.transform.position - a1.transform.forward * 22) + Vector3.up * .1f, Quaternion.identity); seen.Clear();
                for (float t = 0; t < (snake ? 14 : 9); t += Time.deltaTime) { Watch(); yield return null; }
                Check(State(a1) != "Attack" && !a1.brain.Engaged, $"{name}: leaves it at that, {string.Join(">", seen)}");
                if (snake) yield return Keep(a1, AnimalActivity.Idle, 3.6f);
            }
            // ---- hurt, then killed
            float was = Enumerable.Range(0, a1.anatomy.Count).Sum(a1.anatomy.Normalized); seen.Clear();
            field.Strike(a1.id, ItemId.StoneAxe, kind.animation.hitClipDamage + 1); for (float t = 0; t < .35f; t += Time.deltaTime) { Watch(); yield return null; }
            Check(!a1.dead && Enumerable.Range(0, a1.anatomy.Count).Sum(a1.anatomy.Normalized) < was && seen.Contains("Hit"), $"{name}: a blow hurts it and shows, {string.Join(">", seen)}");
            if (snake)
            {
                // stretched out, it flinches and strikes as it lies; half uncoiled it does what is nearer
                foreach (var (what, slither, flinch) in new[] { ("slithering", 4.5f, "HitStretched"), ("starting to uncoil", .7f, "Hit"), ("nearly uncoiled", 2f, "HitStretched") })
                {
                    var c = field.Spawn(kind, On(a1.transform.position + a1.transform.right * 3), 0); seen.Clear(); yield return Keep(c, AnimalActivity.Wander, slither); string before = State(c);
                    field.Strike(c.id, ItemId.StoneAxe, kind.animation.hitClipDamage + 1); bool shot = false;
                    for (float t = 0; t < 4; t += Time.deltaTime) { var s = State(c); if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s); if (!shot && t > .15f) { shot = true; Picture("Rattlesnake_hurt_" + what.Replace(' ', '_'), c, 1.6f, new Vector3(1, .6f, .3f)); } yield return null; }
                    Check(seen.Contains(flinch) && !seen.Contains(flinch == "Hit" ? "HitStretched" : "Hit"), $"Rattlesnake: hurt while {what}, {before}: {string.Join(">", seen)}"); field.Remove(c); yield return null;
                }
                {
                    var c = field.Spawn(kind, On(a1.transform.position + a1.transform.right * 3), 0); seen.Clear(); yield return Keep(c, AnimalActivity.Wander, 4.5f); c.brain.ResetEncounter();
                    float whole = Hurts(), last = whole; var losses = new List<string>(); me.Teleport(On(c.transform.position + c.transform.forward * .5f) + Vector3.up * .05f, Quaternion.identity); int shots = 0; var wire = c.GetComponentInChildren<Animator>();
                    for (float t = 0; t < 7; t += Time.deltaTime)
                    {
                        var s = State(c); if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s); var now = wire.GetCurrentAnimatorStateInfo(0); if (Hurts() < last - 1) { losses.Add($"{last - Hurts():F0} at {t:F1} s"); } last = Hurts();
                        if (shots < 3 && now.IsName("AttackStretched") && now.normalizedTime > .2f + shots * .28f) Picture("Rattlesnake_strike_stretched_" + shots++, c, 1.6f, new Vector3(1, .5f, .3f));
                        if (seen.Contains("AttackStretched") && s != "AttackStretched" && t < 6) { t = 6; me.Teleport(On(c.transform.position - c.transform.forward * 22) + Vector3.up * .1f, Quaternion.identity); }
                        yield return null;
                    }
                    Check(seen.Contains("AttackStretched") && Hurts() < whole, $"Rattlesnake: strikes stretched out ({whole:F0} to {Hurts():F0}: {string.Join(", ", losses)}), {string.Join(">", seen)}"); field.Remove(c); yield return null;
                }
                var b = field.Spawn(kind, Spot(20), 0); yield return Keep(b, AnimalActivity.Wander, 4); field.Kill(b.id); yield return new WaitForSeconds(2); Check(b.Ragdolled, "Rattlesnake: goes limp when killed on the move"); Picture("Rattlesnake_dead_stretched", b, 2, new Vector3(1, .6f, .3f));
                yield return Keep(a1, AnimalActivity.Idle, 3.6f);
            }
            field.Kill(a1.id); Check(a1.dead && a1.Ragdolled, name + ": dies and goes limp at once");
            yield return new WaitForSeconds(4); gap = Gap(a1); var final = Skin(a1); float lying = final.Max(p => p.y - Ground(p));
            // a low animal is hardly lower dead than alive: its trunk must be down on the ground instead
            bool slumped = a1.Ragdolled && a1.PartBody(0).worldCenterOfMass.y - Ground(a1.PartBody(0).worldCenterOfMass) < kind.body.hitboxes[0].radius * 1.35f;
            Check(a1.Ragdolled == kind.body.ragdoll && gap > -.15f && gap < .1f && (lying < Mathf.Max(.2f, height * .75f) || slumped), $"{name}: lies on the ground ({gap * 100:F0} to {lying * 100:F0} cm{(a1.Ragdolled ? ", ragdoll" : "")})");
            Check(a1.corpse != null, name + ": can be butchered"); Picture(name + "_dead", a1, near, new Vector3(1, .8f, .3f));
            field.Remove(a1); yield return null;
        }

        float Hurts() { float sum = 0; foreach (BodyPart p in Enum.GetValues(typeof(BodyPart))) sum += health.GetNormalized(p) * 100; return sum; }
    }
}
#endif

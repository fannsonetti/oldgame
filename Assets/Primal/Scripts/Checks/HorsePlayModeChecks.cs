#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Play the Game scene, then run PRIMAL/Check Horse (or Stag, or Doe: the animals with a health pool per leg): herds
    /// appearing where they live, the horse's four coats, the stag's antlers, hooves on the ground, gaits
    /// keeping pace, fear of people and wolves, a health pool per leg, limping, going down on two bad legs, network and save,
    /// the ragdoll, then hauling, skinning and butchering. Results and pictures go to Temp/PrimalValidation/<animal>.
    /// The world file is never written: saving stays off until play stops.
    /// </summary>
    public sealed class HorsePlayModeChecks : MonoBehaviour
    {
        static string who = "Horse";
        static string Folder => "Temp/PrimalValidation/" + who;
        readonly List<string> results = new List<string>();
        GameplaySession session; FoodWorld food; BuildingWorld builds; Camera shot; int exceptions; string firstException;

        [UnityEditor.MenuItem("PRIMAL/Check Horse (Play Mode)")]
        static void Run() => Run("Horse");
        [UnityEditor.MenuItem("PRIMAL/Check Stag (Play Mode)")]
        static void RunStag() => Run("Stag");
        [UnityEditor.MenuItem("PRIMAL/Check Doe (Play Mode)")]
        static void RunDoe() => Run("Doe");
        static void Run(string animal) { if (!Application.isPlaying) return; who = animal; new GameObject("Animal checks").AddComponent<HorsePlayModeChecks>(); }

        void OnEnable() => Application.logMessageReceived += Logged;
        void OnDisable() => Application.logMessageReceived -= Logged;
        void Logged(string text, string trace, LogType type)
        {
            if (type != LogType.Exception && !(type == LogType.Error && !text.StartsWith("[Animal checks]"))) return;
            exceptions++; if (firstException == null) firstException = text + "\n" + trace;
        }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Animal checks] " + who + ": " + message);
        }

        void Picture(string name, Vector3 target, float distance, Vector3 from)
        {
            if (!shot) { shot = new GameObject("Check camera").AddComponent<Camera>(); shot.enabled = false; shot.fieldOfView = 45; shot.nearClipPlane = .02f; }
            shot.transform.position = target + from.normalized * distance; shot.transform.LookAt(target);
            var rt = RenderTexture.GetTemporary(960, 640, 24); shot.targetTexture = rt; shot.Render();
            var old = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(960, 640, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); t.Apply();
            File.WriteAllBytes(Folder + "/" + name + ".png", t.EncodeToPNG());
            RenderTexture.active = old; shot.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Destroy(t);
        }

        Vector3 Ground(Vector3 p) { p.y = session.environment.GroundHeight(p.x, p.z); return p; }
        BuildingPiece Build(string id, Vector3 at)
        {
            at = Ground(at); var before = new HashSet<uint>(builds.pieces.Keys);
            builds.Execute(new BuildOp { kind = BuildOpKind.Place, def = id, position = at, rotation = Quaternion.identity, amount = 1 }, at);
            return builds.pieces.Values.FirstOrDefault(p => !before.Contains(p.Id));
        }
        List<ItemStack> Do(FoodOpKind kind, uint id, int part = 0, float amount = 0) =>
            food.Execute(new FoodOp { kind = kind, id = id, part = part, amount = amount }, food.Where(food.records[id]));
        FoodRecord Put(FoodData data, BuildingPiece station)
        {
            var before = new HashSet<uint>(food.records.Keys);
            var back = food.Execute(new FoodOp { kind = FoodOpKind.Place, food = data, station = station.Id, position = station.transform.position }, station.transform.position);
            return back.Count > 0 ? null : food.records.Values.FirstOrDefault(r => !before.Contains(r.id));
        }
        IEnumerator Settle(FoodRecord r) { for (float t = 0; t < 14 && !r.settled; t += Time.deltaTime) yield return null; }

        /// <summary>Lowest skin point above the ground right under it.</summary>
        float Lowest(Animal a)
        {
            var r = a.GetComponentInChildren<SkinnedMeshRenderer>(); var baked = new Mesh(); r.BakeMesh(baked, true);
            float low = baked.vertices.Select(v => r.transform.TransformPoint(v)).Min(p => p.y - session.environment.GroundHeight(p.x, p.z));
            Destroy(baked); return low;
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder); foreach (var f in Directory.GetFiles(Folder)) File.Delete(f);
            session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            SaveSystem.Current = null;   // nothing from here reaches the world file, and it stays so until play stops
            var player = session.Players[0]; var pack = player.GetComponent<Inventory>(); var butcher = player.GetComponent<PlayerButcher>();
            food = session.Food; builds = session.Buildings; var wildlife = session.Animals;
            var kind = wildlife.Species(who); var wolfKind = wildlife.Species("Wolf");
            Check(kind && wildlife.species.Select(s => s.networkId).Distinct().Count() == wildlife.species.Length, "It is a species with its own network id");
            if (!kind) yield break;

            // ---------------------------------------------------------- the world's own herds
            for (float t = 0; t < 10 && wildlife.animals.Count(a => a && a.species == kind) < kind.population.count; t += Time.deltaTime) yield return null;
            var wild = wildlife.animals.Where(a => a && a.species == kind).ToArray();
            var places = wild.Select(a => Biomes.At(Terrain.activeTerrain, a.home).name).Distinct().ToArray();
            Check(wild.Length >= kind.population.count, $"They appear by themselves ({wild.Length} of {kind.population.count}, saved ones included)");
            Check(wild.Length > 0 && places.All(p => kind.population.ForBiome(p).weight > 0), "They live where they belong: " + string.Join(", ", places));
            if (wild.Length > 0) Picture("0_wild", wild[0].transform.position + Vector3.up, 9, new Vector3(1, .4f, -1));

            wildlife.populate = false;
            foreach (var a in wildlife.animals.ToArray()) wildlife.Remove(a);
            Array.Clear(pack.slots, 0, pack.slots.Length); pack.Touch();
            var hud = FindObjectOfType<GameplayHud>(); if (hud) hud.EmptyHands(false);
            yield return new WaitForSeconds(.5f);
            var home = player.transform.position;
            void Away() => player.Teleport(Ground(home + new Vector3(-90, 0, 0)) + Vector3.up * .3f, Quaternion.identity);
            Animal Place(Vector3 offset, float yaw = 0)
            {
                var made = wildlife.Spawn(kind, Ground(home + offset), yaw);
                made.brain.Activity = AnimalActivity.Idle; made.brain.Timer = 60; return made;
            }

            // ---------------------------------------------------------- coats, standing
            Away();
            var row = new List<Animal>(); for (int i = 0; i < 4; i++) row.Add(Place(new Vector3(i * 2.2f, 0, 8)));
            yield return new WaitForSeconds(1.5f);
            if (row[0].GetComponent<HorseCoat>()) Check(row.Select(a => a.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial.name).Distinct().Count() == 4, "Four horses in a row wear the four coats");
            if (kind.carcass.antlers > 0) Check(row[0].GetComponentsInChildren<MeshRenderer>().Count(r => r.name.StartsWith("Antler") && r.sharedMaterial && r.sharedMaterial.mainTexture) == kind.carcass.antlers, "It wears its antlers");
            var heads = row.All(a => a.transform.InverseTransformPoint(a.GetComponentsInChildren<Transform>().First(t => t.name == "Head").position).z > .5f);
            Check(heads, "They face forward");
            Check(row[0].GetComponentsInChildren<BodyPartHitbox>().Length == kind.body.hitboxes.Length, $"Every hurtbox is on ({kind.body.hitboxes.Length})");
            float low = row.Min(Lowest), high = row.Max(Lowest);
            Check(low > -.12f && high < .08f, $"They stand on the ground (lowest skin {low:F3} .. {high:F3} m)");
            Picture("1_coats", Ground(home + new Vector3(3.3f, 0, 8)) + Vector3.up * .9f, 8, new Vector3(.5f, .3f, 1));
            foreach (var a in row.Skip(1)) wildlife.Remove(a);
            var horse = row[0]; var animator = horse.GetComponentInChildren<Animator>();

            // ---------------------------------------------------------- gaits
            horse.brain.Activity = AnimalActivity.Wander; horse.brain.Timer = 30; var from = horse.transform.position;
            yield return new WaitForSeconds(3);
            float walked = Vector3.Distance(from, horse.transform.position);
            float hooves = animator.speed * kind.animation.GroundSpeed(horse.motion.run, animator.GetFloat("Injury"));
            Check(walked > kind.movement.walkSpeed * 1.5f && walked < kind.movement.walkSpeed * 3.6f, $"It walks ({walked:F1} m in 3 s)");
            Check(Mathf.Abs(hooves - horse.motion.speed) < .15f, $"Walking hooves keep pace ({hooves:F2} of {horse.motion.speed:F2} m/s)");
            Picture("2_walk", horse.transform.position + Vector3.up * .9f, 4.5f, horse.transform.right + Vector3.up * .1f);
            foreach (var (activity, state) in new[] { (AnimalActivity.Eat, "Eat"), (AnimalActivity.Rest, "Rest") })
            {
                horse.brain.Activity = activity; horse.brain.Timer = 30; bool reached = false;
                for (float t = 0; t < 6 && !reached; t += Time.deltaTime) { if (horse.brain.Activity != activity) { horse.brain.Activity = activity; horse.brain.Timer = 30; } reached = animator.GetCurrentAnimatorStateInfo(0).IsName(state); yield return null; }
                yield return new WaitForSeconds(.6f);
                Check(reached, $"The {state} clip plays");
                Picture("3_" + state.ToLowerInvariant(), horse.transform.position + Vector3.up * .7f, 4.5f, horse.transform.right + Vector3.up * .15f);
            }
            wildlife.Remove(horse);

            // ---------------------------------------------------------- fear
            var shy = Place(new Vector3(0, 0, 25)); yield return new WaitForSeconds(.5f);
            player.Teleport(Ground(shy.transform.position + shy.transform.forward * (kind.behaviour.still + 2.5f)) + Vector3.up * .3f, Quaternion.identity);
            var ears = shy.GetComponentInChildren<Animator>(); bool watchful = false;
            for (float t = 0; t < 4 && !watchful; t += Time.deltaTime) { watchful = ears.GetCurrentAnimatorStateInfo(0).IsName("Alert"); yield return null; }
            Check(watchful, $"A person standing farther off makes it watchful ({shy.brain.Activity})");
            Picture("3_alert", shy.transform.position + Vector3.up * .9f, 4.5f, shy.transform.right + Vector3.up * .15f);
            player.Teleport(Ground(shy.transform.position + shy.transform.right * 4) + Vector3.up * .3f, Quaternion.identity);
            bool fled = false; for (float t = 0; t < 3 && !fled; t += Time.deltaTime) { fled = shy.brain.Activity == AnimalActivity.Flee; yield return null; }
            Check(fled, $"A person four metres away sends it running ({shy.brain.Activity})");
            float top = 0; from = shy.transform.position;
            for (float t = 0; t < 2; t += Time.deltaTime) { if (shy.motion.speed > top) top = shy.motion.speed; yield return null; }
            var gait = shy.GetComponentInChildren<Animator>(); hooves = gait.speed * kind.animation.GroundSpeed(shy.motion.run, gait.GetFloat("Injury"));
            Check(top > kind.movement.runSpeed * .6f, $"It gallops (top {top:F1} m/s, {Vector3.Distance(from, shy.transform.position):F1} m in 2 s)");
            Check(Mathf.Abs(hooves - shy.motion.speed) < .6f, $"Galloping hooves keep pace ({hooves:F2} of {shy.motion.speed:F2} m/s)");
            Picture("4_gallop", shy.transform.position + Vector3.up * .9f, 5, shy.transform.right + Vector3.up * .1f);
            wildlife.Remove(shy); Away();
            var prey = Place(new Vector3(0, 0, 10)); yield return new WaitForSeconds(.5f);
            var wolf = wildlife.Spawn(wolfKind, Ground(prey.transform.position + new Vector3(6, 0, 0)), -90);
            fled = false; for (float t = 0; t < 3 && !fled; t += Time.deltaTime) { fled = prey.brain.Activity == AnimalActivity.Flee; yield return null; }
            Check(fled, $"It runs from a wolf ({prey.brain.Activity})");
            wildlife.Remove(wolf); wildlife.Remove(prey);

            // ---------------------------------------------------------- a pool per leg
            var hurt = Place(new Vector3(0, 0, 8)); yield return new WaitForSeconds(.5f);
            string[] bones = { "Forearm.L", "Forearm.R", "Shin.L", "Shin.R" }; string[] legs = { "ForelegL", "ForelegR", "HindLegL", "HindLegR" };
            int Box(string bone) => Array.FindIndex(kind.body.hitboxes, h => h.bone == bone);
            void Hit(Animal a, string bone, ItemId weapon, float damage)
            {
                var c = a.PartCollider(Box(bone)); wildlife.Strike(c.GetComponent<BodyPartHitbox>(), weapon, damage, c.bounds.center, false, a.transform.right * 4);
            }
            for (int i = 0; i < 4; i++)
            {
                var was = Enumerable.Range(0, hurt.anatomy.Count).Select(k => hurt.anatomy[k].health).ToArray();
                Hit(hurt, bones[i], ItemId.StoneAxe, 12);
                var fell = Enumerable.Range(0, hurt.anatomy.Count).Where(k => hurt.anatomy[k].health < was[k] - .01f).Select(k => hurt.anatomy.Region(k).name).ToArray();
                Check(fell.Length == 1 && fell[0] == legs[i], $"A blow to {bones[i]} hurts only {legs[i]} ({string.Join(", ", fell)})");
            }
            wildlife.Remove(hurt); hurt = Place(new Vector3(0, 0, 8)); animator = hurt.GetComponentInChildren<Animator>(); yield return new WaitForSeconds(.5f);
            for (int i = 0; i < 12 && hurt.anatomy.Normalized(3) > 0; i++) Hit(hurt, "Forearm.L", ItemId.StoneMaul, 40);
            Check(!hurt.dead && hurt.anatomy.Stage != MobilityStage.Downed && hurt.anatomy.Stage != MobilityStage.Healthy, $"It stands on three legs ({hurt.anatomy})");
            Away(); yield return new WaitForSeconds(1);
            hurt.brain.Flee(hurt.transform.position, hurt.transform.position - hurt.transform.forward * 4); hurt.brain.Timer = 20;
            yield return new WaitForSeconds(1); from = hurt.transform.position; yield return new WaitForSeconds(2);
            float limp = Vector3.Distance(from, hurt.transform.position);
            hooves = animator.speed * kind.animation.GroundSpeed(hurt.motion.run, animator.GetFloat("Injury"));
            Check(limp > .2f && limp < 4 && animator.GetFloat("Injury") > .8f, $"It limps away ({limp:F1} m in 2 s, injury blend {animator.GetFloat("Injury"):F2})");
            Check(Mathf.Abs(hooves - hurt.motion.speed) < .3f, $"Limping hooves keep pace ({hooves:F2} of {hurt.motion.speed:F2} m/s)");
            Picture("5_limp", hurt.transform.position + Vector3.up * .9f, 4.5f, hurt.transform.right + Vector3.up * .1f);
            for (int i = 0; i < 12 && hurt.anatomy.Normalized(5) > 0; i++) Hit(hurt, "Shin.L", ItemId.StoneMaul, 40);
            yield return new WaitForSeconds(4);
            Check(!hurt.dead && hurt.anatomy.Stage == MobilityStage.Downed && animator.GetBool("Downed"), $"Two ruined legs bring it down alive ({hurt.anatomy.Stage})");
            Picture("6_downed", hurt.transform.position + Vector3.up * .5f, 4.5f, hurt.transform.right + Vector3.up * .4f);

            // ---------------------------------------------------------- network and save
            using (var stream = new MemoryStream())
            {
                wildlife.Write(new BinaryWriter(stream));
                var guest = new GameObject("Guest animals").AddComponent<AnimalField>(); guest.authority = false; guest.Begin(session, session.GetComponentInChildren<ResourceField>() ?? FindObjectOfType<ResourceField>());
                stream.Position = 0; guest.Read(new BinaryReader(stream)); yield return null;
                var copy = guest.Find(hurt.id);
                Check(copy && copy.species == kind && copy.motion.downed, "A guest sees the same animal, down");
                Check(copy && copy.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial == hurt.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial, "A guest sees the same coat");
                guest.populate = false; foreach (var x in guest.animals.ToArray()) guest.Remove(x); Destroy(guest.gameObject);
            }
            var rec = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { animals = wildlife.Capture() })).animals.FirstOrDefault(r => r.id == hurt.id);
            Check(rec != null && rec.species == who && rec.regions.Length == kind.anatomy.regions.Length, "A living one is saved with every pool");
            wildlife.Remove(hurt);

            // ---------------------------------------------------------- death at a gallop
            var runner = Place(new Vector3(0, 0, 10)); yield return new WaitForSeconds(.4f);
            runner.brain.Flee(runner.transform.position, runner.transform.position - Vector3.forward * 5); runner.brain.Timer = 30;
            yield return new WaitForSeconds(1.2f);
            var fall = runner.transform.position; wildlife.Kill(runner.id); yield return new WaitForSeconds(kind.body.ragdollAfter * .9f);
            Picture("7_death", runner.Centre + Vector3.up * .5f, 5, runner.transform.right + Vector3.up * .3f);
            yield return new WaitForSeconds(.3f); Check(runner.dead && runner.Ragdolled, "It goes limp mid-fall");
            for (float t = 0; t < 14 && !runner.Settled; t += Time.deltaTime) yield return null;
            float height = runner.Centre.y - session.environment.GroundHeight(runner.Centre.x, runner.Centre.z);
            var limbs = Enumerable.Range(0, kind.body.hitboxes.Length).Select(i => runner.PartBody(i).worldCenterOfMass).Max(p => Vector3.Distance(p, runner.Centre));
            Check(runner.Settled && height > .05f && height < .9f && limbs < 2.6f, $"The body settles whole on the ground (trunk {height:F2} m up, farthest part {limbs:F1} m, slid {Vector3.Distance(fall, runner.Centre):F1} m)");
            Picture("8_dead", runner.Centre + Vector3.up * .3f, 4.5f, new Vector3(1, .8f, -1));

            // ---------------------------------------------------------- haul, skin, butcher
            var corpse = food.CorpseOf(runner.id); var got = corpse == null ? new List<ItemStack>() : Do(FoodOpKind.Take, corpse.id);
            Check(got.Count == 1 && got[0].item == ItemId.Carcass, "Its body can be taken"); if (got.Count != 1) { Finish(); yield break; }
            player.Teleport(Ground(home) + Vector3.up * .3f, Quaternion.identity);
            butcher.Receive(got[0]); yield return new WaitForSeconds(.5f);
            Check(pack.CarryingCarcass, "It is carried on the shoulder");
            Picture("9_carried", player.transform.position + Vector3.up * 1.1f, 4, -player.transform.forward + player.transform.right * .9f + Vector3.up * .2f);
            var data = pack.Carcass ?? got[0].food; pack.ReleaseCarcass();
            var spot = home + new Vector3(0, 0, 7); 
            var researched = BuildingDefinition.Researched; BuildingDefinition.Researched = null;   // everything known while these two go up
            BuildingPiece frame = null, table = null;
            for (int i = 0; i < 24 && !table; i++)   // trees and slopes refuse some spots
            {
                var at = home + Quaternion.Euler(0, i * 45, 0) * new Vector3(0, 0, 7 + i / 8 * 5);
                player.Teleport(Ground(at + new Vector3(0, 0, -3)) + Vector3.up * .3f, Quaternion.identity);
                if (!frame) { frame = Build("skinning_frame", at); if (frame) spot = at; } else table = Build("butchering_table", at);
            }
            BuildingDefinition.Researched = researched;
            Check(frame && table, "A skinning frame and a butchering table can be built"); if (!frame || !table) { Finish(); yield break; }
            player.Teleport(Ground(spot + new Vector3(0, 0, -3)) + Vector3.up * .3f, Quaternion.identity);
            var hung = Put(data, frame); Check(hung != null, "It hangs on the skinning frame"); if (hung == null) { Finish(); yield break; }
            yield return Settle(hung); var b = food.Body(hung.id).Bounds;
            Check(hung.settled && b.min.y - session.environment.GroundHeight(b.center.x, b.center.z) > -.15f, $"Hung, it stays out of the ground (lowest {b.min.y - session.environment.GroundHeight(b.center.x, b.center.z):F2} m)");
            Picture("10_hung", b.center, 4.5f, new Vector3(1, .15f, .3f));
            var skins = new List<ItemStack>(); for (int i = 0; i < 4 && !hung.food.skinned; i++) skins.AddRange(Do(FoodOpKind.Skin, hung.id, 0, .34f));
            Check(hung.food.skinned && skins.Any(s => s.item == ItemId.Pelt) && ItemIcons.Get(skins.First(s => s.item == ItemId.Pelt)), "Skinning gives the hide, with an icon");
            Check(skins.Where(s => s.item == ItemId.Antler).Sum(s => s.count) == kind.carcass.antlers && ItemIcons.Get(ItemId.Antler), $"Its antlers come off with the hide ({kind.carcass.antlers})");
            yield return new WaitForSeconds(.4f); Picture("11_skinned", food.Body(hung.id).Bounds.center, 4.5f, new Vector3(1, .15f, .3f));
            var onTable = Put(Do(FoodOpKind.Take, hung.id)[0].food, table); Check(onTable != null, "It can be put on the butchering table"); if (onTable == null) { Finish(); yield break; }
            yield return Settle(onTable); float lies = food.Body(onTable.id).Bounds.center.y - table.transform.position.y;
            Check(lies > .6f, $"It stays on the table (middle {lies:F2} m up)"); Picture("12_table", food.Body(onTable.id).Bounds.center, 4.5f, new Vector3(.5f, .6f, -1));
            float before = onTable.food.TotalMeat; var cuts = new List<ItemStack>(); var parts = kind.carcass.parts;
            for (int round = 0; round < 10 && food.records.ContainsKey(onTable.id); round++)
                for (int p = 0; p < parts.Length; p++)
                    if (food.records.ContainsKey(onTable.id) && !onTable.food.Removed(p) && !onTable.food.Holds(p)) cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, p));
            float meat = cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Chunk && s.food.cut != FoodData.Organs).Sum(s => s.food.TotalMeat);
            Check(!food.records.ContainsKey(onTable.id) && Mathf.Abs(meat - before) < .01f, $"Butchering gives all the meat as cuts ({meat:F1} of {before:F1} kg)");
            Check(cuts.Where(s => s.item == ItemId.RawMeat).All(s => FoodData.Checked(s.food.Copy()) != null && ItemIcons.Get(s)), "Every cut saves and has an icon: " + string.Join(", ", cuts.Where(s => s.item == ItemId.RawMeat).Select(s => s.food.Name).Distinct()));
            Finish();
        }

        void Finish()
        {
            Check(exceptions == 0, $"No errors while checking ({exceptions})" + (firstException == null ? "" : ": " + firstException));
            session.Animals.populate = false;
            if (shot) Destroy(shot.gameObject);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }
    }
}
#endif

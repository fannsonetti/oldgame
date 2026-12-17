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
    /// Play the Game scene, then run PRIMAL/Check Chickens: hens and roosters, grassland-only flocks, fleeing people and
    /// hunters, the kill, the pack, plucking, skinning, butchering and the spit. Results and pictures go to
    /// Temp/PrimalValidation/Chicken. The world file is never written; everything made is removed.
    /// </summary>
    public sealed class ChickenPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Chicken";
        readonly List<string> results = new List<string>();
        GameplaySession session; FoodWorld food; BuildingWorld builds; Camera shot;

        [UnityEditor.MenuItem("PRIMAL/Check Chickens (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Chicken checks").AddComponent<ChickenPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Chicken checks] " + message);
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

        BuildingPiece Build(string id, Vector3 at)
        {
            at.y = session.environment.GroundHeight(at.x, at.z);
            var before = new HashSet<uint>(builds.pieces.Keys);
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
        Vector3 Ground(Vector3 p) { p.y = session.environment.GroundHeight(p.x, p.z); return p; }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder);
            session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            var player = session.Players[0]; CookingPlayModeChecks.Teach(player); var pack = player.GetComponent<Inventory>(); var butcher = player.GetComponent<PlayerButcher>();
            food = session.Food; builds = session.Buildings; var wildlife = session.Animals;
            var savedSlots = (ItemStack[])pack.slots.Clone();
            var savedWorld = SaveSystem.Current; SaveSystem.Current = null;   // nothing from here reaches the world file
            wildlife.populate = false;
            foreach (var a in wildlife.animals.ToArray()) wildlife.Remove(a);
            Array.Clear(pack.slots, 0, pack.slots.Length); pack.Touch();
            yield return new WaitForSeconds(.5f);
            var home = player.transform.position;
            var kind = wildlife.Species("Chicken");
            Check(kind && kind.networkId == 2 && wildlife.species.Count(s => s.networkId == 2) == 1, "The chicken is a species of its own (network id 2)");
            var rules = kind.population;
            Check(rules.ForBiome("Grassland").weight > .9f && rules.ForBiome("Forest").weight == 0 && rules.ForBiome("Grassland").packMin >= 3, "Flocks of three or more, in grassland only");

            // ---------------------------------------------------------- the flock
            var birds = new List<Animal>();
            for (int i = 0; i < 4; i++) birds.Add(wildlife.Spawn(kind, Ground(home + new Vector3(4 + i * .5f, 0, 6 + (i % 2) * .6f)), i * 70));
            player.Teleport(home + new Vector3(-30, 0, 0), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            var looks = birds.Select(b => b.GetComponent<ChickenLook>()).ToArray();
            int roosters = looks.Count(l => l.rooster.enabled && !l.hen.enabled), hens = looks.Count(l => l.hen.enabled && !l.rooster.enabled);
            Check(roosters == 1 && hens == 3, $"One bird in four is a rooster ({roosters} roosters, {hens} hens)");
            float lowest = birds.Min(b => b.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).Min(r => r.bounds.min.y) - session.environment.GroundHeight(b.transform.position.x, b.transform.position.z));
            Check(Mathf.Abs(lowest) < .06f, $"They stand on the ground ({lowest:F3} m)");
            var middle = birds.Aggregate(Vector3.zero, (s, b) => s + b.transform.position) / birds.Count;
            Picture("1_flock", middle + Vector3.up * .25f, 3.2f, new Vector3(.6f, .35f, -1));
            Picture("1b_flock_close", birds[1].transform.position + Vector3.up * .25f, 1.1f, new Vector3(1, .2f, -.3f));

            // ---------------------------------------------------------- fleeing people and hunters
            player.Teleport(birds[0].transform.position + new Vector3(-1.5f, .3f, 0), Quaternion.identity);
            yield return new WaitForSeconds(.6f);
            Check(birds[0].brain.Activity != AnimalActivity.Flee, $"A nearby person leaves a chicken calm ({birds[0].brain.Activity})");
            player.Teleport(home + new Vector3(-40, 0, 0), Quaternion.identity);
            yield return new WaitForSeconds(4);
            var wolf = wildlife.Spawn(wildlife.Species("Wolf"), Ground(birds[2].transform.position + new Vector3(2.5f, 0, 0)), -90);
            yield return new WaitForSeconds(.6f);
            Check(birds[2].brain.Activity == AnimalActivity.Flee, $"A wolf close by sends a chicken running ({birds[2].brain.Activity})");
            Check(wolf.brain.Activity != AnimalActivity.Flee, "The wolf itself is not frightened of hunters");
            wildlife.Remove(wolf);
            foreach (var b in birds.Skip(1)) wildlife.Remove(b);

            // ---------------------------------------------------------- the kill and the pack
            var bird = birds[0]; bird.transform.position = Ground(home + new Vector3(3, 0, 3)); bird.brain.Activity = AnimalActivity.Idle;
            player.Teleport(home + new Vector3(0, .3f, 0), Quaternion.identity);
            yield return null;
            wildlife.Strike(bird.id, ItemId.Club, 100, Vector3.right * 1.5f);
            var corpse = food.CorpseOf(bird.id);
            Check(bird.dead && corpse != null, "A dead chicken becomes a body that can be taken");
            for (float t = 0; t < 12 && !bird.Settled; t += Time.deltaTime) yield return null;
            yield return null;
            Check(bird.Settled, "Its ragdoll settles");
            Picture("2_dead", bird.Centre, 1, new Vector3(1, .8f, -1));
            var got = Do(FoodOpKind.Take, corpse.id);
            Check(got.Count == 1 && got[0].item == ItemId.Carcass && got[0].food.species == "Chicken" && got[0].food.Name == "chicken", "Picking it up gives the chicken carcass");
            butcher.Receive(got[0]); yield return null;
            int slot = Array.FindIndex(pack.slots, s => s.item == ItemId.Carcass);
            Check(slot >= 0 && !pack.CarryingCarcass && ItemIcons.Get(pack.slots[slot]), "A chicken goes in the pack, with its icon");
            var data = pack.slots[slot].food; pack.Take(slot);
            var copy = JsonUtility.FromJson<FoodData>(JsonUtility.ToJson(new FoodData { species = "Chicken", plucked = true, pluck = 1 }));
            Check(copy.plucked && FoodData.Checked(copy) != null, "Plucking is saved and shared with the rest of the food data");

            // ---------------------------------------------------------- frame: pluck
            var spot = home + new Vector3(0, 0, 6);
            var frame = Build("skinning_frame", spot); var table = Build("butchering_table", spot + new Vector3(4, 0, 0)); var fire = Build("campfire", spot + new Vector3(-4, 0, 0));
            player.Teleport(spot + new Vector3(0, .5f, -2), Quaternion.identity);
            var hung = Put(data, frame);
            Check(hung != null, "The chicken hangs on the frame");
            yield return Settle(hung);
            var view = food.Body(hung.id);
            Check(hung.settled && view.Bounds.size.y > view.Bounds.size.z * .8f, $"It hangs by its feet (height {view.Bounds.size.y:F2}, length {view.Bounds.size.z:F2})");
            Picture("3_hung", view.Bounds.center, 1.2f, new Vector3(1, .15f, .3f));
            Check(Do(FoodOpKind.Cut, hung.id, 1).Count == 0, "Nothing is butchered on the frame");
            Do(FoodOpKind.Skin, hung.id, 0, .34f); Do(FoodOpKind.Skin, hung.id, 0, .16f); yield return new WaitForSeconds(.4f);
            Check(hung.food.pluck > .4f && hung.food.skin == 0, "The first work on the frame plucks it");
            Picture("4_plucking", food.Body(hung.id).Bounds.center, 1.2f, new Vector3(1, .15f, .3f));
            var feathers = new List<ItemStack>(); for (int i = 0; i < 4 && !hung.food.plucked; i++) feathers.AddRange(Do(FoodOpKind.Skin, hung.id, 0, .34f));
            Check(hung.food.plucked && hung.food.skinned && feathers.Count == 1 && feathers[0].item == ItemId.Feather && feathers[0].count == kind.carcass.feathers, "Plucking gives feathers");
            Check(hung.food.Name == "Plucked chicken" && hung.food.Edible, "A plucked chicken is named so and can be eaten whole");
            butcher.Receive(feathers[0]); yield return new WaitForSeconds(.4f);
            Check(ItemIcons.Get(ItemId.Feather), "Feather icon renders");
            Picture("5_plucked", food.Body(hung.id).Bounds.center, 1.2f, new Vector3(1, .15f, .3f));
            Check(Do(FoodOpKind.Skin, hung.id, 0, .34f).Count == 0, "A plucked bird has nothing left to skin: no pelt");
            var older = FoodData.Checked(new FoodData { species = "Chicken", skinned = true });
            Check(older.plucked && older.Name == "Plucked chicken", "A skinned chicken from an older save counts as plucked");

            // ---------------------------------------------------------- table: every cut
            var taken = Do(FoodOpKind.Take, hung.id)[0].food;
            var onTable = Put(taken, table); yield return Settle(onTable);
            Picture("8_table", food.Body(onTable.id).Bounds.center, 1.1f, new Vector3(.5f, .9f, -1));
            var config = kind.carcass; float before = onTable.food.TotalMeat; var cuts = new List<ItemStack>();
            Check(onTable.food.Quick && !FoodData.Carcass("Wolf").Quick, "A chicken is butchered anywhere, a wolf part by part");
            cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, -1));
            Check(cuts.Count(s => s.item == ItemId.RawMeat && s.food.cut == "Breast" && s.food.Name == "Chicken breast") == 2, "The first cut anywhere gives two breasts");
            cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, -1));
            Check(onTable.food.Removed(config.Part("Foot_L")) && !onTable.food.Removed(config.Part("Thigh_R")), "The second takes a whole leg off the carcass");
            var half = JsonUtility.FromJson<FoodData>(JsonUtility.ToJson(onTable.food));
            Check(FoodData.Checked(half) != null && half.NextPiece().name == "Leg_R", "A part-butchered chicken keeps its place through a save");
            yield return null; yield return Settle(onTable);
            Picture("9_partly_cut", food.Body(onTable.id).Bounds.center, 1.1f, new Vector3(.5f, .9f, -1));
            for (int i = 0; i < 2; i++) cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, -1));
            float cutMeat = cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Chunk && s.food.cut != FoodData.Organs).Sum(s => s.food.TotalMeat);
            Check(!food.records.ContainsKey(onTable.id) && Mathf.Abs(cutMeat - before) < .01f, $"Butchering gives all the meat as cuts ({cutMeat:F2} of {before:F2} kg)");
            Check(cuts.Where(s => s.item == ItemId.AnimalFat).Sum(s => s.count) == 2 && !cuts.Any(s => s.item == ItemId.Pelt), "The fat comes with the carcass");
            Check(cuts.Any(s => s.item == ItemId.Bone) && cuts.Any(s => s.item == ItemId.RawMeat && s.food.cut == FoodData.Organs), "Bones and organs come too");
            var names = cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Organs && s.food.cut != FoodData.Chunk).Select(s => s.food.cut).ToArray();
            Check(string.Join(",", names) == "Breast,Breast,Leg_L,Leg_R,Frame", "Five pieces: " + string.Join(", ", names));
            Check(cuts.Where(s => s.item == ItemId.RawMeat).All(s => FoodData.Checked(s.food.Copy()) != null), "Every cut loads from a save");
            // a save from before: single parts already gone must not be given again
            var old = FoodData.Carcass("Chicken"); old.skinned = true;
            old.Butcher(config.Part("Foot_L")); old.Butcher(config.Part("Drumstick_L"));
            float had = old.TotalMeat, gave = 0;
            for (int i = 0; i < 4; i++) { var more = old.ButcherNext(); if (more != null) gave += more.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Organs).Sum(s => s.food.TotalMeat); }
            Check(old.Cleared && Mathf.Abs(gave - had) < .01f, $"An older part-butchered chicken finishes without extra meat ({gave:F2} of {had:F2} kg)");
            int n = 0;
            foreach (var cut in cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Organs && s.food.cut != FoodData.Chunk).Take(6))
            { var p = Put(cut.food, table); if (p != null) n++; }
            yield return new WaitForSeconds(2);
            Picture("10_cuts", table.transform.position + Vector3.up * .85f, 1.4f, new Vector3(.2f, .9f, -1));

            // ---------------------------------------------------------- spit
            fire.state.wood = 6; fire.state.lit = true; builds.Commit(fire);
            var spit = Build("cooking_spit_1", fire.transform.position);
            var roast = Put(new FoodData { species = "Chicken", plucked = true, pluck = 1, cooking = new[] { new CookState() } }, spit);
            Check(roast != null, "A whole plucked chicken goes on the spit");
            yield return new WaitForSeconds(1);
            if (roast != null) Picture("11_spit_whole", food.Body(roast.id).Bounds.center, 1.2f, new Vector3(.4f, .5f, -1));
            if (roast != null) Do(FoodOpKind.Take, roast.id);
            var drum = Put(FoodData.Cut("Chicken", "Leg_L"), spit); var breast = Put(FoodData.Cut("Chicken", "Breast"), spit);
            Check(drum != null && breast != null, "Cuts go on the spit");
            yield return new WaitForSeconds(1);
            if (drum != null) Picture("12_spit_cuts", food.Body(drum.id).Bounds.center, 1.2f, new Vector3(.4f, .5f, -1));

            // ---------------------------------------------------------- tidy up (the stations stay until play stops: the world file is not written)
            foreach (var r in food.records.Values.ToArray()) if (r.station == frame.Id || r.station == table.Id || r.station == spit.Id) food.Execute(new FoodOp { kind = FoodOpKind.Take, id = r.id }, food.Where(r));
            Array.Copy(savedSlots, pack.slots, pack.slots.Length); pack.Touch();
            SaveSystem.Current = savedWorld; wildlife.populate = true;
            if (shot) Destroy(shot.gameObject);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }
    }
}
#endif

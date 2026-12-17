#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Play the Game scene, then run PRIMAL/Check Sheep: herds led by a ram in grassland, coats and colours, fleeing people
    /// and wolves, wolves hunting them, shearing (wool by growth, no harm, no second shearing), regrowth, network and
    /// save round trips, then the kill, the shoulder, skinning (no wool twice), mutton cuts and the spit. Results and
    /// pictures go to Temp/PrimalValidation/Sheep. The world file is never written; everything made is removed.
    /// </summary>
    public sealed class SheepPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Sheep";
        readonly List<string> results = new List<string>();
        GameplaySession session; FoodWorld food; BuildingWorld builds; Camera shot;

        [UnityEditor.MenuItem("PRIMAL/Check Sheep (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Sheep checks").AddComponent<SheepPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Sheep checks] " + message);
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
        static SkinnedMeshRenderer Shown(Animal a) => a.GetComponent<AnimalCoat>().coats.FirstOrDefault(c => c.enabled);
        static bool Whole(Animal a) { for (int i = 0; i < a.anatomy.Count; i++) if (a.anatomy.Normalized(i) < .999f) return false; return true; }
        List<ItemStack> Shear(Animal a, float amount) => food.Execute(new FoodOp { kind = FoodOpKind.Shear, id = (uint)a.id, amount = amount }, a.transform.position + Vector3.right);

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
            var ewe = wildlife.Species("Sheep"); var ram = wildlife.Species("Ram"); var wolfKind = wildlife.Species("Wolf");
            Check(ewe && ram && ewe.networkId == 3 && ram.networkId == 4 && wildlife.species.Select(s => s.networkId).Distinct().Count() == wildlife.species.Length, "Ewe (3) and ram (4) are species with their own network ids");
            var rules = ewe.population;
            Check(rules.ForBiome("Grassland").weight > .9f && rules.ForBiome("Taiga").weight == 0 && rules.ForBiome("Grassland").packMin >= 3 && rules.herdLeader == ram && ram.population.count == 0,
                "Herds of three or more in grassland only; rams appear only leading a herd");
            Check(ewe.behaviour.hunted && ewe.behaviour.fleesPredators && ram.behaviour.hunted && wolfKind.behaviour.aggroRadius > 0, "Sheep are hunted by wolves and flee them");

            // ---------------------------------------------------------- a herd, led by a ram
            var spawnGroup = typeof(AnimalField).GetMethod("SpawnGroup", BindingFlags.NonPublic | BindingFlags.Instance);
            // a herd for certain: no lone animal, always led
            float chance = rules.leaderChance, lone = rules.loneChance; var lones = rules.biomes.Select(b => b.loneChance).ToArray();
            rules.leaderChance = 1; rules.loneChance = 0; foreach (var b in rules.biomes) b.loneChance = 0;
            var at = Ground(home + new Vector3(6, 0, 8));
            int made = (int)spawnGroup.Invoke(wildlife, new object[] { ewe, at, 5 });
            rules.leaderChance = chance; rules.loneChance = lone; for (int i = 0; i < lones.Length; i++) rules.biomes[i].loneChance = lones[i];
            var herd = wildlife.animals.Where(a => a && !a.dead).ToList();
            Check(made >= 3 && herd.Count == made && herd.Count(a => a.species == ram) == 1 && herd.Select(a => a.pack).Distinct().Count() == 1 && herd[0].pack != 0,
                $"A herd ({made}) is one pack with one ram ({herd.Count(a => a.species == ram)} rams)");
            player.Teleport(home + new Vector3(-40, 0, 0), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            Check(herd.All(a => a.wool >= ewe.wool.spawnMin - .01f && a.wool <= 1), "Each appears with a part-grown fleece");
            // the lowest point of each standing body against the ground right under it (they pitch with slopes)
            float lowest = float.MaxValue, highest = float.MinValue;
            foreach (var a in herd.Where(a => a.brain.Activity != AnimalActivity.Rest))
            {
                var r = Shown(a); var baked = new Mesh(); r.BakeMesh(baked, true);
                var foot = baked.vertices.Select(v => r.transform.TransformPoint(v)).OrderBy(p => p.y - session.environment.GroundHeight(p.x, p.z)).First();
                float gap = foot.y - session.environment.GroundHeight(foot.x, foot.z); Destroy(baked);
                lowest = Mathf.Min(lowest, gap); highest = Mathf.Max(highest, gap);
            }
            Check(lowest > -.06f && highest < .06f, $"They stand on the ground (feet {lowest:F3} .. {highest:F3} m)");
            var middle = herd.Aggregate(Vector3.zero, (s, b) => s + b.transform.position) / herd.Count;
            Picture("1_herd", middle + Vector3.up * .5f, 7, new Vector3(.6f, .35f, -1));
            var leader = herd.First(a => a.species == ram);
            Picture("1b_ram", leader.transform.position + Vector3.up * .6f, 2.4f, leader.transform.right + leader.transform.forward * .6f + Vector3.up * .2f);

            // ---------------------------------------------------------- coats and colours
            var sheep = herd.First(a => a.species == ewe);
            float[] stages = { 1, .6f, .3f, .05f }; var shown = new List<string>();
            foreach (var g in stages) { sheep.wool = g; sheep.ShowWool(); shown.Add(Shown(sheep).name); }
            Check(shown.Distinct().Count() == 4 && shown[3].EndsWith("_Shorn") && shown[0] == "Sheep_Ewe", "Four coats follow the growth: " + string.Join(", ", shown));
            sheep.wool = 1; sheep.woolTint = Items.Tint(new Color(.3f, .26f, .23f)); sheep.ShowWool();
            var block = new MaterialPropertyBlock(); Shown(sheep).GetPropertyBlock(block, 1);
            Check(block.GetColor("_Color").r < .4f, "The fleece shows its colour");
            sheep.brain.Activity = AnimalActivity.Idle;
            Picture("2_dark_fleece", sheep.transform.position + Vector3.up * .5f, 2.2f, sheep.transform.right + Vector3.up * .3f);

            // ---------------------------------------------------------- fear: people and wolves
            player.Teleport(sheep.transform.position + new Vector3(-1.5f, .3f, 0), Quaternion.identity);
            yield return new WaitForSeconds(.6f);
            Check(sheep.brain.Activity != AnimalActivity.Flee, $"A nearby person leaves a sheep calm ({sheep.brain.Activity})");
            player.Teleport(home + new Vector3(-60, 0, 0), Quaternion.identity);
            yield return new WaitForSeconds(5);
            var target = herd.Last(a => a.species == ewe);
            var wolf = wildlife.Spawn(wolfKind, Ground(target.transform.position + new Vector3(4, 0, 0)), -90);
            bool fled = false;
            for (float t = 0; t < 2 && !fled; t += Time.deltaTime) { fled = target.brain.Activity == AnimalActivity.Flee; yield return null; }
            Check(fled, $"A wolf coming at it sends a sheep running ({target.brain.Activity})");
            Check(wolf.brain.Activity == AnimalActivity.Chase || wolf.brain.Activity == AnimalActivity.Attack || wolf.brain.Activity == AnimalActivity.LegBite, $"The wolf goes after the sheep ({wolf.brain.Activity})");
            var trace = new List<string>(); float note = 0;
            for (float t = 0; t < 25 && herd.All(a => !a.dead && Whole(a)); t += Time.deltaTime)
            {
                if ((note -= Time.deltaTime) <= 0)
                {
                    note = 1; var near = herd.OrderBy(a => Vector3.Distance(a.transform.position, wolf.transform.position)).First();
                    trace.Add($"{t:0}s wolf {wolf.brain.Activity} {wolf.motion.speed:0.0}m/s, nearest sheep {Vector3.Distance(near.transform.position, wolf.transform.position):0.0} m {near.brain.Activity} {near.motion.speed:0.0}m/s");
                }
                yield return null;
            }
            var bitten = herd.FirstOrDefault(a => a.dead || !Whole(a));
            Check(bitten, "The wolf catches and bites a sheep" + (bitten ? "" : ": " + string.Join(" | ", trace.Take(12))));
            if (bitten) Picture("3_wolf_attack", bitten.transform.position + Vector3.up * .5f, 4, new Vector3(1, .5f, -1));
            wildlife.Remove(wolf);
            foreach (var a in herd.Where(a => a && a != sheep)) wildlife.Remove(a);
            foreach (var r in food.records.Values.ToArray()) food.Execute(new FoodOp { kind = FoodOpKind.Take, id = r.id }, food.Where(r));
            yield return null;

            // ---------------------------------------------------------- shearing
            sheep.transform.position = Ground(home + new Vector3(3, 0, 3)); sheep.home = sheep.transform.position;
            player.Teleport(home + new Vector3(-60, 0, 0), Quaternion.identity);
            sheep.wool = .3f; sheep.woolTint = Items.Tint(new Color(.93f, .88f, .76f)); sheep.ShowWool();
            Check(Shear(sheep, .34f).Count == 0 && AnimalField.Unshearable(sheep) != null && sheep.shorn == 0, "A short fleece cannot be shorn");
            sheep.wool = .9f; sheep.ShowWool();
            var wool = new List<ItemStack>();
            for (int i = 0; i < 6 && wool.Count == 0; i++) { wool.AddRange(Shear(sheep, .34f)); yield return null; }
            int expected = Mathf.RoundToInt(ewe.wool.fullYield * .9f);
            Check(wool.Count == 1 && wool[0].item == ItemId.Wool && wool[0].count == expected && wool[0].tint == sheep.woolTint, $"Shearing a 90% fleece gives {expected} wool of its colour ({(wool.Count > 0 ? wool[0].count : 0)})");
            Check(sheep.wool < .01f && Shown(sheep).name.EndsWith("_Shorn") && Whole(sheep) && !sheep.dead, $"It is left shorn and unhurt (wool {sheep.wool:F2}, {Shown(sheep).name}, unhurt {Whole(sheep)}, dead {sheep.dead})");
            Check(sheep.heldUntil > Time.time - 1 && sheep.brain.Activity != AnimalActivity.Flee, "It is held still while shorn");
            Check(Shear(sheep, .34f).Count == 0, "It cannot be shorn again until the fleece grows back");
            Picture("4_shorn", sheep.transform.position + Vector3.up * .5f, 2.2f, sheep.transform.right + Vector3.up * .3f);
            float was = sheep.wool; yield return new WaitForSeconds(2);
            float rate = (sheep.wool - was) / 2, day = (session.clock.dayMinutes + session.clock.nightMinutes) * 60;
            Check(sheep.wool > was && Mathf.Abs(rate * ewe.wool.regrowDays * day - 1) < .35f, $"The fleece grows back over {ewe.wool.regrowDays} days ({rate * day:F3} a day)");
            butcher.Receive(wool[0]); butcher.Receive(new ItemStack { item = ItemId.Wool, count = 2 }); yield return null;
            var woolSlots = pack.slots.Where(s => s.item == ItemId.Wool).ToArray();
            Check(woolSlots.Length == 2 && woolSlots.Any(s => s.tint == wool[0].tint && s.count == expected), "Wool of different colours keeps apart in the pack");
            Check(ItemIcons.Get(woolSlots[0]) && ItemIcons.Get(ItemId.Shears) && ItemIcons.Get(ItemId.Wool) && ItemModels.HeldMaterial(ItemId.Shears).mainTexture, "Shears and wool icons and models render");
            var saved = JsonUtility.FromJson<ItemStack>(JsonUtility.ToJson(woolSlots.First(s => s.tint != 0)));
            Check(saved.tint == wool[0].tint, "A wool stack keeps its colour through a save");
            var shears = CraftingCatalog.Find("shears"); var spin = CraftingCatalog.Find("spin_wool");
            Check(shears != null && shears.outputs[0].Item == ItemId.Shears && spin != null && spin.materials[0].Item == ItemId.Wool && Items.CraftDurability(ItemId.Shears) > 0, "Shears are crafted, wear out, and wool spins into cord");

            // ---------------------------------------------------------- network and save
            using (var stream = new MemoryStream())
            {
                var w = new BinaryWriter(stream); sheep.wool = .62f; int tint = sheep.woolTint; wildlife.Write(w);
                sheep.wool = .1f; sheep.woolTint = 5; stream.Position = 0; wildlife.Read(new BinaryReader(stream));
                Check(Mathf.Abs(sheep.wool - .62f) < .01f && sheep.woolTint == tint, "Fleece growth and colour cross the network");
            }
            var records = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { animals = wildlife.Capture() })).animals;
            var rec = records.FirstOrDefault(r => r.id == sheep.id);
            Check(rec != null && rec.species == "Sheep" && Mathf.Abs(rec.wool - .62f) < .01f && rec.tint == sheep.woolTint && rec.regions.Length == ewe.anatomy.regions.Length, "Living sheep are saved with fleece, colour and health");

            // ---------------------------------------------------------- the kill: a shorn and a full fleece
            var full = wildlife.Spawn(ewe, Ground(home + new Vector3(6, 0, 3)), 0); full.wool = 1; full.woolTint = 0;
            sheep.wool = .05f;
            player.Teleport(home + new Vector3(0, .3f, 0), Quaternion.identity);
            yield return null;
            wildlife.Kill(sheep.id); wildlife.Kill(full.id);
            var shornBody = food.CorpseOf(sheep.id); var fullBody = food.CorpseOf(full.id);
            Check(shornBody != null && fullBody != null && shornBody.food.HideModel.EndsWith("Shorn_PS1") && fullBody.food.HideModel.EndsWith("Whole_PS1"), "A shorn sheep's body is shorn, a full one woolly");
            for (float t = 0; t < 12 && !(sheep.Settled && full.Settled); t += Time.deltaTime) yield return null;
            Check(sheep.Settled && full.Settled, "Their ragdolls settle");
            Picture("5_dead", full.Centre + Vector3.up * .2f, 2.2f, new Vector3(1, .8f, -1));
            var got = Do(FoodOpKind.Take, fullBody.id);
            Check(got.Count == 1 && got[0].item == ItemId.Carcass && got[0].food.Config.hauled && got[0].food.wool == 1, "Picking one up gives a sheep carcass, fleece and all");
            hudEmpty(player); butcher.Receive(got[0]); yield return null;
            Check(pack.CarryingCarcass && pack.Carcass.species == "Sheep", "A sheep is carried on the shoulder");
            Picture("6_carried", player.transform.position + Vector3.up * 1.3f, 2.6f, -player.transform.forward + player.transform.right * .7f + Vector3.up * .2f);
            var data = pack.Carcass; pack.ReleaseCarcass();
            var shornData = Do(FoodOpKind.Take, shornBody.id)[0].food;

            // ---------------------------------------------------------- frame: skin (wool only from the unshorn)
            var spot = home + new Vector3(0, 0, 7);
            var frame = Build("skinning_frame", spot); var frame2 = Build("skinning_frame", spot + new Vector3(0, 0, 3));
            var table = Build("butchering_table", spot + new Vector3(4, 0, 0)); var fire = Build("campfire", spot + new Vector3(-4, 0, 0));
            player.Teleport(spot + new Vector3(0, .5f, -2), Quaternion.identity);
            var hung = Put(data, frame); var hung2 = Put(shornData, frame2);
            Check(hung != null && hung2 != null, "Sheep hang on the skinning frame");
            yield return Settle(hung); yield return Settle(hung2);
            Picture("7_hung", food.Body(hung.id).Bounds.center, 2.4f, new Vector3(1, .15f, .3f));
            var skins = new List<ItemStack>(); var skins2 = new List<ItemStack>();
            for (int i = 0; i < 4 && !hung.food.skinned; i++) skins.AddRange(Do(FoodOpKind.Skin, hung.id, 0, .34f));
            for (int i = 0; i < 4 && !hung2.food.skinned; i++) skins2.AddRange(Do(FoodOpKind.Skin, hung2.id, 0, .34f));
            var hideWool = skins.Where(s => s.item == ItemId.Wool).Sum(s => s.count);
            Check(skins.Any(s => s.item == ItemId.Pelt) && hideWool == ewe.carcass.wool, $"Skinning a full fleece gives the hide and {ewe.carcass.wool} wool ({hideWool})");
            Check(skins2.Any(s => s.item == ItemId.Pelt) && !skins2.Any(s => s.item == ItemId.Wool), "A shorn sheep's hide gives no wool twice");
            Check(ItemIcons.Get(skins.First(s => s.item == ItemId.Pelt)), "The sheep's hide has an icon");
            yield return new WaitForSeconds(.4f);
            Picture("8_skinned", food.Body(hung.id).Bounds.center, 2.4f, new Vector3(1, .15f, .3f));

            // ---------------------------------------------------------- table: every cut
            var onTable = Put(Do(FoodOpKind.Take, hung.id)[0].food, table); yield return Settle(onTable);
            var config = ewe.carcass; float before = onTable.food.TotalMeat; var cuts = new List<ItemStack>();
            Check(!onTable.food.Quick, "A sheep is butchered part by part");
            for (int round = 0; round < 10 && food.records.ContainsKey(onTable.id); round++)
                for (int p = 0; p < config.parts.Length; p++)
                    if (food.records.ContainsKey(onTable.id) && !onTable.food.Removed(p) && !onTable.food.Holds(p)) { cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, p)); if (round == 0 && p == 4) { yield return Settle(onTable); Picture("9_partly_cut", food.Body(onTable.id).Bounds.center, 1.6f, new Vector3(.5f, .9f, -1)); } }
            float cutMeat = cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Chunk && s.food.cut != FoodData.Organs).Sum(s => s.food.TotalMeat);
            Check(!food.records.ContainsKey(onTable.id) && Mathf.Abs(cutMeat - before) < .01f, $"Butchering gives all the meat as cuts ({cutMeat:F1} of {before:F1} kg)");
            Check(cuts.Any(s => s.food != null && s.food.Name == "Mutton loin"), "Cuts are mutton: " + string.Join(", ", cuts.Where(s => s.item == ItemId.RawMeat).Select(s => s.food.Name).Distinct()));
            Check(cuts.Where(s => s.item == ItemId.Bone).Sum(s => s.count) >= 8 && cuts.Where(s => s.item == ItemId.AnimalFat).Sum(s => s.count) == 3
                && cuts.Count(s => s.item == ItemId.RawMeat && s.food.cut == FoodData.Organs) == 2, "Bones, fat and organs come with the cuts");
            Check(cuts.Where(s => s.item == ItemId.RawMeat).All(s => FoodData.Checked(s.food.Copy()) != null && ItemIcons.Get(s)), "Every cut loads from a save and has an icon");
            foreach (var cut in cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Organs && s.food.cut != FoodData.Chunk).Take(6)) Put(cut.food, table);
            yield return new WaitForSeconds(2);
            Picture("10_cuts", table.transform.position + Vector3.up * .85f, 1.8f, new Vector3(.2f, .9f, -1));

            // ---------------------------------------------------------- spit
            fire.state.wood = 6; fire.state.lit = true; builds.Commit(fire);
            var spit = Build("cooking_spit_1", fire.transform.position);
            var leg = Put(FoodData.Cut("Sheep", "HindLeg_L"), spit); var ribs = Put(FoodData.Cut("Sheep", "Ribs"), spit);
            Check(leg != null && ribs != null, "Mutton leg and ribs go on the spit");
            yield return new WaitForSeconds(4);
            Check(leg != null && CookState.Mean(leg.food.cooking[0].heat) > 30, $"Mutton cooks over the fire ({(leg != null ? CookState.Mean(leg.food.cooking[0].heat) : 0):F0}°)");
            if (leg != null) Picture("11_spit", food.Body(leg.id).Bounds.center, 1.4f, new Vector3(.4f, .5f, -1));
            var eaten = FoodData.Cut("Sheep", "Loin"); eaten.cooking[0].done = 1;
            Check(eaten.Edible && eaten.Quality > .9f, "Cooked mutton is good to eat");

            // ---------------------------------------------------------- tidy up (stations stay until play stops: the world file is not written)
            foreach (var r in food.records.Values.ToArray()) food.Execute(new FoodOp { kind = FoodOpKind.Take, id = r.id }, food.Where(r));
            foreach (var a in wildlife.animals.ToArray()) wildlife.Remove(a);
            Array.Copy(savedSlots, pack.slots, pack.slots.Length); pack.Touch();
            SaveSystem.Current = savedWorld; wildlife.populate = true;
            if (shot) Destroy(shot.gameObject);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }

        static void hudEmpty(PlayerMotor player) { var hud = FindObjectOfType<GameplayHud>(); if (hud) hud.EmptyHands(false); }
    }
}
#endif

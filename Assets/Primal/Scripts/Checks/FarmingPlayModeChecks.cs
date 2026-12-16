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
    /// Play the Game scene, then run PRIMAL/Check Farming: wild crops are found and picked by hand, ground is broken with the
    /// hoe, planted, watered, grown, harvested and replanted from its own seed; then thirst, rain, flowering, the sickle,
    /// poisonous potatoes, refusals, a mirrored guest, a large field, and a save and reload. Runs in a temporary world that is
    /// deleted after. Results and pictures go to Temp/PrimalValidation/Farming.
    /// </summary>
    public sealed class FarmingPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Farming";
        readonly List<string> results = new List<string>();
        GameplaySession session; PlayerMotor player; Inventory pack; PlayerSurvival survival; AnatomicalHealth health; PlayerFarmer farmer;
        CharacterPresentation body; GameplayHud hud; FarmWorld farm; LocalPlayerInput input;

        [UnityEditor.MenuItem("PRIMAL/Check Farming (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Farming checks").AddComponent<FarmingPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Farming checks] " + message);
        }
        void Note(string message) { results.Add("NOTE " + message); File.WriteAllLines(Folder + "/results.txt", results); }

        IEnumerator Load()
        {
            var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            while (!op.isDone) yield return null;
            do { session = FindObjectOfType<GameplaySession>(); yield return null; } while (!session || !session.Ready || !session.Players.ContainsKey(0));
            player = session.Players[0]; pack = player.GetComponent<Inventory>(); survival = player.GetComponent<PlayerSurvival>(); health = player.GetComponent<AnatomicalHealth>();
            farmer = player.GetComponent<PlayerFarmer>(); hud = FindObjectOfType<GameplayHud>(); input = player.GetComponent<LocalPlayerInput>(); farm = session.Farm;
            yield return new WaitForSeconds(1);
            body = player.GetComponentInChildren<CharacterPresentation>();
            // the checks hold the controls: an unfocused editor counts as no input at all
            input.enabled = false; typeof(LocalPlayerInput).GetField("active", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(input, true);
            input.view.enabled = false;
        }

        void Hold(ItemId item, int count = 1, int water = 0) { hud.SelectSlot(0); pack.slots[0] = item == ItemId.None ? default : new ItemStack { item = item, count = count, water = water }; pack.Touch(); }
        void Look(Vector3 at, float back = 1.1f, float up = 1.7f)
        {
            var away = -player.transform.forward; away.y = 0;
            var eye = input.view.transform; eye.position = player.transform.position + away.normalized * back + Vector3.up * up + player.transform.right * .4f; eye.LookAt(at);
        }
        void Stand(Vector3 at, Vector3 facing) { var p = farm.Ground(at.x, at.z) + Vector3.up * .05f; facing.y = p.y; player.Teleport(p, Quaternion.LookRotation(Vector3.ProjectOnPlane(facing - p, Vector3.up))); }
        IEnumerator Press(bool mouse, Func<bool> until, float most = 5)
        {
            for (float end = Time.time + most; Time.time < end && !until();) { if (mouse) PlayerFarmer.PressMouse = true; else PlayerFarmer.PressInteract = true; yield return null; }
            PlayerFarmer.PressMouse = PlayerFarmer.PressInteract = false;
            yield return null; yield return null;
        }
        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Folder + "/" + name + ".png"); yield return new WaitForSeconds(.3f); }
        int Count(ItemId item) => pack.slots.Where(s => s.item == item).Sum(s => s.count);
        static int Total(List<ItemStack> stacks, ItemId item) => stacks.Where(s => s.item == item).Sum(s => s.count);
        List<ItemStack> Do(FarmOpKind kind, Vector3 at, ItemId tool = ItemId.None, CropKind crop = CropKind.None, uint id = 0) => farm.Execute(new FarmOp { kind = kind, position = at, tool = tool, crop = crop, id = id }, at);
        CropRecord Grown(CropKind kind, Vector3 at, float growth)
        {
            farm.Execute(new FarmOp { kind = FarmOpKind.Plant, crop = kind, position = at }, at);
            var c = farm.Around(at, .1f).FirstOrDefault(); if (c != null) c.growth = growth; return c;
        }

        bool Field(Vector3 from, int across, out Vector2Int corner)
        {
            for (int ring = 0; ring < 60; ring++) for (int k = 0; k < 12; k++)
            {
                float a = k * Mathf.PI / 6; corner = FarmWorld.CellOf(from + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * ring * 4); bool good = true;
                for (int z = 0; z < across && good; z++) for (int x = 0; x < across && good; x++) good = farm.CanTill(corner + new Vector2Int(x, z), out _);
                if (good) return true;
            }
            corner = default; return false;
        }

        IEnumerator Start()
        {
            Application.runInBackground = true; Directory.CreateDirectory(Folder); DontDestroyOnLoad(gameObject);
            var previous = SaveSystem.Current;
            var world = SaveSystem.Create("Farming check (temporary)", "1", 1);
            SaveSystem.Current = world;
            yield return Load();
            float day = farm.DaySeconds;

            // ---------------------------------------------------------- knowledge
            var mind = player.GetComponent<PlayerKnowledge>();
            Check(!mind.State.Knows("stone_hoe") && !mind.State.Discovered("concept.agriculture"), "A new survivor does not know the stone hoe");

            // ---------------------------------------------------------- wild crops
            var wide = farm.WildNear(player.transform.position, 400);
            Note($"Wild crops within 400 m of the start: {string.Join(", ", wide.GroupBy(w => w.kind).Select(g => g.Key + " " + g.Count()))}; nearest {(wide.Count > 0 ? wide.Min(w => Vector3.Distance(w.at, player.transform.position)) : -1):0} m");
            Check(wide.Select(w => w.kind).Distinct().Count() == 4 && wide.Count < 2500, "All four crops grow wild around the start, without crowding it");
            var wild = wide.Where(w => !FarmWorld.Occupied(w.at) && session.ResourceNodes.sources.All(s => (s.position - w.at).sqrMagnitude > 4)).OrderBy(w => (w.at - player.transform.position).sqrMagnitude).First(w => w.kind == CropKind.Wheat);
            Stand(wild.at + new Vector3(0, 0, -1.2f), wild.at); Hold(ItemId.None); yield return new WaitForSeconds(1);
            Look(wild.at + Vector3.up * .3f); yield return null; yield return null;
            Check(farmer.ClaimsInteract, "Looking at a wild plant offers to harvest it");
            yield return Shot("01_wild");
            int near = farm.WildNear(wild.at, 10).Count;
            yield return Press(false, () => farm.WildNear(wild.at, 10).Count < near);
            Check(farm.WildNear(wild.at, 10).Count == near - 1 && Count(ItemId.Wheat) >= 1 && Count(ItemId.WheatSeeds) >= 1, $"Picking it by hand with E gives wheat and seed ({Count(ItemId.Wheat)}, {Count(ItemId.WheatSeeds)})");
            var again = farm.Execute(new FarmOp { kind = FarmOpKind.HarvestWild, wild = wild.key, position = wild.at }, wild.at);
            Check(again.Count + farm.WildNear(wild.at, .5f).Count(w => w.key == wild.key) == 0 || farm.WildNear(wild.at, .5f).All(w => w.key != wild.key), "A wild plant cannot be picked twice");
            farm.Advance(day * 2.5f); int before = farm.WildNear(wild.at, 10).Count;
            farm.Advance(day * 4); Check(before < near && farm.WildNear(wild.at, 10).Count == near, "Wild plants grow back after days, and only to what stood there");

            // ---------------------------------------------------------- the hoe
            Check(Field(wild.at, 6, out var corner), "A stretch of open grassland can be cultivated");
            Vector3 At(int x, int z) => farm.Centre(corner + new Vector2Int(x, z));
            Vector3 Spot(int x, int z, float dz = 0) => FarmWorld.Row(At(x, z) + new Vector3(-.36f, 0, dz));
            var first = At(2, 2); Stand(first + new Vector3(0, 0, -1.3f), first); Hold(ItemId.StoneHoe); yield return new WaitForSeconds(1);
            Look(first); yield return null; yield return null;
            Check(farmer.ClaimsMouse && body.Held == ItemId.StoneHoe, "The hoe offers to cultivate the ground");
            yield return Press(true, () => farm.soil.Count > 0);
            Check(farm.soil.Count == 1 && farm.SoilAt(first) != null, "A swing of the hoe breaks one square of ground");
            Check(pack.slots[0].craftWear > 0, "The hoe wears with use");
            yield return Shot("02_tilled");
            for (int z = 0; z < 4; z++) for (int x = 0; x < 6; x++) if (farm.SoilAt(At(x, z)) == null) Do(FarmOpKind.Till, At(x, z), ItemId.StoneHoe);
            Check(farm.soil.Count == 24, "Neighbouring squares join into a field");
            Do(FarmOpKind.Till, At(5, 5), ItemId.Stick); farm.Execute(new FarmOp { kind = FarmOpKind.Till, position = At(5, 5), tool = ItemId.StoneHoe }, At(5, 5) + Vector3.right * 9);
            Check(farm.soil.Count == 24, "No cultivating without a hoe, or from out of reach");
            yield return Refusals();

            // ---------------------------------------------------------- planting and watering by hand
            var plot = Spot(2, 2); Hold(ItemId.WheatSeeds, 3); Stand(plot + new Vector3(0, 0, -1.2f), plot); yield return new WaitForSeconds(.5f);
            Look(plot); yield return null; yield return null;
            yield return Press(true, () => farm.crops.Count > 0);
            Check(farm.crops.Count == 1 && pack.slots[0].count == 2, "A seed in hand is planted straight into the soil");
            var wheat = farm.crops.Values.First();
            Check(!farm.CanPlant(Crop.Of(CropKind.Wheat), new Vector3(wheat.x, 0, wheat.z + .2f), out var why), $"Plants keep their distance ({why})");
            var refused = Do(FarmOpKind.Plant, new Vector3(wheat.x, 0, wheat.z + .1f), ItemId.None, CropKind.Wheat);
            Check(Total(refused, ItemId.WheatSeeds) == 1 && farm.crops.Count == 1, "A refused seed comes back");
            Check(Crop.Planted(ItemId.PoisonousPotato) == null && Crop.Planted(ItemId.Wheat) == null && Crop.Planted(ItemId.Potato) != null, "Poisonous potatoes cannot be planted; potatoes can");
            float damp = farm.SoilAt(first).moisture;
            Hold(ItemId.WateringVessel, 1, 8); yield return new WaitForSeconds(.4f);
            var bare = At(2, 2) + new Vector3(.2f, 0, .1f); Look(bare); yield return null; yield return null;
            StartCoroutine(Press(true, () => pack.slots[0].water < 8)); yield return new WaitForSeconds(.5f); yield return Shot("03_pouring"); yield return new WaitForSeconds(1.5f);
            Check(pack.slots[0].water == 7 && farm.SoilAt(first).moisture > damp + .4f && farm.SoilAt(At(1, 1)).moisture > damp + .4f, $"The vessel waters the soil around ({farm.SoilAt(first).moisture:0.00})");
            yield return Shot("03_watered");
            input.view.transform.position = player.transform.position + player.transform.forward * 2 + player.transform.right * 1.6f + Vector3.up * 1.2f; input.view.transform.LookAt(player.transform.position + Vector3.up * .8f); yield return Shot("03_carried");

            // ---------------------------------------------------------- growth
            float last = 0; bool smooth = true; var stages = new List<CropStage>();
            for (int i = 0; i < 60 && !wheat.Ripe; i++)
            {
                farm.Advance(day / 12); if (farm.SoilAt(first).moisture < .35f) farm.SoilAt(first).moisture = .8f;
                smooth &= wheat.growth > last && wheat.growth - last < .05f; last = wheat.growth;
                if (!stages.Contains(wheat.Stage)) stages.Add(wheat.Stage);
            }
            Check(smooth && stages.SequenceEqual(new[] { CropStage.Seedling, CropStage.Young, CropStage.Mid, CropStage.Grown }), "Growth is gradual through every stage");
            Hold(ItemId.None); yield return new WaitForSeconds(.3f); Look(farm.Ground(wheat.x, wheat.z) + Vector3.up * .4f); yield return null; yield return null;
            yield return Shot("04_ripe");
            int seeds = Count(ItemId.WheatSeeds), ears = Count(ItemId.Wheat);
            yield return Press(false, () => farm.crops.Count == 0);
            Check(farm.crops.Count == 0 && Count(ItemId.WheatSeeds) > seeds && Count(ItemId.Wheat) > ears, $"E harvests ripe wheat and its seed (+{Count(ItemId.Wheat) - ears}, +{Count(ItemId.WheatSeeds) - seeds})");
            Check(Do(FarmOpKind.Harvest, plot, ItemId.None, CropKind.None, wheat.id).Count == 0, "The same plant cannot be harvested twice");

            // moisture
            var soil = farm.SoilAt(first); foreach (var s in farm.soil.Values) s.moisture = 1;
            farm.Advance(day); Check(soil.moisture > .45f && soil.moisture < .75f, $"Soaked soil is still damp after a day ({soil.moisture:0.00})");
            var thirsty = Grown(CropKind.Onion, Spot(0, 0), .5f); var drySoil = farm.SoilAt(Spot(0, 0));
            drySoil.moisture = .2f; farm.Advance(60); float slow = thirsty.growth - .5f; thirsty.growth = .5f; drySoil.moisture = .9f; farm.Advance(60); float full = thirsty.growth - .5f;
            thirsty.growth = .5f; drySoil.moisture = 0; farm.Advance(60);
            Check(slow > 0 && slow < full * .7f && thirsty.growth == .5f && thirsty.thirst > 0, "Dry soil slows growth, then stops it");
            farm.Advance(day * .5f); bool alive = !thirsty.dead; farm.Advance(day * .6f);
            Check(alive && thirsty.dead, "Only a long drought kills a plant");
            Check(Do(FarmOpKind.Clear, Spot(0, 0), ItemId.None, CropKind.None, thirsty.id).Count == 0 && farm.crops.Count == 0, "A plant dead of thirst is cleared away and gives nothing");
            foreach (var s in farm.soil.Values) s.moisture = .1f;
            session.Weather.SetWeather(new[] { "heavyrain", "1" }, player.transform.position, true); yield return new WaitForSeconds(4);
            float raining = session.Weather.Sample(first).rain; farm.Advance(120);
            Check(raining > .2f && soil.moisture > .1f + raining * .3f, $"Rain fills the soil (rain {raining:0.00}, moisture {soil.moisture:0.00})");
            session.Weather.SetWeather(new[] { "clear", "1" }, player.transform.position, true); yield return new WaitForSeconds(3);

            // ---------------------------------------------------------- what each crop gives
            foreach (var s in farm.soil.Values) s.moisture = 1;
            farm.Chance = () => .999f;
            var carrot = Grown(CropKind.Carrot, Spot(0, 0), 1.2f); var got = Do(FarmOpKind.Harvest, Spot(0, 0), ItemId.None, CropKind.None, carrot.id);
            Check(Total(got, ItemId.Carrot) >= 2 && Total(got, ItemId.CarrotSeeds) == 0, "A ripe carrot is food, without seed");
            carrot = Grown(CropKind.Carrot, Spot(0, 0), 1.2f); farm.Advance(day * 2); Check(carrot.Flowering, "A carrot left standing flowers");
            got = Do(FarmOpKind.Harvest, Spot(0, 0), ItemId.None, CropKind.None, carrot.id); Check(Total(got, ItemId.CarrotSeeds) >= 3 && Total(got, ItemId.Carrot) == 0, "A flowering carrot gives seed instead");
            var onion = Grown(CropKind.Onion, Spot(0, 0), 2.1f); got = Do(FarmOpKind.Harvest, Spot(0, 0), ItemId.None, CropKind.None, onion.id); Check(Total(got, ItemId.OnionSeeds) >= 3, "A flowering onion gives seed");
            var potato = Grown(CropKind.Potato, Spot(0, 0), 1.1f); got = Do(FarmOpKind.Harvest, Spot(0, 0), ItemId.None, CropKind.None, potato.id); Check(Total(got, ItemId.Potato) >= 3 && Total(got, ItemId.PoisonousPotato) == 0, $"A potato plant gives several potatoes ({Total(got, ItemId.Potato)})");
            farm.Chance = () => 0;
            potato = Grown(CropKind.Potato, Spot(0, 0), 1.1f); got = Do(FarmOpKind.Harvest, Spot(0, 0), ItemId.None, CropKind.None, potato.id); Check(Total(got, ItemId.PoisonousPotato) == 1 && Total(got, ItemId.Potato) >= 2, "Now and then one of them is poisonous");
            farm.Chance = () => UnityEngine.Random.value;
            var old = Grown(CropKind.Potato, Spot(0, 0), 1.9f); farm.Advance(day); Check(old.dead && Total(Do(FarmOpKind.Clear, Spot(0, 0), ItemId.None, CropKind.None, old.id), ItemId.Potato) == 1, "A plant left too long withers, but leaves enough to plant again");

            // sickle, by hand
            for (int i = 0; i < 5; i++) Grown(CropKind.Wheat, Spot(2, 2, -.3f + i % 2 * .32f) + Vector3.right * (.375f * (i / 2)), 1.1f);
            int stand = farm.crops.Count; Hold(ItemId.StoneSickle); Stand(plot + new Vector3(0, 0, -1.2f), plot); yield return new WaitForSeconds(.6f);
            var aim = farm.crops.Values.First(); Look(farm.Ground(aim.x, aim.z) + Vector3.up * .4f); yield return null; yield return null;
            yield return Press(false, () => farm.crops.Count < stand);
            Check(stand == 5 && farm.crops.Count == 0, $"One stroke of the sickle reaps the stand ({stand} to {farm.crops.Count})");

            // eating
            survival.hunger = .3f; Hold(ItemId.Carrot, 2); Check(survival.Eat(pack, 0) && survival.hunger > .4f && pack.slots[0].count == 1, "Carrots are food");
            survival.sickness = 0; Hold(ItemId.PoisonousPotato); Check(survival.Eat(pack, 0) && survival.sickness >= PlayerSurvival.PotatoSickness - 1, "A poisonous potato makes the eater sick for a while");
            yield return new WaitForSeconds(.5f); Check(!health.IsDead, "One does not kill"); survival.sickness = 0; health.ResetHealth();

            // filling the vessel
            var home = player.transform.position; var water = home; bool shore = false; var rng = new System.Random(9); var land = Terrain.activeTerrain;
            for (int i = 0; i < 60000 && !shore; i++)
            {
                water = farm.Ground(land.transform.position.x + land.terrainData.size.x * (float)rng.NextDouble(), land.transform.position.z + land.terrainData.size.z * (float)rng.NextDouble());
                float depth = WaterMap.Depth(water); shore = depth > .3f && depth < .8f && PlayerSurvival.WaterAt(water, out _, out _);
            }
            var hands = player.GetComponent<PlayerInteraction>(); Hold(ItemId.WateringVessel); Check(!hands.Fill(0), "An empty vessel cannot be filled on dry land");
            player.Teleport(water + Vector3.up * .05f, Quaternion.identity); yield return new WaitForSeconds(.5f);
            Check(shore && hands.Fill(0) && pack.slots[0].water == PlayerInteraction.WaterCapacity(ItemId.WateringVessel), $"Standing in water, the vessel fills ({pack.slots[0].water})");
            player.Teleport(home + Vector3.up * .05f, player.transform.rotation); Stand(plot + new Vector3(0, 0, -1.2f), plot); yield return new WaitForSeconds(1);

            // uprooting by hand
            var young = Grown(CropKind.Carrot, plot, .5f); Hold(ItemId.None); yield return new WaitForSeconds(.4f); Look(farm.Ground(young.x, young.z) + Vector3.up * .2f); yield return null; yield return null;
            yield return Press(false, () => farm.crops.Count == 0); Check(farm.crops.Count == 0, "Holding E pulls up an unwanted plant");
            // restoring by hand
            Hold(ItemId.StoneHoe); yield return new WaitForSeconds(.4f); Look(first); yield return null; yield return null;
            yield return Press(false, () => farm.SoilAt(first) == null); Check(farm.SoilAt(first) == null, "The hoe lays cultivated ground back to grass");
            Do(FarmOpKind.Till, first, ItemId.StoneHoe);

            // ---------------------------------------------------------- pictures of every stage, then a guest, a big field, and the disk
            foreach (var s in farm.soil.Values) s.moisture = s.x - corner.x < 3 ? .08f : .95f;
            float[] growths = { .1f, .5f, .8f, 1.3f, 2.4f };
            for (int kind = 1; kind <= 4; kind++) for (int g = 0; g < 5; g++) if (growths[g] < Crop.Of((CropKind)kind).LastGrowth) Grown((CropKind)kind, Spot(g, kind - 1, .05f), growths[g]);
            farm.Advance(1); Hold(ItemId.None); Stand(At(2, 0) + Vector3.back * 6, At(2, 2)); yield return new WaitForSeconds(.5f);
            input.view.transform.position = At(2, 0) + new Vector3(0, 2.1f, -1.9f); input.view.transform.LookAt(At(2, 1) + Vector3.forward * .2f); yield return null; yield return Shot("05_stages");
            Mirror(world);

            session.MarkDirty(); session.SaveWorld();
            var disk = SaveSystem.ListSaves().First(s => s.id == world.id); int cells = farm.soil.Count, plants = farm.crops.Count; var sample = farm.crops.Values.First(c => c.kind == CropKind.Potato); float grew = sample.growth;
            farm.Execute(new FarmOp { kind = FarmOpKind.HarvestWild, wild = wild.key, position = wild.at }, wild.at); bool taken = farm.WildNear(wild.at, .1f).Count == 0; session.SaveWorld();
            disk = SaveSystem.ListSaves().First(s => s.id == world.id);
            SaveSystem.Current = disk; yield return Load();
            Check(farm.soil.Count == cells && farm.crops.Count == plants && farm.crops.TryGetValue(sample.id, out var back) && Mathf.Abs(back.growth - grew) < .02f, $"Soil, crops and growth survive a reload ({farm.soil.Count}, {farm.crops.Count})");
            Check(taken && farm.WildNear(wild.at, .1f).Count == 0, "A picked wild plant is still gone after the reload");

            // ponytail: one synthetic size; profile a real 40x40 field if farms ever grow past this
            for (int z = 0; z < 60; z++) for (int x = 0; x < 60; x++) { var c = corner + new Vector2Int(x, z + 8); farm.soil[c] = new SoilRecord { x = c.x, z = c.y, moisture = .7f }; }
            foreach (var c in farm.soil.Keys.ToList()) if (c.y >= corner.y + 8) Grown(CropKind.Wheat, FarmWorld.Row(farm.Centre(c)), .2f + (c.x & 15) / 12f);
            Stand(At(2, 0) + Vector3.back * 3, At(2, 8)); yield return new WaitForSeconds(1);
            input.view.transform.position = At(2, 5) + Vector3.up * 3; input.view.transform.LookAt(At(20, 30)); yield return new WaitForSeconds(1);
            var watch = System.Diagnostics.Stopwatch.StartNew(); farm.Advance(1); double step = watch.Elapsed.TotalMilliseconds;
            watch.Restart(); typeof(FarmView).GetMethod("Rebuild", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(farm.View, new object[] { input.view.transform.position }); double build = watch.Elapsed.TotalMilliseconds;
            Check(farm.crops.Count > 3000 && step < 4 && build < 25, $"{farm.crops.Count} crops step in {step:0.0} ms and rebuild in {build:0.0} ms, about once a second; {farm.View.Drawn} drawn");
            yield return Shot("06_large");

            var file = SaveSystem.Current; SaveSystem.Current = previous;
            yield return Load();
            SaveSystem.Delete(file); Note("Done"); Destroy(gameObject);
        }

        /// <summary>Ground the hoe must refuse, found on the real island.</summary>
        IEnumerator Refusals()
        {
            var terrain = Terrain.activeTerrain; var size = terrain.terrainData.size; var rng = new System.Random(5); bool wet = false, steep = false;
            for (int i = 0; i < 20000 && !(wet && steep); i++)
            {
                var p = farm.Ground(terrain.transform.position.x + size.x * (float)rng.NextDouble(), terrain.transform.position.z + size.z * (float)rng.NextDouble());
                if (farm.CanTill(FarmWorld.CellOf(p), out var why)) continue;
                wet |= why.Contains("water"); steep |= why.Contains("steep");
                if (i % 2000 == 0) yield return null;
            }
            Check(wet && steep, "Ground under water and steep slopes are refused");
        }

        /// <summary>A second farm that only listens must end up equal to this one, whatever happens here.</summary>
        void Mirror(SaveData world)
        {
            var current = SaveSystem.Current; SaveSystem.Current = new SaveData();
            var guest = new GameObject("Mirror farm").AddComponent<FarmWorld>(); FarmOp asked = null; guest.Request = op => asked = op; guest.Begin(null, null); SaveSystem.Current = current;
            void Page(Action<BinaryWriter> page) { using var m = new MemoryStream(); using var w = new BinaryWriter(m); page(w); w.Flush(); m.Position = 0; using var r = new BinaryReader(m); guest.Apply(r); if (m.Position != m.Length) Check(false, "The guest reads a whole page"); }
            bool Same() => guest.soil.Count == farm.soil.Count && guest.crops.Count == farm.crops.Count && farm.soil.All(s => guest.soil.TryGetValue(s.Key, out var g) && Mathf.Abs(g.moisture - s.Value.moisture) < .02f)
                && farm.crops.All(c => guest.crops.TryGetValue(c.Key, out var g) && g.kind == c.Value.kind && g.dead == c.Value.dead && Mathf.Abs(g.growth - c.Value.growth) < .02f);
            foreach (var page in farm.Snapshot()) Page(page);
            Check(Same(), "A joining guest receives the whole farm");
            var sent = farm.Share; int pages = 0; farm.Share = p => { pages++; Page(p); };
            farm.Flush(); pages = 0; farm.Flush(); Check(pages == 0, "Nothing is sent while nothing changes");
            var plant = farm.crops.Values.First(c => c.Ripe); Do(FarmOpKind.Harvest, new Vector3(plant.x, 0, plant.z), ItemId.None, CropKind.None, plant.id); farm.Advance(600); farm.Flush();
            Check(pages == 1 && Same(), "Harvests, growth and drying reach the guest as one page");
            guest.Submit(new FarmOp { kind = FarmOpKind.Clear, id = farm.crops.Keys.First() }, default);
            Check(asked != null && Same() && guest.Execute(asked, default).Count == 0, "A guest only asks; it changes nothing itself");
            farm.Share = sent; DestroyImmediate(guest.gameObject);
        }
    }
}
#endif

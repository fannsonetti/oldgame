#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// Enter a procedural world from the menu, then run PRIMAL/World/Play a Procedural World: a first day through the game's own actions
    /// (gather, craft, fell, build, farm, eat, drink, weather, fight, wounds, the status panel), then the world is saved, left, loaded
    /// from disk twice and compared. Results: Temp/PrimalValidation/ProceduralPlay/results_[km2].txt.
    /// </summary>
    public sealed class ProceduralPlayChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/ProceduralPlay";
        readonly List<string> results = new List<string>(); string file;
        GameplaySession session; PlayerMotor player; Inventory pack; PlayerSurvival survival; AnatomicalHealth health; PlayerInteraction hands; PlayerCrafting crafting; LocalPlayerInput input; GameplayHud hud;
        ResourceField field; BuildingWorld builds; Vector3 home;

        [UnityEditor.MenuItem("PRIMAL/World/Play a Procedural World (Play Mode)")]
        static void Run() { if (Application.isPlaying && SaveSystem.Current?.IsProcedural == true) new GameObject("Procedural play checks").AddComponent<ProceduralPlayChecks>(); else Debug.LogError("Enter a procedural world first."); }

        void Check(bool ok, string message) { results.Add((ok ? "PASS " : "FAIL ") + message); File.WriteAllLines(file, results); if (!ok) Debug.LogError("[Procedural play] " + message); }
        void Note(string message) { results.Add("NOTE " + message); File.WriteAllLines(file, results); }

        void Bind()
        {
            player = session.Players[0]; pack = player.GetComponent<Inventory>(); survival = player.GetComponent<PlayerSurvival>(); health = player.GetComponent<AnatomicalHealth>(); hands = player.GetComponent<PlayerInteraction>();
            crafting = player.GetComponent<PlayerCrafting>(); input = player.GetComponent<LocalPlayerInput>(); hud = FindObjectOfType<GameplayHud>(); field = session.ResourceNodes; builds = session.Buildings;
            // the checks hold the controls: an unfocused editor counts as no input at all
            input.enabled = false; typeof(LocalPlayerInput).GetField("active", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(input, true);
        }

        IEnumerator Load()
        {
            var op = SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex); while (!op.isDone) yield return null;
            do { session = FindObjectOfType<GameplaySession>(); yield return null; } while (!session || !session.Ready || !session.Players.ContainsKey(0));
            yield return new WaitForSeconds(1); Bind();
        }

        Vector3 Ground(Vector3 p) { p.y = session.environment.GroundHeight(p.x, p.z); return p; }
        void Stand(Vector3 by, float off = .6f) { var p = Ground(by + new Vector3(0, 0, -off)); p.y = Mathf.Max(p.y, by.y - .3f); player.Teleport(p + Vector3.up * .05f, Quaternion.identity); }
        string Panel() => string.Join(" | ", hud.GetComponentsInChildren<Text>(true).Where(t => t.enabled && t.transform.parent && t.transform.parent.name == "Status panel").Select(t => t.text));
        static string Print(ItemStack[] slots) => string.Join(",", slots.Select(s => $"{s.item}:{s.count}:{s.craftWear}:{s.dull}:{s.water}"));
        BuildingPiece Build(string id, Vector3 at)
        {
            var before = new HashSet<uint>(builds.pieces.Keys); builds.Execute(new BuildOp { kind = BuildOpKind.Place, def = id, position = Ground(at), rotation = Quaternion.identity, amount = 1 }, at);
            return builds.pieces.Values.FirstOrDefault(p => !before.Contains(p.Id));
        }

        IEnumerator Gather(ItemId item, int count, float range)
        {
            int had = pack.Count(item); float far = 0;
            for (int tries = 0; tries < 12 && pack.Count(item) < had + count; tries++)
            {
                var s = field.sources.Where(x => x.IsPickup && x.item == item && x.remaining > 0 && !x.timber).OrderBy(x => (x.position - home).sqrMagnitude).FirstOrDefault();
                if (s == null) break; far = Mathf.Max(far, Vector3.Distance(s.position, home)); Stand(s.position); yield return new WaitForSeconds(.4f);
                if (hands.TryPickup(s)) for (float end = Time.time + 3; hands.PickingUp && Time.time < end;) yield return null; else yield return null;
            }
            Check(pack.Count(item) >= had + count, $"Gathered {pack.Count(item) - had} {Items.Name(new ItemStack { item = item, count = 1 })} by hand, at most {far:0} m from the arrival"); Check(far < range, $"  within {range:0} m");
        }

        IEnumerator Craft(string id)
        {
            var recipe = CraftingCatalog.Find(id); var make = recipe.outputs[0].Item; int had = pack.Count(make); bool began = crafting.StartCraft(recipe, 0);
            for (float end = Time.time + recipe.seconds + 4; crafting.Busy && Time.time < end;) yield return null;
            Check(began && pack.Count(make) > had, $"Crafted {recipe.id}" + (began ? "" : ": " + crafting.Notice));
        }

        IEnumerator Start()
        {
            Application.runInBackground = true; DontDestroyOnLoad(gameObject); Directory.CreateDirectory(Folder); file = $"{Folder}/results_{SaveSystem.Current.world.sizeKm2}.txt";
            session = FindObjectOfType<GameplaySession>(); Bind(); home = player.transform.position; var save = SaveSystem.Current;

            // ---------------------------------------------------------- arrival
            string land = WorldRegions.Name(WorldRegions.At(Terrain.activeTerrain, home)); Check(land.Contains("rass") || land.Contains("eadow"), "The arrival is in grassland: " + land); Check(Mathf.Abs(home.y - Ground(home).y) < 1 && !PlayerSurvival.WaterAt(home, out _, out _), "The player stands on dry ground");
            Check(!health.creative && pack.slots.Take(Inventory.Carry).Count(s => !s.Empty) <= 3, "A survival start: hands nearly empty");

            // ---------------------------------------------------------- gather and craft by hand
            yield return Gather(ItemId.Stick, 4, 200); yield return Gather(ItemId.Flint, 3, 400); yield return Gather(ItemId.Stone, 3, 400);
            int fiber = 0; foreach (var bush in field.sources.Where(s => s.IsBush && !s.berryBush && s.bush.berries == 0).OrderBy(s => (s.position - home).sqrMagnitude).Take(5).ToList()) for (int i = 0; i < 12; i++) { var got = field.UseBush(bush, true); if (got.Empty) break; if (pack.Add(got) && got.item == ItemId.Fiber) fiber++; }
            Check(fiber >= 12, $"Five bushes give {fiber} fibre");
            var berry = field.sources.Where(s => s.IsBush && s.bush.berries > 0).OrderBy(s => (s.position - home).sqrMagnitude).FirstOrDefault(); Check(berry != null && Vector3.Distance(berry.position, home) < 200, "Berries grow within 200 m");
            ItemId fruit = ItemId.None; if (berry != null) { var got = field.UseBush(berry, false); if (!got.Empty) { fruit = got.item; pack.Add(got); } }
            var mind = player.GetComponent<PlayerKnowledge>(); Note($"Level {mind.State.Level}, {mind.State.xp:0.#} XP, {mind.State.Points} points after gathering"); Check(mind.Learn(KnowledgeCatalog.Engram("cord")), "A new survivor can learn cord at once");
            yield return Craft("cord"); yield return Craft("cord"); yield return Craft("hand_axe");

            // ---------------------------------------------------------- fell a tree, trim it, cut it
            var tree = field.sources.Where(s => s.punch && s.label == "Tree" && s.visual && s.visual.GetComponent<TrunkShape>() && s.landmark == null).OrderBy(s => (s.position - home).sqrMagnitude).First(); int treeId = tree.id; var treeAt = tree.position;
            Note($"Nearest tree {Vector3.Distance(treeAt, home):0} m away"); Stand(treeAt, 1.6f); yield return new WaitForSeconds(.6f); var had = new HashSet<int>(field.Timber.pieces.Keys); int blows = 0;
            while (blows < 400 && field.sources.Contains(tree) && field.Use(tree, player.transform.position, out _, ItemId.HandAxe, treeAt + Vector3.up)) blows++;
            Check(!field.sources.Contains(tree) && field.sources.Any(s => s.id == treeId && s.IsStump), $"A hand axe fells a tree ({blows} blows) and leaves its stump"); player.Teleport(Ground(treeAt + new Vector3(-9, 0, -9)), Quaternion.identity);
            var top = field.Timber.pieces.Values.FirstOrDefault(p => !had.Contains(p.id) && !p.stump); for (float end = Time.time + 25; top && !top.Settled && Time.time < end;) yield return null;
            Check(top && top.Settled, "The trunk comes to rest"); int sticks = field.sources.Count(s => s.id >= TimberYard.FirstId && s.item == ItemId.Stick);
            for (int i = 0; i < 400 && top && top.HasCrown; i++) field.Timber.Strike(top, top.Point(top.height), player.transform.position, 1);
            Check(top && !top.HasCrown && field.sources.Count(s => s.id >= TimberYard.FirstId && s.item == ItemId.Stick) > sticks, "Cutting off the crown leaves sticks"); float cut = top ? top.y0 + 1.2f / top.Scale : 0;
            for (int i = 0; i < 800 && top; i++) if (!field.Timber.Strike(top, top.Point(cut), player.transform.position, 2)) break;
            yield return new WaitForSeconds(5); var logs = field.Timber.pieces.Values.Where(p => !had.Contains(p.id) && !p.stump).ToList(); Check(logs.Count >= 2 && logs.All(p => p.Settled), $"Cut through, it lies in {logs.Count} lengths");
            var half = logs.OrderByDescending(p => p.Length).First(); field.Timber.Strike(half, half.Centre, player.transform.position, 1); Check(half.cutting.Count == 1, "Another cut is begun and left");
            var light = logs.FirstOrDefault(p => p.pickup != null && p.pickup.item == ItemId.Log); if (light) { var reward = default(ItemStack[]); Check(field.Use(light.pickup, light.Centre, out reward) && reward[0].timber != null, "A length can be taken as a log"); yield return null; if (reward != null) { field.DropLog(Ground(home + new Vector3(6, 0, -6)) + Vector3.up * .1f, reward[0].timber); yield return new WaitForSeconds(4); } }

            // ---------------------------------------------------------- camp
            while (mind.State.Level < 20) mind.Gain(50); foreach (string known in new[] { "campfire", "workbench" }) Check(mind.Learn(KnowledgeCatalog.Engram(known)), $"Learned {known} with engram points ({mind.CanLearn(KnowledgeCatalog.Engram(known))})");
            var fire = Build("campfire", home + new Vector3(-6, 0, -3)); Check(fire && fire.Complete, "A campfire stands"); var bench = Build("crafting_station", home + new Vector3(-9, 0, 2)); Check(bench && bench.Complete, "A workbench stands");
            var farm = session.Farm; var cell = Vector2Int.zero; bool field1 = false; for (int r = 4; r < 60 && !field1; r += 3) for (int k = 0; k < 12 && !field1; k++) { cell = FarmWorld.CellOf(home + Quaternion.Euler(0, k * 30, 0) * Vector3.forward * r); field1 = farm.CanTill(cell, out _); }
            var plot = farm.Centre(cell); farm.Execute(new FarmOp { kind = FarmOpKind.Till, position = plot, tool = ItemId.StoneHoe }, plot); var row = FarmWorld.Row(plot); farm.Execute(new FarmOp { kind = FarmOpKind.Plant, crop = CropKind.Wheat, position = row }, row); Check(field1 && farm.soil.Count == 1 && farm.crops.Count == 1, "A field near the camp takes a seed");

            // ---------------------------------------------------------- food and water
            survival.hunger = .5f; survival.thirst = .5f; int slot = System.Array.FindIndex(pack.slots, s => s.item == fruit && !s.Empty); Check(fruit != ItemId.None && survival.Eat(pack, slot) && survival.hunger > .5f, "Eating berries helps hunger");
            Vector3? fresh = null; for (float r = 10; r < 400 && fresh == null; r += 6) for (int k = 0; k < 72 && fresh == null; k++) { var p = Ground(home + Quaternion.Euler(0, k * 5, 0) * Vector3.forward * r); if (PlayerSurvival.FreshWaterAt(p, out _)) fresh = p; }
            Check(fresh != null && Vector3.Distance(fresh.Value, home) < 300, $"Fresh water {(fresh == null ? -1 : Vector3.Distance(fresh.Value, home)):0} m from the arrival");
            if (fresh != null) { player.Teleport(fresh.Value + Vector3.up * .05f, Quaternion.identity); yield return new WaitForSeconds(.5f); bool wet = PlayerSurvival.FreshWaterAt(player.transform.position, out float clean); Check(wet && survival.Drink(clean) && survival.thirst > .5f, $"Drinking from it helps thirst (cleanliness {clean:0.0})"); survival.sickness = 0; }

            // ---------------------------------------------------------- weather and temperature
            var climate = player.GetComponent<PlayerTemperature>(); player.Teleport(Ground(home + new Vector3(12, 0, 12)) + Vector3.up * .05f, Quaternion.identity); climate.wetness = 0; session.Weather.Change(WeatherKind.HeavyRain, 0); for (int i = 0; i < 4; i++) { session.Weather.Tick(.5f); yield return new WaitForSeconds(.6f); }
            float before = climate.Felt; Check(WeatherSystem.Name(session.Weather.Sample(player.transform.position).kind) == "Heavy rain", "Heavy rain falls"); for (int i = 0; i < 400; i++) climate.Simulate(.25f); Check(climate.wetness > .3f && climate.Felt < before + .5f, $"It soaks and cools the player (wet {climate.wetness:0.00}, felt {before:0.0} to {climate.Felt:0.0} C)");
            yield return new WaitForSeconds(.5f); Check(Panel().Contains("Heavy rain") && Panel().Contains("feels") && Panel().Contains("Day "), "The panel shows weather, felt temperature and the hour: " + Panel());

            // ---------------------------------------------------------- a fight, wounds and their care
            var wolf = session.Animals.Spawn(session.Animals.Species("Wolf"), Ground(player.transform.position + new Vector3(0, 0, 7)), 180); float whole = Enumerable.Range(0, 6).Sum(i => health.GetNormalized((BodyPart)i)); for (float end = Time.time + 25; Time.time < end && Enumerable.Range(0, 6).Sum(i => health.GetNormalized((BodyPart)i)) >= whole;) yield return null;
            Check(Enumerable.Range(0, 6).Sum(i => health.GetNormalized((BodyPart)i)) < whole, "A wolf attacks and wounds the player"); session.Animals.Strike(wolf.id, ItemId.Spear, 200); yield return null; Check(wolf.dead || !session.Animals.animals.Contains(wolf), "The wolf can be killed");
            if (!Enumerable.Range(0, 6).Any(i => health.Bleeding((BodyPart)i) > 0)) Combat.Strike(health, BodyPart.LeftArm, ItemId.BoneKnife, 18, player.transform.position + Vector3.up); var part = (BodyPart)Enumerable.Range(0, 6).First(i => health.Bleeding((BodyPart)i) > 0); health.Infect(part, .3f);
            yield return new WaitForSeconds(.5f); Check(Panel().Contains("Bleeding") && Panel().Contains("Infected"), "The panel names the bleeding and the infected part: " + Panel()); var free = System.Array.FindIndex(pack.slots, 0, Inventory.Carry, s => s.Empty); pack.slots[free] = new ItemStack { item = ItemId.Bandage, count = 2 }; pack.Touch();
            bool dressed = hands.Treat(free, part); for (float end = Time.time + 8; hands.IsTreating && Time.time < end;) yield return null; yield return new WaitForSeconds(.2f); Check(dressed && health.Bandaged(part), "A bandage goes on the wound");
            int axe = System.Array.FindIndex(pack.slots, s => s.item == ItemId.HandAxe); if (axe >= Inventory.HotbarSize) { pack.Move(axe, 1); axe = 1; } if (axe >= 0) { pack.Condition(axe, 5, 3); hud.SelectSlot(axe); } yield return new WaitForSeconds(.5f); Check(axe >= 0 && Panel().Contains("Hand axe") && Panel().Contains("edge"), "The panel shows the tool in hand and its condition: " + Panel());
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot($"{Folder}/panel_{save.world.sizeKm2}.png"); yield return new WaitForSeconds(.5f);

            // ---------------------------------------------------------- across the world: streaming and memory
            var terrain = Terrain.activeTerrain; float across = terrain.terrainData.size.x; long least = long.MaxValue, most = 0; double slowest = 0; int stops = 0; var rng = new System.Random(3);
            for (int i = 0; i < 400 && stops < 24; i++)
            {
                var p = Ground(terrain.transform.position + new Vector3((float)rng.NextDouble(), 0, (float)rng.NextDouble()) * across); if (p.y < WorldGen.WorldPlan.SeaLevel + 1 || PlayerSurvival.WaterAt(p, out _, out _)) continue;
                player.Teleport(p + Vector3.up * .05f, Quaternion.identity); stops++; for (float end = Time.realtimeSinceStartup + 2.5f; Time.realtimeSinceStartup < end;) { yield return null; slowest = System.Math.Max(slowest, Time.unscaledDeltaTime); }
                long now = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20; least = System.Math.Min(least, now); most = System.Math.Max(most, now); if (player.transform.position.y < p.y - 2) Check(false, $"Fell through the ground at {p}");
            }
            Check(stops == 24 && most < 4096, $"24 places across the world hold the player; memory {least} to {most} MB, graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB, slowest frame {slowest * 1000:0} ms"); player.Teleport(home, Quaternion.identity); yield return new WaitForSeconds(2);

            // ---------------------------------------------------------- save, leave, load, twice
            string id = save.id; var ids = new List<int> { treeId }; string first = null;
            for (int round = 1; round <= 2; round++)
            {
                string bag = Print(pack.slots); float hunger = survival.hunger, wet = climate.wetness; string built = string.Join(",", builds.pieces.Values.OrderBy(p => p.Id).Select(p => p.def.id + p.Id)); var timber = Timbers(); int soil = farm.soil.Count, crops = farm.crops.Count; double phase = session.clock.Phase; int parts = Enumerable.Range(0, 6).Count(i => health.Bandaged((BodyPart)i)); var kind = session.Weather.Kind;
                session.MarkDirty(); session.SaveWorld(); var disk = SaveSystem.ListSaves().First(s => s.id == id); Check(disk.land == save.land && disk.seed == save.seed && disk.world.sizeKm2 == save.world.sizeKm2, $"Save {round}: the file keeps the land"); Note($"File {new FileInfo(Path.Combine(SaveSystem.Folder, id + ".json")).Length / 1024} KB, {disk.timber.Count} timbers, {disk.spent.Count} taken");
                SaveSystem.Current = disk; yield return Load(); farm = session.Farm; climate = player.GetComponent<PlayerTemperature>();
                Check(Vector3.Distance(Ground(home), home) < 1, $"Load {round}: the same ground"); Check(Print(pack.slots) == bag, "  the same pack"); Check(string.Join(",", builds.pieces.Values.OrderBy(p => p.Id).Select(p => p.def.id + p.Id)) == built, "  the same buildings: " + built);
                Check(Mathf.Abs(survival.hunger - hunger) < .03f && Mathf.Abs(climate.wetness - wet) < .1f && Enumerable.Range(0, 6).Count(i => health.Bandaged((BodyPart)i)) == parts, "  the same body, hunger and wetness"); Check(System.Math.Abs(session.clock.Phase - phase) < .02 && session.Weather.Kind == kind, "  the same hour and weather");
                Check(farm.soil.Count == soil && farm.crops.Count == crops, "  the same field"); var now = Timbers(); Check(Same(timber, now, out string how), "  the same timber: " + how);
                player.Teleport(Ground(treeAt + new Vector3(-6, 0, -6)) + Vector3.up * .05f, Quaternion.identity); yield return new WaitForSeconds(3); Check(field.sources.Count(s => s.id == treeId) == 1 && field.sources.First(s => s.id == treeId).IsStump, "  the felled tree is still a stump");
                if (round == 1) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot($"{Folder}/timber_{save.world.sizeKm2}.png"); first = now.Count + ""; } player.Teleport(home, Quaternion.identity); yield return new WaitForSeconds(1);
            }
            Note("Done"); Destroy(gameObject);
        }

        Dictionary<int, (Vector3 at, float length, bool stump, int cuts)> Timbers() => field.Timber.pieces.Values.Where(p => p && (p.id >= TimberYard.FirstId || p.id < 0)).ToDictionary(p => p.id, p => (p.Centre, p.Length, p.stump, p.cutting.Count));
        static bool Same(Dictionary<int, (Vector3 at, float length, bool stump, int cuts)> a, Dictionary<int, (Vector3 at, float length, bool stump, int cuts)> b, out string how)
        {
            float moved = 0; bool same = a.Count == b.Count; foreach (var p in a) if (b.TryGetValue(p.Key, out var q)) { moved = Mathf.Max(moved, Vector3.Distance(p.Value.at, q.at)); same &= Mathf.Abs(p.Value.length - q.length) < .01f && p.Value.stump == q.stump && p.Value.cuts == q.cuts; } else same = false;
            how = $"{a.Count} pieces before, {b.Count} after, moved at most {moved:0.00} m"; return same && moved < .1f;
        }
    }
}
#endif

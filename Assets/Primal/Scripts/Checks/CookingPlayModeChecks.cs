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
    /// Play the Game scene, then run PRIMAL/Check Cooking: kill, ragdoll, carry, hang, skin, butcher, portion, cook, eat,
    /// save and reload, and the guest mirror. Results and pictures go to Temp/PrimalValidation/Cooking.
    /// The world's save file is never written; everything made is removed.
    /// </summary>
    public sealed class CookingPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Cooking";
        readonly List<string> results = new List<string>();
        GameplaySession session; FoodWorld food; BuildingWorld builds; PlayerMotor player; Inventory pack; Camera shot;

        [UnityEditor.MenuItem("PRIMAL/Check Cooking (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Cooking checks").AddComponent<CookingPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Cooking checks] " + message);
        }
        void Note(string message) { results.Add("NOTE " + message); File.WriteAllLines(Folder + "/results.txt", results); }

        void Picture(string name, Vector3 target, float distance, Vector3 from)
        {
            if (!shot) { shot = new GameObject("Check camera").AddComponent<Camera>(); shot.enabled = false; shot.fieldOfView = 45; shot.nearClipPlane = .05f; }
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
        internal static bool SpitPlaybackCheck()
        {
            var def = BuildingDefinition.Find("cooking_spit_1");
            var initial = new BuildingRecord { placed = def.Components.Length, seated = def.Components[def.SpitComponent].hits };
            var guest = BuildingPiece.Create(def, initial, null);
            try
            {
                float Angle()
                {
                    var q = guest.SpitRotor.localRotation;
                    return 2 * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg;
                }

                guest.QueueSpit(new BuildingRecord { spitAt = 10, spitRemaining = 90 });
                for (int frame = 1; frame <= 150; frame++)
                {
                    if (frame == 105) guest.QueueSpit(new BuildingRecord { spitAt = 11, spitAngle = 90 });
                    guest.AnimateSpit(.01f);
                    float expected = 90 * Mathf.Clamp01(frame * .01f - .18f);
                    if (Mathf.Abs(Mathf.DeltaAngle(Angle(), expected)) > .02f) return false;
                }

                guest.QueueSpit(new BuildingRecord { spitAt = 20, spitAngle = 90, spitRemaining = 90 });
                for (int frame = 1; frame <= 170; frame++)
                {
                    if (frame == 33) guest.QueueSpit(new BuildingRecord { spitAt = 20.25, spitAngle = 112.5f, spitRemaining = 67.5f, spitSpinning = true });
                    if (frame == 140) guest.QueueSpit(new BuildingRecord { spitAt = 21.3, spitAngle = 207 });
                    guest.AnimateSpit(.01f);
                    float expected = 90 + 90 * Mathf.Clamp(frame * .01f - .18f, 0, 1.3f);
                    if (Mathf.Abs(Mathf.DeltaAngle(Angle(), expected)) > .02f) return false;
                }
                return true;
            }
            finally { Destroy(guest.gameObject); }
        }

        void Quarter(BuildingPiece spit)
        {
            builds.Execute(new BuildOp { kind = BuildOpKind.SpitPress, piece = spit.Id }, spit.transform.position);
            builds.Execute(new BuildOp { kind = BuildOpKind.SpitRelease, piece = spit.Id }, spit.transform.position);
        }

        List<ItemStack> Do(FoodOpKind kind, uint id, int part = 0, float amount = 0) =>
            food.Execute(new FoodOp { kind = kind, id = id, part = part, amount = amount }, food.Where(food.records[id]));
        FoodRecord Put(FoodData data, BuildingPiece station)
        {
            var before = new HashSet<uint>(food.records.Keys);
            var back = food.Execute(new FoodOp { kind = FoodOpKind.Place, food = data, station = station.Id, position = station.transform.position }, station.transform.position);
            if (back.Count > 0) return null;
            return food.records.Values.FirstOrDefault(r => !before.Contains(r.id));
        }
        IEnumerator Settle(FoodRecord r) { for (float t = 0; t < 14 && !r.settled; t += Time.deltaTime) yield return null; }

        IEnumerator Load()
        {
            var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            while (!op.isDone) yield return null;
            do { session = FindObjectOfType<GameplaySession>(); yield return null; } while (!session || !session.Ready || !session.Players.ContainsKey(0));
            food = session.Food; builds = session.Buildings; player = session.Players[0]; pack = player.GetComponent<Inventory>(); Teach(player);
            yield return new WaitForSeconds(.5f);
        }

        /// <summary>The builder knows every engram: what is learned, and when, is not this check's business.</summary>
        internal static void Teach(PlayerMotor player) { var known = player.GetComponent<PlayerKnowledge>().State.learned; foreach (var e in KnowledgeCatalog.Engrams) if (!known.Contains(e.id)) known.Add(e.id); }

        // The real thing: a temporary world written to disk, left, and loaded again; then deleted.
        IEnumerator Persistence()
        {
            DontDestroyOnLoad(gameObject);
            var previous = SaveSystem.Current;
            var world = SaveSystem.Create("Cooking check (temporary)", "1", 1);
            SaveSystem.Current = world;
            yield return Load();
            var wildlife = session.Animals; var home = player.transform.position;
            var at = home + new Vector3(2, 0, 2); at.y = session.environment.GroundHeight(at.x, at.z);
            var wolf = wildlife.Spawn(wildlife.Species("Wolf"), at, 30); yield return new WaitForSeconds(.3f);
            wildlife.Kill(wolf.id); var corpse = food.CorpseOf(wolf.id);
            yield return Settle(corpse); var lay = wolf.Centre; int wolfId = wolf.id;
            var table = Build("butchering_table", home + new Vector3(5, 0, 4)); var fire = Build("campfire", home + new Vector3(-5, 0, 4));
            var rabbit = FoodData.Carcass("Rabbit"); rabbit.skinned = true;
            var onTable = Put(rabbit, table); yield return Settle(onTable);
            Do(FoodOpKind.Cut, onTable.id, 2); yield return null; yield return Settle(onTable);
            var layTable = food.Body(onTable.id).Bounds.center;
            fire.state.wood = 4; fire.state.lit = true; builds.Commit(fire);
            var spit = Build("cooking_spit_1", fire.transform.position);
            var cut = Put(FoodData.Cut("Wolf", "HindLeg_L"), spit); Quarter(spit); yield return new WaitForSeconds(6);
            pack.Add(FoodData.Cut("Rabbit", "Torso").Stack()); pack.CarryCarcass(FoodData.Carcass("Wolf"));
            player.GetComponent<PlayerSurvival>().sickness = 50;
            float brown = cut.food.cooking[0].brown.Max(); int count = food.records.Count; uint cutId = cut.id, tableId = onTable.id;
            session.MarkDirty(); session.SaveWorld();
            var onDisk = SaveSystem.ListSaves().Find(s => s.id == world.id);
            Check(onDisk != null && onDisk.food.Count == count && onDisk.carriedCarcass.species == "Wolf", "The world file holds the food");
            SaveSystem.Current = onDisk;
            yield return Load();
            Check(food.records.Count == count && food.records.ContainsKey(cutId) && Mathf.Abs(food.records[cutId].turn - 90) < .01f && food.records[cutId].food.cooking[0].brown.Max() >= brown, "Cooking and turning persist across a reload");
            var back = session.Animals.Find(wolfId);
            Check(back && back.dead && back.Settled && Vector3.Distance(back.Centre, lay) < .15f, $"An untouched body lies where it settled ({(back ? Vector3.Distance(back.Centre, lay) : -1):F2} m off)");
            yield return new WaitForSeconds(.5f);
            var again = food.Body(tableId);
            Check(again && food.records[tableId].food.Removed(2) && Vector3.Distance(again.Bounds.center, layTable) < .1f, "A part-butchered carcass returns as it lay");
            Check(pack.CarryingCarcass && pack.slots.Any(s => s.item == ItemId.RawMeat && s.food.cut == "Torso") && player.GetComponent<PlayerSurvival>().sickness > 30, "Pack, shoulder and illness persist");
            ScreenCapture.CaptureScreenshot(Folder + "/15_reloaded.png"); yield return new WaitForSeconds(.5f);
            var file = SaveSystem.Current;
            SaveSystem.Current = previous; file.remote = false;
            yield return Load();
            SaveSystem.Delete(file);
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder);
            Check(SpitPlaybackCheck(), "Guest tap and hold use the same continuous angular speed with staggered packet arrival");
            session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            player = session.Players[0]; pack = player.GetComponent<Inventory>(); Teach(player);
            var health = player.GetComponent<AnatomicalHealth>(); var survival = player.GetComponent<PlayerSurvival>();
            var butcher = player.GetComponent<PlayerButcher>(); var body = player.GetComponentInChildren<CharacterPresentation>();
            food = session.Food; builds = session.Buildings; var wildlife = session.Animals;
            var savedSlots = (ItemStack[])pack.slots.Clone(); var savedCarcass = pack.Carcass;
            var savedWorld = SaveSystem.Current; SaveSystem.Current = null;   // nothing from here reaches the world file
            wildlife.populate = false;
            foreach (var a in wildlife.animals.ToArray()) wildlife.Remove(a);
            Array.Clear(pack.slots, 0, pack.slots.Length); pack.ReleaseCarcass(); pack.ReleaseLog(); pack.Touch();
            yield return new WaitForSeconds(1);
            var home = player.transform.position;

            // ---------------------------------------------------------- simulation
            float Cooked(float thickness, float fire, bool rotate, out float burn, out float browned)
            {
                var s = new CookState(); float time = 0, turn = 0;
                while (s.done < 1 && time < 1200) { Cooking.Tick(s, thickness, fire, turn, 1); time++; if (rotate) turn += 30; }
                burn = s.burn.Max(); browned = CookState.Mean(s.brown); return time;
            }
            float lowT = Cooked(.15f, .35f, true, out float lowBurn, out float lowBrown), midT = Cooked(.15f, .6f, true, out float midBurn, out _);
            float highT = Cooked(.15f, 1f, false, out float highBurn, out _), rabbitT = Cooked(.08f, .6f, true, out _, out _), chunkT = Cooked(.05f, .6f, true, out _, out _);
            Note($"cooked through: wolf joint low {lowT}s (burn {lowBurn:F2}, brown {lowBrown:F2}), medium {midT}s (burn {midBurn:F2}), high unturned {highT}s (burn {highBurn:F2}); rabbit {rabbitT}s; chunk {chunkT}s");
            Check(lowT < 900 && lowBurn < .3f, "A low fire cooks a thick joint through without burning it");
            Check(highT < lowT && highBurn > .9f, "A high unturned fire burns the outside by the time the middle is done");
            Check(chunkT < rabbitT && rabbitT < midT * .75f, "Smaller and thinner cooks faster");
            var carry = new CookState(); for (int i = 0; i < 60; i++) Cooking.Tick(carry, .12f, 1, 0, 1);
            float atRemoval = carry.core; for (int i = 0; i < 30; i++) Cooking.Tick(carry, .12f, 0, 0, 1); float after = carry.core;
            for (int i = 0; i < 1500; i++) Cooking.Tick(carry, .12f, 0, 0, 1);
            Check(after > atRemoval + 1 && carry.core < 30, $"Heat carries on cooking off the fire ({atRemoval:F0} to {after:F0} C), then cools ({carry.core:F0} C)");
            var one = new CookState(); for (int i = 0; i < 40; i++) Cooking.Tick(one, .1f, .8f, 0, 1);
            Check(one.brown[2] > one.brown[0] + .2f, "Only the side facing the fire browns quickly");

            // ---------------------------------------------------------- death, ragdoll, pickup
            var rabbitKind = wildlife.Species("Rabbit"); var wolfKind = wildlife.Species("Wolf");
            var at = home + new Vector3(3, 0, 2); at.y = session.environment.GroundHeight(at.x, at.z);
            var rabbit = wildlife.Spawn(rabbitKind, at, 0); yield return new WaitForSeconds(.5f);
            var died = rabbit.transform.position; wildlife.Strike(rabbit.id, ItemId.Club, 100, Vector3.right * 3);
            var rr = food.CorpseOf(rabbit.id);
            Check(rabbit.dead && rr != null, "A dead rabbit becomes a body that can be taken");
            for (float t = 0; t < 12 && !rabbit.Settled; t += Time.deltaTime) yield return null;
            yield return null;
            Check(rabbit.Settled && rr.settled && rr.at.Length > 0, "The ragdoll freezes once settled");
            Check(rabbit.Centre.x > died.x + .05f, $"The blow threw it the way it came ({rabbit.Centre.x - died.x:F2} m)");
            Picture("1_rabbit_dead", rabbit.Centre, 1.4f, new Vector3(1, .7f, -1));
            var got = Do(FoodOpKind.Take, rr.id);
            Check(got.Count == 1 && got[0].item == ItemId.Carcass && got[0].food.species == "Rabbit", "Picking it up gives the carcass");
            butcher.Receive(got[0]); yield return null;
            int rabbitSlot = Array.FindIndex(pack.slots, s => s.item == ItemId.Carcass);
            Check(rabbitSlot >= 0 && !wildlife.animals.Contains(rabbit), "A rabbit goes in the pack and its body leaves the world");
            Check(ItemIcons.Get(pack.slots[rabbitSlot]), "Carcass icon renders");

            var wat = home + new Vector3(-4, 0, 3); wat.y = session.environment.GroundHeight(wat.x, wat.z);
            var wolf = wildlife.Spawn(wolfKind, wat, 90); yield return new WaitForSeconds(.5f);
            wildlife.Kill(wolf.id); var wr = food.CorpseOf(wolf.id);
            for (float t = 0; t < 12 && !wolf.Settled; t += Time.deltaTime) yield return null;
            yield return null;
            Picture("2_wolf_dead", wolf.Centre, 3, new Vector3(1, .8f, -1));
            player.Teleport(wolf.Centre + new Vector3(0, .3f, -1.2f), Quaternion.identity);
            var hud = FindObjectOfType<GameplayHud>(); hud.EmptyHands(false); yield return null;
            butcher.Receive(Do(FoodOpKind.Take, wr.id)[0]); yield return new WaitForSeconds(1);
            Check(pack.CarryingCarcass && pack.Carcass.species == "Wolf" && body.Held == ItemId.Carcass, "A dead wolf is carried over the shoulder");
            Check(pack.HaulEffort > .2f && !pack.CarryLog(TimberData.Standard), "The load slows its carrier and fills both arms");
            Picture("3_wolf_carried", player.transform.position + Vector3.up * 1.2f, 3, new Vector3(1, .3f, .6f));

            // ---------------------------------------------------------- stations
            var spot = home + new Vector3(0, 0, 6);
            var frame = Build("skinning_frame", spot); var table = Build("butchering_table", spot + new Vector3(4, 0, 0)); var fire = Build("campfire", spot + new Vector3(-4, 0, 0));
            Check(frame && table && fire && frame.Complete && table.Complete && fire.Complete, "Frame, table and campfire build");
            foreach (var id in new[] { "lean_to", "bed", "crafting_station", "drying_rack", "storage_rack", "stairs", "log_steps", "fence", "gate" })
            {
                var d = BuildingDefinition.Find(id);
                if (!d || !d.Model || Enumerable.Range(0, d.Components.Length).Any(c => d.ComponentMesh(c).vertexCount == 0)) Check(false, id + " uses its model");
            }
            int n = 0;
            foreach (var id in new[] { "lean_to", "bed", "crafting_station", "drying_rack", "storage_rack", "stairs", "log_steps", "fence", "gate" }) Build(id, spot + new Vector3(-14 + 4 * n++, 0, 9));
            yield return null;
            Picture("4_structures", spot + new Vector3(0, 1, 9), 17, new Vector3(0, .5f, -1));
            Picture("4b_structures_back", spot + new Vector3(0, 1, 9), 17, new Vector3(-.4f, .5f, 1));
            player.Teleport(spot + new Vector3(0, .5f, -2), Quaternion.identity);

            var wolfData = pack.Carcass; pack.ReleaseCarcass();
            var hung = Put(wolfData, frame);
            Check(hung != null, "The carried wolf hangs on the frame");
            yield return Settle(hung);
            var view = food.Body(hung.id);
            Check(hung.settled && view && view.Bounds.min.y > frame.transform.position.y - .1f && view.Bounds.size.y > view.Bounds.size.z,
                $"It hangs head down under gravity (height {view.Bounds.size.y:F2}, lowest {view.Bounds.min.y - frame.transform.position.y:F2})");
            Picture("5_wolf_hung", view.Bounds.center, 4, new Vector3(.4f, .15f, 1));
            Check(Do(FoodOpKind.Cut, hung.id, 1).Count == 0, "Nothing is butchered on the frame");
            Do(FoodOpKind.Skin, hung.id, 0, .34f); Do(FoodOpKind.Skin, hung.id, 0, .16f); yield return new WaitForSeconds(.6f);
            Picture("6_wolf_skinning", food.Body(hung.id).Bounds.center, 4, new Vector3(.4f, .15f, 1));
            var pelt = new List<ItemStack>(); for (int i = 0; i < 4 && !hung.food.skinned; i++) pelt.AddRange(Do(FoodOpKind.Skin, hung.id, 0, .34f));
            Check(hung.food.skinned && pelt.Count == 1 && pelt[0].item == ItemId.Pelt && pelt[0].food.species == "Wolf", "Skinning gives the wolf pelt");
            butcher.Receive(pelt[0]); yield return Settle(hung); yield return new WaitForSeconds(.6f);
            Picture("7_wolf_skinned", food.Body(hung.id).Bounds.center, 4, new Vector3(.4f, .15f, 1));

            var taken = Do(FoodOpKind.Take, hung.id)[0].food;
            Check(taken.skinned, "Its state travels with it off the frame");
            var onTable = Put(taken, table); yield return Settle(onTable);
            view = food.Body(onTable.id); float top = table.transform.position.y + FoodWorld.TableHeight;
            Check(onTable.settled && Mathf.Abs(view.Bounds.min.y - top) < .45f && view.Bounds.center.y > top - .15f && view.Bounds.center.y < top + .45f,
                $"It lies on the table (centre {view.Bounds.center.y - top:F2} over the top, lowest {view.Bounds.min.y - top:F2})");
            Picture("8_wolf_table", view.Bounds.center, 3.2f, new Vector3(.5f, .8f, -1));
            var config = wolfKind.carcass;
            // what the player's view picks out, and what the hands say they can do
            var aim = typeof(PlayerButcher).GetMethod("Aim", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var eyes = player.GetComponent<LocalPlayerInput>().view.transform; int picked = 0, wanted = 0;
            player.Teleport(table.transform.position + new Vector3(0, .1f, -1.5f), Quaternion.identity); Physics.SyncTransforms();
            foreach (var part in new[] { "HindLeg_L", "HindLeg_R", "Ribs", "Loin", "Head" })
            {
                var t = view.transform.Find("Part " + config.Part(part)); var centre = t.GetComponent<Renderer>().bounds.center;
                eyes.position = centre + new Vector3(0, 1.4f, -.5f); eyes.LookAt(centre);
                var args = new object[] { food, null, -1, null, false }; aim.Invoke(butcher, args); wanted++;
                if (args[1] == onTable && (int)args[2] == config.Part(part)) picked++; else Note($"aiming at {part} picked part {args[2]}");
            }
            Check(picked >= 3, $"Looking at a part of the carcass targets it ({picked} of {wanted})");
            Check(Do(FoodOpKind.Cut, onTable.id, config.Part("Loin")).Count == 0, "The trunk comes last");
            float before = onTable.food.TotalMeat; var cuts = new List<ItemStack>();
            cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, config.Part("HindLeg_L"))); cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, config.Part("Foreleg_L")));
            yield return null; yield return Settle(onTable);
            Check(onTable.food.Removed(config.Part("HindLeg_L")) && food.Body(onTable.id), "Removed parts leave the carcass");
            Picture("9_wolf_partly_cut", food.Body(onTable.id).Bounds.center, 3.2f, new Vector3(.5f, .8f, -1));
            foreach (var part in new[] { "HindLeg_R", "Foreleg_R", "Head", "Ribs", "Loin" }) cuts.AddRange(Do(FoodOpKind.Cut, onTable.id, config.Part(part)));
            float cutMeat = cuts.Where(s => s.item == ItemId.RawMeat && s.food.cut != FoodData.Chunk && s.food.cut != FoodData.Organs).Sum(s => s.food.TotalMeat);
            Check(!food.records.ContainsKey(onTable.id) && Mathf.Abs(cutMeat - before) < .01f, $"Butchering gives all the meat as cuts ({cutMeat:F1} of {before:F1} kg)");
            Check(cuts.Any(s => s.item == ItemId.Bone) && cuts.Any(s => s.item == ItemId.AnimalFat) && cuts.Any(s => s.item == ItemId.RawMeat && s.food.cut == FoodData.Organs) && cuts.Any(s => s.item == ItemId.RawMeat && s.food.cut == FoodData.Chunk), "Bones, fat, organs and trimmings come too");

            var leg = cuts.First(s => s.food != null && s.food.cut == "HindLeg_L").food;
            var piece = Put(leg, table); yield return Settle(piece);
            float whole = piece.food.TotalMeat, thick = piece.food.Thickness(0);
            piece.food.cooking[0].brown[1] = 1.1f; piece.food.cooking[0].brown[3] = .2f;
            Do(FoodOpKind.Split, piece.id);
            var halves = food.records.Values.Where(r => r.station == table.Id && r.food.cut == "HindLeg_L").ToArray();
            Check(halves.Length == 2 && Mathf.Abs(halves.Sum(h => h.food.TotalMeat) - whole) < .001f && halves[0].food.Thickness(0) < thick, "Portioning halves a cut and keeps all its meat");
            Check(halves.Any(h => h.food.cooking[0].brown[1] > 1) && halves.Any(h => h.food.cooking[0].brown[1] < 1), "Each portion keeps the cooking of its own side");
            yield return Settle(halves[0]); yield return Settle(halves[1]);
            var chunkPut = Put(cuts.First(s => s.food != null && s.food.cut == FoodData.Chunk).food, table); yield return Settle(chunkPut);
            Picture("10_portions", table.transform.position + Vector3.up * .85f, 1.8f, new Vector3(.2f, .9f, -1));

            // ---------------------------------------------------------- fire
            fire.state.wood = 6; fire.state.lit = true; builds.Commit(fire);
            var rabbitData = pack.slots[rabbitSlot].food; pack.Take(rabbitSlot);
            rabbitData.skinned = true; rabbitData.skin = 1;
            var spit = Build("cooking_spit_1", fire.transform.position);
            var largeSpit = Build("cooking_spit_2", fire.transform.position + Vector3.forward * 4);
            Check(spit && largeSpit && FoodWorld.StationOf(fire) == Station.None, "Both tiers build separately from the campfire");
            var wolfRoast = Put(FoodData.Carcass("Wolf"), largeSpit);
            Check(wolfRoast != null && Put(FoodData.Carcass("Wolf"), spit) == null, "A whole wolf fits only on the larger spit");
            Do(FoodOpKind.Take, wolfRoast.id);
            var roast = Put(rabbitData, spit);
            Check(roast != null, "The smaller spit fits a whole rabbit");
            float t0 = Time.time; Time.timeScale = 8;
            yield return new WaitForSeconds(12);
            Check(roast.food.cooking[0].brown[2] > roast.food.cooking[0].brown[0] + .15f, "The belly over the fire browns first");
            for (int i = 0; i < 18; i++) { Quarter(spit); yield return new WaitForSeconds(3); }
            Time.timeScale = 1; yield return new WaitForSeconds(.6f);
            var torso = roast.food.cooking[0];
            Note($"rabbit after {Time.time - t0:F0}s turned: done {torso.done:F2}, core {torso.core:F0}, brown {string.Join(" ", torso.brown.Select(b => b.ToString("F2")))}, burn {torso.burn.Max():F2}, moisture {torso.moisture:F2}");
            Check(torso.done > .9f && torso.burn.Max() < .6f, "Turned over a full fire, the rabbit cooks through without charring black");
            Picture("11_rabbit_roast", food.Body(roast.id).Bounds.center, 1.6f, new Vector3(.4f, .5f, -1));
            Check(fire.state.wood < 6 && fire.state.ash > 0, "The fire burns its wood to ash");
            Check(CampfireFuel.Heat(new BuildingRecord { lit = true, wood = 1 }) < CampfireFuel.Heat(new BuildingRecord { lit = true, wood = 2.5f }) && CampfireFuel.Heat(new BuildingRecord { lit = false, wood = 6 }) == 0, "Fire heat follows its fuel");

            var cooked = Do(FoodOpKind.Take, roast.id)[0].food;
            fire.state.wood = 6; fire.state.lit = true; builds.Commit(fire);
            Check(Put(rabbitData, fire) == null, "A bare campfire is not a cooking station");
            Check(!FoodData.Carcass("Wolf").Edible, "A whole wolf cannot be eaten");
            var charred = FoodData.Cut("Wolf", "HindLeg_R"); var c0 = charred.cooking[0]; c0.done = 1; for (int i = 0; i < 4; i++) { c0.brown[i] = 2; c0.burn[i] = i == 2 ? 1 : 0; }
            var loin = FoodData.Cut("Wolf", "Loin");
            Check(Put(loin, spit) == null, "The full length of a wolf loin needs the larger spit");
            var s1 = Put(charred, largeSpit); var s2 = Put(loin, largeSpit); var s3 = Put(FoodData.Cut("Wolf", FoodData.Chunk), largeSpit);
            yield return new WaitForSeconds(1);
            Picture("13_cuts_on_spit", largeSpit.transform.position + Vector3.up * .9f, 2.5f, new Vector3(.3f, .45f, -1));
            Check(s1 != null && s2 != null && s3 != null && s2.spitStart >= s1.spitStart + s1.spitWidth
                && s3.spitStart >= s2.spitStart + s2.spitWidth, "Three cuts share disjoint intervals");
            var loinBody = food.Body(s2.id).transform;
            var rotor = largeSpit.SpitRotor;
            var middle = loinBody.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center;
            Check(Vector3.Dot(loinBody.forward, rotor.right) > .999f
                && Mathf.Abs(rotor.InverseTransformPoint(loinBody.TransformPoint(middle)).x - (s2.spitStart + (s2.spitWidth - .01f) * .5f)) < .001f,
                "The loin runs lengthwise through its reserved interval");
            var testCut = FoodData.Cut("Rabbit", "HindLeg_L");
            var lastStart = s3.spitStart;
            var gap = s2.spitStart;
            Do(FoodOpKind.Take, s2.id);
            Check(food.Execute(new FoodOp { kind = FoodOpKind.Take, id = s2.id }, largeSpit.transform.position).Count == 0, "A concurrent take cannot duplicate a removed cut");
            s2 = Put(testCut, largeSpit);
            Check(s2 != null && Mathf.Approximately(s2.spitStart, gap) && s3.spitStart == lastStart, "A smaller cut fills an interior gap without moving the other cuts");
            Check(food.Body(s1.id).transform.parent == rotor, "Mounted food follows the physical shaft");
            foreach (var cut in new[] { "HindLeg_L", "HindLeg_R", "Foreleg_L", "Foreleg_R", FoodData.Chunk, FoodData.Organs })
            {
                var target = FoodBody.Create(FoodData.Cut("Rabbit", cut), null);
                target.transform.rotation = Quaternion.AngleAxis(90, Vector3.right);
                var meshPart = target.GetComponentInChildren<MeshFilter>();
                var bounds = meshPart.sharedMesh.bounds;
                var nearMiss = new Ray(meshPart.transform.TransformPoint(bounds.max.x + .01f, bounds.center.y, bounds.min.z - .5f),
                    meshPart.transform.forward);
                Check(target.PartAt(nearMiss, out _) < 0 && target.PickupAt(nearMiss, out _), $"A near miss selects a rabbit {cut} after rolling");
                Destroy(target.gameObject);
            }

            // ---------------------------------------------------------- save and load
            var save = new SaveData { food = food.records.Values.ToList(), carriedCarcass = FoodData.Carcass("Wolf"), inventory = new[] { cooked.Stack() } };
            var loaded = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save));
            var r2 = loaded.food.First(r => r.id == s1.id);
            Check(loaded.food.Count == food.records.Count && FoodData.Checked(r2.food).cooking[0].burn[2] == 1 && r2.station == largeSpit.Id, "World food survives a save");
            var probe = new GameObject("Probe pack").AddComponent<Inventory>(); probe.Load(loaded.inventory); probe.LoadCarcass(loaded.carriedCarcass);
            Check(FoodData.Has(probe.slots[0].food) && Mathf.Approximately(probe.slots[0].food.cooking[0].done, cooked.cooking[0].done) && probe.CarryingCarcass, "Carried and packed food keeps its cooking");
            Check(probe.Move(0, 7) && FoodData.Has(probe.slots[7].food), "Moving a slot keeps the food's data");
            Destroy(probe.gameObject);
            // a restart: a second world built from the saved records
            var oldWidth = FoodLook.SpitBounds(loin).size.x + .01f;
            var leftEnd = largeSpit.def.SpitLimits.x + .01f;
            var legacyLoin = new FoodRecord { id = uint.MaxValue, station = largeSpit.Id, slot = -1, food = loin.Copy(), spitStart = leftEnd + r2.spitWidth, spitWidth = oldWidth };
            var overflowLoin = new FoodRecord { id = uint.MaxValue - 1, station = spit.Id, slot = -1, food = loin.Copy(), spitStart = spit.def.SpitLimits.x + .01f, spitWidth = oldWidth };
            loaded.food.Add(legacyLoin);
            loaded.food.Add(overflowLoin);
            // Model the old save with a loin before the two smaller pieces.
            loaded.food.First(r => r.id == s2.id).spitStart = legacyLoin.spitStart + oldWidth;
            loaded.food.First(r => r.id == s3.id).spitStart = legacyLoin.spitStart + oldWidth + s2.spitWidth;
            SaveSystem.Current = loaded;
            var again = new GameObject("Reloaded food").AddComponent<FoodWorld>(); again.Begin(session);
            yield return new WaitForSeconds(1);
            Check(again.records.Count == loaded.food.Count && again.Body(s2.id), "A reloaded world shows its food");
            Check(legacyLoin.station == largeSpit.Id && legacyLoin.spitWidth > oldWidth
                && again.records[s2.id].spitStart >= legacyLoin.spitStart + legacyLoin.spitWidth && overflowLoin.station == 0,
                "An old save repacks its corrected intervals and keeps any overflow near the spit");
            again.enabled = false; Destroy(again.gameObject); SaveSystem.Current = null;

            // ---------------------------------------------------------- guest mirror
            var guest = new GameObject("Guest food").AddComponent<FoodWorld>(); FoodOp asked = null; guest.Request = op => asked = op; guest.Begin(session);
            foreach (var r in food.records.Values) guest.Apply(JsonUtility.FromJson<FoodRecord>(JsonUtility.ToJson(r)));
            yield return new WaitForSeconds(.5f);
            Check(guest.records.Count == food.records.Count && guest.Body(s1.id), "A guest sees every record");
            var guestCut = guest.Body(s1.id).transform;
            var hostCut = food.Body(s1.id).transform;
            Check(Vector3.Distance(guestCut.localPosition, hostCut.localPosition) < .001f
                && Quaternion.Angle(guestCut.localRotation, hostCut.localRotation) < .01f, "The guest mounts the cut in the same rotor space as the host");
            guest.Submit(new FoodOp { kind = FoodOpKind.Take, id = s1.id }, largeSpit.transform.position);
            Check(asked != null && asked.kind == FoodOpKind.Take && guest.records.ContainsKey(s1.id), "A guest asks the host and changes nothing itself");
            var wire = JsonUtility.FromJson<FoodOp>(JsonUtility.ToJson(asked));
            Check(food.Execute(wire, largeSpit.transform.position).Count == 1, "Only the authority grants a take");
            guest.ApplyRemoved(s1.id); Check(!guest.records.ContainsKey(s1.id), "Removal reaches the guest");
            Destroy(guest.gameObject);

            // ---------------------------------------------------------- eating
            Array.Clear(pack.slots, 0, pack.slots.Length); pack.Touch(); health.ResetHealth();
            pack.Add(cooked.Stack()); survival.hunger = .2f; survival.sickness = 0; survival.Roll = () => 0;
            int meal = Array.FindIndex(pack.slots, s => !s.Empty);
            Check(ItemIcons.Get(pack.slots[meal]), "Cooked rabbit icon renders");
            Check(survival.Eat(pack, meal) && survival.hunger > .45f && pack.Count(ItemId.Carcass) == 0 && pack.Count(ItemId.Bone) == 2, $"Eating the cooked rabbit feeds (hunger {survival.hunger:F2}) and leaves bones");
            Check(!survival.Sick || cooked.Undercooked > .1f, "Cooked meat does not sicken");
            pack.Add(FoodData.Cut("Wolf", "HindLeg_R").Stack()); meal = Array.FindIndex(pack.slots, s => s.item == ItemId.RawMeat);
            float mass = pack.slots[meal].food.TotalMeat; survival.hunger = .2f;
            Check(survival.Eat(pack, meal) && survival.Sick && pack.slots[meal].food.TotalMeat < mass - .3f, "A mouthful of raw joint takes some of it and can sicken");
            var good = FoodData.Cut("Wolf", FoodData.Chunk); good.cooking[0].done = 1.2f;
            var burnt = good.Copy(); for (int i = 0; i < 4; i++) burnt.cooking[0].burn[i] = 1; var dry = good.Copy(); dry.cooking[0].moisture = .2f;
            Check(burnt.Quality < good.Quality * .5f && dry.Quality < good.Quality && PlayerSurvival.IllnessRisk(good) == 0, "Burnt and dried meat feed less");
            Picture("14_end", fire.transform.position + Vector3.up, 6, new Vector3(.3f, .6f, -1));

            // ---------------------------------------------------------- cleanup
            foreach (var id in food.records.Keys.ToArray()) food.Remove(id);
            foreach (var p in builds.pieces.Values.Where(p => (p.transform.position - spot).sqrMagnitude < 500).ToArray())
                builds.Execute(new BuildOp { kind = BuildOpKind.Dismantle, piece = p.Id }, p.transform.position);
            survival.sickness = 0; survival.hunger = 1; survival.Roll = () => UnityEngine.Random.value; health.ResetHealth();
            pack.ReleaseCarcass(); Array.Copy(savedSlots, pack.slots, savedSlots.Length); pack.LoadCarcass(savedCarcass); pack.Touch();
            SaveSystem.Current = savedWorld; wildlife.populate = true; session.ResetPlayer(0);
            if (shot) Destroy(shot.gameObject);
            yield return Persistence();
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }
    }
}
#endif

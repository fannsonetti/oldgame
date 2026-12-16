#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>Disposable scene; no session, saved world or live inventory is used. Results and captures are under Temp.</summary>
    public sealed class PickupPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Pickups", RestoreKey = "Primal.PickupChecks.Scene";
        public GameObject modelPrefab, playerPrefab;
        public bool Done { get; private set; }
        readonly List<string> results = new List<string>();
        PlayerInteraction hands; Inventory pack; CharacterPresentation body; LocalPlayerInput input;
        ResourceField field; Material material; Camera cameraView; WorldMarkers markers;
        bool reloadLocked;
        SaveData previousSave; bool swappedSave;
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        static object Get(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);
        static void Tick(PlayerInteraction h) => typeof(PlayerInteraction).GetMethod("ContinuePickup", Private).Invoke(h, null);

        [MenuItem("PRIMAL/Validation/Pickups and Cut Preview")]
        public static void Run()
        {
            if (EditorApplication.isPlaying || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty) throw new InvalidOperationException("Run from a saved scene outside Play mode.");
            var session = FindObjectOfType<GameplaySession>();
            var model = session ? session.characters[0].model : AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Characters/Caveman.fbx");
            SessionState.SetString(RestoreKey, UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var checks = new GameObject("Pickup checks").AddComponent<PickupPlayModeChecks>();
            checks.modelPrefab = model;
            checks.playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Primal/Prefabs/GameplayPlayer.prefab");
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void RestoreScene()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredEditMode) return;
                string path = SessionState.GetString(RestoreKey, ""); if (string.IsNullOrEmpty(path)) return;
                SessionState.EraseString(RestoreKey); EditorSceneManager.OpenScene(path);
            };
        }

        void Check(bool ok, string label)
        {
            results.Add((ok ? "PASS " : "FAIL ") + label);
            Directory.CreateDirectory(Folder); File.WriteAllLines(Folder + "/results.txt", results);
            if (!ok) Debug.LogError("[Pickup checks] " + label);
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Folder + "/" + name + ".png", shot.EncodeToPNG()); Destroy(shot);
        }

        IEnumerator Advance(float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until) { if (hands.PickingUp) Tick(hands); yield return null; }
        }

        void OnDestroy() { if (swappedSave) SaveSystem.Current = previousSave; if (reloadLocked) EditorApplication.UnlockReloadAssemblies(); }

        ResourceField.Source Loose(ItemId item, Vector3 position)
        {
            var visual = new GameObject("Test " + item, typeof(MeshFilter), typeof(MeshRenderer)); visual.transform.SetParent(transform);
            visual.transform.position = position;
            visual.GetComponent<MeshFilter>().sharedMesh = ItemModels.Build(item, new System.Random(1));
            visual.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(item);
            var source = field.PickupSource(item, position, visual); source.id = field.sources.Count + 10; field.sources.Add(source); return source;
        }

        TimberPiece Timber(float length, float radius)
        {
            var go = new GameObject("Test timber"); go.transform.SetParent(field.transform);
            go.transform.SetPositionAndRotation(new Vector3(0, .25f, 1), Quaternion.Euler(0, 0, -90));
            var p = go.AddComponent<TimberPiece>(); p.yard = field.Timber; p.id = TimberYard.FirstId;
            p.height = p.y1 = length; p.r0 = p.r1 = radius; p.crownStart = length;
            field.Timber.pieces[p.id] = p; p.Build(material, material); p.RestAt(go.transform.position, go.transform.rotation); return p;
        }

        IEnumerator Start()
        {
            EditorApplication.LockReloadAssemblies(); reloadLocked = true;
            previousSave = SaveSystem.Current; swappedSave = true; SaveSystem.Current = new SaveData { difficulty = 0, remote = true };
            Directory.CreateDirectory(Folder);
            Primal.UI.Theme.InitFonts(null, null);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.transform.position = Vector3.down * .15f; ground.transform.localScale = new Vector3(20, .3f, 20);
            var light = new GameObject("Light").AddComponent<Light>(); light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(45, -25, 0);
            RenderSettings.ambientLight = new Color(.6f, .6f, .6f);
            cameraView = new GameObject("Check camera").AddComponent<Camera>(); cameraView.tag = "MainCamera";
            cameraView.transform.position = new Vector3(2.5f, 1.8f, -2.5f); cameraView.transform.LookAt(new Vector3(0, .7f, .3f)); cameraView.backgroundColor = new Color(.11f, .14f, .15f); cameraView.clearFlags = CameraClearFlags.SolidColor;
            field = new GameObject("Check resource field").AddComponent<ResourceField>();
            material = new Material(Shader.Find("Primal/PS1 Lit")); material.color = new Color(.7f, .5f, .3f);
            Set(field.Timber, "bark", material); Set(field.Timber, "wood", material);
            // One isolated player, using the actual rig and presentation, with input driven only by these checks.
            var player = Instantiate(playerPrefab); player.name = "Check player"; player.transform.position = Vector3.zero;
            var motor = player.GetComponent<PlayerMotor>(); motor.enabled = false;
            pack = player.AddComponent<Inventory>(); input = player.GetComponent<LocalPlayerInput>(); input.enabled = false; Set(input, "active", true);
            var model = Instantiate(modelPrefab, player.transform);
            body = model.AddComponent<CharacterPresentation>(); body.Initialize(motor);
            hands = player.AddComponent<PlayerInteraction>(); hands.field = field; hands.enabled = false;
            var view = cameraView.gameObject.AddComponent<ThirdPersonCamera>(); view.enabled = false; input.view = view;
            var canvas = new GameObject("Check HUD", typeof(Canvas), typeof(CanvasScaler)); canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            markers = canvas.AddComponent<WorldMarkers>(); markers.Bind(hands, input);
            var hud = new GameObject("Check hotbar").AddComponent<GameplayHud>(); hud.enabled = false;
            Set(hud, "body", body); Set(hud, "inventory", pack); Set(hud, "interaction", hands);
            pack.slots[0] = new ItemStack { item = ItemId.StoneAxe, count = 1 }; body.Held = ItemId.StoneAxe;
            yield return null;

            var console = canvas.gameObject.AddComponent<GameConsole>();
            console.enabled = false; console.Bind(input);
            var consoleSession = new GameObject("Console check session").AddComponent<GameplaySession>();
            consoleSession.enabled = false;
            ((Dictionary<int, PlayerMotor>)Get(consoleSession, "players")).Add(0, motor);
            Set(console, "session", consoleSession);
            typeof(GameConsole).GetMethod("SetOpen", Private).Invoke(console, new object[] { true, "/" });
            var consoleEntry = (InputField)Get(console, "field");
            const string typed = "/give fli";
            bool echoes = true;
            for (int length = 2; length <= typed.Length; length++)
            {
                consoleEntry.text = typed.Substring(0, length);
                echoes &= consoleEntry.textComponent.text == consoleEntry.text;
            }
            Check(echoes, "The console displays each character typed into /give");
            typeof(GameConsole).GetMethod("Complete", Private).Invoke(console, new object[] { 1 });
            Check(consoleEntry.text == "/give flint" && consoleEntry.textComponent.text == "/give flint",
                "Tab completes /give and displays the completed item");
            consoleEntry.text += " 2";
            typeof(GameConsole).GetMethod("Submit", Private).Invoke(console, null);
            Check(pack.Count(ItemId.Flint) == 2, "Submitting the completed /give command grants the requested count");
            pack.Remove(ItemId.Flint, 2);
            typeof(GameConsole).GetMethod("SetOpen", Private).Invoke(console, new object[] { false, "" });
            Destroy(consoleSession.gameObject);

            var source = Loose(ItemId.Wood, new Vector3(0, .08f, .6f));
            Check(!hands.TryPickup(source) && !field.Use(source, player.transform.position, out _, ItemId.StoneAxe), "A held tool blocks pickup locally and at the shared resource boundary");
            hud.EmptyHands();
            Check(body.Held == ItemId.None && hud.HandsStowed && pack.slots[0].item == ItemId.StoneAxe && pack.slots[0].count == 1, "Z stows the hands without clearing or consuming the selected stack");
            hud.SelectSlot(0); Check(!hud.HandsStowed && hud.SelectedSlot == 0, "Selecting even the same hotbar slot equips it again"); hud.EmptyHands();
            Check(hands.TryPickup(source), "Empty hands start one pickup reach");
            hud.SelectSlot(1); Check(hud.SelectedSlot == 0 && hud.HandsStowed, "Hotbar selection cannot replace an object during its pickup");
            yield return Advance(.2f);
            Check(source.visual && field.sources.Contains(source) && pack.Count(ItemId.Wood) == 0 && !body.transform.Find("Carried pickup"), "Before contact the original remains in the world and inventory is unchanged");
            Check((float)Get(body, "gatherWeight") > .7f, "The reach uses the original gather pose without an added shoulder or pelvis correction");
            float pickupDeadline = Time.time + 1f;
            while (hands.PickingUp && (float)Get(hands, "pickupReturnAt") < 0 && Time.time < pickupDeadline)
            {
                Tick(hands);
                yield return new WaitForEndOfFrame();
            }
            Check(!field.sources.Contains(source) && !source.visual && body.transform.Find("Carried pickup") && pack.Count(ItemId.Wood) == 0, "At contact the world object leaves and its copied mesh stays in the returning hand, with no inventory reward yet");
            var carried = body.transform.Find("Carried pickup");
            Check(carried && carried.GetComponentsInChildren<Collider>().Length == 0, "The carried copy has no colliders or resource scripts");
            yield return Shot("1-contact");
            Set(hands, "pickupReturnAt", Time.time - PlayerInteraction.PickupReturnTime * .55f);
            if (hands.PickingUp) Tick(hands);
            yield return new WaitForEndOfFrame();
            Check(body.transform.Find("Carried pickup") && pack.Count(ItemId.Wood) == 0, "The object remains visible during the return");
            Check(!body.Gathering && body.PickupMotion > CharacterPresentation.PickupContact, "The original gather pose releases while the item stays in hand as the character stands");
            yield return Shot("2-return");
            yield return Advance(.3f); yield return null;
            Check(!hands.PickingUp && !body.transform.Find("Carried pickup") && pack.Count(ItemId.Wood) == 1, "Only the completed return adds exactly one Wood and clears the hand");

            var cancelled = Loose(ItemId.Stick, new Vector3(0, .1f, .6f));
            hands.TryPickup(cancelled); Set(input, "active", false); Tick(hands); Set(input, "active", true);
            Check(!hands.PickingUp && field.sources.Contains(cancelled) && pack.Count(ItemId.Stick) == 0, "Cancelling before contact leaves the item untouched");
            field.Request = (s, point, keen) => { };
            hands.TryPickup(cancelled); yield return Advance(.43f); yield return Advance(.5f);
            Check(hands.PickingUp && pack.Count(ItemId.Stick) == 0 && !body.transform.Find("Carried pickup"), "A guest waits at contact for host confirmation without creating an item");
            hands.PickupResult(cancelled.id, null); Check(!hands.PickingUp && field.sources.Contains(cancelled), "A denied co-op pickup releases the hand without removing the resource");
            hands.TryPickup(cancelled); yield return Advance(.43f);
            field.Request = null;
            var stickVisual = cancelled.visual;
            bool granted = field.Use(cancelled, player.transform.position, out var reward);
            hands.PickupResult(cancelled.id, reward, stickVisual);
            Check(granted && hands.PickingUp && pack.Count(ItemId.Stick) == 0, "A host-approved pickup starts the return without granting its sticks yet");
            yield return Advance(.5f);
            Check(!hands.PickingUp && pack.Count(ItemId.Stick) == 3, "A host-approved pickup grants its three sticks exactly once");

            var strain = MushroomStrains.Generate(42, 100000002, Biomes.Woodland);
            var other = Enumerable.Range(100000003, 200).Select(id => MushroomStrains.Generate(42, id, Biomes.Woodland))
                .First(s => s.shape == strain.shape);
            var mushroom = new ItemStack { item = strain.shape, count = 1, mushroom = strain };
            var wild = Loose(mushroom.item, new Vector3(0, .08f, .6f));
            wild.stack = mushroom;
            wild.visual.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(mushroom);
            Check(hands.TryPickup(wild), "One mushroom can be picked up individually");
            yield return Advance(.85f);
            int fungiSlot = Array.FindIndex(pack.slots, s => s.mushroom?.id == strain.id);
            Check(fungiSlot >= 0 && !wild.visual, "The returning hand places the actual strain in the pack");
            if (fungiSlot >= 0)
            {
                hands.Give(new[] { mushroom, new ItemStack { item = other.shape, count = 2, mushroom = other } });
                Check(pack.slots[fungiSlot].count == 2 && pack.slots.Count(s => s.mushroom?.id == other.id) == 1,
                    "Identical strains stack and a different strain with the identical shape gets its own slot");
                Check(pack.Move(fungiSlot, 1, 1) && pack.slots[1].mushroom?.id == strain.id && pack.slots[fungiSlot].count == 1,
                    "Splitting a stack carries its strain into the hotbar");
                hud.SelectSlot(1);
                var selected = pack.slots[hud.SelectedSlot];
                body.Held = selected.item; body.HeldMushroom = selected.mushroom;
                yield return new WaitForEndOfFrame();
                var heldMushroom = (GameObject)Get(body, "heldModel");
                Check(heldMushroom && body.HeldMushroom?.id == strain.id &&
                    heldMushroom.GetComponent<Renderer>().sharedMaterial == ItemModels.HeldMaterial(mushroom)
                    && ItemIcons.Get(mushroom), "Held model and rendered inventory icon use the strain's art");
                var storage = new ItemStack[Workbench.End];
                int chest = Inventory.Size + Workbench.First;
                Check(Workbench.Move(pack.slots, storage, 0, 0, fungiSlot, chest, 1, true, null, true)
                    && storage[Workbench.First].mushroom?.id == strain.id, "Chest transfer preserves the exact strain");
                Check(Workbench.Move(pack.slots, storage, 0, 0, chest, fungiSlot, 1, true, null, true), "Chest returns the same mushroom to the pack");
                var restored = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { inventory = pack.slots }));
                pack.Load(restored.inventory);
                Check(pack.slots[1].mushroom?.id == strain.id && pack.slots[fungiSlot].mushroom?.id == strain.id,
                    "Inventory save and reload preserve split stacks and full strain records");
                Check(hands.Drop(fungiSlot, 1), "A mushroom can be dropped one at a time");
                var drop = field.CaptureLoose().Single(s => s.stack.mushroom?.id == strain.id);
                Check(field.Get(drop.id)?.visual.GetComponent<Renderer>().sharedMaterial == ItemModels.HeldMaterial(mushroom),
                    "The dropped item's texture and strain match its patch");
                var eater = player.AddComponent<PlayerSurvival>();
                eater.hunger = .5f;
                string consumed = null;
                eater.MushroomConsumed += s => consumed = s.id;
                Check(eater.Eat(pack, 1) && consumed == strain.id && pack.slots[1].Empty, "Eating consumes one item and records the actual dose");
                hud.EmptyHands();
            }

            var trunk = Timber(2f, .12f);
            Set(field.Timber, "nextId", trunk.id + 1);
            Check(trunk.Collectable(out var item, out int count, out _) && item == ItemId.Log && count == 1, "A substantial separated section is exactly one Log");
            trunk.y1 = .59f;
            Check(trunk.Collectable(out item, out count, out _) && item == ItemId.Wood && count == 1, "A short but thick section under 60 cm is one Wood");
            trunk.r0 = trunk.r1 = .06f;
            Check(trunk.Collectable(out item, out count, out _) && item == ItemId.Wood && count == 1, "A short section of wood thickness is exactly one Wood");
            trunk.r0 = trunk.r1 = .03f;
            Check(trunk.Collectable(out item, out count, out _) && item == ItemId.Stick && count == 1, "A short section too thin for wood is one Stick");
            trunk.r0 = trunk.r1 = .06f; trunk.y1 = .6f;
            Check(trunk.Collectable(out item, out count, out _) && item == ItemId.Log && count == 1, "A 60 cm segment is a Log");
            trunk.r0 = trunk.r1 = .12f;
            trunk.r0 = trunk.r1 = .12f; trunk.y1 = 4;
            Check(!trunk.Collectable(out _, out _, out var why) && why.StartsWith("Too long") && trunk.Description.StartsWith("Trunk · 4.0"), "Oversized sections are clearly labelled Trunk with their length and cannot be carried");
            trunk.y1 = 2.3f;
            bool preview = trunk.PreviewCut(.42f, out float cut, out string prediction);
            Check(preview && prediction == "Wood + Log", "A compact cut preview names both resulting resources without measurements");
            Check(!trunk.PreviewCut(.05f, out _, out _), "There is no misleading cut preview at an uncuttable end");
            Set(hands, "<LookedTimber>k__BackingField", trunk); Set(hands, "timberPoint", trunk.Point(cut)); body.Held = ItemId.StoneAxe;
            yield return new WaitForEndOfFrame(); // WorldMarkers pins and fills the tooltip in LateUpdate.
            var texts = ((RectTransform)Get(markers, "tip")).GetComponentsInChildren<Text>().Select(t => t.text).ToArray();
            Check(texts.Contains("Cut") && texts.Contains(prediction) && texts.Contains("LMB") && !texts.Any(t => t.Contains(" m")) && GameObject.Find("Timber cut preview"), "Abundance shows a compact cut action and small result text with no trunk length");
            var tip = (RectTransform)Get(markers, "tip");
            Vector3 expected = cameraView.WorldToViewportPoint(hands.TimberPoint);
            Check(Vector2.Distance(tip.anchorMin, new Vector2(expected.x, expected.y)) < .001f, "Interaction prompt follows the aimed timber point");
            Set(hands, "timberPoint", trunk.Point(trunk.y1 - .4f)); yield return new WaitForEndOfFrame();
            expected = cameraView.WorldToViewportPoint(hands.TimberPoint);
            Check(Vector2.Distance(tip.anchorMin, new Vector2(expected.x, expected.y)) < .001f, "Looking along a log moves its prompt with the aim");
            Set(hands, "timberPoint", trunk.Point(cut));
            Check(tip.GetComponentsInChildren<Image>().Length == 1 && ((Text)Get(markers, "reason")).fontSize == 15, "The original tooltip has only its keycap image, no background, and small text below");
            yield return Shot("3-cut-preview");
            for (int difficulty = 1; difficulty <= 2; difficulty++)
            {
                SaveSystem.Current.difficulty = difficulty; yield return new WaitForEndOfFrame();
                Check(tip.gameObject.activeSelf && ((Text)Get(markers, "action")).text == "Cut" && ((Text)Get(markers, "reason")).text == "" && !((LineRenderer)Get(markers, "cutLine")).enabled, Difficulty.Of(difficulty).name + " keeps the action prompt and hides predictions");
            }
            SaveSystem.Current.difficulty = 0;
            var measureRecipe = Recipe.All.Single(r => r.outputs[0].Item == ItemId.MeasuringCord);
            pack.Add(ItemId.Stick, 1); pack.Add(ItemId.Cord, 2);
            var crafter = player.AddComponent<PlayerCrafting>();
            Check(crafter.StartCraft(measureRecipe, 0), "One stick and two cords can make a measuring tool");
            yield return new WaitForSeconds(measureRecipe.seconds + .1f);
            Check(pack.Count(ItemId.MeasuringCord) == 1 && pack.Count(ItemId.Cord) == 0, "The timed craft spends materials and makes one measuring tool");
            body.Held = ItemId.MeasuringCord;
            Check(hands.Measurement == null && hands.TryMeasure(trunk), "Equipped measuring cord measures the aimed settled timber on Interact");
            Check(hands.Measurement == trunk.Data.Measurements && hands.Measurement.Contains(2.3f.ToString("F2") + " m") && hands.Measurement.Contains(24f.ToString("F1") + " cm"), "Measurement reports real length and midpoint diameter in explicit units");
            bool tooltipsBefore = GameSettings.Data.interactionTooltips;
            GameSettings.Data.interactionTooltips = false;
            for (int difficulty = 0; difficulty < 3; difficulty++)
            {
                SaveSystem.Current.difficulty = difficulty; yield return new WaitForEndOfFrame();
                Check(tip.gameObject.activeSelf && ((Text)Get(markers, "reason")).text == hands.Measurement, Difficulty.Of(difficulty).name + " shows deliberate tool measurements even with hints off");
            }
            GameSettings.Data.interactionTooltips = tooltipsBefore; SaveSystem.Current.difficulty = 0;
            Check(trunk && field.Timber.pieces.ContainsKey(trunk.id) && pack.Count(ItemId.MeasuringCord) == 1 && !pack.CarryingLog, "Measuring consumes neither tool nor timber and does not pick it up");
            var toolModel = (GameObject)Get(body, "heldModel");
            Check(toolModel && toolModel.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0 && ItemIcons.Get(ItemId.MeasuringCord), "Measuring cord has a held model and inventory icon");
            yield return Shot("3b-measuring-cord");
            Set(hands, "<LookedTimber>k__BackingField", null);
            Check(hands.Measurement == null && !hands.TryMeasure(trunk), "Looking away clears the readout and cannot measure a different target");
            Set(hands, "<LookedTimber>k__BackingField", trunk);
            Set(trunk, "<Settled>k__BackingField", false);
            Check(!hands.TryMeasure(trunk) && hands.Measurement == null, "Moving timber cannot be measured");
            Set(trunk, "<Settled>k__BackingField", true);
            body.Held = ItemId.StoneAxe;
            Check(!hands.TryMeasure(trunk), "Measuring requires the measuring tool in hand");
            int id = trunk.id; for (int n = 0; n < 6 && field.Timber.pieces.ContainsKey(id); n++) field.Timber.Apply(id, cut, Vector2.up, 2);
            var halves = field.Timber.pieces.Values.OrderBy(p => p.y0).ToArray();
            Check(halves.Length == 2 && halves[0].SectionName(halves[0].y0, halves[0].y1, halves[0].HasCrown) + " + " + halves[1].SectionName(halves[1].y0, halves[1].y1, halves[1].HasCrown) == prediction, "The actual split produces exactly the two sections promised by the preview");
            typeof(TimberYard).GetMethod("Loose", Private).Invoke(field.Timber, new object[] { ItemId.Wood, new Vector3(0, 0, 2), 0f, 3 });
            Check(field.sources.Count(s => s.item == ItemId.Wood && s.remaining == 1 && s.yield == 1) == 3, "Three loose wood resources spawn as three separate one-item objects");
            body.Held = ItemId.None;
            var logSource = Loose(ItemId.Log, player.transform.position + Vector3.forward * .6f);
            for (int i = Inventory.HotbarSize; i < Inventory.Carry; i++) pack.slots[i] = new ItemStack { item = ItemId.Stone, count = 30 };
            Check(pack.Add(ItemId.Log, 1) == 1 && !pack.CanFit(ItemId.Log) && !Inventory.Accepts(0, ItemId.Log), "Logs cannot enter the pack or hotbar");
            Check(hands.TryPickup(logSource), "A log can be lifted with a full pack");
            yield return Advance(1.4f); yield return null;
            Check(pack.CarryingLog && !hands.PickingUp && body.Held == ItemId.Log && !pack.slots.Any(s => s.item == ItemId.Log), "Pickup carries exactly one log outside the inventory");
            Check(!hands.TryPickup(Loose(ItemId.Stick, player.transform.position + Vector3.forward * .5f)), "Both occupied hands block another pickup");
            hud.SelectSlot(0); Check(hud.HandsStowed && body.Held == ItemId.Log, "Hotbar switching cannot equip a weapon while carrying");
            var energy = player.GetComponent<PlayerStamina>(); energy.SetValue(100);
            motor.controlsReady = true;
            for (int i = 0; i < 60; i++) motor.Simulate(new PlayerCommand { move = Vector2.up, sprint = true }, 1f / 60);
            Check(!motor.Sprinting && motor.DesiredVelocity.magnitude <= motor.walkSpeed * .61f, "Carrying slows walking and blocks sprint input");
            Check(energy.Current < 99 && energy.Current > 97, "One second of carrying slowly drains stamina");
            float before = energy.Current; motor.Simulate(default, 1);
            Check(energy.Current < before - 1, "Standing still with a log drains stamina without regeneration");
            yield return null; yield return Shot("4-two-handed-log");
            int logsBefore = field.sources.Count(s => s.item == ItemId.Log);
            hud.EmptyHands();
            yield return Advance(2);
            Check(!pack.CarryingLog && body.Held == ItemId.None && field.sources.Count(s => s.item == ItemId.Log) == logsBefore + 1, "Empty hands puts one collectable log back into the world");
            pack.CarryLog();
            Check(pack.Remove(ItemId.Log, 1) == 1 && !pack.CarryingLog, "Building consumes the carried log");
            pack.Load(new[] { new ItemStack { item = ItemId.Log, count = 3 } });
            Check(pack.CarryingLog && pack.LegacyLogs == 2 && !pack.slots.Any(s => s.item == ItemId.Log), "Old saved stacks migrate to one carried log and loose surplus");
            pack.Load(null, true); Check(pack.CarryingLog, "A separately saved carry is restored");
            energy.SetValue(0);
            typeof(PlayerInteraction).GetMethod("Update", Private).Invoke(hands, null);
            Check(pack.CarryingLog, "Exhaustion retains the log");
            var tiredHealth = player.GetComponent<AnatomicalHealth>(); tiredHealth.ResetHealth();
            energy.Simulate(2, false, true, pack.LogEffort);
            Check(tiredHealth.GetHealth(BodyPart.LeftLeg) < 100 && tiredHealth.GetHealth(BodyPart.RightLeg) < 100 && tiredHealth.GetHealth(BodyPart.Torso) == 100, "Exhausted carrying strains both legs without injuring the torso");
            tiredHealth.ResetHealth(); pack.ReleaseLog(); body.Held = ItemId.None;
            energy.SetValue(100);
            var original = Timber(1.8f, .09f); original.ends.Add(new TrunkCut { y = 0, depth = .8f, toward = Vector2.right }); original.Rebuild();
            var originalData = original.Data;
            original.transform.position = player.transform.position + Vector3.forward * .7f + Vector3.up * .12f - original.transform.up * (original.Length * .5f);
            original.RestAt(original.transform.position, original.transform.rotation);
            Set(field.Timber, "nextId", original.id + 1);
            typeof(TimberYard).GetMethod("Offer", Private).Invoke(field.Timber, new object[] { original });
            var groundCentre = original.Point((original.y0 + original.y1) * .5f);
            var groundAxis = original.transform.up;
            Check(hands.TryPickup(original.pickup), "The original cut timber can be lifted");
            float contactDeadline = Time.time + 1;
            while (original && hands.PickingUp && Time.time < contactDeadline) { Tick(hands); yield return null; }
            yield return new WaitForEndOfFrame();
            var lift = body.transform.Find("Carried pickup");
            var liftCentre = lift ? lift.position + lift.up * ((originalData.y0 + originalData.y1) * .5f * originalData.scale) : Vector3.zero;
            Check(lift && Vector3.Distance(groundCentre, liftCentre) < .06f && Vector3.Dot(groundAxis, lift.up) > .98f,
                "At contact the lift starts at the original log's position and angle");
            yield return Advance(.35f); yield return new WaitForEndOfFrame();
            lift = body.transform.Find("Carried pickup");
            liftCentre = lift ? lift.position + lift.up * ((originalData.y0 + originalData.y1) * .5f * originalData.scale) : Vector3.zero;
            Check(lift && !pack.CarryingLog && liftCentre.y > groundCentre.y + .15f && liftCentre.y < body.LogCentre(player.transform.forward).y - .15f,
                "The log is visibly between the ground and shoulder during the lift");
            yield return Shot("4b-log-mid-lift");
            yield return Advance(.65f); yield return null;
            Check(pack.CarryingLog && pack.CarriedTimber.Diameter == originalData.Diameter && pack.CarriedTimber.cuts.Length == 1, "Picking up a cut log retains its real dimensions and notch");
            var held = (GameObject)Get(body, "heldModel");
            Check(held && Mathf.Abs(held.GetComponent<MeshFilter>().sharedMesh.bounds.size.y - originalData.Length) < .02f
                && Vector3.Dot(held.transform.up, player.transform.forward) > .98f, "The original log rests lengthwise on the shoulder at its real length");
            Check(held && Vector3.Dot(held.transform.position - player.transform.position, player.transform.right) - pack.LogDiameter * .5f >= .13f, "The shoulder-carried log clears the head and torso");
            var rig = (Dictionary<string, Transform>)Get(body, "bones");
            var leftWrist = rig["Hand.L"]; var rightWrist = rig["Hand.R"];
            Check(held && held.transform.InverseTransformPoint(leftWrist.position).z * held.transform.InverseTransformPoint(rightWrist.position).z < 0,
                "The two hands reach opposite sides of the shoulder-carried log");
            Check(Vector3.Angle(body.HandLongAxis(0), leftWrist.position - rig["LowerArm.L"].position) <= 31
                && Vector3.Angle(body.HandLongAxis(1), rightWrist.position - rig["LowerArm.R"].position) <= 31,
                "Both wrists stay within 30 degrees of forearm alignment while carrying");
            cameraView.transform.position = player.transform.position + new Vector3(-2, 1.5f, 3); cameraView.transform.LookAt(player.transform.position + Vector3.up);
            yield return Shot("5-original-log-front");
            pack.ReleaseLog(); pack.CarryLog(new TimberData { r0 = .35f, r1 = .35f, height = 2.4f, y1 = 2.4f });
            yield return Advance(.4f);
            held = (GameObject)Get(body, "heldModel");
            Check(held && Vector3.Dot(held.transform.up, player.transform.forward) > .98f
                && Vector3.Dot(held.transform.position - player.transform.position, player.transform.right) - .35f >= .13f, "A thick log keeps its shoulder alignment and head clearance");
            yield return Shot("6-large-log-shoulder");
            pack.ReleaseLog(); pack.CarryLog(originalData); yield return null;
            hands.DropLog(); yield return Advance(3);
            var dropped = field.sources.FirstOrDefault(s => s.item == ItemId.Log && s.timber && Mathf.Abs(s.timber.Data.Diameter - originalData.Diameter) < .001f);
            Check(dropped != null && dropped.timber.ends.Count == 1 && Mathf.Abs(dropped.timber.Length - originalData.Length) < .001f, "Dropping retains the same dimensions and cuts and settles for collection");
            var health = player.GetComponent<AnatomicalHealth>(); health.ResetHealth();
            var falling = Timber(2.2f, .18f);
            falling.transform.position = player.transform.position + Vector3.up * 3 - Vector3.right * 1.1f;
            falling.Loosen(Vector3.down * 4);
            float headBefore = health.GetHealth(BodyPart.Head);
            yield return Advance(1.2f);
            Check(health.GetHealth(BodyPart.Head) < headBefore, "A real falling rigidbody strikes the player's head through controller contact");
            falling.gameObject.SetActive(false); Destroy(falling.gameObject); health.ResetHealth();
            energy.SetValue(100); pack.CarryLog();
            player.GetComponent<AnatomicalHealth>().ApplyDamage(BodyPart.LeftArm, 10000);
            typeof(PlayerInteraction).GetMethod("Update", Private).Invoke(hands, null);
            Check(!pack.CarryingLog && hands.Refusal(ItemId.Log) == "Logs need both hands", "Losing either arm drops the log and prevents lifting another");
            Check(pack.CanFit(new[] { new ItemStack { item = ItemId.Log, count = 1 } }) == false, "Complete rewards cannot sneak logs into inventory");
            int failures = results.Count(result => result.StartsWith("FAIL "));
            results.Add($"DONE {results.Count} checks; failures: {failures}");
            File.WriteAllLines(Folder + "/results.txt", results);
            Done = true; Debug.Log("[Pickup checks]\n" + string.Join("\n", results));
            reloadLocked = false; EditorApplication.UnlockReloadAssemblies();
        }
    }
}
#endif

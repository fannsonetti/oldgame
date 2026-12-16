#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Play the Game scene, then run PRIMAL/Check Weapons. Gives the local player each weapon, swings it, and writes
    /// results plus a contact sheet (rows: weapons; columns: carried, wind-up, impact, follow-through).
    /// </summary>
    public sealed class WeaponPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Weapons";
        const int Cell = 320;
        readonly List<string> results = new List<string>();

        [UnityEditor.MenuItem("PRIMAL/Check Weapons (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Weapon checks").AddComponent<WeaponPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Weapon checks] " + message);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && !session.Ready) yield return null;
            Check(session, "Gameplay ready");
            CheckRules();
            var player = session.Players[0];
            var input = player.GetComponent<LocalPlayerInput>(); var hands = player.GetComponent<PlayerInteraction>();
            var pack = player.GetComponent<Inventory>(); var body = player.GetComponentInChildren<CharacterPresentation>();
            var hud = FindObjectOfType<GameplayHud>(); var view = Camera.main.GetComponent<ThirdPersonCamera>();
            var saved = (ItemStack[])pack.slots.Clone();
            float oldStep = Time.captureDeltaTime;
            var panel = FindObjectOfType<InventoryPanel>(); // it would cover the shots
            if (panel && panel.Open) typeof(InventoryPanel).GetMethod("SetOpen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(panel, new object[] { false });
            input.enabled = false; hands.enabled = false; view.enabled = false;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 60;
            var ids = new[] { ItemId.StoneAxe, ItemId.Spear, ItemId.Club, ItemId.BoneKnife, ItemId.FlintKnife, ItemId.StoneMaul, ItemId.SpikedClub, ItemId.JawboneClub, ItemId.AntlerPick, ItemId.HandAxe, ItemId.Harpoon, ItemId.Bow };
            var sheet = new Texture2D(Cell * 4, Cell * ids.Length, TextureFormat.RGB24, false);
            for (int i = 0; i < 60; i++) { player.Simulate(default, 1f / 60); yield return null; }
            for (int row = 0; row < ids.Length; row++)
            {
                var id = ids[row]; var move = WeaponMove.For(id);
                var mesh = ItemModels.Build(id, new System.Random(1)); var b = mesh.bounds;
                Check(mesh.vertexCount > 100 && b.max.y > .12f && b.min.y < -.05f, $"{id} model: grip at origin, bounds {b.min:F2} .. {b.max:F2}");
                if (id == ItemId.StoneAxe) Check(b.max.x > -b.min.x, "Axe blade is on +x");
                Destroy(mesh);
                Check(ItemIcons.Get(id), id + " icon renders");
                Check(Array.Exists(Recipe.All, r => r.outputs[0].Item == id), id + " is craftable");

                Array.Clear(pack.slots, 0, pack.slots.Length);
                pack.slots[hud.SelectedSlot] = new ItemStack { item = id, count = 1 };
                if (id == ItemId.Bow) pack.slots[Inventory.Carry - 1] = new ItemStack { item = ItemId.Arrow, count = 5 };
                for (int i = 0; i < 20; i++) yield return null;
                Check(body.Held == id, id + " is held");
                var at = player.transform.position;
                Camera.main.transform.position = at + player.transform.right * 1.5f + player.transform.forward * 1.9f + Vector3.up * 1.5f;
                Camera.main.transform.LookAt(at + Vector3.up * 1.1f + player.transform.forward * .25f);

                var shots = new[] { -1f, move.windup * .95f, move.ImpactTime, move.windup + move.strike };
                yield return Shot(sheet, 0, ids.Length - 1 - row);
                if (id == ItemId.Bow)
                {
                    // the bow is aimed, not swung; columns: carried, raised, half drawn, full draw
                    foreach (float draw in new[] { 0f, .5f, 1f }) { for (int i = 0; i < 25; i++) { body.BowDraw = draw; yield return null; } yield return Shot(sheet, 1 + (int)(draw * 2), ids.Length - 1 - row); }
                    float apart = Vector3.Dot(body.HandGoal(0) - body.HandGoal(1), player.transform.forward);
                    Check(apart > .3f, $"Full draw: bow hand {apart:F2} m ahead of the string hand");
                    body.BowDraw = -1; continue;
                }
                float start = Time.time; body.Punch(1); int next = 1;
                while (Time.time - start < move.Duration + .1f)
                {
                    if (next < shots.Length && Time.time - start >= shots[next] - .008f)
                    { yield return Shot(sheet, next, ids.Length - 1 - row); next++; }
                    else yield return null;
                }
                Check(next == shots.Length, id + " swing played through");
            }
            yield return CheckHits(player, pack, body, hud);
            yield return CheckArms(player, pack, body, hud);
            File.WriteAllBytes(Folder + "/sheet.png", sheet.EncodeToPNG()); Destroy(sheet);
            Array.Copy(saved, pack.slots, saved.Length); pack.Load(saved);
            Time.captureDeltaTime = oldStep; input.enabled = true; hands.enabled = true; view.enabled = true;
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }

        // every weapon's own hitbox has to find the bruiser's hurtboxes from a fighting distance
        public bool ContactDone { get; private set; }
        public IEnumerator CheckWeaponContact(ItemId item)
        {
            var player=FindObjectOfType<GameplaySession>().Players[0];var pack=player.GetComponent<Inventory>();
            var input=player.GetComponent<LocalPlayerInput>();var hands=player.GetComponent<PlayerInteraction>();
            bool wasInput=input.enabled,wasHands=hands.enabled;input.enabled=hands.enabled=false;
            var saved=(ItemStack[])pack.slots.Clone();
            yield return CheckHits(player,pack,player.GetComponentInChildren<CharacterPresentation>(),FindObjectOfType<GameplayHud>(),item);
            Array.Copy(saved,pack.slots,saved.Length);pack.Load(saved);input.enabled=wasInput;hands.enabled=wasHands;
            ContactDone=true;results.Add("DONE");File.WriteAllLines(Folder+"/results.txt",results);
        }
        IEnumerator CheckHits(PlayerMotor player, Inventory pack, CharacterPresentation body, GameplayHud hud, ItemId? only=null)
        {
            var brute = FindObjectOfType<BruiserBody>(); if (!brute) yield break;
            brute.enabled = false;
            var target = brute.GetComponent<AnatomicalHealth>(); var contacts = new List<WeaponContact>();
            var home = player.transform.position; var old = body.Struck;
            body.Struck = c => { if (c.hurtbox.owner == target) contacts.Add(c); };
            var ids = new[] { ItemId.None, ItemId.StoneAxe, ItemId.Spear, ItemId.Club, ItemId.BoneKnife, ItemId.FlintKnife, ItemId.StoneMaul, ItemId.SpikedClub, ItemId.JawboneClub, ItemId.AntlerPick, ItemId.HandAxe, ItemId.Harpoon };
            if(only.HasValue)ids=new[]{only.Value};
            foreach (var id in ids)
            {
                Array.Clear(pack.slots, 0, pack.slots.Length);
                if (id != ItemId.None) pack.slots[hud.SelectedSlot] = new ItemStack { item = id, count = 1 };
                var log = new List<string>(); int landed = 0;bool workingFace=false;
                foreach (float distance in new[] { .55f, .7f, .95f, 1.1f, 1.25f, 1.4f, 1.55f, 1.7f, 2.1f, 2.4f })
                {
                    target.ResetHealth(); contacts.Clear(); body.AimPitch = 0;
                    var at = brute.transform.position - brute.transform.right * 0 + brute.transform.forward * distance;
                    player.Teleport(at + Vector3.up * .05f, Quaternion.LookRotation(-brute.transform.forward));
                    for (int i = 0; i < 40; i++) { player.Simulate(default, 1f / 60); yield return null; }
                    contacts.Clear(); // Ignore the previous distance's recovery while settling at the new position.
                    body.Punch(1);
                    for (int i = 0; i < 100; i++) yield return null;
                    foreach (var c in contacts) { landed++;workingFace|=c.weapon==id; log.Add($"{distance}m {c.hurtbox.part} {c.damage:F0} {(c.weapon == ItemId.None ? "blunt" : c.piercing?"pierce":"working face")}"); }
                }
                Check(landed > 0, $"{(id == ItemId.None ? "Fist" : id.ToString())} lands: {string.Join("; ", log)}");
                if(id!=ItemId.None&&WeaponMove.For(id).style!=BlowStyle.Blunt)Check(workingFace,id+" lands with its point or cutting edge");
            }
            target.ResetHealth(); brute.enabled = true; body.Struck = old; player.Teleport(home, player.transform.rotation);

            // a severed arm and leg, for the eye
            target.Sever(BodyPart.LeftArm); target.Sever(BodyPart.RightLeg);
            yield return new WaitForSeconds(1.5f);
            var look = brute.transform;
            for (int shot = 0; shot < 2; shot++)
            {
                var joint = look.position + Vector3.up * (shot == 0 ? 1.3f : .55f);
                Camera.main.transform.position = joint + (look.forward - look.right * (shot == 0 ? .8f : -.5f)).normalized * .9f + Vector3.up * .15f;
                Camera.main.transform.LookAt(joint);
                yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Folder + "/stump" + shot + ".png"); yield return new WaitForSeconds(.4f);
            }
            target.ResetHealth(); yield return null;

            // a killing blow hands the body to physics; coming back takes it away again
            var corpse = brute.GetComponentInChildren<CharacterPresentation>();
            var pelvis = Array.Find(corpse.GetComponentsInChildren<Transform>(), t => t.name == "Hips"); float standing = pelvis.position.y;
            brute.enabled = false; target.ApplyDamage(BodyPart.Head, 1000);
            yield return new WaitForSeconds(2);
            var hips = pelvis.GetComponent<Rigidbody>();
            Check(corpse.Ragdolled && hips && !hips.isKinematic && hips.position.y < standing - .3f, $"Dead body ragdolls and falls (hips {standing:F2} -> {(hips ? hips.position.y : 0):F2})");
            Camera.main.transform.position = look.position + look.forward * 2.2f + Vector3.up * 1.6f; Camera.main.transform.LookAt(look.position + Vector3.up * .2f);
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Folder + "/ragdoll.png"); yield return new WaitForSeconds(.4f);
            target.ResetHealth(); yield return null; yield return null;
            Check(!corpse.Ragdolled && !corpse.GetComponentInChildren<CharacterJoint>(), "Back to life, the ragdoll is gone");
            brute.enabled = true;
        }

        // attacking backwards, and what broken arms do to a weapon. arms.png rows: sound, right arm broken, left arm broken
        IEnumerator CheckArms(PlayerMotor player, Inventory pack, CharacterPresentation body, GameplayHud hud)
        {
            var health = player.GetComponent<AnatomicalHealth>(); var at = player.transform.position;
            player.Teleport(at, Quaternion.identity);
            for (int i = 0; i < 60; i++) player.Simulate(new PlayerCommand { move = Vector2.down, aim = true, sprint = true }, 1f / 60);
            Check(player.transform.forward.z > .99f && player.transform.position.z < at.z - .5f && !player.Sprinting, "Attacking while walking backwards keeps facing the view");
            player.Teleport(at, Quaternion.identity);
            var sheet = new Texture2D(Cell * 4, Cell * 3, TextureFormat.RGB24, false);
            var hurt = new[] { BodyPart.Head, BodyPart.RightArm, BodyPart.LeftArm };
            var ids = new[] { ItemId.Spear, ItemId.StoneAxe };
            for (int row = 0; row < 3; row++)
                for (int w = 0; w < 2; w++)
                {
                    health.ResetHealth(); if (row > 0) health.ApplyDamage(hurt[row], 100);
                    Array.Clear(pack.slots, 0, pack.slots.Length); pack.slots[hud.SelectedSlot] = new ItemStack { item = ids[w], count = 1 };
                    for (int i = 0; i < 40; i++) { player.Simulate(default, 1f / 60); yield return null; }
                    int lead = row == 1 ? 0 : 1;
                    Check(body.LeadHand == lead, hurt[row] + " row: " + ids[w] + " is in the working hand");
                    Camera.main.transform.position = at + player.transform.forward * 2.3f + player.transform.right * .9f + Vector3.up * 1.4f;
                    Camera.main.transform.LookAt(at + Vector3.up * 1.05f);
                    yield return Shot(sheet, w * 2, 2 - row);
                    body.Punch(lead); var move = body.MoveFor(lead); float start = Time.time;
                    while (Time.time - start < move.ImpactTime) yield return null;
                    yield return Shot(sheet, w * 2 + 1, 2 - row);
                    yield return new WaitForSeconds(move.Duration);
                }
            File.WriteAllBytes(Folder + "/arms.png", sheet.EncodeToPNG()); Destroy(sheet);
            health.ResetHealth();
        }

        // the swing physics and hit effectiveness, without a scene
        void CheckRules()
        {
            var axe = WeaponMove.For(ItemId.StoneAxe); var spear = WeaponMove.For(ItemId.Spear);
            var fast = Vector3.forward * 6;
            Check(Combat.Evaluate(axe, ItemId.StoneAxe, BodyPart.Torso, 1, fast, Vector3.up, Vector3.forward, out var edge, out var cuts) && cuts == ItemId.StoneAxe, "Axe edge cuts");
            Check(Combat.Evaluate(axe, ItemId.StoneAxe, BodyPart.Torso, .2f, fast, Vector3.up, Vector3.forward, out var haft, out var bruise) && bruise == ItemId.None && haft < edge, "Haft only bruises, weakly");
            Check(Combat.Evaluate(axe, ItemId.StoneAxe, BodyPart.Head, 1, fast, Vector3.up, Vector3.forward, out var head, out _) && head > edge, "Head hits hurt more");
            Check(Combat.Evaluate(spear, ItemId.Spear, BodyPart.Torso, 1, fast, Vector3.right, Vector3.up, out _, out var swept) && swept == ItemId.None, "A spear swept sideways does not stab");
            Check(!Combat.Evaluate(axe, ItemId.StoneAxe, BodyPart.Torso, 1, fast * .1f, Vector3.up, Vector3.forward, out _, out _), "A touch is no blow");
            float healthy = Reach(axe, WeaponSwing.Speed(1), 1), weak = Reach(axe, WeaponSwing.Speed(.25f), 1);
            Check(weak > healthy * 1.8f, $"A weak arm swings slower ({healthy:F2}s / {weak:F2}s)");
            var held = new WeaponSwing(); var loose = new WeaponSwing(); held.Rest(spear); loose.Rest(spear);
            held.Step(spear, .5f); loose.Step(spear, .5f, 0);
            Check(loose.axis.y < held.axis.y - .2f, "A two-handed weapon sags in one hand");
            var blocked = new WeaponSwing(); var club = WeaponMove.For(ItemId.Club); blocked.Rest(club); blocked.Begin(); blocked.Step(club, club.windup + .05f);
            float blockedAt = blocked.time; blocked.Rebound(); blocked.Step(club, .2f);
            Check(blocked.Rebounding && blocked.time < blockedAt && !blocked.Striking(club), "A blow blocked by scenery plays back the way it came");
            blocked.Step(club, 1); Check(!blocked.Swinging(club), "then ends where it started");
            foreach (var body in new[] { "Male_Body_Avg", "Male_Body_Lean", "Male_Body_Stocky", "Female_Body_Avg", "Female_Body_Lean", "Female_Body_Broad" })
                Check(Resources.LoadAll<AnimationClip>("Animations/Combat/" + body).Length == 41, body + " has all 41 combat clips");
            float widest = 0; for (int i = 0; i < 500; i++) widest = Mathf.Max(widest, Vector3.Angle(Vector3.forward, PlayerInteraction.Spread(Vector3.forward, 4)));
            Check(widest <= 4.01f && widest > 3 && PlayerInteraction.Spread(Vector3.forward, 0) == Vector3.forward, $"Arrows scatter within the bloom ({widest:F2} of 4 degrees)");
        }

        // seconds until the hand has been driven out in front
        static float Reach(WeaponMove move, float speed, float support)
        {
            var swing = new WeaponSwing(); swing.Rest(move); swing.Begin(); float t = 0;
            while (t < 5 && (swing.time < move.windup || swing.hand.z < .6f)) { swing.Step(move, speed / 120, support); t += 1f / 120; }
            return t;
        }

        static IEnumerator Shot(Texture2D sheet, int column, int row)
        {
            yield return new WaitForEndOfFrame();
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            int side = screen.height * 4 / 5, x0 = (screen.width - side) / 2, y0 = (screen.height - side) / 2;
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                    sheet.SetPixel(column * Cell + x, row * Cell + y, screen.GetPixel(x0 + x * side / Cell, y0 + y * side / Cell));
            Destroy(screen);
        }
    }
}
#endif

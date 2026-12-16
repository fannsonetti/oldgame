#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Play the Game scene, then run PRIMAL/Check Slingshot: the recipe, the stretching bands, a real shot, where its stone ends up and what it does to a body.</summary>
    public sealed class SlingshotPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Slingshot";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly List<string> results = new List<string>();

        [UnityEditor.MenuItem("PRIMAL/Check Slingshot (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Slingshot checks").AddComponent<SlingshotPlayModeChecks>(); }

        void Check(bool ok, string message)
        {
            results.Add((ok ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!ok) Debug.LogError("[Slingshot checks] " + message);
        }

        // how far the pouch is from where it hangs at rest, and from the drawing fingers
        static Vector3 Pouch(GameObject held)
        {
            var mesh = held.GetComponent<MeshFilter>().sharedMesh; var v = mesh.vertices; var follow = mesh.uv2; var sum = Vector3.zero; int n = 0;
            for (int i = 0; i < v.Length; i++) if (follow[i].x > .999f) { sum += v[i]; n++; }
            return sum / Mathf.Max(1, n);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder); foreach (var old in Directory.GetFiles(Folder)) File.Delete(old);
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            var recipe = Recipe.All.FirstOrDefault(r => r.outputs[0].Item == ItemId.Slingshot);
            Check(recipe != null && recipe.materials.All(m => m.Item == ItemId.Stick || m.Item == ItemId.Cord || m.Item == ItemId.Fiber), "Crafted from stick, cord and fibre");
            Check(KnowledgeCatalog.Engram("bow").after.Contains("slingshot"), "The bow builds on the slingshot");
            Check(ItemIcons.Get(ItemId.Slingshot), "Icon renders"); SaveIcon();

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position = new Vector3(0, 499.9f, 0); floor.transform.localScale = new Vector3(80, .2f, 80);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.position = new Vector3(0, 502, 15); wall.transform.localScale = new Vector3(20, 4, .3f);
            var eye = new GameObject("Slingshot camera").AddComponent<Camera>(); eye.CopyFrom(Camera.main); eye.enabled = false; eye.fieldOfView = 32; eye.nearClipPlane = .05f;
            float step = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 60;
            var player = session.Players[0]; var hands = player.GetComponent<PlayerInteraction>(); var input = player.GetComponent<LocalPlayerInput>();
            var pack = player.GetComponent<Inventory>(); var hud = FindObjectOfType<GameplayHud>();
            hands.enabled = false; input.enabled = false; var view = input.view; input.view = null; // shots go straight ahead
            if (view) view.enabled = false;

            // every body: the pouch is in the fingers at full draw, and back at rest once let go
            for (int b = 0; b < 6; b++)
            {
                var motor = session.SpawnPlayer(3, b < 3 ? CharacterKind.Caveman : CharacterKind.Cavewoman, false, true, new CharacterAppearance(0, 0, 0, b % 3));
                yield return null;
                motor.GetComponent<LocalPlayerInput>().enabled = false;
                var body = motor.GetComponentInChildren<CharacterPresentation>();
                motor.Teleport(new Vector3(0, 500.05f, 0), Quaternion.identity); body.Held = ItemId.Slingshot;
                var name = (b < 3 ? "Male" : "Female") + b % 3;
                for (int i = 0; i < 60; i++) { motor.Simulate(default, 1f / 60); yield return null; }
                yield return Picture(eye, motor.transform, name + "_0carry");
                var held = (GameObject)typeof(CharacterPresentation).GetField("heldModel", Private).GetValue(body);
                var rest = Pouch(held);
                var head = body.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
                for (int i = 0; i <= 75; i++)
                {
                    body.BowDraw = Mathf.Min(1, i / 51f); motor.Simulate(default, 1f / 60); yield return null;
                    if (b == 0 && (i == 8 || i == 14 || i == 25 || i == 38)) yield return Picture(eye, motor.transform, name + "_1draw" + i.ToString("00"));
                }
                yield return Picture(eye, motor.transform, name + "_2full");
                var nocked = (GameObject)typeof(CharacterPresentation).GetField("nocked", Private).GetValue(body);
                Vector3 pouch = held.transform.TransformPoint(Pouch(held)), stone = nocked.GetComponent<Renderer>().bounds.center;
                Check(nocked.activeSelf && Vector3.Distance(pouch, stone) < .02f, $"{name}: the stone sits in the pouch ({Vector3.Distance(pouch, stone) * 100:F1} cm)");
                Vector3 pull = pouch - held.transform.TransformPoint(rest); float off = Vector3.Angle(-pull, motor.transform.forward);
                Check(pull.magnitude > .35f && off < 25, $"{name}: drawn {pull.magnitude:F2} m back, {off:F0} degrees off the aim; fork faces {Vector3.Angle(held.transform.right, motor.transform.forward):F0} off");
                Check(Vector3.Distance(pouch, head.position) < .35f, $"{name}: drawn to the face ({Vector3.Distance(pouch, head.position):F2} m from the head bone)");
                body.ReleaseBow(); body.BowDraw = -1;
                for (int i = 0; i < 6; i++) yield return null;
                if (b == 0) yield return Picture(eye, motor.transform, name + "_3loosed");
                Check(Vector3.Distance(Pouch(held), rest) < .001f && !nocked.activeSelf, name + ": the bands snap back");
                session.RemovePlayer(3); yield return null;
            }

            // a real shot at the wall: one stone spent, and found again at its foot
            var field = hands.field; var mine = player.GetComponentInChildren<CharacterPresentation>();
            player.Teleport(new Vector3(0, 500.05f, 0), Quaternion.identity);
            System.Array.Clear(pack.slots, 0, pack.slots.Length);
            pack.slots[hud.SelectedSlot] = new ItemStack { item = ItemId.Slingshot, count = 1 }; pack.slots[Inventory.Carry - 1] = new ItemStack { item = ItemId.Stone, count = 3 };
            for (int i = 0; i < 20; i++) yield return null;
            Check(mine.Held == ItemId.Slingshot && hands.HoldingBow, "Held from the hotbar and aimed like a bow");
            var bloom = typeof(PlayerInteraction).GetField("<Bloom>k__BackingField", Private); var shoot = typeof(PlayerInteraction).GetMethod("Shoot", Private);
            int before = field.sources.Count(s => s.item == ItemId.Stone && s.position.y > 400);
            bloom.SetValue(hands, 0f); shoot.Invoke(hands, new object[] { 1f });
            Check(pack.Count(ItemId.Stone) == 2, "A shot spends one stone");
            Check(FindObjectsOfType<ArrowShot>().Length == 1, "One stone in flight");
            for (int i = 0; i < 60; i++) yield return null;
            var landed = field.sources.Where(s => s.item == ItemId.Stone && s.position.y > 400).ToArray();
            Check(landed.Length == before + 1 && landed.Last().position.z < 15 && landed.Last().position.z > 13.5f && landed.Last().IsPickup, "The stone lies at the foot of the wall, ready to pick up" + (landed.Length > 0 ? " " + landed.Last().position : ""));
            Check(FindObjectsOfType<ArrowShot>().Length == 0 && ArrowShot.Lying.Count == 0, "It does not stick like an arrow");

            // a body: bruised, less than by an arrow, with nothing left in it
            var lost = new float[2];
            for (int k = 0; k < 2; k++)
            {
                var victim = session.SpawnPlayer(3, CharacterKind.Caveman, false, true); yield return null;
                victim.GetComponent<LocalPlayerInput>().enabled = false; victim.Teleport(new Vector3(0, 500.05f, 8), Quaternion.Euler(0, 180, 0));
                for (int i = 0; i < 40; i++) { victim.Simulate(default, 1f / 60); yield return null; }
                var health = victim.GetComponent<AnatomicalHealth>(); float Total() => Enumerable.Range(0, 6).Sum(p => health.GetHealth((BodyPart)p));
                float whole = Total(); var weapon = k == 0 ? ItemId.Slingshot : ItemId.Bow; var ammo = Items.Ammo(weapon);
                ArrowShot.Fire(hands, player.GetComponent<AnatomicalHealth>(), new Vector3(0, 501.3f, 1), Vector3.forward, WeaponMove.For(weapon).damage * 1.2f, ArrowShot.FullSpeed(ammo), ammo);
                for (int i = 0; i < 25; i++) yield return null;
                lost[k] = whole - Total();
                if (k == 0) Check(Enumerable.Range(0, 6).All(p => health.Embedded((BodyPart)p) == 0), "Nothing is left in the wound");
                session.RemovePlayer(3); yield return null;
            }
            Check(lost[0] > 3 && lost[0] < lost[1], $"A stone hurts ({lost[0]:F1}), an arrow more ({lost[1]:F1})");

            Time.captureDeltaTime = step; input.view = view; if (view) view.enabled = true; hands.enabled = input.enabled = true;
            Destroy(floor); Destroy(wall); Destroy(eye.gameObject);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results); Destroy(gameObject);
        }

        static void SaveIcon()
        {
            var icon = ItemIcons.Get(ItemId.Slingshot); var rt = RenderTexture.GetTemporary(icon.width, icon.height); Graphics.Blit(icon, rt); RenderTexture.active = rt;
            var copy = new Texture2D(icon.width, icon.height); copy.ReadPixels(new Rect(0, 0, icon.width, icon.height), 0, 0); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Folder + "/icon.png", copy.EncodeToPNG()); Destroy(copy);
        }

        // front three-quarter, left side, back three-quarter, right close-up of the hands
        static IEnumerator Picture(Camera eye, Transform who, string name)
        {
            yield return new WaitForEndOfFrame();
            const int W = 480, H = 600; var rt = new RenderTexture(W, H, 24); var sheet = new Texture2D(W * 4, H, TextureFormat.RGB24, false); eye.targetTexture = rt;
            var from = new[] { new Vector3(-1.9f, 1.5f, 3), new Vector3(-3.6f, 1.4f, .2f), new Vector3(1.6f, 1.8f, -3), new Vector3(1.5f, 1.75f, 1.3f) };
            for (int i = 0; i < 4; i++)
            {
                eye.transform.position = who.TransformPoint(from[i]); eye.transform.LookAt(who.TransformPoint(i == 3 ? new Vector3(0, 1.4f, .3f) : new Vector3(0, .95f, .1f)));
                eye.Render(); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), i * W, 0);
            }
            RenderTexture.active = null; eye.targetTexture = null; sheet.Apply();
            File.WriteAllBytes(Folder + "/" + name + ".png", sheet.EncodeToPNG()); Destroy(rt); Destroy(sheet);
        }
    }
}
#endif

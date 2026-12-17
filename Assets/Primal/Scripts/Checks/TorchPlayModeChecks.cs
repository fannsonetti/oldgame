#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Play the Game scene, then run PRIMAL/Check Torch: the hold on every body, lighting at a campfire, the fire itself, its warmth and how it goes out.</summary>
    public sealed class TorchPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Torch";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly List<string> results = new List<string>();

        [UnityEditor.MenuItem("PRIMAL/Check Torch (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Torch checks").AddComponent<TorchPlayModeChecks>(); }

        void Check(bool ok, string message)
        {
            results.Add((ok ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!ok) Debug.LogError("[Torch checks] " + message);
        }
        static GameObject Model(CharacterPresentation body) => (GameObject)typeof(CharacterPresentation).GetField("heldModel", Private).GetValue(body);

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder); foreach (var old in Directory.GetFiles(Folder)) File.Delete(old);
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            Check(Recipe.All.Any(r => r.outputs[0].Item == ItemId.Torch) && !Recipe.All.Any(r => r.outputs[0].Item == ItemId.LitTorch), "Made unlit");
            SaveIcon(ItemId.Torch); SaveIcon(ItemId.LitTorch);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position = new Vector3(0, 499.9f, 0); floor.transform.localScale = new Vector3(80, .2f, 80);
            var eye = new GameObject("Torch camera").AddComponent<Camera>(); eye.CopyFrom(Camera.main); eye.enabled = false; eye.fieldOfView = 32; eye.nearClipPlane = .05f;
            float step = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 60;
            var player = session.Players[0]; CookingPlayModeChecks.Teach(player); var hands = player.GetComponent<PlayerInteraction>(); var input = player.GetComponent<LocalPlayerInput>();
            var pack = player.GetComponent<Inventory>(); var hud = FindObjectOfType<GameplayHud>(); var mine = player.GetComponentInChildren<CharacterPresentation>();
            var saved = (ItemStack[])pack.slots.Clone(); var home = player.transform.position; var facing = player.transform.rotation;

            for (int b = 0; b < 6; b++)
            {
                var motor = session.SpawnPlayer(3, b < 3 ? CharacterKind.Caveman : CharacterKind.Cavewoman, false, true, new CharacterAppearance(0, 0, 0, b % 3));
                yield return null;
                motor.GetComponent<LocalPlayerInput>().enabled = false;
                var body = motor.GetComponentInChildren<CharacterPresentation>(); var name = (b < 3 ? "Male" : "Female") + b % 3;
                motor.Teleport(new Vector3(0, 500.05f, 0), Quaternion.identity);
                foreach (var item in b == 0 ? new[] { ItemId.Torch, ItemId.LitTorch } : new[] { ItemId.LitTorch })
                {
                    body.Held = item;
                    for (int i = 0; i < 90; i++) { motor.Simulate(default, 1f / 60); yield return null; }
                    yield return Picture(eye, motor.transform, name + "_" + item);
                }
                var bones = body.GetComponentsInChildren<Transform>(); Transform B(string n) => bones.First(t => t.name == n);
                string side = body.LeadHand == 0 ? ".L" : ".R";
                Vector3 up = B("UpperArm" + side).position, el = B("LowerArm" + side).position, ha = B("Hand" + side).position;
                // standing, walking and running: the worst of every frame
                foreach (var (gait, cmd) in new[] { ("stands", default(PlayerCommand)), ("walks", new PlayerCommand { move = Vector2.up }), ("runs", new PlayerCommand { move = Vector2.up, sprint = true }) })
                {
                    float tilt = 0, near = 9, flex = 0, low = 999;
                    for (int i = 0; i < 100; i++)
                    {
                        motor.Simulate(cmd, 1f / 60); yield return null; if (i < 40) continue;
                        var m = Model(body).transform; up = B("UpperArm" + side).position; el = B("LowerArm" + side).position; ha = B("Hand" + side).position;
                        tilt = Mathf.Max(tilt, Vector3.Angle(m.up, Vector3.up));
                        flex = Mathf.Max(flex, Vector3.Angle(el - up, ha - el));
                        var head = B("Head").position + Vector3.up * .08f; for (float y = -.12f; y <= .5f; y += .05f) near = Mathf.Min(near, Vector3.Distance(head, m.TransformPoint(Vector3.up * y)));
                        low = Mathf.Min(low, m.TransformPoint(Vector3.up * .4f).y - motor.transform.position.y);
                        if (b % 3 == 0 && i == 70) yield return Picture(eye, motor.transform, name + "_" + gait);
                    }
                    Check(tilt < 25 && near > .24f && flex < 145 && low > 1.2f, $"{name} {gait}: upright within {tilt:F0} degrees, {near:F2} m from the head, elbow {flex:F0}, head of the torch {low:F2} m up");
                }
                session.RemovePlayer(3); yield return null;
            }

            // lit at a campfire, by the player's own hands
            System.Array.Clear(pack.slots, 0, pack.slots.Length); hud.SelectSlot(0);
            pack.slots[0] = new ItemStack { item = ItemId.Torch, count = 1 }; pack.Touch();
            player.Teleport(home, facing);
            for (int i = 0; i < 20; i++) yield return null;
            var builds = session.Buildings; var at = home + player.transform.forward * 1.3f; at.y = session.environment.GroundHeight(at.x, at.z);
            var before = new HashSet<uint>(builds.pieces.Keys);
            builds.Execute(new BuildOp { kind = BuildOpKind.Place, def = "campfire", position = at, rotation = Quaternion.identity, amount = 1 }, at);
            var pit = builds.pieces.Values.FirstOrDefault(p => !before.Contains(p.Id));
            Check(pit && pit.Complete, "A campfire stands by");
            if (pit)
            {
                pit.state.lit = false;
                Check(!hands.LightTorch(pit) && pack.slots[0].item == ItemId.Torch, "A cold campfire lights nothing");
                builds.Execute(new BuildOp { kind = BuildOpKind.Fuel, piece = pit.Id, item = ItemId.Wood, count = 3 }, at);
                builds.Execute(new BuildOp { kind = BuildOpKind.Light, piece = pit.Id }, at);
                Check(pit.state.lit && hands.LightTorch(pit) && pack.slots[0].item == ItemId.LitTorch, "A burning one lights the torch in hand");
                for (int i = 0; i < 90; i++) yield return null;
                yield return Picture(eye, player.transform, "campfire");
                builds.Execute(new BuildOp { kind = BuildOpKind.Extinguish, piece = pit.Id }, at);
                double phase = session.clock.Phase; session.SetHour(0);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Picture(eye, player.transform, "night"); session.clock.SetPhase(phase);
            }
            else { hands.enabled = true; pack.SetTorch(0, true); }
            for (int i = 0; i < 120; i++) yield return null;
            var fire = mine.GetComponentInChildren<TorchFire>(); var light = fire ? fire.GetComponentInChildren<Light>() : null;
            Check(mine.Held == ItemId.LitTorch && fire && light && light.enabled, "The torch in hand burns");
            if (fire)
            {
                Check(fire.GetComponentsInChildren<ParticleSystem>().Length == 4 && fire.GetComponentsInChildren<ParticleSystem>().All(p => p.name == "Embers" || p.particleCount > 0), "Flame and smoke rise from it");
                float lo = 9, hi = 0; for (int i = 0; i < 120; i++) { lo = Mathf.Min(lo, light.intensity); hi = Mathf.Max(hi, light.intensity); yield return null; }
                Check(hi - lo > .15f && lo > .8f, $"Its light flickers ({lo:F2} to {hi:F2})");
                var chest = player.transform.position + Vector3.up * 1.2f;
                Check(TorchFire.Warmth(chest) > .15f && TorchFire.Warmth(chest + Vector3.right * 4) == 0, $"It warms the holder by {14 * TorchFire.Warmth(chest):F1} degrees and nobody 4 m off");
            }
            // how it goes out
            hud.EmptyHands(); for (int i = 0; i < 5; i++) yield return null;
            Check(pack.slots[0].item == ItemId.LitTorch && !mine.GetComponentInChildren<TorchFire>(), "Stowed at the belt it stays alight, unseen");
            hud.SelectSlot(0); for (int i = 0; i < 5; i++) yield return null;
            Check(hands.StartEating(0) && pack.slots[0].item == ItemId.Torch, "Right-click puts it out");
            pack.SetTorch(0, true); pack.Move(0, Inventory.HotbarSize + 2); for (int i = 0; i < 3; i++) yield return null;
            Check(pack.slots[Inventory.HotbarSize + 2].item == ItemId.Torch, "It goes out in the pack");
            pack.Move(Inventory.HotbarSize + 2, 0); pack.SetTorch(0, true);
            Check(pack.Pull(0).item == ItemId.Torch, "It goes out when dropped");
            for (int i = 0; i < 3; i++) yield return null;
            Check(!FindObjectsOfType<TorchFire>().Any(), "No fire is left behind");

            if (pit) builds.Execute(new BuildOp { kind = BuildOpKind.Dismantle, piece = pit.Id }, at);
            System.Array.Copy(saved, pack.slots, saved.Length); pack.Touch();
            Time.captureDeltaTime = step; Destroy(floor); Destroy(eye.gameObject);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results); Destroy(gameObject);
        }

        static void SaveIcon(ItemId id)
        {
            var icon = ItemIcons.Get(id); var rt = RenderTexture.GetTemporary(icon.width, icon.height); Graphics.Blit(icon, rt); RenderTexture.active = rt;
            var copy = new Texture2D(icon.width, icon.height); copy.ReadPixels(new Rect(0, 0, icon.width, icon.height), 0, 0); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Folder + "/icon_" + id + ".png", copy.EncodeToPNG()); Destroy(copy);
        }

        // front three-quarter, side, back three-quarter, close-up of the fire, the fist from outside and from the palm
        static IEnumerator Picture(Camera eye, Transform who, string name)
        {
            yield return new WaitForEndOfFrame();
            const int W = 480, H = 600, N = 6; var rt = new RenderTexture(W, H, 24); var sheet = new Texture2D(W * N, H, TextureFormat.RGB24, false); eye.targetTexture = rt;
            var from = new[] { new Vector3(1.9f, 1.5f, 3), new Vector3(3.6f, 1.4f, .2f), new Vector3(-1.6f, 1.8f, -3), new Vector3(1.4f, 1.6f, 1.5f), new Vector3(1.1f, 1.25f, .35f), new Vector3(-.5f, 1.35f, 1) };
            for (int i = 0; i < N; i++)
            {
                eye.transform.position = who.TransformPoint(from[i]); eye.transform.LookAt(who.TransformPoint(i > 3 ? new Vector3(.25f, 1.15f, .35f) : i == 3 ? new Vector3(.2f, 1.4f, .3f) : new Vector3(0, 1.1f, .1f)));
                eye.Render(); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), i * W, 0);
            }
            RenderTexture.active = null; eye.targetTexture = null; sheet.Apply();
            File.WriteAllBytes(Folder + "/" + name + ".png", sheet.EncodeToPNG()); Destroy(rt); Destroy(sheet);
        }
    }
}
#endif

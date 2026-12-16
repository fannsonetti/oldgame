#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Primal.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    /// <summary>First and third person: the same body, aim, speed and reach in both, with a picture of each situation from the eyes and from outside.</summary>
    public sealed class PerspectivePlayModeChecks : MonoBehaviour
    {
        public const string Folder = "Captures/Perspective";
        [UnityEditor.MenuItem("PRIMAL/Check Perspectives (Play Mode)")]
        public static void Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
            if (!FindObjectOfType<PerspectivePlayModeChecks>()) new GameObject("Perspective checks").AddComponent<PerspectivePlayModeChecks>();
        }

        public string only; // comma separated situations, empty = all
        readonly List<string> results = new List<string>();
        void Check(bool good, string what) { results.Add((good ? "PASS " : "FAIL ") + what); File.WriteAllLines(Folder + "/results.txt", results); }
        static FieldInfo Field(string name) => typeof(ThirdPersonCamera).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        void Look(float yaw, float pitch) { Field("<Yaw>k__BackingField").SetValue(view, yaw); Field("pitch").SetValue(view, pitch); body.AimPitch = pitch; }

        ThirdPersonCamera view; CharacterPresentation body; PlayerMotor player; Camera eye, outside;
        const int W = 384, H = 216;
        Texture2D Shot(Camera camera, bool own)
        {
            var target = RenderTexture.GetTemporary(W, H, 24); RenderTexture was = camera.targetTexture;
            if (own) Graphics.Blit(was, target); else { camera.targetTexture = target; camera.Render(); camera.targetTexture = was; }
            var active = RenderTexture.active; RenderTexture.active = target;
            var picture = new Texture2D(W, H, TextureFormat.RGB24, false); picture.ReadPixels(new Rect(0, 0, W, H), 0, 0); picture.Apply();
            RenderTexture.active = active; RenderTexture.ReleaseTemporary(target); return picture;
        }

        sealed class Scene { public string name; public ItemId held; public float pitch; public int frames = 45; public Func<int, PlayerCommand> move; public Action<int> act; public Outfit? worn; }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (!session || !session.Ready || session.Players.Count == 0) { yield return null; session = FindObjectOfType<GameplaySession>(); }
            yield return new WaitForSeconds(1);
            player = session.Players.Values.First(p => p.GetComponent<LocalPlayerInput>().isLocalPlayer); body = player.GetComponentInChildren<CharacterPresentation>();
            view = FindObjectOfType<ThirdPersonCamera>(); eye = view.GetComponent<Camera>();
            var input = player.GetComponent<LocalPlayerInput>(); var hands = player.GetComponent<PlayerInteraction>(); var pack = player.GetComponent<Inventory>(); var hud = FindObjectOfType<GameplayHud>();
            var health = player.GetComponent<AnatomicalHealth>();
            var saved = (ItemStack[])pack.slots.Clone(); var home = player.transform.position; var turned = player.transform.rotation;
            bool preferred = GameSettings.Data.firstPerson; var dressed = body.Worn; float step = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 60;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position = new Vector3(0, 59.9f, 10); floor.transform.localScale = new Vector3(60, .2f, 60);
            floor.GetComponent<Renderer>().sharedMaterial = new Material(session.characterShader) { color = new Color(.3f, .36f, .26f) };
            outside = new GameObject("Outside view").AddComponent<Camera>(); outside.enabled = false; outside.fieldOfView = 40; outside.nearClipPlane = .05f; outside.farClipPlane = 60;
            outside.clearFlags = CameraClearFlags.SolidColor; outside.backgroundColor = new Color(.45f, .55f, .65f);
            input.enabled = false; hands.enabled = false; input.DebugOpen = true;
            try
            {
                Func<int, PlayerCommand> walk = f => new PlayerCommand { move = Vector2.up, faceView = true }, run = f => new PlayerCommand { move = Vector2.up, sprint = true, faceView = true },
                    crouch = f => new PlayerCommand { crouch = true, faceView = true }, jump = f => new PlayerCommand { jump = f == 15, faceView = true };
                Scene S(string name, ItemId held = ItemId.None, float pitch = 8, Func<int, PlayerCommand> move = null, Action<int> act = null, int frames = 45, Outfit? worn = null) => new Scene { name = name, held = held, pitch = pitch, move = move, act = act, frames = frames, worn = worn };
                Action<int> blow = f => { if (f == 20) body.Punch(body.LeadHand, false); };
                var steel = CharacterOutfit.HeavyAssault; var fur = Outfit.FurCap | Outfit.FurJacket | Outfit.FurLeggings | Outfit.FurBoots | Outfit.FurMitts;
                var scenes = new[]
                {
                    S("empty"), S("down", pitch: 75), S("down45", pitch: 45), S("up", pitch: -60), S("walk", move: walk, pitch: 30), S("run", move: run, pitch: 20), S("crouch", move: crouch, pitch: 30), S("jump", move: jump, pitch: 30, frames: 30),
                    S("axe", ItemId.StoneAxe), S("axe-windup", ItemId.StoneAxe, act: blow, frames: 32), S("axe-blow", ItemId.StoneAxe, act: blow, frames: 42), S("spear", ItemId.Spear), S("spear-blow", ItemId.Spear, act: blow, frames: 42),
                    S("maul", ItemId.StoneMaul), S("maul-windup", ItemId.StoneMaul, act: blow, frames: 40), S("maul-blow", ItemId.StoneMaul, act: blow, frames: 55), S("punch", act: blow, frames: 34),
                    S("axe-strike", ItemId.StoneAxe, act: blow, frames: 37), S("maul-strike", ItemId.StoneMaul, act: blow, frames: 48), S("club", ItemId.Club), S("knife", ItemId.FlintKnife), S("axe-down", ItemId.StoneAxe, 60), S("walk-axe", ItemId.StoneAxe, move: walk), S("walk-down", pitch: 60, move: walk), S("run-axe", ItemId.StoneAxe, move: run), S("bow", ItemId.Bow), S("bow-drawn", ItemId.Bow, act: f => body.BowDraw = 1), S("torch", ItemId.LitTorch), S("stone", ItemId.Stone), S("hammer", ItemId.WoodHammer),
                    S("steel", ItemId.StoneAxe, worn: steel), S("steel-down", ItemId.StoneAxe, 70, worn: steel), S("fur-down", pitch: 60, worn: fur), S("fur", worn: fur),
                };
                var asked = string.IsNullOrEmpty(only) ? null : only.Split(',');
                var done = scenes.Where(s => asked == null || asked.Contains(s.name)).ToArray();
                const int Columns = 4; int rows = Mathf.CeilToInt(done.Length / (float)Columns);
                var sheet = new Texture2D(Columns * W, rows * H * 2, TextureFormat.RGB24, false);
                GameSettings.Data.firstPerson = true;
                for (int n = 0; n < done.Length; n++)
                {
                    var s = done[n];
                    player.Teleport(new Vector3(0, 60, 0), Quaternion.identity); Look(0, s.pitch);
                    body.Worn = s.worn ?? dressed; body.BowDraw = -1;
                    for (int i = 0; i < pack.slots.Length; i++) pack.slots[i] = default;
                    if (s.held != ItemId.None) pack.slots[hud.SelectedSlot] = new ItemStack { item = s.held, count = 1 };
                    float highest = 0, quickest = 0; var was = Vector3.zero;
                    for (int f = 0; f < s.frames; f++)
                    {
                        s.act?.Invoke(f);
                        player.Simulate(s.move != null ? s.move(f) : new PlayerCommand { faceView = true }, 1f / 60);
                        yield return new WaitForEndOfFrame();
                        var at = eye.transform.position - player.transform.position;
                        if (f > 25) { quickest = Mathf.Max(quickest, Mathf.Abs(at.y - was.y) * 60); highest = Mathf.Max(highest, at.y); }
                        was = at;
                    }
                    Check(view.FirstPerson && body.HeadHidden, s.name + ": seen from the eyes, " + was.y.ToString("F2") + " m up, " + new Vector2(was.x, was.z).magnitude.ToString("F2") + " m out; fastest bob " + quickest.ToString("F2") + " m/s");
                    int x = n % Columns * W, y = (rows - 1 - n / Columns) * H * 2;
                    var first = Shot(eye, true); sheet.SetPixels(x, y + H, W, H, first.GetPixels()); Destroy(first);
                    body.HideHead(false); outside.transform.position = player.transform.position + new Vector3(1.9f, 1.5f, 2.6f); outside.transform.LookAt(player.transform.position + Vector3.up * .95f);
                    var whole = Shot(outside, false); sheet.SetPixels(x, y, W, H, whole.GetPixels()); Destroy(whole);
                    body.HideHead(true);
                }
                sheet.Apply(); File.WriteAllBytes(Folder + "/sheet.png", sheet.EncodeToPNG()); Destroy(sheet);

                if (asked == null)
                {
                    body.Worn = dressed; body.BowDraw = -1;
                    // the look and the crosshair line survive switching
                    player.Teleport(new Vector3(0, 60, 0), Quaternion.identity); Look(37, -50); yield return null; yield return null;
                    var ahead = eye.transform.forward; float near = eye.nearClipPlane;
                    GameSettings.Data.firstPerson = false; yield return null; yield return null;
                    Check(Vector3.Angle(ahead, eye.transform.forward) < .1f, "Switching keeps the look");
                    Check(!body.HeadHidden && eye.nearClipPlane > near, "Third person shows the head again");
                    Check(body.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.name == "Hair").All(r => r.shadowCastingMode != ShadowCastingMode.ShadowsOnly), "Hair is drawn again");
                    Look(0, 10); yield return new WaitForSeconds(.5f);
                    float beside = Vector3.Dot(view.Aim.origin - player.transform.position - Vector3.up * player.CameraHeight, eye.transform.forward);
                    Check(Mathf.Abs(beside) < .02f && Vector3.Angle(view.Aim.direction, eye.transform.forward) < .01f, "Third person aims along the crosshair from beside the player");
                    // walking, sprinting and strafing go exactly as far in either view
                    foreach (var way in new[] { new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, -1), new Vector2(1, 1) })
                        foreach (bool sprint in new[] { false, true })
                        {
                            var gone = new float[2];
                            for (int v = 0; v < 2; v++)
                            {
                                player.Teleport(new Vector3(0, 60, 0), Quaternion.identity); player.GetComponent<PlayerStamina>().SetValue(100); for (int i = 0; i < 5; i++) player.Simulate(default, 1f / 60);
                                for (int i = 0; i < 60; i++) player.Simulate(new PlayerCommand { move = way, sprint = sprint, faceView = v == 1 }, 1f / 60);
                                gone[v] = Vector3.Distance(player.transform.position, new Vector3(0, player.transform.position.y, 0));
                            }
                            Check(Mathf.Abs(gone[0] - gone[1]) < .01f && gone[0] > 1, "Same ground covered " + way + (sprint ? " sprinting " : " walking ") + gone[0].ToString("F3") + " / " + gone[1].ToString("F3"));
                        }
                    // the eyes stay on this side of a wall
                    GameSettings.Data.firstPerson = true; player.Teleport(new Vector3(0, 60, 0), Quaternion.identity); Look(0, 0);
                    var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.position = new Vector3(0, 61.5f, 1.5f); wall.transform.localScale = new Vector3(4, 3, .2f); Physics.SyncTransforms();
                    for (int i = 0; i < 90; i++) { player.Simulate(new PlayerCommand { move = Vector2.up, sprint = true, faceView = true }, 1f / 60); yield return null; }
                    Check(eye.transform.position.z + eye.nearClipPlane < 1.4f, "Eyes stay out of a wall: " + (1.4f - eye.transform.position.z).ToString("F2") + " m away");
                    Destroy(wall); yield return null;
                    // death is watched from outside, and coming back returns to the eyes
                    health.ApplyDamage(BodyPart.Head, 1000); yield return null; yield return null;
                    Check(health.IsDead && !view.FirstPerson && !body.HeadHidden, "Death is seen from outside");
                    session.ResetPlayer(0); yield return null; yield return null; yield return null;
                    Check(view.FirstPerson && body.HeadHidden, "Respawn returns to the chosen view");
                }
                Check(results.All(r => !r.StartsWith("FAIL")), "ALL");
                Debug.Log("[Primal] Perspective checks: " + results.Count(r => r.StartsWith("FAIL")) + " failed of " + results.Count);
            }
            finally
            {
                GameSettings.Data.firstPerson = preferred; Time.captureDeltaTime = step; Destroy(floor); Destroy(outside.gameObject);
                body.Worn = dressed; body.BowDraw = -1; pack.Load(saved); player.Teleport(home, turned);
                input.enabled = true; hands.enabled = true; input.DebugOpen = false; Destroy(gameObject);
            }
        }
    }
}
#endif

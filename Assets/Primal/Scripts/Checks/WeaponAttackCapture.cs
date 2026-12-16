#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Play the Game scene, then run PRIMAL/Capture Attack Frames. The player stands still facing forward and swings each
    /// weapon once; every 1/24 s is rendered from the gameplay camera's own angle (perspective, same FOV) into
    /// Captures/Attacks/&lt;weapon&gt;.png. Under each frame a phase strip: red wind-up, yellow strike, grey recover, green after.
    /// Frames read left to right, top to bottom.
    /// </summary>
    public sealed class WeaponAttackCapture : MonoBehaviour
    {
        const string Folder = "Captures/Attacks";
        const int Width = 640, Height = 360, Strip = 8, Gap = 4, Columns = 4, Fps = 24;
        const float Tail = .25f; // keep filming after the move ends, to see it settle

        [UnityEditor.MenuItem("PRIMAL/Capture Attack Frames (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Attack capture").AddComponent<WeaponAttackCapture>(); }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && !session.Ready) yield return null;
            var player = session.Players[0];
            var input = player.GetComponent<LocalPlayerInput>(); var hands = player.GetComponent<PlayerInteraction>();
            var pack = player.GetComponent<Inventory>(); var body = player.GetComponentInChildren<CharacterPresentation>();
            var hud = FindObjectOfType<GameplayHud>(); var main = Camera.main; var view = main.GetComponent<ThirdPersonCamera>();
            var saved = (ItemStack[])pack.slots.Clone(); float oldStep = Time.captureDeltaTime;

            // the angle the game is played from: the follow camera's pose relative to the player
            for (int i = 0; i < 10; i++) yield return null;
            var p = player.transform;
            Vector3 camOffset = Quaternion.Inverse(p.rotation) * (main.transform.position - p.position);

            input.enabled = false; hands.enabled = false; view.enabled = false;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 120; // fine simulation; frames are sampled at 24 fps

            var cam = new GameObject("Capture camera").AddComponent<Camera>();
            cam.CopyFrom(main); cam.enabled = false;
            var rt = new RenderTexture(Width, Height, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
            var read = new Texture2D(Width, Height, TextureFormat.RGB24, false);

            var ids = new[] { ItemId.StoneAxe, ItemId.Spear, ItemId.Club, ItemId.BoneKnife, ItemId.FlintKnife, ItemId.StoneMaul, ItemId.SpikedClub, ItemId.JawboneClub, ItemId.AntlerPick, ItemId.HandAxe, ItemId.Harpoon };
            var home = p.position; var facing = p.rotation;
            foreach (var id in ids)
            {
                var move = WeaponMove.For(id);
                player.Teleport(home, facing); body.AimPitch = 0;
                System.Array.Clear(pack.slots, 0, pack.slots.Length);
                pack.slots[hud.SelectedSlot] = new ItemStack { item = id, count = 1 };
                for (int i = 0; i < 120; i++) { player.Simulate(default, 1f / 120); yield return null; } // settle into the carry

                int frames = Mathf.CeilToInt((move.Duration + Tail) * Fps) + 1, rows = (frames + Columns - 1) / Columns;
                int cellW = Width + Gap, cellH = Height + Strip + Gap;
                var sheet = new Texture2D(cellW * Columns, cellH * rows, TextureFormat.RGB24, false);
                sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
                // same viewpoint as play, zoomed onto the fighter so the weapon reads: ~3 m of height fills the frame
                Vector3 eye = p.position + p.rotation * camOffset, chest = p.position + Vector3.up * 1.1f + p.forward * .4f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(chest - eye, Vector3.up));
                cam.fieldOfView = 2 * Mathf.Atan(1.5f / Vector3.Distance(eye, chest)) * Mathf.Rad2Deg;

                float start = Time.time; body.Punch(body.LeadHand);
                for (int n = 0; n < frames; n++)
                {
                    while (Time.time - start < n / (float)Fps - .001f) yield return null;
                    yield return new WaitForEndOfFrame(); // after the arms and weapon are posed
                    int x0 = (n % Columns) * cellW, y0 = (rows - 1 - n / Columns) * cellH + Gap;
                    cam.Render();
                    var old = RenderTexture.active; RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); RenderTexture.active = old;
                    sheet.SetPixels(x0, y0 + Strip, Width, Height, read.GetPixels());
                    float t = n / (float)Fps;
                    var phase = t < move.windup ? Color.red : t < move.windup + move.strike ? Color.yellow : t < move.Duration ? Color.grey : Color.green;
                    for (int y = 0; y < Strip; y++) for (int x = 0; x < Width; x++) sheet.SetPixel(x0 + x, y0 + y, phase);
                }
                File.WriteAllBytes($"{Folder}/{id}.png", sheet.EncodeToPNG()); Destroy(sheet);
                Debug.Log($"[Attack capture] {id}: {frames} frames, {move.Duration:F2}s move");
            }
            Destroy(cam.gameObject); rt.Release(); Destroy(rt); Destroy(read);
            System.Array.Copy(saved, pack.slots, saved.Length); pack.Load(saved);
            player.Teleport(home, facing);
            Time.captureDeltaTime = oldStep; input.enabled = true; hands.enabled = true; view.enabled = true;
            Debug.Log("[Attack capture] DONE -> " + Path.GetFullPath(Folder));
            Destroy(gameObject);
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Equipment/save regressions and multi-angle pose captures for all six body shapes.</summary>
    public sealed class ClothingPlayModeChecks : MonoBehaviour
    {
        public static string Folder = "Captures/Clothing";
        [UnityEditor.MenuItem("PRIMAL/Run Clothing Play Mode Checks")]
        public static void Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
            if (FindObjectOfType<ClothingPlayModeChecks>()) return;
            var session = FindObjectOfType<GameplaySession>();
            if (!session || !session.Ready || session.Players.Count != 1 || FindObjectOfType<SharedWorld>())
                throw new InvalidOperationException("Run clothing checks in a single-player Game scene.");
            new GameObject("Clothing Play Mode Checks").AddComponent<ClothingPlayModeChecks>();
        }
        public string only; // comma separated pose names, empty = all
        const int W = 240, H = 270;
        const float Floor = 15.15f;

        sealed class Pose
        {
            public string name; public int frames; public float size = 1.08f, look = .88f;
            public Func<int, PlayerCommand> command; public Action<int, PlayerMotor, CharacterPresentation, AnatomicalHealth> act;
        }

        static Pose P(string name, int frames, Func<int, PlayerCommand> command = null, Action<int, PlayerMotor, CharacterPresentation, AnatomicalHealth> act = null, float size = 1.08f, float look = .88f) =>
            new Pose { name = name, frames = frames, command = command, act = act, size = size, look = look };

        static List<Pose> Poses()
        {
            Func<int, PlayerCommand> walk = f => new PlayerCommand { move = Vector2.up }, run = f => new PlayerCommand { move = Vector2.up, sprint = true },
                sneak = f => new PlayerCommand { move = Vector2.up, crouch = true }, crouch = f => new PlayerCommand { crouch = true };
            Action<int, PlayerMotor, CharacterPresentation, AnatomicalHealth> oneLeg = (f, p, b, h) => { if (f == 0) h.ApplyDamage(BodyPart.LeftLeg, 100); },
                noLegs = (f, p, b, h) => { if (f == 0) { h.ApplyDamage(BodyPart.LeftLeg, 100); h.ApplyDamage(BodyPart.RightLeg, 100); } };
            var list = new List<Pose>
            {
                P("idle", 70),
                P("sit", 60, null, (f, p, b, h) => { if (f == 0) { b.enabled = false; var pose = b.gameObject.AddComponent<SeatedPreviewPose>(); pose.Initialize(p.transform, true); } }),
                P("walk-a", 80, walk), P("walk-b", 89, walk), P("walk-c", 98, walk),
                P("run-a", 80, run), P("run-b", 86, run), P("run-c", 93, run),
                P("crouch", 50, crouch, null, .9f, .68f), P("crouchwalk-a", 80, sneak, null, .9f, .68f), P("crouchwalk-b", 94, sneak, null, .9f, .68f),
                P("jump-windup", 36, f => new PlayerCommand { jump = f == 30 }),
                P("jump-apex", 52, f => new PlayerCommand { jump = f == 30 }, null, 1.3f, 1.3f),
                P("jump-fall", 62, f => new PlayerCommand { jump = f == 30 }, null, 1.3f, 1.1f),
                P("runjump", 108, f => new PlayerCommand { move = Vector2.up, sprint = true, jump = f == 92 }, null, 1.3f, 1.2f),
                P("landing", 72, f => new PlayerCommand { jump = f == 30 }),
                P("hop-a", 80, walk, oneLeg), P("hop-b", 92, walk, oneLeg),
                P("crawl-a", 130, walk, noLegs, 1.15f, .4f), P("crawl-b", 152, walk, noLegs, 1.15f, .4f), P("crawl-rest", 120, null, noLegs, 1.15f, .4f),
                P("immobile", 120, null, (f, p, b, h) => { if (f == 0) foreach (var part in new[] { BodyPart.LeftLeg, BodyPart.RightLeg, BodyPart.LeftArm, BodyPart.RightArm }) h.ApplyDamage(part, 100); }, 1.15f, .4f),
                P("dead", 130, null, (f, p, b, h) => { if (f == 20) h.ApplyDamage(BodyPart.Head, 100); }, 1.15f, .35f),
                P("punch", 47, null, (f, p, b, h) => { if (f == 30) b.Punch(1); }),
                P("axe-idle", 60, null, (f, p, b, h) => b.Held = ItemId.StoneAxe),
                P("axe-hit", 52, null, (f, p, b, h) => { b.Held = ItemId.StoneAxe; if (f == 30) b.Punch(1); }),
                P("spear-hit", 50, null, (f, p, b, h) => { b.Held = ItemId.Spear; if (f == 30) b.Punch(1); }),
                P("maul-windup", 52, null, (f, p, b, h) => { b.Held = ItemId.StoneMaul; if (f == 30) b.Punch(1); }),
                P("gather", 75, null, (f, p, b, h) => b.Gather(p.transform.position + p.transform.forward * .55f + Vector3.up * .15f)),
                P("treat-leg", 75, null, (f, p, b, h) => { if (f == 1) h.Cut(BodyPart.LeftLeg); b.Treating = (int)BodyPart.LeftLeg; }),
                P("treat-torso", 75, null, (f, p, b, h) => { if (f == 1) h.Cut(BodyPart.Torso); b.Treating = (int)BodyPart.Torso; }),
                P("injured", 60, null, (f, p, b, h) => { if (f == 1) { foreach (BodyPart part in Enum.GetValues(typeof(BodyPart))) { h.Cut(part, 35); } b.StabRandom(BodyPart.Torso); } }),
                P("severed", 140, walk, (f, p, b, h) => { if (f == 30) { h.Sever(BodyPart.LeftArm); h.Sever(BodyPart.RightLeg); } }, 1.15f, .6f),
            };
            return list;
        }

        IEnumerator Start()
        {
            float previous = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 60;
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder + "/results.txt", "RUNNING " + DateTime.UtcNow.ToString("O"));
            var session = FindObjectOfType<GameplaySession>();
            while (!session.Ready || !session.Players.ContainsKey(0)) yield return null;
            var local = session.Players[0].gameObject; bool wasActive = local.activeSelf; local.SetActive(false);
            var canvases = new Dictionary<Canvas, bool>();
            foreach (var canvas in FindObjectsOfType<Canvas>(true)) { canvases[canvas] = canvas.enabled; canvas.enabled = false; }
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position = new Vector3(0, Floor - .15f, 20); floor.transform.localScale = new Vector3(8, .3f, 90);
            var ground = new Material(session.characterShader) { color = new Color(.28f, .33f, .25f) }; floor.GetComponent<Renderer>().sharedMaterial = ground;
            Physics.SyncTransforms();
            var eye = new GameObject("Capture camera").AddComponent<Camera>(); eye.enabled = false; eye.orthographic = true;
            eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = new Color(.42f, .52f, .62f); eye.nearClipPlane = .1f; eye.farClipPlane = 12;
            var sun = new GameObject("Capture fill").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = .5f; sun.transform.rotation = Quaternion.Euler(35, 150, 0);
            var poses = Poses();
            if (!string.IsNullOrEmpty(only)) poses = poses.FindAll(x => ("," + only + ",").Contains("," + x.name + ","));
            var sheets = new Dictionary<string, Texture2D>();
            foreach (var pose in poses) sheets[pose.name] = new Texture2D(W * 6, H * 6, TextureFormat.RGB24, false);
            var report = new List<string>(); bool passed = false;
            // a failed Require must still hand the session back: a hidden local player breaks every later check in this Play session
            try {
            for (int body = 0; body < 6; body++)
            {
                var kind = (CharacterKind)(body / 3);
                var look = new CharacterAppearance(body % 3 == 2 ? 3 : 1, body % 3, body % 3, body % 3);
                foreach (var pose in poses)
                {
                    session.RemovePlayer(1); yield return null;
                    var p = session.SpawnPlayer(1, kind, false, true, look);
                    yield return null; yield return null;
                    var h = p.GetComponent<AnatomicalHealth>(); var b = p.GetComponentInChildren<CharacterPresentation>();
                    float start = pose.name.StartsWith("run") || pose.name.StartsWith("walk") || pose.name.StartsWith("crawl") ? -15 : 0;
                    p.Teleport(new Vector3(0, Floor + .04f, start), Quaternion.identity);
                    for (int f = 0; f < pose.frames; f++)
                    {
                        pose.act?.Invoke(f, p, b, h);
                        p.GetComponent<PlayerStamina>().SetValue(100);
                        p.Simulate(pose.command != null ? pose.command(f) : default, 1f / 60);
                        yield return null;
                    }
                    pose.act?.Invoke(pose.frames, p, b, h);
                    p.Simulate(pose.command != null ? pose.command(pose.frames) : default, 1f / 60);
                    yield return new WaitForEndOfFrame();
                    var focus = p.transform.position; focus.y = p.transform.position.y + pose.look;
                    CheckWardrobe(p, b, kind);
                    float[] yaw = { 30, 90, 215, 15, 15, 15 };
                    for (int view = 0; view < 6; view++)
                    {
                        b.Worn = view < 3 ? CharacterOutfit.For(kind) : view == 3 ? Outfit.Loincloth : view == 4 ? Outfit.HideDress : Outfit.None;
                        var direction = Quaternion.AngleAxis(yaw[view], Vector3.up) * p.transform.forward;
                        eye.orthographicSize = pose.size; eye.transform.position = focus + direction * 5 + Vector3.up * .9f; eye.transform.LookAt(focus);
                        Shoot(eye, sheets[pose.name], body * W, (5 - view) * H);
                    }
                    if (pose.name == "dead" || pose.name == "crawl-rest") Require(Lowest(b) > -.025f, "Prone body stays above ground: " + look.BodyName(kind) + " " + pose.name);
                    if (pose.name == "idle") Require(Mathf.Abs(Lowest(b)) < .025f, "Idle soles meet the ground: " + look.BodyName(kind));
                    report.Add(pose.name + " " + p.name + " " + look.BodyName(kind) + " lowest=" + Lowest(b).ToString("F3") + " rootY=" + (p.transform.position.y - Floor).ToString("F3"));
                }
            }
            foreach (var pose in poses) { sheets[pose.name].Apply(); File.WriteAllBytes(Folder + "/" + pose.name + ".png", sheets[pose.name].EncodeToPNG()); Destroy(sheets[pose.name]); }
            File.WriteAllLines(Folder + "/lowest.txt", report.ToArray());
            passed = true;
            }
            finally
            {
                session.RemovePlayer(1); local.SetActive(wasActive);
                foreach (var canvas in canvases) if (canvas.Key) canvas.Key.enabled = canvas.Value;
                Destroy(floor); Destroy(ground); Destroy(eye.gameObject); Destroy(sun.gameObject); Time.captureDeltaTime = previous;
                if (!passed) { File.WriteAllText(Folder + "/results.txt", "FAIL " + DateTime.UtcNow.ToString("O") + " (see console)"); Destroy(gameObject); }
            }
            File.WriteAllText(Folder + "/results.txt", "PASS " + DateTime.UtcNow.ToString("O") + "\nAll six shapes: equipment moves, independent pieces, save/load, no re-grant, shared skeleton/material, renderer reuse.\nColumns: male Avg/Lean/Stocky, female Avg/Lean/Broad.\nRows: dressed front/side/back, loincloth only, dress only, bare.\nPoses: " + string.Join(", ", poses.ConvertAll(p => p.name)));
            Debug.Log("[Primal] Clothing Play Mode checks PASSED"); Destroy(gameObject);
        }


        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("[Clothing Check] " + message);
        }

        static void CheckWardrobe(PlayerMotor player, CharacterPresentation body, CharacterKind kind)
        {
            var inventory = player.GetComponent<Inventory>();
            var save = new SaveData { version = 2, character = kind };
            save.Dress(); inventory.Load(save.inventory);
            int legs = Inventory.Carry + (int)Wear.Legs - 1, torso = Inventory.Carry + (int)Wear.Torso - 1;
            body.Worn = CharacterOutfit.Of(inventory.slots);
            body.Worn = Outfit.Loincloth; body.Worn = CharacterOutfit.Of(inventory.slots); // under the shift the braies are put away
            var cloth = body.Body.transform.Find("Loincloth").GetComponent<SkinnedMeshRenderer>();
            Require(cloth.sharedMesh.vertexCount == ClothingArt.Garment(body.look.BodyName(kind), Outfit.Loincloth).vertexCount, "Matching shape");
            foreach (var bone in cloth.bones) Require(Array.IndexOf(body.Body.bones, bone) >= 0, "Shared skeleton");
            Require(cloth.sharedMaterial == body.ownedMaterial, "Shared appearance and injury material");
            Require(inventory.Move(legs, 0), "Loincloth moves into pack");
            body.Worn = CharacterOutfit.Of(inventory.slots);
            Require(!cloth.gameObject.activeSelf, "Removing loincloth hides it");
            Require((body.Worn & Outfit.HideDress) != 0 == (kind == CharacterKind.Cavewoman), "Dress stays independent");
            if (kind == CharacterKind.Cavewoman) Require(inventory.Move(torso, 1), "Dress moves into pack");
            body.Worn = CharacterOutfit.Of(inventory.slots);
            Require(body.Worn == Outfit.None, "Both pieces removed");
            save.inventory = (ItemStack[])inventory.slots.Clone();
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)); copy.Upgrade(); copy.Dress();
            Require(CharacterOutfit.Of(copy.inventory) == Outfit.None, "Removed clothes stay off after save/load");
            inventory.Load(copy.inventory);
            Require(inventory.Count(ItemId.Loincloth) == 1 && inventory.Count(ItemId.HideDress) == (kind == CharacterKind.Cavewoman ? 1 : 0), "No duplicate grants");
            Require(inventory.Move(0, legs), "Re-equip loincloth");
            if (kind == CharacterKind.Cavewoman) Require(inventory.Move(1, torso), "Re-equip dress");
            body.Worn = CharacterOutfit.Of(inventory.slots);
            Require(cloth.gameObject.activeSelf == (kind == CharacterKind.Caveman) && cloth == body.Body.transform.Find("Loincloth").GetComponent<SkinnedMeshRenderer>(), "Re-equip reuses renderer");
            Require(body.Worn == CharacterOutfit.For(kind), "Starting outfit restored");
        }

        // lowest skinned vertex above the floor: negative means something sinks into the ground
        static float Lowest(CharacterPresentation b)
        {
            float lowest = 99;
            foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = new Mesh(); r.BakeMesh(mesh, true);
                var m = r.transform.localToWorldMatrix; var used = new HashSet<int>(r.sharedMesh.triangles);
                var v = mesh.vertices; foreach (int i in used) lowest = Mathf.Min(lowest, m.MultiplyPoint3x4(v[i]).y - Floor);
                Destroy(mesh);
            }
            return lowest;
        }

        static void Shoot(Camera eye, Texture2D sheet, int x, int y)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24); eye.targetTexture = rt; ItemIcons.RenderClean(eye); eye.targetTexture = null;
            var old = RenderTexture.active; RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), x, y); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
        }
    }
}

#endif

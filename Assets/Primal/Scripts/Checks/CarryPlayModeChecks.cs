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
    /// Play the Game scene, then run PRIMAL/Check Carrying (Play Mode): dangling legs, carrying a player who cannot walk,
    /// severed limbs as items and on a spit. Results and pictures go to Temp/PrimalValidation/Carry. Nothing is saved.
    /// </summary>
    public sealed class CarryPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Carry";
        readonly List<string> results = new List<string>();
        Camera shot; int failed;

        [UnityEditor.MenuItem("PRIMAL/Check Carrying (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Carry checks").AddComponent<CarryPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            if (!condition) { failed++; Debug.LogError("[Carry checks] " + message); }
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
        }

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

        void Dangling()
        {
            var pivot = Vector3.up; var rest = new Vector3(.2f, -1, 0).normalized; var tip = pivot + rest * .5f; var speed = Vector3.zero;
            var low = Vector3.zero; var high = Vector3.up * 1.5f;
            float worstLength = 0, worstAngle = 0, inside = 0, moved = 0;
            for (int frame = 0; frame < 360; frame++)
            {
                // two seconds of jerking the carcass about, then standing still
                var step = frame < 120 ? new Vector3(frame % 40 < 20 ? 3 : -3, 0, 0) / 60 : Vector3.zero;
                pivot += step; low += step; high += step; var was = tip + step * 0;
                tip = FoodBody.Dangle(pivot, step * 60, tip, ref speed, rest, .5f, 30, 1f / 60, low, high, .17f);
                worstLength = Mathf.Max(worstLength, Mathf.Abs((tip - pivot).magnitude - .5f));
                worstAngle = Mathf.Max(worstAngle, Vector3.Angle(tip - pivot, rest));
                var spine = high - low; var near = low + spine * Mathf.Clamp01(Vector3.Dot(tip - low, spine) / spine.sqrMagnitude);
                inside = Mathf.Max(inside, .17f - Vector3.Distance(tip, near));
                if (frame > 330) moved = Mathf.Max(moved, Vector3.Distance(tip, was));
            }
            Check(worstLength < .001f, $"A dangling leg keeps its length ({worstLength:F4})");
            Check(worstAngle < 45, $"and stays inside its joint ({worstAngle:F0} deg)");
            Check(inside < .04f, $"and out of the carrier's trunk ({inside:F3} m)");
            Check(moved < .002f, $"and comes to rest when the carrier does ({moved:F4} m)");
        }

        IEnumerator Wait(float seconds) { yield return new WaitForSeconds(seconds); }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder);
            Dangling();
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            var savedWorld = SaveSystem.Current; SaveSystem.Current = null;
            var food = session.Food;
            var a = session.Players[0]; CookingPlayModeChecks.Teach(a); var pack = a.GetComponent<Inventory>(); var hands = a.GetComponent<PlayerInteraction>();
            var savedSlots = (ItemStack[])pack.slots.Clone();
            Array.Clear(pack.slots, 0, pack.slots.Length); pack.Touch();
            var input = a.GetComponent<LocalPlayerInput>(); bool enabled = input.enabled; input.enabled = false;
            var ha = a.GetComponent<AnatomicalHealth>(); ha.ResetHealth();
            if (session.Players.ContainsKey(1)) session.RemovePlayer(1);
            yield return null;

            PlayerMotor Other()
            {
                var made = session.SpawnPlayer(1, CharacterKind.Cavewoman, false, true);
                made.Teleport(a.transform.position + a.transform.forward * 1.1f, a.transform.rotation);
                return made;
            }
            var b = Other(); yield return Wait(1);
            var hb = b.GetComponent<AnatomicalHealth>(); var ca = a.GetComponent<PlayerCarry>(); var cb = b.GetComponent<PlayerCarry>();

            // ---------------------------------------------------------- carrying
            Check(PlayerCarry.Refusal(ca, cb) != null, "Someone who can walk cannot be picked up");
            hb.ApplyDamage(BodyPart.LeftLeg, 100); hb.ApplyDamage(BodyPart.RightLeg, 100); yield return Wait(1.5f);
            float torso = hb.GetHealth(BodyPart.Torso), left = hb.GetHealth(BodyPart.LeftLeg);
            var pickupPosition = a.transform.position;
            ca.Ask(cb);
            float carryDrift = 0;
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                a.Simulate(default, 1f / 60);
                carryDrift = Mathf.Max(carryDrift, Vector3.ProjectOnPlane(a.transform.position - pickupPosition, Vector3.up).magnitude);
            }
            Check(ca.Carrying == cb && cb.CarriedBy == ca && b.Carried && pack.Hauling, "A player with broken legs is picked up and fills the carrier's hands");
            var rig = ca.Presentation.GetComponentsInChildren<Transform>();
            foreach (string side in new[] { ".L", ".R" })
            {
                var upper = Array.Find(rig, bone => bone.name == "UpperArm" + side);
                var elbow = Array.Find(rig, bone => bone.name == "LowerArm" + side);
                var wrist = Array.Find(rig, bone => bone.name == "Hand" + side);
                float bend = Vector3.Angle(elbow.position - upper.position, wrist.position - elbow.position);
                Check(bend > 45 && wrist.position.y > elbow.position.y, $"Cradle arm {side} bends and lifts at the wrist ({bend:F0} deg)");
            }
            Check(carryDrift < .1f, $"The carried body does not push a stationary carrier ({carryDrift:F3} m)");
            var hitboxes = b.GetComponentsInChildren<BodyPartHitbox>().Select(box => box.GetComponent<Collider>()).ToArray();
            Check(hitboxes.Length > 0 && hitboxes.Where(hitbox => hitbox.enabled).All(hitbox => hitbox.isTrigger), "The carried body keeps its hitboxes without blocking movement");
            var rootBefore = b.transform.position;
            for (int i = 0; i < 30; i++) b.Simulate(new PlayerCommand { move = Vector2.up, jump = true, sprint = true }, 1f / 60);
            Check(Vector3.Distance(rootBefore, b.transform.position) < .05f, "The carried player cannot move on their own");
            Check(hb.GetHealth(BodyPart.Torso) == torso && hb.GetHealth(BodyPart.LeftLeg) == left, "Injuries are unchanged by being carried");
            var centre = a.transform.position + Vector3.up;
            // the local body is hidden from its own first-person view: show it for the pictures
            a.GetComponentInChildren<CharacterPresentation>().SetCameraVisibility(1);
            Picture("carry_front", centre, 2.8f, a.transform.forward + Vector3.up * .15f);
            Picture("carry_side", centre, 2.8f, a.transform.right + Vector3.up * .15f);
            Picture("carry_back", centre, 2.8f, -a.transform.forward + a.transform.right * .6f + Vector3.up * .4f);
            var passengerHips = cb.Presentation.GetComponentsInChildren<Transform>().First(bone => bone.name == "Hips");
            var stillRotation = Quaternion.Inverse(a.transform.rotation) * passengerHips.rotation;
            float sway = 0;
            for (int i = 0; i < 90; i++)
            {
                a.Simulate(new PlayerCommand { move = Vector2.up }, 1f / 60);
                yield return null;
                var rotation = Quaternion.Inverse(a.transform.rotation) * passengerHips.rotation;
                sway = Mathf.Max(sway, Quaternion.Angle(stillRotation, rotation));
            }
            Check(sway > 1, $"The carried body sways relative to the carrier's heading while walking ({sway:F1} deg)");
            a.Simulate(default, 1f / 60);
            ca.Ask(null); yield return Wait(1);
            Check(!ca.Carrying && !cb.CarriedBy && !b.Carried && !pack.Hauling, "and set down again");
            Check(hitboxes.Where(hitbox => hitbox.enabled).All(hitbox => !hitbox.isTrigger), "The released player's hitboxes are solid again");
            float apart = Vector3.Distance(a.transform.position, b.transform.position);
            Check(apart < 1.8f && b.transform.position.y > session.environment.GroundHeight(b.transform.position.x, b.transform.position.z) - .2f, $"onto the ground beside the carrier ({apart:F2} m)");

            ca.Ask(cb); yield return null; ha.ApplyDamage(BodyPart.LeftArm, 100); yield return Wait(.5f);
            Check(!ca.Carrying && !b.Carried, "A carrier who loses an arm drops them");
            ha.ResetHealth(); yield return null;
            ca.Ask(cb); yield return null; ha.ApplyDamage(BodyPart.Torso, 100); yield return Wait(.5f);
            Check(!ca.Carrying && !b.Carried, "A carrier who dies drops them");
            session.ResetPlayer(0); yield return Wait(1); input.enabled = false;
            b.Teleport(a.transform.position + a.transform.forward * 1.1f, a.transform.rotation); yield return Wait(.5f);
            ca.Ask(cb); yield return null;
            Check(ca.Carrying == cb, "Picked up again");
            session.RemovePlayer(1); yield return Wait(.5f);
            Check(!ca.Carrying && !pack.Hauling, "A carried player who leaves frees the carrier");

            // ---------------------------------------------------------- severed limbs
            b = Other(); yield return Wait(1); hb = b.GetComponent<AnatomicalHealth>();
            var before = new HashSet<uint>(food.records.Keys);
            hb.Sever(BodyPart.LeftArm); hb.Sever(BodyPart.LeftLeg); yield return Wait(3);
            List<FoodRecord> Limbs() => food.records.Values.Where(r => !before.Contains(r.id) && r.food.IsLimb).ToList();
            var limbs = Limbs();
            Check(limbs.Count == 2, $"Two severed limbs are two items in the world ({limbs.Count})");
            if (limbs.Count == 2)
            {
                var arm = limbs.First(r => r.food.limb == 1); var leg = limbs.First(r => r.food.limb == 3);
                var armSize = FoodLook.SpitBounds(arm.food).size; var legSize = FoodLook.SpitBounds(leg.food).size;
                Check(armSize.x > .35f && armSize.x < 1.1f && legSize.x > .25f && legSize.x < .9f, $"They keep their real size (arm {armSize.x:F2} m, leg {legSize.x:F2} m)");
                var view = food.Body(arm.id);
                Check(view && view.Bounds.center.y > session.environment.GroundHeight(view.Bounds.center.x, view.Bounds.center.z) - .1f, "and lie on the ground");
                if (view) Picture("limb_ground", view.Bounds.center, 1.2f, Vector3.up + Vector3.back * .6f);

                var taken = food.Execute(new FoodOp { kind = FoodOpKind.Take, id = arm.id }, food.Where(arm));
                Check(taken.Count == 1 && taken[0].item == ItemId.SeveredLimb && taken[0].food.limb == 1, "Picking one up gives that limb");
                Check(food.Execute(new FoodOp { kind = FoodOpKind.Take, id = arm.id }, a.transform.position).Count == 0 && Limbs().Count == 1, "It cannot be taken twice");
                Check(pack.Add(taken[0]) && pack.Count(ItemId.SeveredLimb) == 1, "It goes in the inventory");
                var json = JsonUtility.ToJson(taken[0].food);
                var round = FoodData.Checked(JsonUtility.FromJson<FoodData>(json));
                Check(round != null && round.Name == taken[0].food.Name && round.look == arm.food.look && round.Stack().item == ItemId.SeveredLimb, "It stays the same limb through save and network data");
                Check(ItemIcons.Get(pack.slots.First(s => s.item == ItemId.SeveredLimb)) != null, "It has an icon");
                var body = a.GetComponentInChildren<CharacterPresentation>();
                yield return Wait(.5f);
                if (body.Held == ItemId.SeveredLimb) { yield return Wait(.5f); Picture("limb_held", a.transform.position + Vector3.up, 2, a.transform.forward + a.transform.right * .5f); }
                int slot = Array.FindIndex(pack.slots, s => s.item == ItemId.SeveredLimb);
                Check(slot >= 0 && hands.Drop(slot, 1), "It can be dropped from the inventory");
                yield return Wait(1);
                Check(pack.Count(ItemId.SeveredLimb) == 0 && Limbs().Count == 2, "Dropping leaves exactly one copy, in the world");

                var builds = session.Buildings;
                var at = a.transform.position + a.transform.right * 3; at.y = session.environment.GroundHeight(at.x, at.z);
                var old = new HashSet<uint>(builds.pieces.Keys);
                builds.Execute(new BuildOp { kind = BuildOpKind.Place, def = "cooking_spit_1", position = at, rotation = Quaternion.identity, amount = 1 }, at);
                var spit = builds.pieces.Values.FirstOrDefault(p => !old.Contains(p.Id));
                Check(spit, "A spit stands");
                if (spit)
                {
                    foreach (var limb in Limbs())
                    {
                        var got = food.Execute(new FoodOp { kind = FoodOpKind.Take, id = limb.id }, food.Where(limb));
                        food.Execute(new FoodOp { kind = FoodOpKind.Place, station = spit.Id, food = got[0].food }, spit.transform.position);
                    }
                    yield return Wait(1);
                    var hung = Limbs().Where(r => r.station == spit.Id).OrderBy(r => r.spitStart).ToList();
                    Check(hung.Count >= 1 && Limbs().Count + pack.Count(ItemId.SeveredLimb) <= 2, $"Limbs go on the spit without being copied ({hung.Count} fit)");
                    Check(hung.All(r => Mathf.Abs(r.spitWidth - FoodLook.SpitBounds(r.food).size.x) < .02f), "Each takes the length it really is");
                    if (hung.Count == 2) Check(hung[0].spitStart + hung[0].spitWidth <= hung[1].spitStart + .001f, "and they do not overlap");
                    Picture("limb_spit", spit.transform.position + Vector3.up * .8f, 2.2f, spit.transform.forward + Vector3.up * .4f);
                    foreach (var r in Limbs()) food.Remove(r.id);
                }
                foreach (var r in Limbs()) food.Remove(r.id);
            }

            session.RemovePlayer(1);
            Array.Copy(savedSlots, pack.slots, savedSlots.Length); pack.Touch();
            ha.ResetHealth(); input.enabled = enabled; SaveSystem.Current = savedWorld;
            if (shot) Destroy(shot.gameObject);
            results.Add(failed == 0 ? "DONE all passed" : "DONE " + failed + " failed");
            File.WriteAllLines(Folder + "/results.txt", results);
            Debug.Log("[Primal] Carry checks finished: " + failed + " failed of " + (results.Count - 1));
            Destroy(gameObject);
        }
    }
}
#endif

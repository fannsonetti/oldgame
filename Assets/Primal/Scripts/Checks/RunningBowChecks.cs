#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Run in the Game scene in Play mode. Measures final bone motion, projectile flight and release feedback.</summary>
    public sealed class RunningBowChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/RunningBow";
        readonly List<string> results = new List<string>();
        public bool Done { get; private set; }
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        void Check(bool ok, string message)
        {
            results.Add((ok ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Running and bow check floor";
            floor.transform.position = new Vector3(0, 499.9f, 0);
            floor.transform.localScale = new Vector3(100, .2f, 160);
            var view = FindObjectOfType<ThirdPersonCamera>();
            bool shake = GameSettings.Data.cameraShake;
            var created = new List<GameObject>();
            try
            {
                for (int skin = 0; skin < 2; skin++)
                {
                    var motor = session.SpawnPlayer(3 + skin, skin == 0 ? CharacterKind.Caveman : CharacterKind.Cavewoman, false, true);
                    yield return null;
                    motor.GetComponent<LocalPlayerInput>().enabled = false;
                    var body = motor.GetComponentInChildren<CharacterPresentation>();
                    var hand = System.Array.Find(body.GetComponentsInChildren<Transform>(), t => t.name == "Hand.R");
                    var chest = System.Array.Find(body.GetComponentsInChildren<Transform>(), t => t.name == "Chest");
                    foreach (var item in new[] { ItemId.None, ItemId.Club, ItemId.Spear, ItemId.Bow })
                    {
                        motor.Teleport(new Vector3(0, 500.05f, -45), Quaternion.identity);
                        body.Held = item; body.BowDraw = -1;
                        float minHand = 100, maxHand = -100, chestTurn = 0;
                        Quaternion firstChest = Quaternion.identity;
                        for (int frame = 0; frame < 100; frame++)
                        {
                            motor.GetComponent<PlayerStamina>().SetValue(100);
                            motor.Simulate(new PlayerCommand { move = Vector2.up, sprint = true }, Mathf.Min(Time.deltaTime, .05f));
                            yield return new WaitForEndOfFrame();
                            if (frame < 35) continue;
                            float reach = motor.transform.InverseTransformPoint(hand.position).z;
                            minHand = Mathf.Min(minHand, reach); maxHand = Mathf.Max(maxHand, reach);
                            if (frame == 35) firstChest = Quaternion.Inverse(motor.transform.rotation) * chest.rotation;
                            chestTurn = Mathf.Max(chestTurn, Quaternion.Angle(firstChest, Quaternion.Inverse(motor.transform.rotation) * chest.rotation));
                        }
                        string label = (skin == 0 ? "Male " : "Female ") + item;
                        Check(maxHand - minHand > .12f, label + " final running hand travel " + (maxHand - minHand).ToString("F3") + " m");
                        Check(chestTurn > 3, label + " running torso motion " + chestTurn.ToString("F1") + " degrees");
                        if (item == ItemId.Club)
                        {
                            body.Punch(body.LeadHand);
                            yield return new WaitForSeconds(.18f);
                            Check(body.CombatClip != null && (body.CombatClip.Contains("Attack") || body.CombatClip.Contains("To_Ready")), label + " retains authored attack");
                            yield return new WaitForSeconds(1);
                        }
                        if (item == ItemId.Bow)
                        {
                            body.BowDraw = 1; yield return new WaitForSeconds(.3f);
                            Check(body.CombatClip == "Bow_Hold", label + " retains full-draw pose");
                            body.ReleaseBow(); body.BowDraw = -1; yield return null;
                            Check(body.CombatClip == "Bow_Release", label + " retains release pose");
                            yield return new WaitForSeconds(.9f);
                        }
                    }
                }
                var local = session.Players[0];
                var hands = local.GetComponent<PlayerInteraction>();
                var health = local.GetComponent<AnatomicalHealth>();
                Vector3 origin = new Vector3(0, 1000, 0);
                var arrow = ArrowShot.Fire(hands, health, origin, new Vector3(0, .6f, 1), 10);
                created.Add(arrow.gameObject);
                yield return new WaitForSeconds(4.2f);
                Check(arrow && arrow.transform.position.z > 180, "Full-draw arrow travels over 180 m and survives the old four-second cutoff");
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); created.Add(wall);
                wall.transform.position = origin + new Vector3(0, 0, 65); wall.transform.localScale = new Vector3(10, 20, .2f);
                Physics.SyncTransforms();
                var impact = ArrowShot.Fire(hands, health, origin, Vector3.forward, 10); created.Add(impact.gameObject);
                yield return new WaitForSeconds(1.5f);
                Check(impact && ArrowShot.Lying.Contains(impact) && impact.transform.parent == wall.transform, "Fast arrow still collides and sticks in a thin target at 65 m");
                var recoil = typeof(ThirdPersonCamera).GetMethod("BowRecoil", Private);
                var releaseTime = typeof(ThirdPersonCamera).GetField("bowReleased", Private);
                float yaw = view.Yaw, pitch = view.Pitch;
                GameSettings.Data.cameraShake = true; view.BowRelease(1);
                releaseTime.SetValue(view, Time.time - .07f);
                Check(Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(view, null)) > 2.5f, "Full draw has a strong release impulse");
                GameSettings.Data.cameraShake = false;
                Check(Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(view, null)) < .001f, "Camera Shake off disables bow kick");
                GameSettings.Data.cameraShake = true; releaseTime.SetValue(view, Time.time - .3f);
                Check(Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(view, null)) < .001f && view.Yaw == yaw && view.Pitch == pitch, "Kick settles without changing chosen aim");
            }
            finally
            {
                GameSettings.Data.cameraShake = shake;
                session.RemovePlayer(3); session.RemovePlayer(4);
                Destroy(floor);
                foreach (var go in created) if (go) Destroy(go);
            }
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results); Done = true;
        }
    }
}
#endif

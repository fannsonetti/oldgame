using System;
using System.Reflection;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using BodyPart = Primal.Gameplay.BodyPart;

namespace Primal.EditorTools
{
    static class CombatIntegrationChecks
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Set(CharacterPresentation body, string field, object value) => typeof(CharacterPresentation).GetField(field, Private).SetValue(body, value);
        static void Pose(CharacterPresentation body)
        {
            var play = typeof(CharacterPresentation).GetMethod("PlayCombatClip", Private);
            Require((bool)play.Invoke(body, new object[] { 1f }), "Combat clips load");
            Set(body, "combatChanged", Time.time - 1);
            play.Invoke(body, new object[] { 1f });
        }
        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
        static void Impact(CharacterPresentation body, int side, bool harvest = false)
        {
            body.Punch(side, harvest);
            var move = body.MoveFor(side); var swing = body.Swing;
            swing.time = move.ImpactTime; Set(body, "swing", swing); Pose(body);
        }

        [MenuItem("PRIMAL/Animation/Check Combat Integration")]
        public static void Run()
        {
            Require(!Application.isPlaying, "Run combat integration checks outside Play Mode");
            var items = new[] { ItemId.None, ItemId.Club, ItemId.SpikedClub, ItemId.JawboneClub, ItemId.HandAxe,
                ItemId.StoneAxe, ItemId.AntlerPick, ItemId.BoneKnife, ItemId.FlintKnife, ItemId.Spear, ItemId.Harpoon, ItemId.StoneMaul, ItemId.Bow, ItemId.Slingshot };
            var attacks = new[] { "Unarmed_Attack_CrossR", "Swing1H_Attack_Horizontal", "Swing1H_Attack_Horizontal", "Swing1H_Attack_Horizontal",
                "Chop1H_Attack_Chop", "Chop1H_Attack_Chop", "Chop1H_Attack_Chop", "Blade1H_Attack_Slash", "Blade1H_Attack_Slash", "Thrust2H_Attack_Thrust",
                "Thrust2H_Attack_Thrust", "Overhead2H_Attack_Overhead" };
            var contacts = new[] { 7, 13, 13, 13, 13, 13, 13, 7, 7, 9, 9, 17 };
            int checkedPoses = 0;
            for (int sex = 0; sex < 2; sex++) for (int shape = 0; shape < 3; shape++)
            {
                var kind = sex == 0 ? CharacterKind.Caveman : CharacterKind.Cavewoman;
                var look = new CharacterAppearance(0, 0, 0, shape);
                var actor = new GameObject("Combat integration fixture"); GameObject reference = null;
                try
                {
                    var motor = actor.AddComponent<PlayerMotor>();
                    typeof(PlayerMotor).GetProperty("Grounded").GetSetMethod(true).Invoke(motor, new object[] { true });
                    var model = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Bodies/" + look.BodyName(kind)), actor.transform);
                    var body = model.AddComponent<CharacterPresentation>(); body.kind = kind; body.look = look; body.Initialize(motor);
                    reference = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Bodies/" + look.BodyName(kind)));
                    Transform rig = null;
                    foreach (var t in reference.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("_Rig")) rig = t;
                    for (int w = 0; w < items.Length; w++)
                    {
                        Set(body, "swingMove", null); Set(body, "combatReadyUntil", 0f); Set(body, "combatReady", false);
                        Set(body, "combatTransitionAt", -10f); body.Held = items[w]; Pose(body);
                        Require(body.CombatClip.EndsWith("Idle_Relaxed"), look.BodyName(kind) + " relaxed " + items[w]);
                        if (Items.Ammo(items[w]) != ItemId.None)
                        {
                            foreach (float draw in new[] { .1f, .5f, 1f })
                            {
                                body.BowDraw = draw; Pose(body);
                                Require(body.CombatClip == (draw < .3f ? "Bow_Nock" : draw < 1 ? "Bow_Draw" : "Bow_Hold"), "Bow charge phase");
                                checkedPoses++;
                            }
                            body.ReleaseBow(); body.BowDraw = 0; Pose(body); Require(body.CombatClip == "Bow_Release", "Actual bow release");
                            body.BowDraw = -1; checkedPoses++; continue;
                        }
                        body.Punch(1);
                        var move = items[w] == ItemId.None ? WeaponMove.Fist : WeaponMove.For(items[w]);
                        var swing = body.Swing; swing.time = move.ImpactTime; Set(body, "swing", swing); Pose(body);
                        Require(body.CombatClip == attacks[w], "Attack mapping " + items[w]);
                        Require(Mathf.Abs(body.CombatClipTime - contacts[w] / 30f) < .0001f, "Contact timing " + items[w]);
                        var clip = Resources.Load<AnimationClip>("Animations/Combat/" + look.BodyName(kind) + "/" + attacks[w]);
                        clip.SampleAnimation(rig.gameObject, body.CombatClipTime);
                        foreach (var t in model.GetComponentsInChildren<Transform>())
                        {
                            if (t.name != "Hand.R" && t.name != "LowerArmTwist.R" && t.name != "Hips") continue;
                            foreach (var expected in rig.GetComponentsInChildren<Transform>()) if (expected.name == t.name)
                                Require(Quaternion.Angle(expected.rotation, t.rotation) < .1f, "Authored pose " + look.BodyName(kind) + "/" + items[w] + "/" + t.name);
                        }
                        Require(!float.IsNaN(body.transform.position.x), "Finite pose"); checkedPoses++;
                    }
                    Set(body, "swingMove", null); body.Held = ItemId.HandAxe; Impact(body, 1, true);
                    Require(body.CombatClip == "Chop1H_Harvest", "Tree chopping uses harvest");
                    Set(body, "swingMove", null); body.Held = ItemId.None; Impact(body, 0);
                    Require(body.CombatClip == "Unarmed_Attack_JabL", "Left jab");
                    actor.GetComponent<AnatomicalHealth>().rightArm.current = 0;
                    Set(body, "swingMove", null); body.Held = ItemId.Spear; Impact(body, 0);
                    Require(body.CombatClip == "Thrust2H_Attack_Thrust", "Injured lead arm uses mirrored spear");
                    CheckMirroredHand(body, rig, look.BodyName(kind));
                    actor.GetComponent<AnatomicalHealth>().rightArm.current = 100;
                    Set(body, "swingMove", null); body.Held = ItemId.BoneKnife; Impact(body, 1);
                    Require(body.CombatClip == "Blade1H_Attack_Stab", "Second knife attack stabs");
                    Require(Mathf.Abs(body.CombatClipTime - 6f / 30) < .0001f, "Stab timing");
                    Set(body, "swingMove", null); body.Held = ItemId.Club;
                    Set(body, "combatReadyUntil", 0f); Set(body, "combatReady", false); body.Punch(1); Pose(body);
                    Require(body.CombatClip == "Swing1H_Relaxed_To_Ready", "First attack raises the weapon during windup");
                    Set(body, "swingMove", null); Set(body, "combatReadyUntil", 0f); Set(body, "combatTransitionAt", Time.time - 1);
                    Pose(body); Require(body.CombatClip == "Swing1H_Ready_To_Relaxed", "Combat timeout lowers weapon");
                    Set(body, "swingMove", null); body.Held = ItemId.None;
                    typeof(PlayerMotor).GetProperty("Speed").GetSetMethod(true).Invoke(motor, new object[] { 2f });
                    Set(body, "combatReadyUntil", 0f); Set(body, "combatReady", false); Pose(body);
                    Require((float)typeof(CharacterPresentation).GetField("combatWeight", Private).GetValue(body) == 0, "Unarmed walking keeps procedural arms");
                    Require((float)typeof(CharacterPresentation).GetField("combatLegWeight", Private).GetValue(body) == 0, "Walking keeps procedural legs");
                    CheckRecovery(body, motor);
                    body.Held = ItemId.Spear; Set(body, "swingMove", null);
                    typeof(PlayerMotor).GetProperty("Speed").GetSetMethod(true).Invoke(motor, new object[] { 6f });
                    Pose(body);
                    Require(body.CombatClip == "Thrust2H_Idle_Ready", "Moving spear uses the two-handed carry");
                    Require((float)typeof(CharacterPresentation).GetField("combatWeight", Private).GetValue(body) > .99f, "Running keeps the spear carry pose");
                    Require((float)typeof(CharacterPresentation).GetField("combatLegWeight", Private).GetValue(body) == 0, "Spear carry leaves the running legs free");
                    checkedPoses += 7;
                }
                finally { UnityEngine.Object.DestroyImmediate(actor); if (reference) UnityEngine.Object.DestroyImmediate(reference); }
            }
            Debug.Log("Combat integration PASS: " + checkedPoses + " poses across all six bodies; weapon mapping, contact timing, retargeted poses, bow phases, harvest and left-hand attacks.");
        }

        [MenuItem("PRIMAL/Animation/Check Combat Balance")]
        public static void RunBalanceChecks()
        {
            PrimalGameplayBuilder.Validate();
            Run();
            CheckMeleeSweep();
            var go = new GameObject("Bow recoil fixture");
            bool shake = GameSettings.Data.cameraShake;
            try
            {
                var camera = go.AddComponent<ThirdPersonCamera>();
                var recoil = typeof(ThirdPersonCamera).GetMethod("BowRecoil", Private);
                var released = typeof(ThirdPersonCamera).GetField("bowReleased", Private);
                GameSettings.Data.cameraShake = true;
                camera.BowRelease(1); released.SetValue(camera, Time.time - .035f);
                float full = Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(camera, null));
                Require(full > 3, "Full draw gives a sharp camera kick");
                camera.BowRelease(.2f); released.SetValue(camera, Time.time - .035f);
                Require(Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(camera, null)) < full, "Light draw gives less recoil");
                GameSettings.Data.cameraShake = false;
                Require(Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(camera, null)) < .001f, "Camera Shake setting disables recoil");
                GameSettings.Data.cameraShake = true; released.SetValue(camera, Time.time - .3f);
                Require(Quaternion.Angle(Quaternion.identity, (Quaternion)recoil.Invoke(camera, null)) < .001f, "Bow recoil settles completely");
            }
            finally { GameSettings.Data.cameraShake = shake; UnityEngine.Object.DestroyImmediate(go); }
            Debug.Log("[Primal] Combat balance PASS: bandages, resting recovery, melee sweeps, spear locomotion and bow recoil.");
        }

        static void CheckMeleeSweep()
        {
            var actor = new GameObject("Melee sweep fixture");
            var target = new GameObject("Melee sweep target");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                // Away from scene geometry; a tiny target sits between two of the eight shaft samples.
                actor.transform.position = new Vector3(0, 1000, 0);
                var motor = actor.AddComponent<PlayerMotor>();
                var body = actor.AddComponent<CharacterPresentation>();
                body.motor = motor; Set(body, "health", actor.GetComponent<AnatomicalHealth>());
                var hand = new GameObject("Hand.R"); hand.transform.SetParent(actor.transform, false);
                ((System.Collections.Generic.Dictionary<string, Transform>)typeof(CharacterPresentation).GetField("bones", Private).GetValue(body)).Add("Hand.R", hand.transform);
                var weapon = new GameObject("Test spear"); weapon.transform.SetParent(actor.transform, false);
                weapon.transform.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward);
                Set(body, "heldModel", weapon); Set(body, "heldLength", 1.2f);
                body.Held = ItemId.Spear; body.Punch(1); Set(body, "swingWeight", 1f);
                var move = WeaponMove.For(ItemId.Spear);
                target.transform.position = actor.transform.position + new Vector3(.08f, 0, .675f);
                target.layer = 2;
                var health = target.AddComponent<AnatomicalHealth>(); health.ResetHealth();
                var box = target.AddComponent<BodyPartHitbox>(); box.owner = health; box.part = BodyPart.Torso;
                target.AddComponent<SphereCollider>().radius = .03f;
                wall.transform.position = actor.transform.position + new Vector3(20, 0, 0);
                var sweep = typeof(CharacterPresentation).GetMethod("SweepWeapon", Private);
                var input = actor.AddComponent<LocalPlayerInput>();
                typeof(LocalPlayerInput).GetProperty("Active").GetSetMethod(true).Invoke(input, new object[] { true });
                var hands = actor.AddComponent<PlayerInteraction>();
                typeof(PlayerInteraction).GetMethod("Awake", Private).Invoke(hands, null);
                int hits = 0; hands.Hit = (hit, damage, item, point, piercing, impulse, depth, thrown) => { if (hit.owner == health) hits++; };
                var onStruck = typeof(PlayerInteraction).GetMethod("OnStruck", Private);
                body.Struck = c => onStruck.Invoke(hands, new object[] { c });
                void Sample(float time, float z)
                {
                    var swing = body.Swing; swing.time = time; Set(body, "swing", swing);
                    weapon.transform.localPosition = new Vector3(0, 0, z); Physics.SyncTransforms();
                    sweep.Invoke(body, new object[] { .05f });
                }
                Sample(move.windup - .01f, -.35f);
                Require(hits == 0, "Windup cannot damage a target");
                Sample(move.windup + .04f, 0);
                Require(hits == 1, "The first strike frame hits an off-centre target between shaft samples");
                Sample(move.windup + .09f, .2f);
                Require(hits == 1, "One swing cannot damage the same target twice");
                body.Punch(1); Set(body, "swingWeight", 1f);
                wall.transform.position = actor.transform.position + new Vector3(0, 0, .53f);
                wall.transform.localScale = new Vector3(2, 2, .03f);
                Sample(move.windup - .01f, -.35f); Sample(move.windup + .04f, 0);
                Require(hits == 1, "Melee tolerance does not hit through a wall");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(actor); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        static void CheckMirroredHand(CharacterPresentation body, Transform referenceRig, string bodyName)
        {
            Resources.Load<AnimationClip>("Animations/Combat/" + bodyName + "/Thrust2H_Attack_Thrust").SampleAnimation(referenceRig.gameObject, body.CombatClipTime);
            Transform left = null, right = null;
            foreach (var t in body.GetComponentsInChildren<Transform>()) if (t.name == "Hand.L") left = t;
            foreach (var t in referenceRig.GetComponentsInChildren<Transform>()) if (t.name == "Hand.R") right = t;
            var expected = body.transform.InverseTransformPoint(right.position); expected.x = -expected.x;
            Require(Vector3.Distance(body.transform.InverseTransformPoint(left.position), expected) < .015f, "Mirrored hand position " + bodyName);
        }

        static void CheckRecovery(CharacterPresentation body, PlayerMotor motor)
        {
            typeof(PlayerMotor).GetProperty("Speed").GetSetMethod(true).Invoke(motor, new object[] { 0f });
            body.Held = ItemId.Club; Impact(body, 1);
            Transform hips = null;
            foreach (var bone in body.GetComponentsInChildren<Transform>()) if (bone.name == "Hips") hips = bone;
            var at = hips.localPosition; var rotation = hips.rotation;
            Set(body, "swingMove", null);
            typeof(PlayerMotor).GetProperty("Speed").GetSetMethod(true).Invoke(motor, new object[] { 2f });
            var play = typeof(CharacterPresentation).GetMethod("PlayCombatClip", Private);
            play.Invoke(body, new object[] { 0f });
            Require(Vector3.Distance(at, hips.localPosition) < .0001f, "Recovery preserves hip position at transition start");
            Require(Quaternion.Angle(rotation, hips.rotation) < .1f, "Recovery preserves hip rotation at transition start");
            play.Invoke(body, new object[] { .05f });
            float weight = (float)typeof(CharacterPresentation).GetField("combatWeight", Private).GetValue(body);
            Require(weight > 0 && weight < 1, "Recovery fades through intermediate procedural blend weights");
            play.Invoke(body, new object[] { 1f });
            Require((float)typeof(CharacterPresentation).GetField("combatWeight", Private).GetValue(body) == 0, "Recovery fully yields to procedural walking");
        }
    }
}

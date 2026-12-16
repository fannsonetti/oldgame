#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using Primal.UI;

namespace Primal.Gameplay
{
    /// <summary>Disposable play-mode checks, including every physics step from animated pose to rest.</summary>
    public sealed class DamageRagdollChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/DamageRagdoll";
        readonly List<string> results = new List<string>();
        public bool Complete { get; private set; }
        public int Failures { get; private set; }
        Camera capture;
        void Check(bool value, string message)
        {
            if (!value) Failures++;
            results.Add((value ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
        }
        static Transform Bone(CharacterPresentation p, string name) => p.GetComponentsInChildren<Transform>().First(t => t.name == name);
        static Rigidbody[] Bodies(CharacterPresentation p) => p.GetComponentsInChildren<Rigidbody>().Where(b => b.name == "Hips" || b.GetComponent<CharacterJoint>()).ToArray();
        static float GroundBelow(Vector3 position, Collider[] surfaces)
        {
            float height = float.NegativeInfinity;
            foreach (var surface in surfaces)
                if (surface.Raycast(new Ray(new Vector3(position.x, 110, position.z), Vector3.down), out var hit, 30)) height = Mathf.Max(height, hit.point.y);
            return height;
        }
        void Picture(CharacterPresentation p, string name)
        {
            var centre = Bone(p, "Hips").position + Vector3.up * .2f;
            capture.transform.position = centre + new Vector3(2.8f, 1.1f, 3);
            capture.transform.LookAt(centre); capture.orthographicSize = 1.25f;
            var target = RenderTexture.GetTemporary(720, 540, 24);
            var old = RenderTexture.active; capture.targetTexture = target; capture.Render(); RenderTexture.active = target;
            var image = new Texture2D(720, 540, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 720, 540), 0, 0); image.Apply();
            File.WriteAllBytes(Folder + "/" + name + ".png", image.EncodeToPNG());
            capture.targetTexture = null; RenderTexture.active = old; RenderTexture.ReleaseTemporary(target); Destroy(image);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || session.Players.Count == 0)) yield return null;
            Check(session && session.Ready, "Gameplay session ready");
            if (!session) yield break;
            var player = session.Players[0];
            var input = player.GetComponent<LocalPlayerInput>(); input.enabled = false;
            player.controlsReady = true;
            var brute = FindObjectOfType<BruiserBody>(); if (brute) brute.enabled = false;
            var h = player.GetComponent<AnatomicalHealth>(); var energy = player.GetComponent<PlayerStamina>();
            var survival = player.GetComponent<PlayerSurvival>(); survival.enabled = false;
            h.ResetHealth(); survival.hunger = 1; survival.thirst = 0; survival.Simulate(1);
            float value = h.GetHealth(BodyPart.Head);
            Check(Enum.GetValues(typeof(BodyPart)).Cast<BodyPart>().All(p => Mathf.Abs(h.GetHealth(p) - value) < .001f) && value < 100, "Dehydration damages all regions equally");
            Check(Enum.GetValues(typeof(BodyPart)).Cast<BodyPart>().All(p => h.Bruising(p) == 0 && h.Bleeding(p) == 0 && h.Blood(p) == 0) && h.Marks.Count == 0, "Dehydration creates no bruises, blood or contact marks");
            h.ResetHealth(); survival.hunger = 0; survival.thirst = 1; survival.Simulate(1);
            Check(h.GetHealth(BodyPart.Torso) < 100 && h.Bruising(BodyPart.Torso) == 0 && h.Marks.Count == 0, "Starvation health loss has no impact injuries");
            h.ApplySystemicDamage(1000);
            Check(Enum.GetValues(typeof(BodyPart)).Cast<BodyPart>().All(p => h.GetHealth(p) == 0), "Fatal systemic tick updates all regions atomically");
            h.ResetHealth(); survival.hunger = survival.thirst = 1;
            h.ApplyImpactDamage(BodyPart.LeftArm, 20);
            Check(h.Bruising(BodyPart.LeftArm) > 0 && h.Bruising(BodyPart.Torso) == 0 && h.Bleeding(BodyPart.LeftArm) == 0, "Blunt damage bruises only the struck region");
            var proxy = new GameObject("Health replication check").AddComponent<AnatomicalHealth>(); proxy.hasStateAuthority = false;
            Check(proxy.ApplySnapshot(h.Capture(1)) && proxy.Bruising(BodyPart.LeftArm) >= h.Bruising(BodyPart.LeftArm), "Bruising replicates independently of health");
            var invalid = h.Capture(2); invalid.bruising = new byte[2];
            Check(!proxy.ApplySnapshot(invalid), "Malformed bruise snapshot rejected"); Destroy(proxy.gameObject);
            h.ResetHealth(); energy.SetValue(100);
            h.Cut(BodyPart.LeftArm, 20);
            Check(h.Bleeding(BodyPart.LeftArm) > 0 && h.Bruising(BodyPart.LeftArm) == 0, "A cut creates an open wound without blunt bruising");
            h.ResetHealth();
            int punches = 0; for (int i = 0; i < 20; i++) if (energy.TryPhysicalAction(BodyPart.RightArm, 6)) punches++;
            Check(punches == 20 && energy.Current > 40, "Twenty healthy punches leave over forty stamina without regeneration");
            float knife = WeaponMove.For(ItemId.BoneKnife).stamina, maul = WeaponMove.For(ItemId.StoneMaul).stamina;
            energy.SetValue(100); energy.TryPhysicalAction(BodyPart.RightArm, knife); float knifeSpent = 100 - energy.Current;
            energy.SetValue(100); energy.TryPhysicalAction(BodyPart.RightArm, maul); float maulSpent = 100 - energy.Current;
            Check(maulSpent > knifeSpent * 3 && maulSpent < 10, "Heavy tools cost more than light tools without excessive drain");
            h.ResetHealth(); energy.SetValue(100);

            // Raised isolated platforms keep trees, animals and variable terrain generation out of physics measurements.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name = "Ragdoll check ground";
            floor.transform.position = new Vector3(0, 99.5f, 0); floor.transform.localScale = new Vector3(80, 1, 80);
            var slope = GameObject.CreatePrimitive(PrimitiveType.Cube); slope.name = "Ragdoll check slope";
            slope.transform.position = new Vector3(18, 101, 0); slope.transform.localScale = new Vector3(9, .5f, 9); slope.transform.rotation = Quaternion.Euler(0, 0, 14);
            var step = GameObject.CreatePrimitive(PrimitiveType.Cube); step.name = "Ragdoll check uneven step";
            step.transform.position = new Vector3(18, 101.4f, .8f); step.transform.localScale = new Vector3(1.3f, .4f, 1);
            capture = new GameObject("Ragdoll validation camera").AddComponent<Camera>(); capture.enabled = false;
            capture.orthographic = true; capture.farClipPlane = 100; capture.clearFlags = CameraClearFlags.SolidColor; capture.backgroundColor = new Color(.16f,.18f,.2f);
            var actors = new[] { player, session.SpawnPlayer(1, CharacterKind.Cavewoman, false, true) };
            actors[1].Teleport(new Vector3(30, 100.04f, -30), Quaternion.identity);
            yield return null;
            for (int actor = 0; actor < actors.Length; actor++)
            {
                var p = actors[actor]; p.controlsReady = true;
                var body = p.GetComponentInChildren<CharacterPresentation>(); var health = p.GetComponent<AnatomicalHealth>();
                var stamina = p.GetComponent<PlayerStamina>();
                for (int scenario = 0; scenario < 8; scenario++)
                {
                    string name = actor + "-" + new[] { "standing", "walking", "sprinting", "attacking", "front-hit", "side-hit", "uneven", "rear-hit" }[scenario];
                    health.ResetHealth(); stamina.SetValue(100);
                    p.Teleport(new Vector3(scenario == 6 ? 18 : 0, scenario == 6 ? 102.6f : 100.04f, -3), Quaternion.identity);
                    yield return new WaitForEndOfFrame();
                    bool swung = false;
                    for (float warmup = 0; warmup < .75f; warmup += Time.deltaTime)
                    {
                        var command = new PlayerCommand { move = scenario == 1 || scenario == 2 ? Vector2.up : Vector2.zero, sprint = scenario == 2 };
                        p.Simulate(command, Time.deltaTime);
                        if (scenario == 3 && warmup > .55f && !swung) { body.Held = ItemId.StoneMaul; body.Punch(1); swung = true; }
                        yield return new WaitForEndOfFrame();
                    }
                    if (scenario == 0)
                    {
                        var root = p.transform.position; var head = Bone(body, "Head"); var before = head.rotation;
                        body.ReceiveImpact(BodyPart.Head, head.position + Vector3.up * .12f, Vector3.back * 8);
                        yield return new WaitForEndOfFrame();
                        Check(!body.Ragdolled && Bodies(body).All(b => b.isKinematic) && Quaternion.Angle(before, head.rotation) > .1f, actor + " head recoils locally without ragdoll");
                        Check(Vector3.Distance(root, p.transform.position) < .001f, actor + " hit does not push the whole controller");
                        for (int f = 0; f < 35; f++) { p.Simulate(default, Time.deltaTime); yield return new WaitForEndOfFrame(); }
                    }
                    var bodies = Bodies(body);
                    float rootSpeed = p.ActualVelocity.z;
                    var positions = bodies.Select(b => b.transform.position).ToArray();
                    var rotations = bodies.Select(b => b.transform.rotation).ToArray();
                    Picture(body, name + "-animated");
                    var hitPart = scenario == 5 ? BodyPart.Head : BodyPart.Torso;
                    Vector3 direction = scenario == 4 ? Vector3.back : scenario == 5 ? Vector3.right : scenario == 7 ? Vector3.forward : Vector3.zero;
                    var point = Bone(body, hitPart == BodyPart.Head ? "Head" : "Chest").position + Vector3.up * .1f;
                    if (direction != Vector3.zero) Combat.Strike(health, hitPart, ItemId.None, 1000, point, false, direction * 18);
                    else health.ApplyDamage(BodyPart.Torso, 1000);
                    yield return new WaitForEndOfFrame();
                    Check(body.Ragdolled && bodies.All(b => !b.isKinematic), name + " all bones enter physics");
                    float snap = bodies.Select((b, i) => Vector3.Distance(b.transform.position, positions[i])).Max();
                    float turn = bodies.Select((b, i) => Quaternion.Angle(b.transform.rotation, rotations[i])).Max();
                    Check(snap < .005f && turn < .5f, name + " last animated pose preserved (m " + snap.ToString("F4") + ", deg " + turn.ToString("F2") + ")");
                    if (direction != Vector3.zero)
                    {
                        // Ground friction can redirect net movement; inspect the actual native force before its first step.
                        float queued = bodies.Sum(b => Vector3.Dot(b.GetAccumulatedForce(), direction)) * Time.fixedDeltaTime;
                        Check(Mathf.Abs(queued - 18) < .1f, name + " fatal impulse carried into native physics (Ns " + queued.ToString("F2") + ")");
                    }
                    if (scenario == 1 || scenario == 2)
                    {
                        float weightedSpeed = bodies.Sum(b => b.mass * b.velocity.z) / bodies.Sum(b => b.mass);
                        Check(rootSpeed > .5f && weightedSpeed > .5f && bodies.Max(b => b.angularVelocity.magnitude) > .1f, name + " inherits running and limb momentum (root " + rootSpeed.ToString("F2") + ", centre " + weightedSpeed.ToString("F2") + ", angular " + bodies.Max(b => b.angularVelocity.magnitude).ToString("F2") + ")");
                    }
                    float maxError = 0, maxSpeed = 0;
                    for (int f = 0; f < 400; f++)
                    {
                        yield return new WaitForFixedUpdate();
                        foreach (var rb in bodies)
                        {
                            maxSpeed = Mathf.Max(maxSpeed, rb.velocity.magnitude);
                            var joint = rb.GetComponent<CharacterJoint>();
                            if (joint) maxError = Mathf.Max(maxError, Vector3.Distance(rb.transform.TransformPoint(joint.anchor), joint.connectedBody.transform.TransformPoint(joint.connectedAnchor)));
                        }
                        if (f == 8 || f == 25 || f == 75) Picture(body, name + "-step" + f);
                    }
                    Picture(body, name + "-rest");
                    var surfaces = new[] { floor.GetComponent<Collider>(), slope.GetComponent<Collider>(), step.GetComponent<Collider>() };
                    var pelvis = Bone(body, "Hips").position; var skull = Bone(body, "Head").position;
                    float hipsHeight = pelvis.y - GroundBelow(pelvis, surfaces), headHeight = skull.y - GroundBelow(skull, surfaces);
                    float motion = bodies.Sum(b => .5f * b.mass * b.velocity.sqrMagnitude + .05f * b.angularVelocity.sqrMagnitude);
                    Check(hipsHeight > -.15f && headHeight > -.15f && hipsHeight < .6f && headHeight < .7f, name + " fully collapses above terrain (hips " + hipsHeight.ToString("F2") + ", head " + headHeight.ToString("F2") + ")");
                    Check(motion < 2, name + " settles (motion " + motion.ToString("F3") + ")");
                    Check(maxError < .14f && maxSpeed < 20, name + " joints remain connected without explosive movement (gap " + maxError.ToString("F3") + ", speed " + maxSpeed.ToString("F2") + ")");
                    health.ResetHealth(); yield return new WaitForEndOfFrame();
                    Check(!body.Ragdolled && Bodies(body).All(b => b.isKinematic), name + " respawn restores animation ownership");
                }
                p.Teleport(new Vector3(30 + actor * 4, 100.04f, -30), Quaternion.identity);
            }
            session.ResetPlayer(0); yield return new WaitForEndOfFrame();
            h.ApplyDamage(BodyPart.Torso, 1000); yield return new WaitForSeconds(1.7f);
            var hud = FindObjectOfType<GameplayHud>();
            var button = hud.GetComponentsInChildren<MenuButton>(true).First(b => b.name == "Respawn");
            Check(button.IsActive() && button.IsInteractable() && Cursor.lockState == CursorLockMode.None, "Death button becomes clickable with an unlocked cursor");
            Check(!button.GetComponentInChildren<ButtonFrame>().fadeRight && !button.GetComponent<RowVisual>() && button.GetComponentInChildren<UnityEngine.UI.Text>().alignment == TextAnchor.MiddleCenter, "Respawn has a full border and centred label without side rules");
            ScreenCapture.CaptureScreenshot(Folder + "/death-screen.png"); yield return new WaitForEndOfFrame();
            button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            yield return new WaitForEndOfFrame();
            Check(!h.IsDead && !player.GetComponentInChildren<CharacterPresentation>().Ragdolled && energy.Current == energy.Maximum, "Clicking Respawn restores health, stamina and animation");
            player.Teleport(new Vector3(0,100.04f,-3), Quaternion.identity);
            h.Sever(BodyPart.LeftLeg); h.Sever(BodyPart.RightArm); yield return new WaitForEndOfFrame();
            var severedBody = player.GetComponentInChildren<CharacterPresentation>();
            h.ApplyDamage(BodyPart.Torso,1000); yield return new WaitForEndOfFrame();
            var missing = new[] { "UpperLeg.L", "LowerLeg.L", "UpperArm.R", "LowerArm.R" }.Select(n => Bone(severedBody,n).GetComponent<Rigidbody>()).ToArray();
            Check(missing.All(b => b.isKinematic && !b.GetComponent<Collider>().enabled && b.GetComponent<CharacterJoint>().connectedBody == null), "Severed limbs cannot anchor the corpse or support its weight");
            for (int i=0;i<400;i++) yield return new WaitForFixedUpdate();
            Check(Bone(severedBody,"Hips").position.y < 100.6f, "Dismembered ragdoll also fully collapses");
            session.ResetPlayer(0); yield return new WaitForEndOfFrame();
            Check(missing.All(b => b.GetComponent<CharacterJoint>().connectedBody != null), "Respawn restores severed-limb joints");
            results.Add("COMPLETE failures=" + Failures); File.WriteAllLines(Folder + "/results.txt", results);
            Debug.Log("[DamageRagdollChecks] COMPLETE failures=" + Failures); Complete = true;
        }
    }
}
#endif

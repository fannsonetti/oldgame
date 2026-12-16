using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>The held weapon as others see it: how it fades with the body, how well it sits in the fist.</summary>
    public sealed partial class CharacterPresentation
    {
        /// <summary>The item model in the holding hand, if any.</summary>
        public GameObject HeldModel => heldModel;
        /// <summary>How far hand 0 = left, 1 = right is from its grip on the held item (the support grip of a two-handed weapon).</summary>
        public float WeaponGripError(int side)
        {
            if(!heldModel||!bones.TryGetValue(side==0?"Hand.L":"Hand.R",out var hand))return 0;
            if(side==HoldingHand&&combatClips.Count>0&&WeaponMove.For(Held)!=null)return Vector3.Distance(CombatGripPoint(hand,side),heldModel.transform.position);
            Vector3 target=heldModel.transform.position+heldModel.transform.up*(side==HoldingHand?0:WeaponMove.For(Held)?.offHand??0);
            return Vector3.Distance(GripPoint(hand,side),target);
        }
        float cameraVisibility=1,effectVisibility=1;
        /// <summary>A mushroom's transparency, laid over the close-camera fade (1 = solid).</summary>
        public float EffectVisibility{get=>effectVisibility;set{if(Mathf.Approximately(value,effectVisibility))return;effectVisibility=value;SetCameraVisibility(cameraVisibility);}}
        MaterialPropertyBlock weaponVisibility;
        readonly System.Collections.Generic.List<Renderer> effectRenderers = new System.Collections.Generic.List<Renderer>();
        public void SetCameraVisibility(float visibility)
        {
            cameraVisibility = visibility;
            if (ownedMaterial) ownedMaterial.SetFloat("_CameraVisibility", visibility);
            FadeCarried(heldModel, visibility);
            FadeCarried(nocked, visibility);
            RefreshEffectVisibility();
        }

        internal void RefreshEffectVisibility()
        {
            // Includes new armor or equipped models created while invisible. forceRenderingOff leaves colliders and
            // gameplay state intact and works for unsupported shaders and the shadow pass at full invisibility.
            if (effectVisibility >= 1 && effectRenderers.Count == 0) return;
            GetComponentsInChildren(true, effectRenderers);
            weaponVisibility ??= new MaterialPropertyBlock();
            foreach (var renderer in effectRenderers)
            {
                if (renderer is ParticleSystemRenderer) continue;
                renderer.forceRenderingOff = effectVisibility <= 0;
                renderer.GetPropertyBlock(weaponVisibility);
                weaponVisibility.SetFloat("_MushroomVisibility", effectVisibility);
                renderer.SetPropertyBlock(weaponVisibility);
            }
            if (effectVisibility >= 1)
            {
                // The normal camera fade still applies after recovery.
                foreach (var renderer in effectRenderers)
                {
                    if (renderer is ParticleSystemRenderer) continue;
                    renderer.GetPropertyBlock(weaponVisibility);
                    weaponVisibility.SetFloat("_MushroomVisibility", 1);
                    renderer.SetPropertyBlock(weaponVisibility);
                }
                effectRenderers.Clear();
                FadeCarried(heldModel, cameraVisibility);
                FadeCarried(nocked, cameraVisibility);
            }
        }

        void FadeCarried(GameObject item, float visibility)
        {
            if (!item || !item.TryGetComponent<Renderer>(out var renderer)) return;
            weaponVisibility ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(weaponVisibility);
            weaponVisibility.SetFloat("_CameraVisibility", visibility);
            renderer.SetPropertyBlock(weaponVisibility);
        }
        // ---------- the owner's first-person picture ----------
        [Header("First person: what is carried, metres from the eyes (right, up, ahead)")]
        public Vector3 viewGrip = new Vector3(.26f, -.27f, .42f);
        public float viewTipForward = 25, viewTipOut = 8;
        int viewFrame = -9; Vector3 viewEyes; Quaternion viewLook; float viewWeight; bool viewPosed;
        static readonly string[] viewArm = { "UpperArm", "LowerArm", "LowerArmTwist", "Hand" };
        readonly Quaternion[] viewBefore = new Quaternion[8]; Vector3 viewHeldAt; Quaternion viewHeldTurn;

        /// <summary>The owner looks out of this body this frame.</summary>
        public void SeenFrom(Vector3 eyes, Quaternion look) { viewFrame = Time.frameCount; viewEyes = eyes; viewLook = look; }

        /// <summary>
        /// Lifts what is calmly carried into the owner's view. Picture only: the true pose is back before physics, hits or anyone else
        /// look at the body, and blows, draws, throws and work are always seen as they are.
        /// </summary>
        void HoldInView(float dt)
        {
            int side = HoldingHand;
            string archetype = CombatArchetype(Held);
            bool calm = viewFrame == Time.frameCount && heldModel && heldModel.activeSelf && !Swinging && !BowPose && !Gathering && !PickingUp && Treating < 0 && !SleepBusy && !Cradling && !CarryTimberPose
                && BowDraw < 0 && throwWind <= 0 && !ThrowReleasing && EatTime < 0 && Time.time - bowReleased >= .8f && crawl < .05f && dead < .05f && !Ragdolled
                && archetype != "Thrust2H" && !(archetype == "Overhead2H" && combatReady);
            viewWeight = Mathf.MoveTowards(viewWeight, calm ? 1 : 0, dt * (calm ? 4 : 10));
            if (viewFrame != Time.frameCount || !heldModel) viewWeight = 0;
            float w = Mathf.SmoothStep(0, 1, viewWeight);
            if (w <= 0 || !bones.TryGetValue("Hand" + HandPose.Side(side), out var hand) || handAxes[side].sqrMagnitude < .1f) return;
            for (int i = 0; i < 8; i++) if (bones.TryGetValue(viewArm[i % 4] + HandPose.Side(i / 4), out var b)) viewBefore[i] = b.localRotation;
            viewHeldAt = heldModel.transform.position; viewHeldTurn = heldModel.transform.rotation;
            if (!viewPosed) { viewPosed = true; StartCoroutine(PutBack()); }

            float outward = side == 0 ? -1 : 1;
            var look = Quaternion.Slerp(Quaternion.Euler(0, viewLook.eulerAngles.y, 0), viewLook, .85f);
            var grip = Vector3.Scale(viewGrip, new Vector3(outward, 1, 1)) * motor.BodySize;
            var at = hand.InverseTransformPoint(heldModel.transform.position); var turn = Quaternion.Inverse(hand.rotation) * heldModel.transform.rotation;
            // a fist held out thumb up, the knuckles ahead: a shaft stands in it, leaning away from the face
            var tip = look * Quaternion.AngleAxis(viewTipForward, Vector3.right) * Quaternion.AngleAxis(-viewTipOut * outward, Vector3.forward);
            Reach(side, Vector3.Lerp(hand.position, viewEyes + look * grip, w), Quaternion.LookRotation(tip * Vector3.forward, tip * Vector3.right * -outward) * Quaternion.Inverse(Quaternion.LookRotation(handAxes[side], palmNormals[side])), w, outward);
            heldModel.transform.SetPositionAndRotation(hand.TransformPoint(at), hand.rotation * turn);
            float support = WeaponMove.For(Held)?.offHand ?? 0;
            if (support > 0 && bones.TryGetValue("Hand" + HandPose.Side(1 - side), out var other) && health.Functional(Arm(1 - side)))
                Reach(1 - side, Vector3.Lerp(other.position, hand.position - heldModel.transform.up * support * .6f, w), other.rotation, 0, -outward);
        }

        void Reach(int side, Vector3 goal, Quaternion turned, float weight, float outward)
        {
            string s = HandPose.Side(side); var hand = bones["Hand" + s];
            Solve("UpperArm" + s, "LowerArm" + s, "Hand" + s, goal, viewLook * new Vector3(outward * .6f, -1, -.2f));
            var target = Quaternion.Slerp(hand.rotation, turned, weight);
            if (bones.TryGetValue("LowerArmTwist" + s, out var twist) && bones.TryGetValue("LowerArm" + s, out var forearm))
            {
                // the forearm takes its share of the turn, so the wrist never wrings
                var axis = (hand.position - forearm.position).normalized; var by = target * Quaternion.Inverse(hand.rotation);
                float angle = Mathf.DeltaAngle(0, 2 * Mathf.Atan2(by.x * axis.x + by.y * axis.y + by.z * axis.z, by.w) * Mathf.Rad2Deg);
                twist.rotation = Quaternion.AngleAxis(angle * .6f, axis) * twist.rotation;
            }
            hand.rotation = target;
        }

        static readonly WaitForEndOfFrame drawn = new WaitForEndOfFrame();
        System.Collections.IEnumerator PutBack()
        {
            yield return drawn;
            viewPosed = false;
            for (int i = 0; i < 8; i++) if (bones.TryGetValue(viewArm[i % 4] + HandPose.Side(i / 4), out var b)) b.localRotation = viewBefore[i];
            if (heldModel) heldModel.transform.SetPositionAndRotation(viewHeldAt, viewHeldTurn);
        }

        Quaternion NeutralWrist(Transform hand,int side)
        {
            var original=rest[hand.name];
            return Quaternion.FromToRotation(original*handAxes[side],hand.localPosition.normalized)*original;
        }
        public float WristJointAngle(int side)=>bones.TryGetValue(side==0?"Hand.L":"Hand.R",out var hand)?Quaternion.Angle(hand.localRotation,NeutralWrist(hand,side)):0;
    }
}

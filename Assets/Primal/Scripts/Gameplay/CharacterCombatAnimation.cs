using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public sealed partial class CharacterPresentation
    {
        readonly Dictionary<string, AnimationClip> combatClips = new Dictionary<string, AnimationClip>();
        Transform combatRig;
        Transform[] combatBones;
        Quaternion[] combatBefore, combatPose, combatPrevious;
        Vector3[] combatPositions;
        Vector3 combatHipPose, combatHipPrevious;
        float combatWeight, combatLegWeight, combatChanged, combatReadyUntil, combatTransitionAt;
        float bowReleased = -10;
        string combatArchetype, combatClip;
        bool combatReady, combatHarvest, combatRaise, combatKnifeStab;
        int combatKnifeCount;
        public string CombatClip => combatClip;
        public float CombatClipTime { get; private set; }

        float eatStart = -1;
        /// <summary>Seconds into a mouthful, or -1. Set by the owner each frame (and from the network); it runs on between updates.</summary>
        public float EatTime
        {
            get => eatStart < 0 || Time.time - eatStart >= PlayerInteraction.EatDuration ? -1 : Time.time - eatStart;
            set { if (value < 0) eatStart = -1; else if (eatStart < 0 || Mathf.Abs(Time.time - eatStart - value) > .2f) eatStart = Time.time - value; }
        }

        static string CombatArchetype(ItemId item)
        {
            switch (item)
            {
                case ItemId.Club: case ItemId.SpikedClub: case ItemId.JawboneClub: return "Swing1H";
                case ItemId.StoneAxe: case ItemId.HandAxe: case ItemId.AntlerPick: case ItemId.WoodHammer: return "Chop1H";
                case ItemId.BoneKnife: case ItemId.FlintKnife: case ItemId.StoneSickle: return "Blade1H";
                case ItemId.Spear: case ItemId.Harpoon: return "Thrust2H";
                case ItemId.StoneMaul: case ItemId.StoneHoe: return "Overhead2H";
                case ItemId.Bow: case ItemId.Slingshot: return "Bow"; // a slingshot is drawn to the cheek the same way
                default: return "Unarmed";
            }
        }

        SkinnedMeshRenderer originalRig, clipRig;
        Transform[] sourceJoints, targetJoints;
        Quaternion[] sourceRest, targetRest;
        Vector3 sourceHips, targetHips;
        int[] targetToSource;

        internal void BindOriginalRig(SkinnedMeshRenderer original, GameObject authored)
        {
            originalRig = original;
            var reference = Instantiate(authored,transform);
            reference.name = "Authored gameplay clip rig";
            reference.transform.localPosition = Vector3.zero;
            reference.transform.localRotation = Quaternion.identity;
            GameplaySession.AlignSurvivor(reference,transform.forward);
            clipRig = reference.GetComponentInChildren<SkinnedMeshRenderer>();
            sourceJoints = clipRig.bones;
            targetJoints = original.bones;
            sourceRest = new Quaternion[sourceJoints.Length];
            targetRest = new Quaternion[targetJoints.Length];
            targetToSource = new int[targetJoints.Length];
            var sourceBind = clipRig.sharedMesh.bindposes;
            var sourceMatrix = transform.worldToLocalMatrix * clipRig.transform.localToWorldMatrix;
            for (int i=0; i<sourceJoints.Length; i++)
                sourceRest[i] = (sourceMatrix * sourceBind[i].inverse).rotation;
            for (int i=0; i<targetJoints.Length; i++)
            {
                targetToSource[i] = System.Array.FindIndex(sourceJoints,b => b.name == targetJoints[i].name);
                targetRest[i] = Quaternion.Inverse(transform.rotation)*targetJoints[i].rotation;
            }
            sourceHips = sourceMatrix.MultiplyPoint3x4(sourceBind[targetToSource[0]].inverse.MultiplyPoint3x4(Vector3.zero));
            targetHips = transform.InverseTransformPoint(targetJoints[0].position);
            foreach (var t in reference.GetComponentsInChildren<Transform>())
                if (t.name == look.BodyName(kind) + "_Rig") { combatRig = t; break; }

            var player = reference.GetComponentInChildren<Animation>();
            AnimationState idle = null;
            if (player)
            {
                foreach (AnimationState state in player)
                    if (state.name.StartsWith("Idle") && (idle == null || state.name.Length < idle.name.Length)) idle = state;
                player.Stop();
                player.enabled = false;
            }
            reference.SetActive(false);
            if (idle != null)
            {
                idle.clip.SampleAnimation(reference,0);
                RetargetPose();
            }
        }

        void SampleGameplayClip(AnimationClip clip, float seconds)
        {
            clip.SampleAnimation(combatRig.gameObject,seconds);
            if (originalRig) RetargetPose();
        }

        void RetargetPose()
        {
            // Apply clip turns from the authoring rig's bind frame to the original FBX's own frame.
            // Joint lengths and the additional finger phalanges remain those of the dressed original.
            for (int i=0; i<targetJoints.Length; i++)
            {
                int source = targetToSource[i];
                if (source < 0) continue;
                var pose = Quaternion.Inverse(transform.rotation)*sourceJoints[source].rotation;
                targetJoints[i].rotation = transform.rotation*pose*Quaternion.Inverse(sourceRest[source])*targetRest[i];
            }
            var movement = transform.InverseTransformPoint(sourceJoints[targetToSource[0]].position)-sourceHips;
            targetJoints[0].position = transform.TransformPoint(targetHips+movement);
        }

        internal Mesh FitOriginalGarment(Outfit piece)
        {
            string bodyName = look.BodyName(kind);
            if (!CharacterOutfit.Modelled(piece,out _,out _))
                return ClothingArt.Tailor(originalRig,bodyName,piece,motor.transform.worldToLocalMatrix,IntactBody);
            var source = ClothingArt.Garment(bodyName,piece);
            if (!source) return null;
            var weights = source.boneWeights;
            var vertices = source.vertices;
            var fromBinds = source.bindposes;
            var toBinds = IntactBody.bindposes;
            var from = clipRig.transform.localToWorldMatrix;
            var to = originalRig.transform.localToWorldMatrix;
            var space = to.inverse * from;
            var offsets = new Vector3[sourceJoints.Length];
            var lookup = new int[sourceJoints.Length];
            for (int i=0; i<lookup.Length; i++)
            {
                string name = sourceJoints[i].name.Replace("LowerArmTwist.","LowerArm.");
                int index = System.Array.FindIndex(targetJoints,b => b.name == name);
                lookup[i] = index >= 0 ? index : 0;
                var previous = space.MultiplyPoint3x4(fromBinds[i].inverse.MultiplyPoint3x4(Vector3.zero));
                offsets[i] = toBinds[lookup[i]].inverse.MultiplyPoint3x4(Vector3.zero)-previous;
            }
            for (int i=0; i<vertices.Length; i++)
            {
                var w = weights[i];
                vertices[i] = space.MultiplyPoint3x4(vertices[i]) + offsets[w.boneIndex0]*w.weight0
                    + offsets[w.boneIndex1]*w.weight1 + offsets[w.boneIndex2]*w.weight2 + offsets[w.boneIndex3]*w.weight3;
                w.boneIndex0 = lookup[w.boneIndex0];
                w.boneIndex1 = lookup[w.boneIndex1];
                w.boneIndex2 = lookup[w.boneIndex2];
                w.boneIndex3 = lookup[w.boneIndex3];
                weights[i] = w;
            }
            var normals = source.normals;
            if (normals.Length == vertices.Length)
                ClearArmourSurface(vertices,normals,space,IntactBody);
            var mesh = Instantiate(source);
            mesh.vertices = vertices;
            mesh.boneWeights = weights;
            mesh.bindposes = toBinds;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Fit the imported plates over the dressed mesh in bind space. Welded corners
        // share a displacement so sections of flat-shaded armour stay closed.
        static void ClearArmourSurface(Vector3[] vertices, Vector3[] normals, Matrix4x4 space, Mesh body)
        {
            const float reach = .14f, clearance = .006f;
            var points = body.vertices;
            var triangles = body.triangles;
            var bounds = new Bounds[triangles.Length/3];
            for (int i=0; i<bounds.Length; i++)
            {
                var a=points[triangles[i*3]];
                var box=new Bounds(a,Vector3.zero);
                box.Encapsulate(points[triangles[i*3+1]]);
                box.Encapsulate(points[triangles[i*3+2]]);
                bounds[i]=box;
            }

            var directions = new Dictionary<Vector3Int,Vector3>();
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p*10000);
            for (int i=0; i<vertices.Length; i++)
            {
                var key=Key(vertices[i]);
                directions.TryGetValue(key,out var sum);
                directions[key]=sum+space.MultiplyVector(normals[i]).normalized;
            }
            var displacements = new Dictionary<Vector3Int,Vector3>();
            for (int i=0; i<vertices.Length; i++)
            {
                var point=vertices[i];
                var key=Key(point);
                if (!displacements.TryGetValue(key,out var movement))
                {
                    var outward=directions[key].normalized;
                    var start=point+outward*reach;
                    var end=point-outward*clearance;
                    var lo=Vector3.Min(start,end);
                    var hi=Vector3.Max(start,end);
                    float nearest=reach+clearance;
                    for (int j=0; j<bounds.Length; j++)
                    {
                        var min=bounds[j].min;
                        var max=bounds[j].max;
                        if (min.x>hi.x || min.y>hi.y || min.z>hi.z || max.x<lo.x || max.y<lo.y || max.z<lo.z) continue;

                        var a=points[triangles[j*3]];
                        var ab=points[triangles[j*3+1]]-a;
                        var ac=points[triangles[j*3+2]]-a;
                        var cross=Vector3.Cross(-outward,ac);
                        float determinant=Vector3.Dot(ab,cross);
                        if (determinant<1e-8f) continue;
                        var delta=start-a;
                        float u=Vector3.Dot(delta,cross)/determinant;
                        if (u<0 || u>1) continue;
                        var q=Vector3.Cross(delta,ab);
                        float v=Vector3.Dot(-outward,q)/determinant;
                        if (v<0 || u+v>1) continue;
                        float distance=Vector3.Dot(ac,q)/determinant;
                        if (distance>=0 && distance<nearest) nearest=distance;
                    }
                    displacements[key]=movement=outward*(reach+clearance-nearest);
                }
                vertices[i]+=movement;
            }
        }

        bool LoadCombatClips()
        {
            if (combatBones != null) return combatClips.Count > 0;
            string body = look.BodyName(kind);
            if (!originalRig)
                foreach (var t in GetComponentsInChildren<Transform>())
                    if (t.name == body + "_Rig") { combatRig = t; break; }
            if (!combatRig) return false;
            foreach (var clip in Resources.LoadAll<AnimationClip>("Animations/Combat/" + body)) combatClips[clip.name] = clip;
            combatBones = originalRig ? originalRig.bones : combatRig.GetComponentsInChildren<Transform>();
            combatBefore = new Quaternion[combatBones.Length]; combatPose = new Quaternion[combatBones.Length];
            combatPrevious = new Quaternion[combatBones.Length]; combatPositions = new Vector3[combatBones.Length];
            for (int i = 0; i < combatBones.Length; i++) combatPose[i] = combatPrevious[i] = Quaternion.Inverse(transform.rotation) * combatBones[i].rotation;
            return combatClips.Count > 0;
        }

        // Map the authored contact frame to the existing gameplay clock, including injury speed, hit-stop and rebound.
        static float CombatAttackTime(WeaponMove move, float time, float length, Vector3 frames)
        {
            float start = frames.x / 30f, contact = frames.y / 30f, end = frames.z / 30f;
            if (time < move.windup) return Mathf.Lerp(0, start, Mathf.Clamp01(time / move.windup));
            if (time < move.ImpactTime) return Mathf.Lerp(start, contact, (time - move.windup) / (move.strike * .5f));
            if (time < move.windup + move.strike) return Mathf.Lerp(contact, end, (time - move.ImpactTime) / (move.strike * .5f));
            return Mathf.Lerp(end, length, Mathf.Clamp01((time - move.windup - move.strike) / move.recover));
        }

        // Shearing (Modeling/Pipeline/Animations/clips_shears.py): every stroke (Punch with shears, also from the network) is one
        // Shears_Cut; the first bends over into the work pose, and a pause longer than ShearGap straightens back up.
        float shearStart = -10, shearLast = -10;
        const float ShearGap = 1.6f; // longer than a stroke's interval at all but the weakest arm

        void Cut(int side)
        {
            if (Time.time - shearLast > ShearGap) shearStart = Time.time;
            shearLast = Time.time; punchSide = side; PunchCount++;
        }

        float ClipLength(string clip) => combatClips.TryGetValue(clip, out var c) ? c.length : 0;

        bool ShearClip(ref string name, ref float seconds)
        {
            if (Held != ItemId.Shears) return false;
            float enter = ClipLength("Shears_Relaxed_To_Work"), now = Time.time, since = now - shearLast;
            if (now - shearStart < enter) { name = "Shears_Relaxed_To_Work"; seconds = now - shearStart; return true; }
            // between strokes the cut holds its last frame, the work pose
            if (since < ShearGap) { name = "Shears_Cut"; seconds = now - Mathf.Max(shearLast, shearStart + enter); return true; }
            if (since - ShearGap < ClipLength("Shears_Work_To_Relaxed")) { name = "Shears_Work_To_Relaxed"; seconds = since - ShearGap; return true; }
            return false;
        }

        // Throwing and eating by hand (Modeling/Pipeline/Animations/clips_throw.py, clips_eat.py), authored right-handed and mirrored.
        /// <summary>How far the throwing arm is wound back, 0..1, or -1. It rides the bow-draw channel, so other machines see it too.</summary>
        float ThrowCharge => !HoldsDrawn && Throwables.TryGet(Held, out _) ? BowDraw : -1;
        float throwReleased = -10, throwWind, throwAim, handBlend;
        float lumpGrip; // 1: the holding hand keeps its Fist shape, fitted to the item (FitGrip), instead of the clip's fingers
        bool throwSpear;
        /// <summary>The item has left the hand: play the throw through.</summary>
        public void ThrowRelease() { throwReleased = Time.time; throwWind = 0; }
        bool ThrowReleasing => Time.time - throwReleased < ClipLength("Throw_Release");

        bool HandClip(ref string name, ref float seconds, float dt)
        {
            float charge = ThrowCharge;
            if (charge >= 0) throwSpear = CombatArchetype(Held) == "Thrust2H";
            throwWind = Mathf.MoveTowards(throwWind, Mathf.Max(0, charge), dt * (charge < 0 ? 1.5f : 3)); // let down without throwing: back the way it came
            if (!health.Functional(Arm(HoldingHand))) { throwWind = 0; return false; }
            if (charge >= 0 || throwWind > 0) { name = throwSpear ? "Throw_Wind_Spear" : "Throw_Wind"; seconds = throwWind * ClipLength(name); }
            else if (ThrowReleasing) { name = "Throw_Release"; seconds = Time.time - throwReleased; }
            else if (EatTime >= 0) { name = "Eat_Food"; seconds = EatTime; }
            else return false;
            // The clips start and end on a standing idle; in a crouch that arm would hang through the folded hips, so skip both ends.
            if (crouch > .5f && name != "Throw_Release") seconds = Mathf.Max(seconds, .25f);
            return crouch < .5f || name.StartsWith("Throw_Wind") || seconds < ClipLength(name) - .35f;
        }

        /// <summary>Marks an actual shot; letting the string down does not play a release.</summary>
        public void ReleaseBow() { bowReleased = Time.time; combatReadyUntil = Time.time + 3; }

        bool PlayCombatClip(float dt)
        {
            if (!LoadCombatClips()) return false;
            bool attacking = Swinging;
            string archetype = attacking && swingMove == WeaponMove.Fist ? "Unarmed" : CombatArchetype(Held);
            if (combatArchetype != archetype)
            {
                combatArchetype = archetype; combatReady = false; combatReadyUntil = 0;
                combatTransitionAt = -10; bowReleased = -10;
            }
            if (attacking || BowPose) combatReadyUntil = Time.time + 3;
            bool ready = Time.time < combatReadyUntil;
            if (ready != combatReady) { combatReady = ready; combatTransitionAt = Time.time; }
            string name = archetype + (ready ? "_Idle_Ready" : "_Idle_Relaxed");
            float seconds = Time.time;
            string transition = archetype + (ready ? "_Relaxed_To_Ready" : "_Ready_To_Relaxed");
            if (combatClips.TryGetValue(transition, out var change) && Time.time - combatTransitionAt < change.length)
            { name = transition; seconds = Time.time - combatTransitionAt; }
            bool mirror = attacking ? swingSide == 0 && swingMove != WeaponMove.Fist : LeadHand == 0 && !HoldsDrawn;
            if (attacking)
            {
                var frames = new Vector3(6, 13, 22);
                switch (archetype)
                {
                    case "Unarmed": name = swingSide == 0 ? "Unarmed_Attack_JabL" : "Unarmed_Attack_CrossR"; frames = swingSide == 0 ? new Vector3(2, 5, 8) : new Vector3(3, 7, 10); break;
                    case "Swing1H": name = "Swing1H_Attack_Horizontal"; break;
                    case "Chop1H": name = combatHarvest ? "Chop1H_Harvest" : "Chop1H_Attack_Chop"; frames = combatHarvest ? new Vector3(7, 13, 20) : new Vector3(6, 13, 23); break;
                    case "Blade1H": name = combatKnifeStab ? "Blade1H_Attack_Stab" : "Blade1H_Attack_Slash"; frames = combatKnifeStab ? new Vector3(3, 6, 9) : new Vector3(4, 7, 10); break;
                    case "Thrust2H": name = "Thrust2H_Attack_Thrust"; frames = new Vector3(5, 9, 12); break;
                    case "Overhead2H": name = "Overhead2H_Attack_Overhead"; frames = new Vector3(11, 17, 21); break;
                }
                float raiseTime = combatRaise ? swingMove.windup * .45f : 0;
                if (raiseTime > 0 && swing.time < raiseTime && combatClips.TryGetValue(archetype + "_Relaxed_To_Ready", out var raise))
                { name = raise.name; seconds = swing.time / raiseTime * raise.length; }
                else if (combatClips.TryGetValue(name, out var attack))
                {
                    float time = swing.time < swingMove.windup ? Mathf.InverseLerp(raiseTime, swingMove.windup, swing.time) * swingMove.windup : swing.time;
                    seconds = CombatAttackTime(swingMove, time, attack.length, frames);
                }
            }
            else if (archetype == "Bow")
            {
                if (Time.time - bowReleased < .8f) { name = "Bow_Release"; seconds = Time.time - bowReleased; }
                else if (BowPose && BowDraw > 0)
                {
                    // Fit nocking and drawing into the existing charge time; the last pose is full draw.
                    if (BowDraw < .3f) { name = "Bow_Nock"; seconds = BowDraw / .3f * (22f / 30); }
                    else if (BowDraw < 1) { name = "Bow_Draw"; seconds = (BowDraw - .3f) / .7f * (16f / 30); }
                    else { name = "Bow_Hold"; seconds = Time.time; }
                }
            }
            bool shearing = !attacking && ShearClip(ref name, ref seconds);
            if (archetype == "Thrust2H" && !attacking && motor.Speed > .1f)
            { name = "Thrust2H_Idle_Ready"; seconds = Time.time; }
            if (attacking) throwWind = 0;
            bool byHand = !attacking && HandClip(ref name, ref seconds, dt), throwing = byHand && name != "Eat_Food";
            handBlend = Mathf.MoveTowards(handBlend, byHand ? 1 : 0, dt * 6);
            throwAim = Mathf.MoveTowards(throwAim, throwing ? 1 : 0, dt * 6);
            float lump = Held != ItemId.None && Held != ItemId.Shears && WeaponMove.For(Held) == null && !ThrowReleasing ? 1 : 0;
            lumpGrip = combatWeight <= 0 ? lump : Mathf.MoveTowards(lumpGrip, lump, dt * 10);
            if (!combatClips.TryGetValue(name, out var clip)) return false;
            float free = (1 - crawl) * (1 - dead) * (1 - gatherWeight) * (1 - treatWeight) * (1 - airPose * (1 - swimWeight)); // afloat the arms still strike and throw (CharacterSwimAnimation)
            // Carry idles must yield to the solved gait; attacks, aiming and an actual bow release keep their authored pose.
            bool carryingSpear = archetype == "Thrust2H" && !attacking && !byHand;
            if (!attacking && !carryingSpear && !byHand && !BowPose && !(archetype == "Bow" && Time.time - bowReleased < .8f))
                free *= 1 - Mathf.Clamp01(motor.Speed / .7f);
            if (Held != ItemId.None && WeaponMove.For(Held) == null && !attacking && !shearing && !byHand) free = 0;
            combatWeight = Mathf.MoveTowards(combatWeight, free, dt * (free < combatWeight ? 4 : 10));
            bool legs = motor.Grounded && motor.Speed < .1f && !motor.Crouching && hop < .01f && Vector3.Dot(motor.GroundNormal, Vector3.up) > .98f
                && health.Functional(BodyPart.LeftLeg) && health.Functional(BodyPart.RightLeg);
            combatLegWeight = Mathf.MoveTowards(combatLegWeight, legs ? combatWeight : 0, dt * 4);
            for (int i = 0; i < combatBones.Length; i++)
            { combatBefore[i] = combatBones[i].localRotation; combatPositions[i] = combatBones[i].localPosition; }
            seconds = clip.wrapMode == WrapMode.Loop ? Mathf.Repeat(seconds, clip.length) : Mathf.Clamp(seconds, 0, clip.length);
            SampleGameplayClip(clip,seconds);
            float stance = !byHand ? ready || attacking ? 1 : 0 : name == "Throw_Release" ? 1 - Mathf.Clamp01(seconds / clip.length) : throwWind;
            StandUpright(Mathf.Lerp(relaxedHipShift, readyHipShift, stance));
            if (name != combatClip)
            {
                System.Array.Copy(combatPose, combatPrevious, combatPose.Length);
                combatHipPrevious = combatClip == null ? combatPositions[System.Array.IndexOf(combatBones, hips)] : combatHipPose;
                combatChanged = Time.time; combatClip = name;
            }
            CombatClipTime = seconds;
            Vector3 hipPosition = hips.localPosition;
            // Cache world deltas before restoring the procedural pose, so mirrored attacks use the opposite arm's bind frame.
            for (int i = 0; i < combatBones.Length; i++)
            {
                var bone = combatBones[i];
                if (!mirror) combatPose[i] = Quaternion.Inverse(transform.rotation) * bone.rotation;
                else
                {
                    string other = SwingClips.Opposite(bone.name);
                    if (bones.TryGetValue(other, out var source) && bindRest.TryGetValue(other, out var sourceBind) && bindRest.TryGetValue(bone.name, out var targetBind))
                    {
                        var turn = Quaternion.Inverse(transform.rotation) * source.rotation * Quaternion.Inverse(sourceBind);
                        combatPose[i] = new Quaternion(turn.x, -turn.y, -turn.z, turn.w) * targetBind;
                    }
                    else combatPose[i] = Quaternion.Inverse(transform.rotation) * bone.rotation;
                }
            }
            if (mirror && restPositions.TryGetValue("Hips", out var hipRest)) hipPosition.x = hipRest.x * 2 - hipPosition.x;
            for (int i = 0; i < combatBones.Length; i++)
            { combatBones[i].localRotation = combatBefore[i]; combatBones[i].localPosition = combatPositions[i]; }
            float blend = Mathf.SmoothStep(0, 1, (Time.time - combatChanged) / (attacking || name == "Throw_Release" ? .12f : .22f));
            combatHipPose = Vector3.Lerp(combatHipPrevious, hipPosition, blend);
            for (int i = 0; i < combatBones.Length; i++)
            {
                var bone = combatBones[i]; string b = bone.name;
                if (bone == combatRig) continue;
                bool lower = b == "Hips" || b.StartsWith("UpperLeg") || b.StartsWith("LowerLeg") || b.StartsWith("Foot") || b.StartsWith("Toes");
                float weight = lower ? combatLegWeight : combatWeight;
                if (carryingSpear && (b == "Spine" || b == "Chest")) weight *= Mathf.Lerp(1, .25f, Mathf.Clamp01(motor.Speed / .7f));
                int side = b.EndsWith(".L") ? 0 : b.EndsWith(".R") ? 1 : -1;
                if (!lower && side >= 0 && !health.Functional(Arm(side))) weight = 0;
                if (!lower && side == HoldingHand && (b.StartsWith("Fingers") || b.StartsWith("Thumb"))) weight *= 1 - lumpGrip;
                if (!lower && side == 1 - HoldingHand && name == "Eat_Food") weight *= 1 - Mathf.Clamp01(motor.Speed / .7f); // the free arm keeps the gait
                // The clips stand upright: a crouch keeps its own folded back unless a blow, a draw, a throw or a bite needs the torso.
                if (!attacking && !BowPose && (b == "Spine" || b == "Chest" || b == "Neck" || b == "Head")) weight *= 1 - crouch * (1 - handBlend);
                var target = Quaternion.Slerp(combatPrevious[i], combatPose[i], blend);
                combatPose[i] = target; // The next transition starts from the pose actually displayed.
                bone.rotation = Quaternion.Slerp(bone.rotation, transform.rotation * target, weight);
                if (bone == hips) bone.localPosition = Vector3.Lerp(bone.localPosition, combatHipPose, weight);
            }
            if (attacking || BowPose || throwAim > 0)
                if (bones.TryGetValue("Spine", out var spine)) spine.rotation = Quaternion.AngleAxis(Mathf.Clamp(AimPitch, -35, 55) * .65f * combatWeight * (attacking || BowPose ? 1 : throwAim), motor.transform.right) * spine.rotation;
            return true;
        }

        // ponytail: corrects the pose at runtime because the clips were keyed on an older, swayed-back rig with the feet well
        // ahead of the hips. Re-keying Primal_CombatAnims.blend on the current bodies would make this (and its knobs) go.
        [Range(0, 10)] public float combatForwardLean = 4;
        [Range(0, .12f)] public float relaxedHipShift = .09f, readyHipShift = .035f; // metres on the male Avg body

        void StandUpright(float shift)
        {
            var ankles = new Vector3[2]; var soles = new Quaternion[2]; var knees = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R";
                if (!bones.TryGetValue("UpperLeg" + side, out var thigh) || !bones.TryGetValue("LowerLeg" + side, out var shin) || !bones.TryGetValue("Foot" + side, out var foot)) return;
                ankles[i] = foot.position; soles[i] = foot.rotation;
                knees[i] = shin.position - (thigh.position + foot.position) * .5f;
            }
            hips.position += motor.transform.forward * (shift * restHipHeight / .87f);
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R";
                Solve("UpperLeg" + side, "LowerLeg" + side, "Foot" + side, ankles[i], knees[i].normalized);
                bones["Foot" + side].rotation = soles[i];
            }
            var lean = Quaternion.AngleAxis(combatForwardLean, motor.transform.right);
            if (bones.TryGetValue("Spine", out var spine)) spine.rotation = lean * spine.rotation;
            if (bones.TryGetValue("Neck", out var neck)) neck.rotation = Quaternion.Inverse(lean) * neck.rotation; // eyes stay level
        }

        bool HoldCombatWeapon(Transform hand, int side)
        {
            if (combatClips.Count == 0 || WeaponMove.For(Held) == null && Held != ItemId.Shears) return false;
            Quaternion turn = side == 1 ? new Quaternion(.0922f, -.0582f, .6678f, .7363f) : new Quaternion(.6678f, .7363f, .0922f, -.0582f);
            // The horizontal club swing leads with its broad side; turn the spiked club's teeth into that arc.
            if (Held == ItemId.SpikedClub) turn *= Quaternion.AngleAxis(side == 1 ? -90 : 90, Vector3.up);
            // The shears' mesh runs along -Z (made in the sheep file, not the weapon pack): stand it on +Y, then lay its two arms
            // across the fist, palm to fingers, so squeezing it closes the blades.
            if (Held == ItemId.Shears) turn *= Quaternion.AngleAxis(side == 1 ? 90 : -90, Vector3.up) * Quaternion.AngleAxis(90, Vector3.right);
            heldModel.transform.SetPositionAndRotation(CombatGripPoint(hand, side), hand.rotation * turn.normalized);
            return true;
        }

        // The slingshot's second UV set (Modeling/Gear/Weapons/Slingshot_PS1.blend, layer "Draw") says how far each vertex follows the
        // pouch: 0 at the fork, 1 at the pouch. The draw hand takes the pouch at the end of the nocking clip.
        static readonly Vector3 pouchRest = new Vector3(-.062f, .082f, 0);
        Mesh bandMesh; Vector3[] bandRest, bandPosed; Vector2[] bandFollow; Vector3 bandPull;

        void StretchBands(bool drawn, Vector3 fingers)
        {
            if (Held != ItemId.Slingshot || !heldModel || shownHeld != Held) { bandPull = Vector3.zero; return; }
            var mesh = heldModel.GetComponent<MeshFilter>().sharedMesh;
            if (mesh != bandMesh) { bandMesh = mesh; bandRest = mesh.vertices; bandPosed = mesh.vertices; bandFollow = mesh.uv2; bandPull = Vector3.zero; }
            var pull = drawn ? (heldModel.transform.InverseTransformPoint(fingers) - pouchRest) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.22f, .3f, BowDraw))
                : Vector3.MoveTowards(bandPull, Vector3.zero, Time.deltaTime * 14); // let go: it snaps back within a few frames
            if (pull == bandPull || bandFollow.Length != bandRest.Length) return;
            bandPull = pull;
            for (int i = 0; i < bandRest.Length; i++) bandPosed[i] = bandRest[i] + pull * bandFollow[i].x;
            mesh.vertices = bandPosed; mesh.RecalculateBounds();
        }

        Vector3 CombatGripPoint(Transform hand, int side)
        {
            if (!bones.TryGetValue("Fingers" + HandPose.Side(side), out var knuckles)) return hand.position;
            return hand.TransformPoint(HandPose.Grip(knuckles.localPosition.y));
        }
    }
}

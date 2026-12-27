using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public sealed partial class CharacterPresentation : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by)
        {
            lastRoot += by; gatherPoint += by; timberPose.position += by; timberLiftStart.position += by; sleepLastRoot += by; pendingPoint += by;
            for (int i = 0; i < 2; i++) { footGoals[i] += by; handGoals[i] += by; hopGoals[i] += by; draggedFeet[i] += by; }
            foreach (var c in feet) { c.position += by; c.start += by; c.end += by; }
            foreach (var c in hands) { c.position += by; c.start += by; c.end += by; }
            for (int i = 0; i < lastSamples.Length; i++) lastSamples[i] += by; // the weapon's sweep
            foreach (var bone in ragdoll) { bone.position += by; bone.centre += by; }
        }

        public PlayerMotor motor;
        public Material ownedMaterial;
        public CharacterKind kind;
        public CharacterAppearance look;
        Outfit worn;
        /// <summary>The clothes showing on this body.</summary>
        public Outfit Worn { get => worn; set { worn = value; CharacterOutfit.Show(body, ownedMaterial, kind, look, value, originalRig ? this : null); CutClothes(); if (headHidden) HideHead(true); } }
        bool headHidden;
        /// <summary>The player's own first-person view: head, hair and headgear are not drawn, but still cast their shadow.</summary>
        public void HideHead(bool hide)
        {
            headHidden = hide;
            if (ownedMaterial) ownedMaterial.SetFloat("_HideHead", hide ? 1 : 0);
            CharacterOutfit.HideHead(GetComponentInChildren<SkinnedMeshRenderer>(), hide);
        }
        public bool HeadHidden => headHidden;
        /// <summary>Where the eyes are in the pose just shown, level with the world.</summary>
        public Vector3 Eyes(Quaternion heading) => bones.TryGetValue("Head", out var head) ? head.position + heading * new Vector3(0, .1f, .1f) * motor.BodySize : motor.transform.position + Vector3.up * motor.CameraHeight;
        [Header("Ground contact and balance")]
        [Range(0,1)] public float groundContactWeight=1;
        [Min(.05f)] public float stepDistance=.28f, stepDuration=.32f, footClearance=.12f;
        [Min(.01f)] public float balanceResponse=.10f, dragResponse=.18f;
        [Range(0,20)] public float maximumBodyLean=11;
        readonly Dictionary<string,Transform> bones=new Dictionary<string,Transform>();
        readonly Dictionary<string,Quaternion> rest=new Dictionary<string,Quaternion>();
        readonly Dictionary<string,Vector3> restPositions=new Dictionary<string,Vector3>();
        readonly Vector3[] footRest=new Vector3[2], handAxes=new Vector3[2], palmNormals=new Vector3[2];
        readonly float[] handLengths={.08f,.08f};
        readonly Vector3[] shinRest=new Vector3[2];
        readonly Quaternion[] footRotations=new Quaternion[2];
        readonly Contact[] feet={new Contact(),new Contact()}, hands={new Contact(),new Contact()};
        readonly Vector3[] draggedFeet=new Vector3[2], dragVelocity=new Vector3[2];
        readonly Vector3[] footGoals=new Vector3[2], handGoals=new Vector3[2];
        readonly Vector3[] handNormals={Vector3.up,Vector3.up};
        AnatomicalHealth health;
        Animation animationPlayer;
        Transform hips;
        float crawl,hop,dead,crouch,air,landing,previousVertical,turnLean,lastYaw;
        // run: 0 at walk speed, 1 at sprint. airPose: jump/fall pose weight. rise: +1 takeoff .. 0 apex .. -1 falling.
        float run,airPose,rise,tuck,bounce,airTime,windup,legLength=.76f,restHipHeight;
        bool wasGrounded,initializedContacts;
        int lastStep=1;
        Vector3 lastRoot, balance, balanceVelocity;
        float lastContactTime;
        // Gait clock for the arms: 0 = left foot lifts, .5 = right foot lifts. Driven by real footfalls so arms never wait on a step.
        float gaitPhase,stepInterval=.3f,lastStepStart=-10,hopSquash;
        readonly Vector3[] hopGoals=new Vector3[2];
        public float MaxHandTwist;
        float weaponBodyDrive,weaponBodyPitch;
        // degrees a held item may turn the hand off its natural pose: wrist bend, and roll shared by forearm and wrist (tuned by eye)
        const float WristBend=55,WristRoll=95,WristSpeed=900; // speed: degrees/second, fast enough for a swing, too slow to pop
        readonly float[] wristRoll=new float[2];readonly Quaternion[] wristBend={Quaternion.identity,Quaternion.identity};
        /// <summary>The bow's draw while aiming, 0..1; -1 when not aiming. Set by the owner each frame (and from the network).</summary>
        public float BowDraw=-1;
        float bowBlend;GameObject nocked;
        /// <summary>A bow or slingshot: in the left hand, drawn with the right.</summary>
        bool HoldsDrawn=>Items.Ammo(Held)!=ItemId.None;
        bool BowPose=>BowDraw>=0&&HoldsDrawn&&health.Functional(BodyPart.LeftArm)&&health.Functional(BodyPart.RightArm);
        /// <summary>The hand an item shows in: a bow or slingshot sits in the left, everything else in the lead hand.</summary>
        int HoldingHand=>HoldsDrawn&&health.Functional(BodyPart.LeftArm)?0:LeadHand;
        Vector3 BowAim(Vector3 forward,Vector3 right)=>Quaternion.AngleAxis(Mathf.Clamp(AimPitch,-60,70),right)*forward;
        uint lastTeleport;
        public Vector3 FootGoal(int side)=>footGoals[side];
        public Vector3 HandGoal(int side)=>handGoals[side];
        public bool HandPlanted(int side)=>hands[side].initialized&&!hands[side].swinging;
        public bool FootPlanted(int side)=>feet[side].initialized&&!feet[side].swinging;
        public Vector3 PalmNormal(int side)=>bones.TryGetValue(side==0?"Hand.L":"Hand.R",out var hand)?hand.rotation*palmNormals[side]:Vector3.zero;
        public Vector3 HandLongAxis(int side)=>bones.TryGetValue(side==0?"Hand.L":"Hand.R",out var hand)?hand.rotation*handAxes[side]:Vector3.zero;
        sealed class Contact
        {
            public Vector3 position,normal=Vector3.up,start,end,endNormal,localAnchor;
            public Transform surface,endSurface;
            public float progress,duration,lift,kick;
            public bool initialized,swinging,recoveryStarted;
        }
        float gatherWeight,lastGather=-10;Vector3 gatherPoint;
        public bool Gathering => Time.time - lastGather < .15f;
        public Vector3 GatherPoint => gatherPoint;
        public bool PickingUp { get; private set; }
        public const float PickupContact = .45f;
        public float PickupMotion { get; private set; } = -1;
        GameObject pickupCarry; int pickupHand;
        TimberPiece reachingTimber;
        TimberData pickupTimber;
        Pose timberPose, timberLiftStart;
        float timberLift, timberGripWeight;
        Vector3 pickupOffset; Quaternion pickupRotation;
        float pickupStarted;
        /// <summary>Call every frame hands are working something at <paramref name="point"/>: stoop and pick at it with both hands.</summary>
        public void Gather(Vector3 point, bool pickup = false)
        {
            if (pickup && (!Gathering || !PickingUp || (point-gatherPoint).sqrMagnitude > .01f)) pickupStarted=Time.time;
            PickingUp=pickup; gatherPoint=point; lastGather=Time.time;
            PickupMotion = -1;
        }
        public void GatherPickup(Vector3 point, float progress, TimberPiece timber = null)
        {
            PickingUp = true; gatherPoint = point;
            if (timber && !pickupCarry && reachingTimber != timber && timber.Collectable(out var item, out _, out _) && item == ItemId.Log)
            {
                reachingTimber = timber;
                pickupTimber = timber.Data;
            }
            if (progress <= PickupContact) Gather(point, true);
            else lastGather = -10; // The original gather pose releases naturally as the character stands up.
            PickupMotion = Mathf.Clamp01(progress);
        }

        /// <summary>Copy only the visible object, never its physics or gameplay scripts, into the collecting hand.</summary>
        public void ShowPickup(GameObject visual)
        {
            ClearPickup();
            pickupHand = health.Functional(Arm(LeadHand)) ? LeadHand : 1 - LeadHand;
            if (!visual || !bones.TryGetValue(pickupHand == 0 ? "Hand.L" : "Hand.R", out var hand)) return;
            pickupCarry = new GameObject("Carried pickup"); pickupCarry.transform.SetParent(transform, false);
            var timber = visual.GetComponent<TimberPiece>();
            pickupTimber = timber && timber.Collectable(out var resource, out _, out _) && resource == ItemId.Log ? timber.Data : null;
            if (pickupTimber != null) timberLiftStart = GroundTimberPose(timber.transform, pickupTimber);
            pickupCarry.transform.SetPositionAndRotation(visual.transform.position, visual.transform.rotation);
            foreach (var filter in visual.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>(); if (!renderer || !filter.sharedMesh) continue;
                var copy = new GameObject("Pickup surface", typeof(MeshFilter), typeof(MeshRenderer));
                copy.transform.SetParent(pickupCarry.transform, false);
                copy.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
                var scale = filter.transform.lossyScale; var parentScale = pickupCarry.transform.lossyScale;
                copy.transform.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
                copy.GetComponent<MeshFilter>().sharedMesh = Instantiate(filter.sharedMesh);
                copy.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            var surfaces = pickupCarry.GetComponentsInChildren<Renderer>();
            var bounds = surfaces.Length > 0 ? surfaces[0].bounds : new Bounds(visual.transform.position, Vector3.zero);
            foreach (var surface in surfaces) bounds.Encapsulate(surface.bounds);
            pickupOffset = Quaternion.Inverse(hand.rotation) * (pickupCarry.transform.position - bounds.center);
            pickupRotation = Quaternion.Inverse(hand.rotation) * pickupCarry.transform.rotation;
            if (pickupTimber == null)
            {
                var filter = visual.GetComponentInChildren<MeshFilter>();
                if (filter && filter.sharedMesh)
                {
                    var size = filter.sharedMesh.bounds.size;
                    int axis = size.y > size.x && size.y > size.z ? 1 : size.x > size.z ? 0 : 2;
                    if (size[axis] > .3f)
                    {
                        var direction = Vector3.zero; direction[axis] = 1;
                        var rotation = Quaternion.FromToRotation(filter.transform.TransformDirection(direction), motor.transform.right) * pickupCarry.transform.rotation;
                        pickupRotation = Quaternion.Inverse(hand.rotation) * rotation;
                        pickupOffset = rotation * Quaternion.Inverse(pickupCarry.transform.rotation) * (pickupCarry.transform.position - bounds.center);
                        pickupOffset = Quaternion.Inverse(hand.rotation) * pickupOffset;
                    }
                }
            }
        }

        public void ClearPickup()
        {
            if (pickupCarry)
            {
                foreach (var f in pickupCarry.GetComponentsInChildren<MeshFilter>()) Destroy(f.sharedMesh);
                Destroy(pickupCarry); pickupCarry = null;
            }
            reachingTimber = null;
            pickupTimber = null;
        }

        public void EndPickup() { ClearPickup(); lastGather = -10; PickupMotion = -1; PickingUp = false; }

        void ShowCarriedPickup()
        {
            if (pickupCarry && bones.TryGetValue(pickupHand == 0 ? "Hand.L" : "Hand.R", out var hand))
            {
                if (pickupTimber != null)
                {
                    pickupCarry.transform.SetPositionAndRotation(
                        timberPose.position - timberPose.rotation * Vector3.up * TimberMidpoint(pickupTimber), timberPose.rotation);
                }
                else pickupCarry.transform.SetPositionAndRotation(GripPoint(hand, pickupHand) + hand.rotation * pickupOffset, hand.rotation * pickupRotation);
            }
        }
        /// <summary>Item shown in the lead fist; None for bare hands.</summary>
        public ItemId Held
        {
            get=>inventory && inventory.CarryingLog ? ItemId.Log : inventory && inventory.CarryingCarcass ? ItemId.Carcass : held;
            // a swing belongs to the item it started with, or the next weapon would finish it
            set{if(held!=value&&swingSide==LeadHand){swingMove=null;swingWeight=0;}held=value;}
        }
        Inventory inventory;
        TimberData remoteTimber = TimberData.Standard, shownTimber;
        string remoteTimberJson;
        public TimberData CarriedLogData => inventory && inventory.CarryingLog ? inventory.CarriedTimber : Hauled ? shoulder : remoteTimber;
        /// <summary>A carcass rides the shoulder in the same two-armed hold as a log of this girth.</summary>
        static readonly TimberData shoulder = new TimberData { r0 = .15f, r1 = .15f, height = 1.2f, y1 = 1.2f };
        internal MushroomStrain HeldMushroom { get; set; }
        int shownMushroomPalette = -1;
        FoodData heldFood; string remoteFoodJson; string shownFood;
        public FoodData HeldFood
        {
            get => inventory && inventory.CarryingCarcass ? inventory.Carcass : FoodData.Has(heldFood) && Inventory.HasData(Held) ? heldFood : null;
            set => heldFood = value;
        }
        public void SetRemoteFood(string json)
        {
            if (remoteFoodJson == json) return;
            remoteFoodJson = json;
            heldFood = string.IsNullOrEmpty(json) ? null : FoodData.Checked(JsonUtility.FromJson<FoodData>(json));
        }
        bool Hauled => Held == ItemId.Carcass && HeldFood != null && HeldFood.Config.hauled;
        bool CarryTimberPose => Held == ItemId.Log || Hauled || pickupTimber != null;
        string FoodKey()
        {
            var d = HeldFood; if (d == null || d.Config == null) return null;
            float look = 0; foreach (var s in d.cooking) look += CookState.Mean(s.brown) + CookState.Mean(s.burn) * 7;
            return d.species + d.limb + d.body + d.look + d.worn + d.owner + d.cut + d.skinned + d.removed + d.fraction.ToString("F2") + (int)(look * 6);
        }
        TimberData PoseTimber => pickupTimber ?? CarriedLogData;
        public void SetRemoteTimber(string json)
        {
            if (remoteTimberJson == json) return;
            remoteTimberJson = json;
            remoteTimber = TimberData.Checked(string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<TimberData>(json));
        }
        static float TimberMidpoint(TimberData data) => (data.y0 + data.y1) * .5f * data.scale;
        static Pose GroundTimberPose(Transform log, TimberData data) =>
            new Pose(log.position + log.up * TimberMidpoint(data), log.rotation);

        Pose ShoulderTimberPose(Vector3 forward, TimberData data)
        {
            var right = Vector3.Cross(Vector3.up, forward);
            float radius = data.Diameter * .5f;
            var shoulder = (bones.TryGetValue("UpperArm.L", out var left) && bones.TryGetValue("UpperArm.R", out var rear))
                ? (left.position + rear.position) * .5f : motor.transform.position + Vector3.up * 1.4f;
            var center = shoulder + right * (.16f + radius) + Vector3.up * (.02f + radius * .78f) + forward * .08f;
            return new Pose(center, Quaternion.LookRotation(right, forward - Vector3.up * .12f));
        }
        public Vector3 LogCentre(Vector3 forward) => ShoulderTimberPose(forward, CarriedLogData).position;

        void PoseTimberCarry(Vector3 forward)
        {
            timberLift = pickupTimber == null ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(PickupContact, 1, PickupMotion));
            timberGripWeight = pickupTimber == null ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, PickupContact, PickupMotion));
            timberPose = ShoulderTimberPose(forward, PoseTimber);
            if (pickupTimber == null) return;
            if (!pickupCarry && reachingTimber) timberLiftStart = GroundTimberPose(reachingTimber.transform, pickupTimber);
            var center = Vector3.Lerp(timberLiftStart.position, timberPose.position, timberLift)
                + forward * (Mathf.Sin(timberLift * Mathf.PI) * .18f);
            var rotation = Quaternion.Slerp(timberLiftStart.rotation, timberPose.rotation, timberLift);
            // Steer the length separately from the bark's roll so a log on its side doesn't swing an end through the ground.
            var start = timberLiftStart.rotation * Vector3.up;
            var heading = Vector3.ProjectOnPlane(start, Vector3.up);
            if (heading.sqrMagnitude > .01f)
            {
                float yaw = Vector3.SignedAngle(heading, forward, Vector3.up);
                float pitch = Mathf.Lerp(Vector3.Angle(start, Vector3.up) - 90, Mathf.Atan(.12f) * Mathf.Rad2Deg, timberLift);
                heading = Quaternion.AngleAxis(yaw * timberLift, Vector3.up) * heading.normalized;
                var axis = Quaternion.AngleAxis(pitch, Vector3.Cross(Vector3.up, heading)) * heading;
                rotation = Quaternion.FromToRotation(rotation * Vector3.up, axis) * rotation;
            }
            timberPose = new Pose(center, rotation);
        }

        void TimberGrip(bool supporting, out Vector3 contact, out Vector3 palm)
        {
            var log = PoseTimber;
            var axis = timberPose.rotation * Vector3.up;
            float halfLength = log.Length * .5f;
            float spacing = Mathf.Min(.22f, halfLength * .45f);
            float offset = spacing * (supporting ? .8f : 1.5f);
            // The near arm cups the outside. The other arm reaches ahead to brace the inner face.
            var radial = timberPose.rotation * new Vector3(-1, 0, supporting ? .85f : -.85f);
            if (pickupTimber != null)
            {
                var startAxis = timberLiftStart.rotation * Vector3.up;
                float reach = Vector3.Dot(gatherPoint - timberLiftStart.position, startAxis);
                offset = Mathf.Lerp(Mathf.Clamp(reach + (supporting ? -spacing : spacing), -halfLength * .9f, halfLength * .9f), offset, timberLift);
                var towardPlayer = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(motor.transform.position - gatherPoint, Vector3.up), startAxis).normalized;
                var groundRadial = Vector3.ProjectOnPlane(towardPlayer + Vector3.up * (supporting ? .7f : 1.8f), startAxis).normalized;
                groundRadial = timberPose.rotation * Quaternion.Inverse(timberLiftStart.rotation) * groundRadial;
                radial = Vector3.Slerp(groundRadial, radial.normalized, timberLift);
            }
            radial = radial.normalized;
            float y = (TimberMidpoint(log) + offset) / log.scale;
            float radius = TrunkShape.Radius(log.r0, log.r1, log.height, y) * log.scale;
            contact = timberPose.position + axis * offset + radial * (radius + .015f);
            palm = -radial;
        }
        ItemId held;
        Vector3? carryMiddle;
        ItemId shownHeld;int heldHand=1;GameObject heldModel;Vector3 heldGrip;Quaternion heldAlign;float heldPalm,heldAlong,heldCurl;
        readonly float[] curl=new float[2];SkinnedMeshRenderer[] skins;
        /// <summary>How closed hand 0 = left, 1 = right is: 0 flat .. 1 fist.</summary>
        public float Curl(int side)=>curl[side];
        public void Initialize(PlayerMotor owner)
        {
            motor=owner;inventory=owner.GetComponent<Inventory>();health=owner.GetComponent<AnatomicalHealth>();animationPlayer=GetComponentInChildren<Animation>();
            if(animationPlayer && animationPlayer.enabled)
            {
                AnimationState idle=null;foreach(AnimationState state in animationPlayer)if(state.name.Contains("Idle")&&(idle==null||state.name.Length<idle.name.Length))idle=state;
                if(idle!=null){animationPlayer.Play(idle.name);animationPlayer.Sample();}animationPlayer.Stop();
            }
            foreach(var t in GetComponentsInChildren<Transform>()){bones[t.name]=t;rest[t.name]=t.localRotation;restPositions[t.name]=t.localPosition;}
            bones.TryGetValue("Hips",out hips);
            if(hips)restHipHeight=hips.position.y-motor.transform.position.y;
            for(int i=0;i<2;i++)if(bones.TryGetValue(i==0?"Foot.L":"Foot.R",out var foot))
            {footRest[i]=motor.transform.InverseTransformPoint(foot.position);footRotations[i]=Quaternion.Inverse(motor.transform.rotation)*foot.rotation;if(bones.TryGetValue(i==0?"LowerLeg.L":"LowerLeg.R",out var shin))shinRest[i]=motor.transform.InverseTransformDirection(foot.position-shin.position).normalized;}
            if(bones.TryGetValue("UpperLeg.L",out var thigh)&&bones.TryGetValue("LowerLeg.L",out var knee)&&bones.TryGetValue("Foot.L",out var ankle))legLength=Vector3.Distance(thigh.position,knee.position)+Vector3.Distance(knee.position,ankle.position);
            MeasureHands();MeasureBind();skins=GetComponentsInChildren<SkinnedMeshRenderer>();InitInjuries();
            AddHitbox("Head",BodyPart.Head,.15f,.26f);AddHitbox("Chest",BodyPart.Torso,.23f,.48f);
            AddHitbox("UpperArm.L",BodyPart.LeftArm,.1f,.28f,"LowerArm.L");AddHitbox("UpperArm.R",BodyPart.RightArm,.1f,.28f,"LowerArm.R");
            AddHitbox("UpperLeg.L",BodyPart.LeftLeg,.13f,.4f,"LowerLeg.L");AddHitbox("UpperLeg.R",BodyPart.RightLeg,.13f,.4f,"LowerLeg.R");
            PrepareRagdoll();
        }
        Dictionary<string, Quaternion> handBinds;
        void MeasureHands()
        {
            var own = GetComponentInChildren<SkinnedMeshRenderer>(); handBinds = own ? HandPose.Binds(own) : new Dictionary<string, Quaternion>();
            if (handBinds.Count > 0)
            {
                // real fingers: every hand bone runs along y, its palm toward z
                for (int side = 0; side < 2; side++)
                {
                    var knuckles = bones["Fingers" + HandPose.Side(side)];
                    handAxes[side] = Vector3.up; palmNormals[side] = Vector3.forward; handLengths[side] = knuckles.localPosition.magnitude * knuckles.parent.lossyScale.x * 1.08f;
                }
                return;
            }
            // The mitten rigs have no finger bones. Recover finger and thumb directions from their weighted vertices.
            for(int side=0;side<2;side++)
            {
                if(!bones.TryGetValue(side==0?"Hand.L":"Hand.R",out var hand))continue;
                var points=new List<Vector3>();Vector3 sum=Vector3.zero;
                Vector3 medial=Vector3.zero; // from the wrist toward the body's midline
                foreach(var renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    int index=System.Array.IndexOf(renderer.bones,hand);if(index<0||renderer.sharedMesh.blendShapeCount==0)continue; // clothes are not hands
                    // Measured in the bind pose, in metres along the hand bone's own axes, so the pose the body is in cannot sway it.
                    var mesh=renderer.sharedMesh;var vertices=mesh.vertices;var weights=mesh.boneWeights;var binds=mesh.bindposes;
                    var toHand=binds[index];float scale=hand.lossyScale.x;
                    int pelvis=System.Array.IndexOf(renderer.bones,hips);if(pelvis>=0)medial=toHand.MultiplyPoint3x4(binds[pelvis].inverse.MultiplyPoint3x4(Vector3.zero));
                    for(int j=0;j<vertices.Length;j++)
                    {
                        var w=weights[j];float weight=(w.boneIndex0==index?w.weight0:0)+(w.boneIndex1==index?w.weight1:0)+(w.boneIndex2==index?w.weight2:0)+(w.boneIndex3==index?w.weight3:0);
                        if(weight<.6f)continue;var point=toHand.MultiplyPoint3x4(vertices[j])*scale;points.Add(point);sum+=point;
                    }
                }
                if(points.Count==0)continue;
                Vector3 longitudinal=(sum/points.Count).normalized;
                float length=0;foreach(var point in points)length=Mathf.Max(length,Vector3.Dot(point,longitudinal));
                Vector3 thumb=Vector3.zero;float radius=0;
                foreach(var point in points)
                {
                    float along=Vector3.Dot(point,longitudinal);if(along<length*.12f||along>length*.8f)continue;
                    Vector3 radial=Vector3.ProjectOnPlane(point,longitudinal);
                    if(radial.sqrMagnitude>radius){radius=radial.sqrMagnitude;thumb=radial.normalized;}
                }
                handAxes[side]=longitudinal;handLengths[side]=length;
                // The mitten is flat: its thinnest cross-section axis beyond the thumb is the palm normal,
                // facing the body's midline. (Perpendicular-to-thumb was ~50 degrees off; the fingertips barely lean.)
                Vector3 e1=Vector3.ProjectOnPlane(thumb.sqrMagnitude>.1f?thumb:Vector3.Cross(longitudinal,Vector3.up),longitudinal).normalized,e2=Vector3.Cross(longitudinal,e1);
                float a=0,b=0,c=0;Vector3 centre=Vector3.zero;int n=0;
                foreach(var point in points)if(Vector3.Dot(point,longitudinal)>length*.55f){centre+=Vector3.ProjectOnPlane(point,longitudinal);n++;}
                if(n>0)centre/=n;
                foreach(var point in points)
                {
                    if(Vector3.Dot(point,longitudinal)<=length*.55f)continue;
                    Vector3 r=Vector3.ProjectOnPlane(point,longitudinal)-centre;float x=Vector3.Dot(r,e1),y=Vector3.Dot(r,e2);a+=x*x;b+=x*y;c+=y*y;
                }
                float major=.5f*Mathf.Atan2(2*b,a-c);
                Vector3 palm=-Mathf.Sin(major)*e1+Mathf.Cos(major)*e2;
                // Toward the pelvis is ambiguous in a T pose; thumb/finger handedness identifies the palm surface.
                Vector3 inward=thumb.sqrMagnitude>.1f?Vector3.Cross(longitudinal,thumb)*(side==1?1:-1):medial;
                palmNormals[side]=(Vector3.Dot(palm,inward)<0?-palm:palm).normalized;
                if(palmNormals[side].sqrMagnitude<.1f) Debug.LogWarning("[Primal] Hand anatomy could not be measured: "+hand.name,this);
            }
        }
        void AddHitbox(string bone,BodyPart part,float radius,float length,string second=null)
        {
            if(!bones.TryGetValue(bone,out var anchor)){Debug.LogWarning("[Primal] Missing hitbox bone "+bone,this);return;}
            var go=new GameObject(part+" Hitbox");go.layer=2;go.transform.SetParent(anchor,false);
            var scale=anchor.lossyScale;go.transform.localScale=new Vector3(1/scale.x,1/scale.y,1/scale.z);
            string next=bone.StartsWith("UpperArm")?bone.Replace("UpperArm","LowerArm"):bone.StartsWith("LowerArm")?bone.Replace("LowerArm","Hand"):bone.StartsWith("UpperLeg")?bone.Replace("UpperLeg","LowerLeg"):bone.StartsWith("LowerLeg")?bone.Replace("LowerLeg","Foot"):bone=="Chest"?"Neck":null;
            Vector3 start=part==BodyPart.Torso&&hips?hips.position:anchor.position;
            Vector3 segment=next!=null&&bones.TryGetValue(next,out var end)?end.position-start:Vector3.up*length;
            go.transform.position=start+segment*.5f;go.transform.rotation=Quaternion.FromToRotation(Vector3.up,segment);
            var collider=go.AddComponent<CapsuleCollider>();collider.isTrigger=false;collider.radius=radius;collider.height=Mathf.Max(radius*2,segment.magnitude);collider.direction=1;
            var controller=motor.GetComponent<CharacterController>();if(controller)Physics.IgnoreCollision(collider,controller);
            var rb=go.AddComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
            var hitbox=go.AddComponent<BodyPartHitbox>();hitbox.owner=health;hitbox.part=part;hitboxes.Add(collider);
            if(second!=null)AddHitbox(second,part,radius*.85f,length*.85f);
        }
        Vector3 Probe(Vector3 desired,float clearance,out Vector3 normal,out Transform surface)
        {
            float top=Mathf.Max(motor.transform.position.y+.95f,desired.y+.65f);
            var origin=new Vector3(desired.x,top,desired.z);
            if(Physics.Raycast(origin,Vector3.down,out var hit,3,motor.environmentMask,QueryTriggerInteraction.Ignore))
            {normal=hit.normal;surface=hit.transform;desired.y=Mathf.Lerp(desired.y,hit.point.y+clearance,groundContactWeight);return desired;}
            normal=Vector3.up;surface=null;return desired;
        }
        void Plant(Contact contact,Vector3 point,Vector3 normal,Transform surface)
        {
            contact.position=point;contact.normal=normal;contact.surface=surface;contact.localAnchor=surface?surface.InverseTransformPoint(point):point;
            contact.initialized=true;contact.swinging=false;
        }
        void BeginStep(Contact c,Vector3 desired,float clearance,float duration,float lift)
        {
            c.start=c.position;c.end=Probe(desired,clearance,out c.endNormal,out c.endSurface);c.progress=0;c.duration=Mathf.Max(.1f,duration);c.swinging=true;
            Vector3 middle=Probe((c.start+c.end)*.5f,clearance,out _,out _);
            c.lift=Mathf.Max(lift,middle.y-Mathf.Lerp(c.start.y,c.end.y,.5f)+.05f);
        }
        void Advance(Contact c,float dt)
        {
            if(!c.initialized)return;
            if(!c.swinging){if(c.surface)c.position=c.surface.TransformPoint(c.localAnchor);return;}
            c.progress=Mathf.Min(1,c.progress+dt/c.duration);
            // Running swing: the foot rises early behind the body (heel kick), then the knee drives it forward to land.
            // The foot must travel forward with the body while it rises; delaying the forward motion swings a straight leg up behind.
            float t=Mathf.SmoothStep(0,1,Mathf.Pow(c.progress,1-.25f*c.kick)),arc=Mathf.Sin(Mathf.Pow(c.progress,1-.35f*c.kick)*Mathf.PI);
            c.position=Vector3.Lerp(c.start,c.end,t)+Vector3.up*(arc*c.lift);c.normal=Vector3.Slerp(c.normal,c.endNormal,t);
            if(c.progress>=1){Plant(c,c.end,c.endNormal,c.endSurface);if(c==feet[0]||c==feet[1])lastContactTime=Time.time;}
        }
        void ResetContacts()
        {
            for(int i=0;i<2;i++)
            {
                var point=Probe(motor.transform.TransformPoint(footRest[i] * motor.BodySize),(footRest[i].y * motor.BodySize),out var normal,out var surface);
                Plant(feet[i],point,normal,surface);draggedFeet[i]=point;dragVelocity[i]=Vector3.zero;hands[i].initialized=false;
            }
            initializedContacts=true;lastContactTime=Time.time;
        }
        internal void ResetEffectContacts() => initializedContacts = false;
        void LateUpdate()
        {
            if(!motor||!hips)return;float dt=Mathf.Min(Time.deltaTime,.05f);if(dt<=0)return;
            if(UpdateRagdoll())return; // dead: physics has the bones
            if(motor.Carried)return; // posed by the carrier, after their own pose (PoseCarried)
            var reaction = motor.Reaction;
            if (reaction && !reaction.BeginPose(this)) return;
            if(!carry)carry=motor.GetComponent<PlayerCarry>();
            if(animationPlayer)animationPlayer.Stop();
            foreach(var pair in bones){pair.Value.localRotation=rest[pair.Key];pair.Value.localPosition=restPositions[pair.Key];}
            if(!initializedContacts||lastTeleport!=motor.TeleportVersion||Vector3.Distance(lastRoot,motor.transform.position)>1.5f)ResetContacts();
            lastTeleport=motor.TeleportVersion;
            lastRoot=motor.transform.position;
            float oldCrawl=crawl;
            crawl=Mathf.MoveTowards(crawl,motor.Mode==LocomotionMode.Crawling||motor.Mode==LocomotionMode.Immobilized?1:0,dt*3);
            hop=Mathf.MoveTowards(hop,motor.Mode==LocomotionMode.Hopping?1:0,dt*4);
            dead=Mathf.MoveTowards(dead,health.IsDead?1:0,dt*1.5f);crouch=Mathf.MoveTowards(crouch,motor.Crouching?1:0,dt*7);
            air=Mathf.MoveTowards(air,motor.Grounded?0:1,dt*10);
            airPose=air*(1-hop)*(1-crawl)*(1-dead);
            windup=Mathf.Max(Mathf.SmoothStep(0,1,motor.JumpWindup),windup-dt*12);
            run=Mathf.MoveTowards(run,motor.Grounded?Mathf.InverseLerp(motor.walkSpeed*1.15f,motor.sprintSpeed*.85f,motor.Speed):run,dt*4);
            rise=Mathf.Clamp(motor.VerticalSpeed/Mathf.Max(.1f,Mathf.Sqrt(2*motor.jumpHeight*-motor.gravity)),-1,1);
            tuck=1-Mathf.Clamp01(Mathf.Max(rise*1.4f,-rise*1.3f));

            if(Mathf.Abs(oldCrawl-crawl)>.001f)for(int i=0;i<2;i++)feet[i].swinging=false;
            if(motor.Grounded&&!wasGrounded)
            {
                landing=Mathf.Clamp01(-previousVertical/8);
                // Contacts were left at the takeoff spot; touch down where the airborne feet actually are.
                if(hop<.05f&&crawl<.05f&&dead<.05f&&airTime>.15f)for(int i=0;i<2;i++){var p=Probe(footGoals[i],(footRest[i].y * motor.BodySize),out var n,out var s);Plant(feet[i],p,n,s);}
            }
            wasGrounded=motor.Grounded;previousVertical=motor.VerticalSpeed;airTime=motor.Grounded?0:airTime+dt;landing=Mathf.MoveTowards(landing,0,dt*3);
            int planted=(feet[0].swinging?0:1)+(feet[1].swinging?0:1);
            bounce=Mathf.Lerp(bounce,planted==0?.04f:-.05f,1-Mathf.Exp(-16*dt));
            Vector3 forward=motor.transform.forward,right=motor.transform.right;
            var horizontal=Vector3.ProjectOnPlane(motor.ActualVelocity,Vector3.up);
            float pace=Mathf.Clamp01(motor.Speed/motor.sprintSpeed),moving=Mathf.Clamp01(motor.Speed/.7f);
            for(int i=0;i<2;i++)
            {
                if(feet[i].swinging&&crawl<.05f&&hop<.05f&&dead<.05f&&motor.Grounded)
                {
                    float remaining=feet[i].duration*(1-feet[i].progress);
                    float injury=health.Severity(i==0?BodyPart.LeftLeg:BodyPart.RightLeg);
                    Vector3 end=motor.transform.TransformPoint(footRest[i] * motor.BodySize)+PredictDisplacement(horizontal,motor.DesiredVelocity,remaining)+motor.DesiredVelocity*(FootLead()*Mathf.Lerp(1,.65f,injury));
                    end=Probe(end,(footRest[i].y * motor.BodySize),out var n,out var s);
                    feet[i].end=Vector3.MoveTowards(feet[i].end,end,dt*6);feet[i].endNormal=n;feet[i].endSurface=s;
                }
                Advance(feet[i],dt);
            }
            if(crawl<.05f&&hop<.05f&&dead<.05f&&motor.Grounded)StandingContacts(horizontal,pace,dt);
            if(Time.time-lastStepStart<.8f||!motor.Grounded)gaitPhase=Mathf.Repeat(gaitPhase+dt/(2*stepInterval),1);
            hopSquash=Mathf.Lerp(hopSquash,motor.Grounded?1:0,1-Mathf.Exp(-14*dt));
            float leftInjury=health.Severity(BodyPart.LeftLeg),rightInjury=health.Severity(BodyPart.RightLeg);
            float leftLoad=feet[0].swinging||!health.Functional(BodyPart.LeftLeg)?0:1,rightLoad=feet[1].swinging||!health.Functional(BodyPart.RightLeg)?0:1;
            float soreLoad=leftLoad*leftInjury+rightLoad*rightInjury;
            float supportShift=(rightLoad-leftLoad)*.035f+(leftInjury-rightInjury)*.075f*moving;
            float armSupport=health.ArmEffectiveness(BodyPart.RightArm)-health.ArmEffectiveness(BodyPart.LeftArm);
            supportShift+=armSupport*.09f*crawl;
            float yaw=motor.transform.eulerAngles.y;float turn=Mathf.Clamp(Mathf.DeltaAngle(lastYaw,yaw)/dt,-220,220);lastYaw=yaw;
            turnLean=Mathf.Lerp(turnLean,-turn*.035f*moving,1-Mathf.Exp(-10*dt));
            if (reaction) turnLean -= turn * .0018f * reaction.Balance * moving;
            float upright=(1-crawl)*(1-dead),grounded=1-air;
            // Feet planted at the takeoff spot must not drag the pelvis down while airborne.
            Vector3 targetBalance=right*supportShift+Vector3.up*((-.10f*moving*(1-hop)-.055f*soreLoad*moving)*upright*grounded-.22f*landing*upright);
            float floorOffset=((feet[0].position.y-(footRest[0].y * motor.BodySize))+(feet[1].position.y-(footRest[1].y * motor.BodySize)))*.5f-motor.transform.position.y;
            targetBalance.y+=Mathf.Clamp(floorOffset,-.12f,.10f)*(1-hop)*upright*grounded;
            balance=Vector3.SmoothDamp(balance,targetBalance,ref balanceVelocity,balanceResponse,3,dt);
            // A punch is thrown from the floor up: hips and shoulders turn the punching side through, the weight drops
            // and shifts forward onto the front foot, the head stays on target. Wind-up (negative drive) draws it all back.
            SimulateSwing(dt,upright);
            weaponBodyDrive=Mathf.MoveTowards(weaponBodyDrive,swingMove!=null?swing.twist*swingWeight:0,dt*4);
            weaponBodyPitch=Mathf.MoveTowards(weaponBodyPitch,swingMove!=null?swing.pitch*swingWeight:0,dt*120);
            bowBlend=Mathf.MoveTowards(bowBlend,BowPose?upright:0,dt*6); // side-on to the target: the body turns right, the head stays on it
            float drive=weaponBodyDrive,strike=Mathf.Max(0,drive),punchTwist=0;
            if(swingMove!=null&&bones.TryGetValue(swingSide==0?"UpperArm.L":"UpperArm.R",out var punchShoulder))
                punchTwist=-Mathf.Sign(Vector3.Dot(punchShoulder.position-motor.transform.position,right))*drive;
            var carriedMove=WeaponMove.For(Held);
            bool thrustStance=carriedMove!=null&&carriedMove.style==BlowStyle.Point&&carriedMove.offHand>0;
            float stanceYaw=thrustStance?(LeadHand==1?35:-35)*upright:0;
            if(thrustStance)punchTwist*=.3f; // the rear driving shoulder stays behind the guiding shoulder
            TreatStance(dt);
            // Gathering stoops over the target: lower the lower it sits, sitting back to stay balanced over the feet.
            gatherWeight=Mathf.MoveTowards(gatherWeight,Gathering?1:0,dt*5);
            float liftStoop = pickupTimber != null && PickupMotion > PickupContact
                ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(PickupContact, 1, PickupMotion)) : gatherWeight;
            float gather=liftStoop*upright*(1-crawl),stoop=gather*Mathf.Clamp01((motor.transform.position.y+.8f-gatherPoint.y)/.8f);
            hips.position+=forward*(.08f*strike+.03f*drive-.07f*stoop)-Vector3.up*(.05f*Mathf.Abs(drive)+(PickingUp?.45f:.28f)*stoop);
            // Prone clearance comes from the skeleton height, so shorter bodies do not sink into the floor.
            // Crouch sits the pelvis down and back, so the torso has to fold forward over the feet to stay balanced.
            // Runners never lock the stance knee: the pelvis rides lower than in a walk. Hops compress on each touchdown.
            hips.position+=balance-Vector3.up*Mathf.Lerp(.34f*crouch*(1-crawl)+Mathf.Max(0,restHipHeight-.26f)*crawl+(.09f+.08f*hopSquash)*hop*(1-crawl),Mathf.Max(0,restHipHeight-.23f),dead)-forward*(.08f*crouch*upright)-Vector3.up*(.15f*windup*upright)
                +Vector3.up*(bounce*run*grounded*upright)-Vector3.up*(.06f*run*grounded*upright);
            float accelerationLean=Mathf.Clamp(Vector3.Dot(motor.PlanarAcceleration,forward)*.35f,-maximumBodyLean,maximumBodyLean);
            float sideLean=Mathf.Clamp(turnLean+(leftInjury-rightInjury)*7*moving,-maximumBodyLean,maximumBodyLean);
            // Pelvis turns toward the leading leg; shoulders counter-rotate (walk subtle, run strong). Never in the air.
            float pelvisYaw=0;
            if(bones.TryGetValue("UpperLeg.L",out var thighL)&&bones.TryGetValue("UpperLeg.R",out var thighR))
            {
                float stride=Mathf.Clamp(Vector3.Dot(footGoals[0]-footGoals[1],forward)/.7f,-1,1);
                float sense=Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up,thighL.position-thighR.position),forward));
                pelvisYaw=stride*sense*(4+6*run)*moving*upright*grounded*(1-hop);
            }
            float hipPitch=(9*crouch+5*run+8*windup+(4*Mathf.Max(rise,0)+10*tuck)*airPose)*upright+12*stoop;
            Quaternion terrain=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,motor.GroundNormal),.35f*(1-crawl));
            hips.rotation=terrain*Quaternion.AngleAxis(Mathf.Lerp(78*crawl+hipPitch,85,dead),right)*Quaternion.AngleAxis(sideLean*(1-crawl)-armSupport*5*crawl,forward)*Quaternion.AngleAxis(pelvisYaw+punchTwist*14+35*bowBlend+stanceYaw*.6f,Vector3.up)*hips.rotation;
            float spinePitch=(accelerationLean*grounded+pace*7+run*9+16*windup+24*crouch*(1-run)+18*landing+8*tuck*airPose+(6+8*hopSquash)*hop)*upright+weaponBodyPitch+(Swinging?Mathf.Clamp(AimPitch,-35,55)*.3f:0)*swingWeight+6*gather+26*stoop+Mathf.Clamp(AimPitch,-35,55)*.35f*bowBlend;
            if(bones.TryGetValue("Spine",out var spine))spine.rotation=Quaternion.AngleAxis(spinePitch,right)*spine.rotation;
            // Share the crouch across the back so the shoulders round forward above the lowered pelvis.
            float chestPitch=14*crouch*(1-run)*upright;
            if(bones.TryGetValue("Chest",out var chest))chest.rotation=Quaternion.AngleAxis(chestPitch,right)*Quaternion.AngleAxis(-pelvisYaw*1.8f+punchTwist*22+25*bowBlend+stanceYaw*.4f,Vector3.up)*chest.rotation;
            // Head counters the torso pitch so the gaze stays level instead of staring at the floor.
            if(bones.TryGetValue("Head",out var head))head.rotation=Quaternion.AngleAxis(-punchTwist*30-60*bowBlend-stanceYaw,Vector3.up)*Quaternion.AngleAxis(-42*crawl*(1-dead)-(hipPitch+spinePitch+chestPitch)*.7f+22*stoop,right)*head.rotation;
            for(int i=0;i<2;i++)
            {
                string side=i==0?".L":".R";BodyPart leg=i==0?BodyPart.LeftLeg:BodyPart.RightLeg;
                Vector3 goal=feet[i].position,normal=feet[i].normal;
                if(airPose>.001f)goal=Vector3.Lerp(goal,AirFoot(i,side,forward,horizontal),airPose);
                // Heel peels off behind the body and the toes point down through the swing; flat feet read as stiff legs.
                float footPitch=0;
                if(hop<.05f&&crawl<.05f&&dead<.05f&&health.Functional(leg))
                {
                    float behind=-Vector3.Dot(feet[i].position-motor.transform.position,forward);
                    footPitch=feet[i].swinging?(15+25*run)*Mathf.Sin(Mathf.Pow(feet[i].progress,.7f)*Mathf.PI)*(1-feet[i].progress*.6f)
                        :Mathf.Clamp01((behind-.12f)/.35f)*(18+14*run)*moving;
                    footPitch*=grounded;
                    if(!feet[i].swinging)goal+=Vector3.up*(.13f*Mathf.Sin(footPitch*Mathf.Deg2Rad));
                }
                if(hop>.05f&&health.Functional(leg))
                {
                    // One planted support while grounded, tucked under the pelvis in flight. Blended, never snapped.
                    Vector3 target=motor.transform.TransformPoint(footRest[i] * motor.BodySize)+Vector3.up*.07f+horizontal*.04f;
                    if(motor.Grounded)
                    {
                        Vector3 support=Probe(motor.transform.TransformPoint(footRest[i] * motor.BodySize)+horizontal*.06f,(footRest[i].y * motor.BodySize),out normal,out var surface);
                        if(Vector3.Distance(feet[i].position,support)>.3f||feet[i].swinging)Plant(feet[i],support,normal,surface);
                        target=feet[i].position;
                    }
                    hopGoals[i]=Vector3.Lerp(hopGoals[i],target,1-Mathf.Exp(-22*dt));
                    goal=Vector3.Lerp(goal,hopGoals[i],Mathf.SmoothStep(0,1,hop));
                }
                else hopGoals[i]=goal;
                if(crawl>.01f||dead>.01f||!health.Functional(leg))
                {
                    Vector3 drag=DragLeg(i,side,forward,dt,out var dragNormal);
                    goal=Vector3.Lerp(goal,drag,health.Functional(leg)?Mathf.Max(crawl,dead):Mathf.Max(crawl,Mathf.Max(hop,dead)));
                    normal=Vector3.Slerp(normal,dragNormal,Mathf.Max(crawl,hop));
                }
                // A leg that just broke starts its drag from where the foot actually is, not a stale spawn-time point.
                else{draggedFeet[i]=goal;dragVelocity[i]=Vector3.zero;}
                footGoals[i]=goal;
                // Knees track out over the toes in a crouch. Prone, the front of the knee faces the ground.
                Vector3 pole=Vector3.Slerp(forward+right*(Mathf.Sign(footRest[i].x)*.45f*crouch),Vector3.down,Mathf.Max(crawl,dead));
                Solve("UpperLeg"+side,"LowerLeg"+side,"Foot"+side,goal,pole);
                if(bones.TryGetValue("Foot"+side,out var foot))
                {
                    Quaternion standing=Quaternion.AngleAxis(footPitch,right)*Quaternion.FromToRotation(Vector3.up,normal)*motor.transform.rotation*footRotations[i];
                    float dragging=Mathf.Max(crawl,Mathf.Max(dead,health.Functional(leg)?0:hop));
                    if(bones.TryGetValue("LowerLeg"+side,out var shin)&&shinRest[i].sqrMagnitude>.1f)
                    {
                        Quaternion aligned=Quaternion.FromToRotation(motor.transform.TransformDirection(shinRest[i]),(foot.position-shin.position).normalized)*motor.transform.rotation*footRotations[i];
                        aligned=Quaternion.AngleAxis(50*Mathf.Max(crawl,dead)+20*hop*(health.Functional(leg)?0:1),right)*aligned;
                        foot.rotation=Quaternion.Slerp(standing,aligned,dragging);
                    }
                    else foot.rotation=standing;
                }
            }
            int lead=HoldingHand;
            var passenger = Cradling ? carry.Carrying.Presentation : null;
            if (!passenger)
            {
                if (CarryTimberPose) PoseTimberCarry(forward);
                PresentArm(lead,forward,right,horizontal,moving,dt);PresentArm(1-lead,forward,right,horizontal,moving,dt);
                PlaySwingClip(dt); // over the solved arms: the Blender clip owns what it animates
            }
            ApplyHitReactions(dt);
            PlaySleepClip(dt); // lying down, asleep or getting up: the whole body follows the sleep clip
            PlaySwimClip(dt);
            if (reaction) reaction.TransformPose(dt);
            if (passenger) passenger.PoseCarried(this);
            ShowHeld(forward);ShowNock();ShowCarriedPickup();
            CurlHands(dt);
            SweepWeapon(Time.deltaTime);
            ShowInjuries(); // last: a limb comes off in the pose just shown
            if (effectVisibility < 1) RefreshEffectVisibility();
            SetCarryHitboxes(false);
            SamplePhysicalPose(Time.deltaTime);
            HoldInView(Time.deltaTime);
        }

        // ---------- carrying the wounded: cradled across the arms, which works whatever is broken or missing ----------
        PlayerCarry carry;
        bool carryHitboxes;

        void SetCarryHitboxes(bool carried)
        {
            if (carryHitboxes == carried) return;
            carryHitboxes = carried;
            // Combat queries include triggers, so the overlapping body can still be hit.
            foreach (var hitbox in hitboxes)
                if (hitbox) hitbox.isTrigger = carried;
        }
        bool Cradling => carry && carry.Carrying;

        void BraceCarriedBody(int index, Vector3 support, Vector3 forward, Vector3 right, Vector3 up)
        {
            string side = index == 0 ? ".L" : ".R";
            hands[index].initialized = false;
            if (!bones.TryGetValue("Hand" + side, out var wrist)) return;

            // The forearm supports the weight while the hand hooks around the outside.
            Vector3 fingers = (forward + up * .8f).normalized;
            Vector3 palm = (-forward * .8f + up).normalized;
            Vector3 goal = support + forward * .10f - up * .065f - fingers * (handLengths[index] * .45f);
            Solve("UpperArm" + side, "LowerArm" + side, "Hand" + side, goal, -up + right * (index == 0 ? -.4f : .4f));
            handGoals[index] = wrist.position;
            if (handAxes[index].sqrMagnitude > .1f && palmNormals[index].sqrMagnitude > .1f)
                wrist.rotation = Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(handAxes[index], palmNormals[index]));
        }

        void Aim(string bone, string child, Vector3 way)
        {
            if (bones.TryGetValue(bone, out var b) && bones.TryGetValue(child, out var c)) b.rotation = Quaternion.FromToRotation(c.position - b.position, way) * b.rotation;
        }

        /// <summary>Lays this body in <paramref name="by"/>'s arms: on its back, head to their left. Injuries are shown as ever.</summary>
        public void PoseCarried(CharacterPresentation by)
        {
            if (!motor || !hips || Ragdolled) return;
            SetCarryHitboxes(true);
            if (animationPlayer) animationPlayer.Stop();
            foreach (var pair in bones) { pair.Value.localRotation = rest[pair.Key]; pair.Value.localPosition = restPositions[pair.Key]; }
            var carrier = by.motor.transform;
            motor.transform.SetPositionAndRotation(carrier.position, carrier.rotation);
            Vector3 shoulders = carrier.position + Vector3.up * (by.restHipHeight + .5f);
            Quaternion sway = Quaternion.identity;
            if (by.bones.TryGetValue("UpperArm.L", out var left) && by.bones.TryGetValue("UpperArm.R", out var rightShoulder))
            {
                shoulders = (left.position + rightShoulder.position) * .5f;
                Vector3 across = rightShoulder.position - left.position;
                if (Vector3.Dot(across, carrier.right) < 0) across = -across;
                sway = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(carrier.right, across), .8f);
            }
            Vector3 forward = sway * carrier.forward, right = sway * carrier.right, up = sway * Vector3.up;
            // The body and both grips follow the same shoulder motion through each step.
            Vector3 face = Quaternion.AngleAxis(-22, right) * up;
            hips.rotation = Quaternion.LookRotation(face, -right) * Quaternion.Inverse(carrier.rotation) * hips.rotation;
            hips.position = shoulders - up * .16f + forward * .27f + right * .14f;
            Aim("Spine", "Chest", -right + up * .30f);
            Aim("Chest", "Neck", -right + up * .48f - forward * .08f);
            Aim("Neck", "Head", -right * .7f + up * .5f - forward * .3f); // head turned in against the carrier
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R"; bool outer = i == 0; // lying head-left, the left side is the far one
                float apart = outer ? .07f : -.07f;
                Aim("UpperLeg" + side, "LowerLeg" + side, right + up * .30f + forward * apart);
                Aim("LowerLeg" + side, "Foot" + side, right * .35f - up + forward * apart); // calves hang over the arm
                if (outer)
                {
                    Aim("UpperArm" + side, "LowerArm" + side, -up + right * .15f + forward * .35f);
                    Aim("LowerArm" + side, "Hand" + side, -up + right * .05f + forward * .05f); // hangs free
                }
                else
                {
                    Aim("UpperArm" + side, "LowerArm" + side, right + up * .15f);
                    Aim("LowerArm" + side, "Hand" + side, right * .5f + forward + up * .2f); // laid across the belly
                }
            }
            if (bones.TryGetValue("Chest", out var chest) && bones.TryGetValue("Neck", out var neck))
                by.BraceCarriedBody(0, Vector3.Lerp(chest.position, neck.position, .5f), forward, right, up);
            by.BraceCarriedBody(1, hips.position + right * .08f, forward, right, up);
            initializedContacts = false; crawl = motor.Mode == LocomotionMode.Standing ? 0 : 1;
            DropHeldModel(); shownHeld = ItemId.None; shownFood = null;
            ShowNock(); CurlHands(Mathf.Min(Time.deltaTime, .05f));
            ShowInjuries();
            SamplePhysicalPose(Time.deltaTime);
        }
        void CurlHands(float dt)
        {
            bool punching=Swinging&&swingMove==WeaponMove.Fist;
            for(int i=0;i<2;i++)
            {
                // relaxed hands hang slightly curled; planted (crawl) and limp hands stay flat
                float target=.2f;
                if(health.ArmEffectiveness(i==0?BodyPart.LeftArm:BodyPart.RightArm)>0)
                {
                    if (Cradling) target = .55f;
                    else if (CarryTimberPose) target = .3f;
                    else if (pickupCarry && i == pickupHand) target = .65f;
                    else if(i==heldHand&&heldModel)target=heldCurl;
                    else if(punching)target=1; // both: the covering hand is a fist too
                    else target=Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(target,.5f,gatherWeight),heldCurl,TwoHandWeight),.8f,bowBlend);
                }
                curl[i]=Mathf.MoveTowards(curl[i],target*(1-Mathf.Max(crawl,dead)),dt*8);
                float grip=curl[i]*(1-combatWeight*(i==heldHand?1-lumpGrip:1))*(1-sleepWeight);
                if(handBinds.Count>0){HandPose.Apply(bones,handBinds,i,HandPose.Flex(bones["Fingers"+HandPose.Side(i)].localRotation)+grip*95);continue;}
                foreach(var renderer in skins)
                {
                    int shape=renderer.sharedMesh.GetBlendShapeIndex(i==0?"Fist.L":"Fist.R");
                    if(shape>=0)renderer.SetBlendShapeWeight(shape,grip*100);
                }
            }
        }
        // Posed after the arm IK every frame rather than parented, so the rig's import scale never touches the item.
        void ShowHeld(Vector3 forward)
        {
            int lead=HoldingHand;
            var foodKey=FoodKey();
            var mushroom = ForageArt.IsMushroom(Held) && HeldMushroom?.shape == Held ? HeldMushroom : null;
            int palette = mushroom?.Palette ?? -1;
            if(Held!=shownHeld||lead!=heldHand||foodKey!=shownFood||palette!=shownMushroomPalette||Held==ItemId.Log&&shownTimber!=CarriedLogData)
            {
                shownTimber = Held == ItemId.Log ? CarriedLogData : null;
                shownHeld=Held;heldHand=lead;shownFood=foodKey;shownMushroomPalette=palette;DropHeldModel();
                if(Hauled)
                {
                    var carcass=FoodBody.Create(HeldFood,transform);
                    carcass.Rigid(.85f,Vector3.down);carcass.Droop(); // slung over the shoulder: limbs, head and tail hang
                    heldModel=carcass.gameObject;carryMiddle=null;
                    var s=transform.lossyScale;heldModel.transform.localScale=new Vector3(1/s.x,1/s.y,1/s.z);
                    SetCameraVisibility(cameraVisibility);
                    heldLength=0;
                }
                else if(Held==ItemId.SeveredLimb&&foodKey!=null)
                {
                    // the limb itself, skin, cloth and all, held by one end
                    var limb=FoodBody.Create(HeldFood,transform);heldModel=limb.gameObject;
                    var ls=transform.lossyScale;heldModel.transform.localScale=new Vector3(1/ls.x,1/ls.y,1/ls.z);
                    var shape=Limb(HeldFood).mesh.bounds;FitGrip(Held,shape);heldLength=shape.size.x;
                    SetCameraVisibility(cameraVisibility);
                }
                else if(Held!=ItemId.None&&Held!=ItemId.SeveredLimb&&(Held!=ItemId.Carcass&&Held!=ItemId.Pelt||foodKey!=null))
                {
                    Material foodMaterial=null;
                    var foodMesh=foodKey!=null?FoodLook.ItemMesh(new ItemStack{item=Held,count=1,food=HeldFood},out foodMaterial):null;
                    if(foodMesh&&Held==ItemId.Pelt){var rolled=foodMesh.vertices;for(int i=0;i<rolled.Length;i++)rolled[i]*=.35f;foodMesh.vertices=rolled;foodMesh.RecalculateBounds();}
                    var mesh=Held == ItemId.Log ? CarriedLogData.Mesh() : foodMesh ? foodMesh : ItemModels.Build(Held,new System.Random(7+(int)Held));
                    heldModel=new GameObject("Held "+Held,typeof(MeshFilter),typeof(MeshRenderer));heldModel.transform.SetParent(transform,false);
                    var parentScale=transform.lossyScale;heldModel.transform.localScale=new Vector3(1/parentScale.x,1/parentScale.y,1/parentScale.z);
                    heldModel.GetComponent<MeshFilter>().sharedMesh=mesh;heldModel.GetComponent<MeshRenderer>().sharedMaterial=foodMaterial?foodMaterial:ItemModels.HeldMaterial(Held, mushroom);
                    if (Held == ItemId.Log)
                    {
                        var yard = FindObjectOfType<TimberYard>();
                        if (yard) heldModel.GetComponent<MeshRenderer>().sharedMaterials = yard.CarryMaterialsFor(CarriedLogData);
                    }
                    if(Held==ItemId.Stone||Items.IsMined(Held)){var shrunk=mesh.vertices;for(int i=0;i<shrunk.Length;i++)shrunk[i]*=.65f;mesh.vertices=shrunk;mesh.RecalculateBounds();} // wider than the hand at world size
                    FitGrip(Held,mesh.bounds);
                    SetCameraVisibility(cameraVisibility);
                    if(Held==ItemId.LitTorch)TorchFire.Attach(heldModel.transform,mesh.bounds.max.y);
                    heldLength=mesh.bounds.max.y;
                }
            }
            if(!heldModel||!bones.TryGetValue(lead==0?"Hand.L":"Hand.R",out var hand))return;
            SetHeldScale(heldModel.transform, Held == ItemId.Log || Hauled ? 1 : motor.BodySize);
            heldModel.SetActive(health.Functional(Arm(lead)) && sleepWeight < .5f && !ThrowReleasing); // no working arm, nothing to hold it with; set aside to sleep; just thrown, the next one is not in hand yet
            if(HoldClipWeapon(hand,lead))return; // a weapon sits in the fist as its swing clip holds it
            if (Held == ItemId.Log)
            {
                heldModel.transform.SetPositionAndRotation(timberPose.position, timberPose.rotation);
                return;
            }
            if (Hauled)
            {
                var axis = timberPose.rotation * Vector3.up;
                var along = Quaternion.LookRotation(axis, Vector3.up);
                var carcass = heldModel.GetComponent<FoodBody>();
                heldModel.transform.rotation = along;
                // the belly rests on the shoulder: the spine a little above it and clear of the head, the length balanced
                // measured once in the rest pose, so a swinging leg never shifts the whole body
                if (carryMiddle == null) carryMiddle = heldModel.transform.InverseTransformVector(carcass.Bounds.center - heldModel.transform.position);
                var middle = heldModel.transform.TransformVector(carryMiddle.Value);
                heldModel.transform.position = timberPose.position + Vector3.up * .02f - along * Vector3.up * carcass.TrunkHeight + Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(axis, Vector3.up).normalized) * .08f - axis * Vector3.Dot(middle, axis);
                if (bones.TryGetValue("Hips", out var low) && bones.TryGetValue("Head", out var high)) carcass.Sway(Time.deltaTime, low.position, high.position, .17f);
                return;
            }
            var rotation=HeldRotation(hand,forward,lead)*heldAlign;
            if (ForageArt.IsMushroom(Held))
            {
                // Keep the cap upright and follow the moving fist by the base of the stem.
                rotation = Quaternion.LookRotation(forward, Vector3.up);
                if (EatTime >= 0) rotation = Quaternion.Slerp(rotation, HeldRotation(hand,forward,lead), .55f);
            }
            else if (Held == ItemId.WateringVessel)
            {
                // hangs level from its handle, spout (-x) outward; at work over the soil the spout points ahead and tips
                rotation = Gathering ? Quaternion.LookRotation(Vector3.Cross(Vector3.up, forward), Vector3.up) * Quaternion.Euler(0, 180, 0) * Quaternion.Euler(0, 0, 50) : Quaternion.LookRotation(lead == 1 ? -forward : forward, Vector3.up);
            }
            heldModel.transform.SetPositionAndRotation((Items.IsTorch(Held)?CombatGripPoint(hand,lead):GripPoint(hand,lead))-rotation*(heldGrip * motor.BodySize),rotation); // a torch sits in the fist where a weapon does
        }
        void SetHeldScale(Transform item, float size)
        {
            var world = transform.lossyScale;
            item.localScale = new Vector3(size / world.x, size / world.y, size / world.z);
        }

        void DropHeldModel()
        {
            if(!heldModel)return;
            var filter=heldModel.GetComponent<MeshFilter>();if(filter)Destroy(filter.sharedMesh); // a carried carcass frees its own
            heldModel.SetActive(false);Destroy(heldModel);heldModel=null;
        }
        float heldSign=1,heldRoll=1; // roll: which way the item is turned about its own shaft in the fist (edge to knuckles or to wrist)
        // while drawing, an arrow lies across the bow from the string fingers, or a stone sits in them and the slingshot's pouch
        void ShowNock()
        {
            Transform hand=null;var ammo=Items.Ammo(Held);bool sling=ammo==ItemId.Stone;
            if(bowBlend<.6f||BowDraw<(sling?.12f:0)||ammo==ItemId.None||!heldModel||!heldModel.activeSelf||!bones.TryGetValue("Hand.R",out hand)){if(nocked)nocked.SetActive(false);StretchBands(false,default);return;}
            if(nocked&&nocked.name!="Nocked "+ammo){Destroy(nocked.GetComponent<MeshFilter>().sharedMesh);Destroy(nocked);nocked=null;}
            if(!nocked)
            {
                nocked=new GameObject("Nocked "+ammo,typeof(MeshFilter),typeof(MeshRenderer));nocked.transform.SetParent(transform,false);
                var s=transform.lossyScale;nocked.transform.localScale=new Vector3(1/s.x,1/s.y,1/s.z)*(sling?.27f:1);
                nocked.GetComponent<MeshFilter>().sharedMesh=ItemModels.Build(ammo,new System.Random(1));nocked.GetComponent<MeshRenderer>().sharedMaterial=ItemModels.HeldMaterial(ammo);
                FadeCarried(nocked,cameraVisibility);
            }
            SetHeldScale(nocked.transform, motor.BodySize * (sling ? .27f : 1));
            nocked.SetActive(true);
            Vector3 nock=hand.position+hand.rotation*handAxes[1]*handLengths[1]*.6f,rest=heldModel.transform.position;
            if(sling){StretchBands(true,nock);nocked.transform.SetPositionAndRotation(nock-heldModel.transform.up*(.0105f * motor.BodySize),heldModel.transform.rotation);return;} // the stone's origin is its underside
            var rotation=Quaternion.FromToRotation(Vector3.up,rest-nock);
            nocked.transform.SetPositionAndRotation(nock+rotation*Vector3.up*(.26f * motor.BodySize),rotation); // the model's nock is .26 below its origin
        }
        // Frame of the closed fist: z runs through it (across the fingers and the palm), y leaves the palm.
        Quaternion HeldRotation(Transform hand,Vector3 forward,int side)
        {
            HandFrame(hand,side,out var along,out var palm);
            // Pointing forward-up. Which way round is fixed while swinging, so a weapon drawn back over the shoulder never flips.
            Vector3 through=Vector3.Cross(along,palm);
            return Quaternion.LookRotation(through*heldSign,palm*heldRoll);
        }
        void HandFrame(Transform hand,int side,out Vector3 along,out Vector3 palm)
        {
            along=hand.rotation*handAxes[side];palm=hand.rotation*palmNormals[side];
            if(along.sqrMagnitude<.1f||palm.sqrMagnitude<.1f){along=-hand.up;palm=motor.transform.right*(side==0?1:-1);}
        }
        Vector3 GripPoint(Transform hand,int side){HandFrame(hand,side,out var along,out var palm);return hand.position+along*handLengths[side]*heldAlong+palm*heldPalm;}
        // Long items run through the fist, gripped near one end; the thicker they are the further the hand stays open.
        // Lumps rest on the palm inside half-closed fingers. Per-item numbers are metres, tuned by eye.
        void FitGrip(ItemId id,Bounds b)
        {
            if (ForageArt.IsMushroom(id))
            {
                heldAlign = Quaternion.identity;
                heldGrip = Vector3.up * (b.min.y + b.size.y * .15f); // the exported pivot sits at the foot of the stem
                heldCurl = .75f; heldAlong = .55f; heldPalm = .035f;
                return;
            }
            if(ItemModels.IsTool(id)||Items.IsTorch(id))
            {
                // modelled weapons: grip at the origin, shaft along +y, blade on +x (turned to lead the swing)
                heldAlign=Quaternion.FromToRotation(Vector3.up,Vector3.forward)*Quaternion.AngleAxis(180,Vector3.up);
                float handle=WeaponProperties.For(id).radius;
                heldGrip=Vector3.zero;heldCurl=Mathf.Lerp(1,.65f,Mathf.InverseLerp(.015f,.045f,handle));heldAlong=.42f;heldPalm=handle;return;
            }
            if(ArtifactModels.Is(id)){var look=ArtifactModels.Of(id);heldAlign=look.hold;heldGrip=look.grip;heldCurl=look.curl;heldAlong=.45f;heldPalm=look.palm;return;}
            if(id==ItemId.WateringVessel){heldAlign=Quaternion.identity;heldGrip=Vector3.up*(b.max.y-.013f);heldCurl=1;heldAlong=.42f;heldPalm=.014f;return;} // by the bar of its handle
            Vector3 size=b.size;
            int axis=size.y>size.x&&size.y>size.z?1:size.x>size.z?0:2;
            if(size[axis]>.3f)
            {
                Vector3 length=Vector3.zero;length[axis]=1;heldAlign=Quaternion.FromToRotation(length,Vector3.forward);
                float radius=id==ItemId.Log?.11f:id==ItemId.Wood?.075f:id==ItemId.Thatch?.032f:.02f;
                heldGrip=b.center;heldGrip[axis]=b.min[axis]+size[axis]*(id==ItemId.Fiber?.15f:id==ItemId.Log?.5f:.22f);
                heldCurl=id==ItemId.Log?.25f:id==ItemId.Wood?.45f:id==ItemId.Thatch?.8f:.9f;
                heldAlong=.42f;heldPalm=.025f+radius;
            }
            else
            {
                heldAlign=Quaternion.identity;heldGrip=b.center;
                heldCurl=id==ItemId.Shears?.9f:.45f;heldAlong=.55f;heldPalm=.025f+b.extents.y*.8f; // item +y faces away from the palm; shears sit in the grip (HoldCombatWeapon)
            }
        }
        void StandingContacts(Vector3 velocity,float pace,float dt)
        {
            int candidate=-1;float worst=0;
            for(int i=0;i<2;i++)
            {
                Vector3 desired=motor.transform.TransformPoint(footRest[i] * motor.BodySize)+Vector3.ClampMagnitude(velocity*.16f,.48f);
                float error=Vector3.ProjectOnPlane(desired-feet[i].position,Vector3.up).magnitude;
                float injury=health.Severity(i==0?BodyPart.LeftLeg:BodyPart.RightLeg);
                float threshold=Mathf.Lerp(.08f,Mathf.Lerp(stepDistance,stepDistance*.65f,injury),Mathf.Clamp01(motor.Speed/.7f))+pace*.12f;
                float score=error/Mathf.Max(.05f,threshold * motor.BodySize);
                if(!feet[i].swinging&&score>worst&&score>1){candidate=i;worst=score;}
            }
            // Walking never has both feet up. Running lets the next foot push off before the other lands: the flight phase.
            float overlap=Mathf.Lerp(1.01f,.72f,run);
            bool busy=(feet[0].swinging&&feet[0].progress<overlap)||(feet[1].swinging&&feet[1].progress<overlap);
            if(candidate<0||busy||Time.time-lastContactTime<.025f)return;
            int other=1-candidate;
            if(candidate==lastStep&&!feet[other].swinging&&motor.Speed>.2f&&Vector3.Distance(feet[other].position,motor.transform.TransformPoint(footRest[other] * motor.BodySize))>.15f)candidate=other;
            if(feet[candidate].swinging)return;
            float severity=health.Severity(candidate==0?BodyPart.LeftLeg:BodyPart.RightLeg);
            float opposite=health.Severity(candidate==0?BodyPart.RightLeg:BodyPart.LeftLeg);
            float duration=Mathf.Lerp(Mathf.Lerp(stepDuration,.15f,pace),.28f,run)+severity*.12f-opposite*.07f;
            duration *= Mathf.Pow(motor.BodySize, .65f);
            // Plan for the pelvis position at touchdown; targeting its current position lands the foot behind the body.
            Vector3 target=motor.transform.TransformPoint(footRest[candidate] * motor.BodySize)+PredictDisplacement(velocity,motor.DesiredVelocity,duration)+motor.DesiredVelocity*(FootLead()*Mathf.Lerp(1,.65f,severity));
            BeginStep(feet[candidate],target,(footRest[candidate].y * motor.BodySize),duration,footClearance+pace*.07f+run*.2f);
            feet[candidate].kick=run;
            float interval=Time.time-lastStepStart;if(interval<.9f)stepInterval=Mathf.Lerp(stepInterval,Mathf.Clamp(interval,.12f,.7f),.5f);lastStepStart=Time.time;
            gaitPhase=Mathf.Repeat(gaitPhase+Mathf.DeltaAngle(gaitPhase*360,candidate*180)/360*.6f,1);
            Advance(feet[candidate],dt);
            lastStep=candidate;lastContactTime=Time.time;
        }
        // Seconds of velocity the foot lands ahead of the pelvis. Runners land nearly under the body; .13 at sprint speed overreaches by ~0.8 m.
        float FootLead()=>Mathf.Lerp(.13f,.045f,run) * Mathf.Pow(motor.BodySize, .65f);
        Vector3 AirFoot(int i,string side,Vector3 forward,Vector3 velocity)
        {
            if(!bones.TryGetValue("UpperLeg"+side,out var thigh))return motor.transform.TransformPoint(footRest[i] * motor.BodySize);
            // Straight legs on takeoff and on the way down, tucked knees around the apex; running jumps split lead/trail leg.
            float extend=1-tuck,split=Mathf.Clamp01(velocity.magnitude/motor.sprintSpeed),lead=i==lastStep?1:-1;
            Vector3 goal=thigh.position+Vector3.down*legLength*Mathf.Lerp(.55f,.96f,extend)
                +forward*(.12f*tuck-.08f*Mathf.Max(rise,0)+lead*split*(.12f+.14f*tuck))
                +Vector3.up*(lead>0?.10f*split*tuck:0);
            float ground=motor.transform.position.y-motor.GroundDistance+(footRest[i].y * motor.BodySize);
            goal.y=Mathf.Max(goal.y,ground);
            return goal;
        }
        Vector3 PredictDisplacement(Vector3 velocity,Vector3 desired,float duration)
        {
            Vector3 change=desired-velocity;float speedChange=change.magnitude;
            if(speedChange<.001f)return desired*duration;
            float rate=desired.sqrMagnitude<.01f?motor.deceleration:Vector3.Dot(velocity,desired)<0?motor.reversalAcceleration:motor.acceleration;
            float accelerationTime=Mathf.Min(duration,speedChange/Mathf.Max(.01f,rate));
            return velocity*accelerationTime+change.normalized*(.5f*rate*accelerationTime*accelerationTime)+desired*Mathf.Max(0,duration-accelerationTime);
        }
        Vector3 DragLeg(int index,string side,Vector3 forward,float dt,out Vector3 normal)
        {
            if(!bones.TryGetValue("UpperLeg"+side,out var upper)||!bones.TryGetValue("LowerLeg"+side,out var knee)||!bones.TryGetValue("Foot"+side,out var foot)){normal=Vector3.up;return feet[index].position;}
            float length=Vector3.Distance(upper.position,knee.position)+Vector3.Distance(knee.position,foot.position);
            float amount=Mathf.Max(crawl,dead);
            float clearance=Mathf.Lerp(footRest[index].y,.22f,Mathf.Max(crawl,dead));
            Vector3 desired=motor.transform.TransformPoint(footRest[index] * motor.BodySize)-forward*Mathf.Lerp(.22f,length*.95f,amount);
            desired=Probe(desired,clearance,out normal,out _);
            // Inertia keeps a useless limb trailing through turns; its ground target never takes a stride.
            draggedFeet[index]=Vector3.SmoothDamp(draggedFeet[index],desired,ref dragVelocity[index],dragResponse,5,dt);
            if(amount>.01f)
            {
                // Prone legs stay near full length whether moving or not, so the knee never folds up when the drag lag disappears.
                Vector3 reach=draggedFeet[index]-upper.position;float d=reach.magnitude;
                if(d>.001f)draggedFeet[index]=upper.position+reach/d*Mathf.Lerp(d,Mathf.Clamp(d,length*.94f,length*.99f),amount);
            }
            draggedFeet[index]=Probe(draggedFeet[index],clearance,out normal,out _);
            return draggedFeet[index];
        }
        void PresentArm(int index,Vector3 forward,Vector3 right,Vector3 velocity,float moving,float dt)
        {
            string side=index==0?".L":".R";if(!bones.TryGetValue("UpperArm"+side,out var upper)||!bones.TryGetValue("LowerArm"+side,out var elbow)||!bones.TryGetValue("Hand"+side,out var hand))return;
            BodyPart part=index==0?BodyPart.LeftArm:BodyPart.RightArm;
            float function=health.ArmEffectiveness(part),length=Vector3.Distance(upper.position,elbow.position)+Vector3.Distance(elbow.position,hand.position);
            float sign=Mathf.Sign(Vector3.Dot(upper.position-motor.transform.position,right));Vector3 outside=right*sign;
            // Contralateral swing from the gait clock: a continuous cosine, so both arms are always in motion
            // (foot-position signals stall during double support and saturate at sprint stride lengths).
            float s=(index==0?1:-1)*Mathf.Cos(gaitPhase*2*Mathf.PI)*moving*(1-crawl);
            float armSwing=s*Mathf.Lerp(.42f,.30f,run);
            Vector3 normalGoal=upper.position+Vector3.down*length*.985f+outside*.09f+forward*(.015f+armSwing*.42f); // near straight, just clear of the thighs
            if(function>0)
            {
                // Running arms bend ~90 degrees and pump: hand to chest height in front, just past the hip behind.
                Vector3 pump=upper.position+Vector3.down*(length*(.62f-.08f*s))+forward*(.06f+.22f*s)+outside*.05f;
                normalGoal=Vector3.Lerp(normalGoal,pump,run);
                Vector3 guard=upper.position+Vector3.down*length*.70f+forward*(.22f+armSwing*.12f)+outside*.02f;
                normalGoal=Vector3.Lerp(normalGoal,guard,crouch*(1-run)*.85f);
            }
            normalGoal+=Vector3.ClampMagnitude(-motor.PlanarAcceleration*.003f,.06f)*function;
            if(index==heldHand&&heldModel&&ItemModels.IsTool(Held)&&!HoldsDrawn)normalGoal+=(forward*.10f+Vector3.up*.06f)*function; // a weapon is carried with the elbow a little bent, clear of the leg
            bool torch=index==heldHand&&heldModel&&Items.IsTorch(Held);
            // a torch is carried upright at chest height, ahead and to the side, the flame clear of the face; the gait barely stirs it
            if(torch)normalGoal=Vector3.Lerp(normalGoal,upper.position+Vector3.down*length*.46f+forward*(length*.58f+armSwing*.04f)+outside*length*.22f,Mathf.Clamp01(function*2));
            Vector3 goal=normalGoal,palmNormal=-outside;
            if(crawl>.01f)
            {
                bool two=health.Functional(BodyPart.LeftArm)&&health.Functional(BodyPart.RightArm);
                float phase=Mathf.Repeat(motor.CrawlPhase+(two?index*.5f:0),1);
                Vector3 reach=upper.position+forward*.31f+outside*.04f;
                reach=Probe(reach,.055f,out var normal,out var surface);
                var contact=hands[index];
                if(!contact.initialized)Plant(contact,reach,normal,surface);
                if(function>0)
                {
                    bool recovery=phase>=.65f;
                    if(!recovery)contact.recoveryStarted=false;
                    if(!contact.swinging&&recovery&&!contact.recoveryStarted&&motor.Speed>.015f)
                    {BeginStep(contact,reach,.055f,.28f/Mathf.Max(.35f,function),.13f);contact.recoveryStarted=true;}
                    if(!contact.swinging&&Vector3.Distance(contact.position,upper.position)>length*.98f)BeginStep(contact,reach,.055f,.22f,.12f);
                    Advance(contact,dt);goal=Vector3.Lerp(goal,contact.position,crawl);handNormals[index]=contact.normal;
                }
                else
                {
                    Vector3 trailing=Probe(upper.position-forward*.25f+outside*.06f,.06f,out normal,out _);
                    goal=Vector3.Lerp(goal,trailing,crawl);contact.initialized=false;handNormals[index]=normal;
                }
                palmNormal=Vector3.Slerp(palmNormal,-handNormals[index],crawl);
            }
            else hands[index].initialized=false;
            if(function>0&&windup>.01f)goal=Vector3.Lerp(goal,upper.position+Vector3.down*length*.80f-forward*length*.50f+outside*.06f,windup*(1-crawl)*(1-dead));
            if(function>0&&airPose>.01f)
            {
                // Arms drive up on takeoff, then open out for balance over the apex and descent.
                Vector3 raise=upper.position+forward*length*.55f+Vector3.up*length*.30f+outside*.05f;
                Vector3 spread=upper.position+outside*length*.55f+Vector3.down*length*.45f+forward*.12f;
                goal=Vector3.Lerp(goal,Vector3.Lerp(spread,raise,Mathf.Clamp01(rise*1.5f)),airPose);
            }
            if(function>0&&landing>.01f)goal=Vector3.Lerp(goal,upper.position+Vector3.down*length*.6f+forward*length*.45f+outside*.08f,landing*.8f*(1-crawl)*(1-dead));
            if(function<=0&&crawl<.1f)goal=upper.position+Vector3.down*length*.95f+outside*.10f;
            if(hop>.01f&&function>0)goal+=outside*(.10f*hop)+forward*(-motor.VerticalSpeed*.025f*hop);
            float gather=gatherWeight*(1-crawl)*(1-dead);
            if(function>0&&gather>.01f)
            {
                // hands alternate: one reaches into the target while the other pulls a handful back toward the body
                float pull=PickingUp?Mathf.SmoothStep(0,1,(Time.time-pickupStarted-.19f)/.16f):Mathf.Max(0,Mathf.Sin(Time.time*8+index*Mathf.PI));
                Vector3 into=gatherPoint+outside*.09f+Vector3.up*(.05f*index);
                if (!PickingUp || index == (health.Functional(Arm(LeadHand)) ? LeadHand : 1-LeadHand))
                    goal=Vector3.Lerp(goal,Vector3.Lerp(into,upper.position+Vector3.down*length*.6f+forward*.18f,pull*.55f),gather);
            }
            if(function>0&&treatWeight>0)goal=Vector3.Lerp(goal,TreatGoal(index,forward,right),treatWeight*(1-dead));
            float cover=swingMove==WeaponMove.Fist&&index!=swingSide?swingWeight*(1-crawl):0;
            if(function>0&&cover>0)goal=Vector3.Lerp(goal,upper.position+Vector3.down*length*.36f+forward*length*.42f-outside*.07f,cover); // off hand up by the chin
            bool leading=swingMove!=null&&index==swingSide;
            if(function>0&&leading)goal=Vector3.Lerp(goal,upper.position+Vector3.ClampMagnitude(SwingDirection(swing.hand),.9f)*length,swingWeight); // never quite locks the elbow
            // two-handed weapons: the other hand reaches for the shaft the lead hand has just been posed with
            if(function>0&&!leading&&heldModel&&TwoHandWeight>0&&bones.TryGetValue(swingSide==0?"Hand.L":"Hand.R",out var other))
                goal=Vector3.Lerp(goal,GripPoint(other,swingSide)+HeldRotation(other,forward,swingSide)*heldAlign*Vector3.up*swingMove.offHand,TwoHandWeight);
            // archer's stance: the bow arm points where the owner looks; the string hand draws back along that line to the cheek
            if(function>0&&bowBlend>0&&bones.TryGetValue("UpperArm.L",out var bowShoulder))
            {
                Vector3 aim=BowAim(forward,right),grip=bowShoulder.position+aim*length*.96f+Vector3.up*.03f;
                Vector3 draw=grip-aim*length*Mathf.Lerp(.18f,.95f,Mathf.Max(0,BowDraw))+Vector3.up*.05f;
                goal=Vector3.Lerp(goal,index==0?grip:draw,bowBlend);
            }
            float timberWeight = CarryTimberPose && function > 0 ? timberGripWeight * (1 - Mathf.Max(crawl, dead)) : 0;
            if (timberWeight > 0)
            {
                TimberGrip(sign > 0, out var contact, out palmNormal);
                var reach = Vector3.ProjectOnPlane(contact - upper.position, palmNormal).normalized;
                goal = Vector3.Lerp(goal, contact - reach * handLengths[index] * .35f, timberWeight);
            }
            Vector3 collapsed=Probe(motor.transform.position+outside*.4f+forward*.52f,.055f,out var collapsedNormal,out _);
            palmNormal=Vector3.Slerp(palmNormal,-collapsedNormal,dead);
            handNormals[index]=Vector3.Slerp(handNormals[index],collapsedNormal,dead);
            goal=Vector3.Lerp(goal,collapsed,dead);handGoals[index]=goal;
            var elbowPole = Vector3.Slerp(-forward + outside * .05f, Vector3.down + outside * .6f, timberWeight);
            Solve("UpperArm"+side,"LowerArm"+side,"Hand"+side,goal,elbowPole);
            // which way round a held item runs through the fist, from the arm's own pose; fixed while swinging or aiming so it never flips
            if(index==heldHand&&swingWeight<.01f&&bowBlend<.01f){HandFrame(hand,index,out var fingers0,out var palm0);heldSign=Vector3.Dot(Vector3.Cross(fingers0,palm0),forward+Vector3.up)<0?-1:1;heldRoll=1;}
            Vector3 forearm=(hand.position-elbow.position).normalized;
            Vector3 fingers=Vector3.RotateTowards(forearm,Vector3.ProjectOnPlane(forward,handNormals[index]).normalized,Mathf.Max(crawl,dead)*75*Mathf.Deg2Rad,0);
            if (timberWeight > 0)
                fingers = Vector3.ProjectOnPlane(forearm, palmNormal).normalized;
            Vector3 palm=Vector3.ProjectOnPlane(palmNormal,fingers).normalized;
            if(handAxes[index].sqrMagnitude>.1f&&palmNormals[index].sqrMagnitude>.1f&&palm.sqrMagnitude>.1f)
            {
                Quaternion localFrame=Quaternion.LookRotation(handAxes[index],palmNormals[index]);
                // Upright the fingers carry on from the forearm with no roll: forcing a palm direction there cost 100-180
                // degrees of wrist roll. Only planted (crawl) and collapsed hands are turned palm-to-ground.
                Quaternion straight=Quaternion.FromToRotation(hand.rotation*handAxes[index],forearm)*hand.rotation;
                Quaternion natural=Quaternion.Slerp(straight,Quaternion.LookRotation(fingers,palm)*Quaternion.Inverse(localFrame),Mathf.Max(crawl,dead));
                Quaternion desired = timberWeight > 0
                    ? Quaternion.Slerp(natural, Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(localFrame), timberWeight) : natural;
                // carried one-handed: the fist tips the head up a little (a bow stands upright) instead of levelling it like a lance
                // The hand pose that puts the held item in frame wanted. With free, the grip (which way the shaft runs through the
                // fist, which way the edge faces) may change to the one the wrist can reach; otherwise it stays, so a swing never flips mid-stroke.
                Quaternion Turn(Quaternion wanted,bool free)
                {
                    var turned=wanted*Quaternion.Inverse(HeldRotation(hand,forward,index)*heldAlign)*hand.rotation;
                    if(!free)return turned;
                    float sign=heldSign,roll=heldRoll,keepSign=sign,keepRoll=roll,best=Quaternion.Angle(turned,natural)-20; // margin: no flicker between near-equal grips
                    for(int g=1;g<4;g++)
                    {
                        heldSign=(g&1)!=0?-keepSign:keepSign;heldRoll=(g&2)!=0?-keepRoll:keepRoll;
                        var t=wanted*Quaternion.Inverse(HeldRotation(hand,forward,index)*heldAlign)*hand.rotation;float cost=Quaternion.Angle(t,natural);
                        if(cost<best){best=cost;turned=t;sign=heldSign;roll=heldRoll;}
                    }
                    heldSign=sign;heldRoll=roll;return turned;
                }
                var carried=WeaponMove.For(Held);
                if(torch||heldModel&&index==heldHand&&ItemModels.IsTool(Held)&&(carried==null||carried.offHand<=0))
                {
                    // a bow too: standing it upright in a hanging fist took a 70 degree bend plus 100 of roll
                    Vector3 hang=torch?Vector3.up:(forward+Vector3.up*.35f).normalized,front=torch?forward:Vector3.down;Vector3.OrthoNormalize(ref hang,ref front);
                    var holding=HeldRotation(hand,forward,index)*heldAlign;
                    if(Vector3.Dot(holding*Vector3.right,front)<0)front=-front; // a mirrored (left) fist has the blade the other way round: don't flip the wrist for it
                    var wanted=Quaternion.LookRotation(Vector3.Cross(front,hang),hang);
                    desired=Quaternion.Slerp(desired,wanted*Quaternion.Inverse(holding)*hand.rotation,(index==swingSide?1-swingWeight:1)*(1-Mathf.Max(crawl,dead))*function);
                }
                if(swingMove!=null&&swingMove!=WeaponMove.Fist&&index==swingSide&&heldModel&&swingWeight>0)
                {
                    // turn the wrist until the weapon lies along the swing's axis with its blade leading
                    Vector3 axis=SwingDirection(swing.axis),edge=SwingDirection(swing.edge);
                    Vector3.OrthoNormalize(ref axis,ref edge);
                    var wanted=Quaternion.LookRotation(Vector3.Cross(edge,axis),axis);
                    desired=Quaternion.Slerp(desired,Turn(wanted,!Swinging||swingWeight<.5f),swingWeight); // held ready, or just starting: grip either way round
                }
                if(bowBlend>0&&index==heldHand&&heldModel&&HoldsDrawn)
                {
                    // the bow stands nearly upright across the aim, canted a little, its back to the target
                    Vector3 aim=BowAim(forward,right),limb=Quaternion.AngleAxis(-12,aim)*Vector3.ProjectOnPlane(Vector3.up,aim).normalized;
                    var wanted=Quaternion.LookRotation(Vector3.Cross(aim,limb),limb);
                    desired=Quaternion.Slerp(desired,Turn(wanted,bowBlend<.5f),bowBlend);
                }
                // Item targets ask for a weapon frame, not a hand pose: keep what they cost the wrist within what a wrist and forearm can do.
                {
                    // Continuous from last frame: a target near 180 degrees of roll would otherwise flip sides frame to frame (the spin).
                    Quaternion extra=desired*Quaternion.Inverse(natural);
                    Vector3 roll=Vector3.Project(new Vector3(extra.x,extra.y,extra.z),forearm);
                    var rollPart=new Quaternion(roll.x,roll.y,roll.z,extra.w);
                    float rollAngle=0;
                    if(rollPart.x*rollPart.x+rollPart.y*rollPart.y+rollPart.z*rollPart.z+rollPart.w*rollPart.w<1e-6f)rollPart=Quaternion.identity;
                    else{rollPart.Normalize();rollPart.ToAngleAxis(out rollAngle,out var rollAxis);if(Vector3.Dot(rollAxis,forearm)<0)rollAngle=-rollAngle;}
                    var bendPart=extra*Quaternion.Inverse(rollPart);
                    rollAngle=Mathf.Repeat(rollAngle-wristRoll[index]+180,360)-180+wristRoll[index]; // the turn nearest last frame's
                    float rollLimit = timberWeight > 0 ? 65 : WristRoll;
                    float bendLimit = timberWeight > 0 ? 30 : WristBend;
                    wristRoll[index]=Mathf.MoveTowards(wristRoll[index],Mathf.Clamp(rollAngle,-rollLimit,rollLimit),WristSpeed*dt);
                    var bendLocal=Quaternion.Inverse(elbow.rotation)*Quaternion.RotateTowards(Quaternion.identity,bendPart,bendLimit)*elbow.rotation;
                    wristBend[index]=Quaternion.RotateTowards(wristBend[index],bendLocal,WristSpeed*dt);
                    desired=elbow.rotation*wristBend[index]*Quaternion.Inverse(elbow.rotation)*Quaternion.AngleAxis(wristRoll[index],forearm)*natural;
                }
                // There are no twist bones: putting the whole pronation on the wrist pinches the forearm skin in half.
                // Roll the forearm about its own axis for most of it (hand position is unchanged), the wrist does the rest.
                Quaternion delta=desired*Quaternion.Inverse(hand.rotation);
                Vector3 twistAxis=Vector3.Project(new Vector3(delta.x,delta.y,delta.z),forearm);
                var twist=new Quaternion(twistAxis.x,twistAxis.y,twistAxis.z,delta.w);
                if(twist.x*twist.x+twist.y*twist.y+twist.z*twist.z+twist.w*twist.w>1e-6f)
                {
                    twist.Normalize();twist.ToAngleAxis(out float angle,out Vector3 axis);if(angle>180)angle-=360;
                    MaxHandTwist=Mathf.Max(MaxHandTwist,Mathf.Abs(angle));
                    elbow.rotation=Quaternion.AngleAxis(angle*.6f,axis)*elbow.rotation;
                }
                hand.rotation=desired;
            }
        }
        void Solve(string upperName,string lowerName,string endName,Vector3 target,Vector3 pole)
        {
            if(!bones.TryGetValue(upperName,out var upper)||!bones.TryGetValue(lowerName,out var lower)||!bones.TryGetValue(endName,out var end))return;
            float a=Vector3.Distance(upper.position,lower.position),b=Vector3.Distance(lower.position,end.position);Vector3 direction=target-upper.position;
            if(a<.001f||b<.001f||direction.sqrMagnitude<.000001f)return;
            bool arm=upperName.StartsWith("UpperArm");
            float minimum=arm?Mathf.Sqrt(a*a+b*b+2*a*b*Mathf.Cos(145*Mathf.Deg2Rad)):Mathf.Abs(a-b)+.003f;
            float maximum=arm?Mathf.Sqrt(a*a+b*b+2*a*b*Mathf.Cos(8*Mathf.Deg2Rad)):(a+b)*.995f;
            float distance=Mathf.Clamp(direction.magnitude,minimum,maximum);direction.Normalize();
            // A limb pointing nearly along its pole would flip the joint to the other side between frames: near there, lean it down instead.
            Vector3 spare=Vector3.ProjectOnPlane(Vector3.down,direction);if(spare.sqrMagnitude<.01f)spare=Vector3.ProjectOnPlane(motor.transform.right,direction);
            Vector3 bend=Vector3.ProjectOnPlane(pole,direction)/Mathf.Max(pole.magnitude,1e-4f);
            bend=(bend+spare.normalized*Mathf.Max(0,.35f-bend.magnitude)).normalized;
            float along=(a*a+distance*distance-b*b)/(2*distance);Vector3 joint=upper.position+direction*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            upper.rotation=Quaternion.FromToRotation(lower.position-upper.position,joint-upper.position)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(end.position-lower.position,upper.position+direction*distance-lower.position)*lower.rotation;
        }
        void OnDestroy(){ClearPickup();if(ragdollMaterial)Destroy(ragdollMaterial);DropHeldModel();DestroyInjuries();if(nocked)Destroy(nocked.GetComponent<MeshFilter>().sharedMesh);if(ownedMaterial)Destroy(ownedMaterial);}
    }
}

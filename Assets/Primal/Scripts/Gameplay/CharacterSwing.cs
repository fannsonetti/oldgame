using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The swings animated in Blender (Modeling/WeaponSwings_PS1.blend, exported to Resources/Animations/WeaponSwings):
    /// one clip per weapon and one for the fist, all thrown with the right hand, plus a one-frame Rest. They play on one
    /// hidden copy of their skeleton; a body copies how far each bone has turned from rest, so every body rig can use
    /// them, and a left-handed swing gets them mirrored. Clip time is swing time: the keys sit on WeaponMove's timings.
    /// </summary>
    static class SwingClips
    {
        static Animation player;
        static readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        static readonly Dictionary<string, Quaternion> rest = new Dictionary<string, Quaternion>();
        static bool tried;
        /// <summary>The skeleton's forearm, so a grip offset scales to each body.</summary>
        public static float Forearm { get; private set; } = 1;

        public static string For(WeaponMove move, ItemId held) => move == WeaponMove.Fist ? "Swing_Fist" : "Swing_" + held;

        static bool Ready()
        {
            if (player) return true;
            if (tried) return false;
            tried = true;
            var asset = Resources.Load<GameObject>("Animations/WeaponSwings");
            if (!asset) { Debug.LogWarning("Weapon swing clips are missing: Resources/Animations/WeaponSwings"); return false; }
            // its root carries the import's axis turn; the frame above it (the world) is the body's upright frame
            var copy = Object.Instantiate(asset); copy.name = "Weapon swing skeleton"; copy.hideFlags = HideFlags.HideAndDontSave;
            player = copy.GetComponent<Animation>();
            foreach (var t in copy.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            if (!player || !Pose("Swing_Rest", 0) || !bones.ContainsKey("WeaponTip.R")) { Object.Destroy(copy); player = null; Debug.LogWarning("Weapon swing clips have no Rest pose or grip bones"); return false; }
            foreach (var pair in bones) rest[pair.Key] = pair.Value.rotation;
            Forearm = Vector3.Distance(bones["LowerArm.R"].position, bones["Hand.R"].position);
            return true;
        }

        public static bool Has(string clip) => Ready() && player[clip] != null;

        /// <summary>Puts the skeleton in the clip's pose this many seconds in. False when there is no such clip.</summary>
        public static bool Pose(string clip, float seconds)
        {
            var state = player ? player[clip] : null;
            if (state == null) return false;
            state.enabled = true; state.weight = 1; state.time = Mathf.Clamp(seconds, 0, state.length);
            player.Sample(); state.enabled = false;
            return true;
        }

        /// <summary>How far the posed bone has turned from rest, in the upright frame; with mirror, its other side's turn, mirrored.</summary>
        public static Quaternion Turn(string bone, bool mirror)
        {
            if (mirror) bone = Opposite(bone);
            if (!bones.TryGetValue(bone, out var t)) return Quaternion.identity;
            var d = t.rotation * Quaternion.Inverse(rest[bone]);
            return mirror ? new Quaternion(d.x, -d.y, -d.z, d.w) : d;
        }

        /// <summary>
        /// The weapon as the posed hand holds it, undone by that hand's turn from rest: grip offset (in forearm lengths), shaft
        /// and working face. Put through a body's own hand turn, it lands in that hand the way the clip has it.
        /// </summary>
        public static void Weapon(bool mirror, out Vector3 grip, out Vector3 shaft, out Vector3 face)
        {
            Vector3 hand = bones["Hand.R"].position, head = bones["Weapon.R"].position, tip = bones["WeaponTip.R"].position;
            shaft = (tip - head).normalized;
            Vector3 at = Vector3.Lerp(head, tip, .04f / .34f); // the grip bone runs 4 cm up to the grip; the tip marker sits 30 cm past it
            face = Vector3.ProjectOnPlane(bones["WeaponFace.R"].position - at, shaft).normalized;
            grip = (at - hand) / Mathf.Max(.01f, Forearm);
            if (mirror) { grip.x = -grip.x; shaft.x = -shaft.x; face.x = -face.x; }
            var undo = Quaternion.Inverse(Turn(mirror ? "Hand.L" : "Hand.R", mirror));
            grip = undo * grip; shaft = undo * shaft; face = undo * face;
        }

        internal static string Opposite(string bone) =>
            bone.EndsWith(".L") ? bone.Substring(0, bone.Length - 2) + ".R" : bone.EndsWith(".R") ? bone.Substring(0, bone.Length - 2) + ".L" : bone;
    }

    /// <summary>
    /// The attacking half of the body: which hand holds the weapon, the Blender clip that swings it, and the weapon's
    /// hitbox, swept through the world each frame against other bodies' hurtboxes. The weapon is held rigidly in the fist.
    /// </summary>
    public sealed partial class CharacterPresentation
    {
        WeaponSwing swing;
        WeaponMove swingMove;  // what is being swung (or carried ready); null before the first weapon or punch
        int swingSide = 1;     // 0 left, 1 right
        float swingWeight;     // how much of the arm the swing owns
        float clipTorso, clipOffHand; // how much of the torso and the other arm the clip owns
        float heldLength;      // grip to tip of the held model
        bool sweeping;         // the hitbox has a previous position to sweep from
        readonly Vector3[] lastSamples = new Vector3[Samples];
        readonly HashSet<Component> struck = new HashSet<Component>();
        readonly Dictionary<string, Quaternion> bindRest = new Dictionary<string, Quaternion>(); // bone rotations in the bind pose, in this body's frame
        static readonly Collider[] touching = new Collider[32];
        static readonly string[] Torso = { "Spine", "Chest" }, ArmChain = { "Shoulder", "UpperArm", "LowerArm", "Hand" };
        const int Samples = 8;

        /// <summary>Where the owner is looking, degrees down from level: tilts the torso in a blow, and aims the bow.</summary>
        public float AimPitch { get; set; }
        /// <summary>Raised on the attacker's body for each victim a swing lands on. Only the attacker's owner listens.</summary>
        public System.Action<WeaponContact> Struck;
        /// <summary>The hand that carries items: the right one, or the left when the right arm is broken or gone.</summary>
        public int LeadHand => health && !health.Functional(BodyPart.RightArm) && health.Functional(BodyPart.LeftArm) ? 0 : 1;
        /// <summary>What a swing of arm 0 = left, 1 = right would be.</summary>
        public WeaponMove MoveFor(int side) { var move = side == LeadHand ? WeaponMove.For(Held) : null; return move == null || move.ranged ? WeaponMove.Fist : move; } // a bow is drawn, not swung
        public bool Swinging => swingMove != null && swing.Swinging(swingMove);
        /// <summary>The state of the swing, for checks.</summary>
        public WeaponSwing Swing => swing;

        static BodyPart Arm(int side) => side == 0 ? BodyPart.LeftArm : BodyPart.RightArm;
        bool TwoHanded => swingMove != null && swingMove.offHand > 0 && swingSide == LeadHand;
        /// <summary>How much of the other hand is on the shaft.</summary>
        float TwoHandWeight => TwoHanded && health.Functional(Arm(1 - swingSide)) ? swingWeight : 0;

        /// <summary>Swings arm 0 = left, 1 = right: its weapon if it holds one, else its fist.</summary>
        public void Punch(int side, bool harvest = false)
        {
            if (Held == ItemId.Shears) { Cut(side); return; } // shears cut a fleece, they never swing
            combatHarvest = harvest;
            combatRaise = Time.time >= combatReadyUntil;
            combatKnifeStab = Items.IsKnife(Held) && combatKnifeCount++ % 2 == 1;
            var move = MoveFor(side);
            if (swingMove != move || swingSide != side) { swingMove = move; swingSide = side; swing.Rest(move); swingWeight = 0; }
            swing.Begin(); punchSide = side; PunchCount++; struck.Clear(); sweeping = false;
        }
        public byte PunchCount { get; private set; }
        public int PunchArm => punchSide;
        int punchSide = -1;

        void SimulateSwing(float dt, float upright)
        {
            int lead = LeadHand;
            if (!Swinging)
            {
                // a weapon is held ready in its clip's first frame; a fist hangs with the walk
                var carried = WeaponMove.For(Held);
                var idle = carried != null && !carried.ranged ? carried : null;
                if (idle != null && (swingMove != idle || swingSide != lead)) { swingMove = idle; swingSide = lead; swing.Rest(idle); swingWeight = 0; }
                else if (idle == null && swingMove != null && swingMove.offHand > 0) swingMove = null;
            }
            if (swingMove == null || !health.Functional(Arm(swingSide)) || (swingMove != WeaponMove.Fist && swingMove != WeaponMove.For(Held)))
            { swingMove = null; swingWeight = 0; return; }
            float support = swingMove.offHand > 0 ? health.ArmEffectiveness(Arm(1 - swingSide)) : 1;
            swing.Step(swingMove, dt * WeaponSwing.Speed(health.ArmEffectiveness(Arm(swingSide))), support);
            bool owns = swing.Swinging(swingMove) && swing.time < swingMove.Duration - swingMove.recover * .4f || swingMove != WeaponMove.Fist;
            float target = owns ? upright : 0;
            if (!swing.Swinging(swingMove)) target *= 1 - Mathf.Clamp01(motor.Speed / .7f);
            swingWeight = Mathf.MoveTowards(swingWeight, target, dt * (owns ? 9 : 5));
        }

        /// <summary>A swing-space direction (outward, up, forward) of the swinging side, in the world.</summary>
        Vector3 SwingDirection(Vector3 v)
        {
            return Quaternion.Euler(0, motor.transform.eulerAngles.y, 0) * new Vector3(swingSide == 1 ? v.x : -v.x, v.y, v.z);
        }

        /// <summary>Bind-pose rotations, from the skin itself: the clips are applied as turns from this pose.</summary>
        void MeasureBind()
        {
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var list = renderer.bones; var binds = renderer.sharedMesh ? renderer.sharedMesh.bindposes : null;
                if (binds == null) continue;
                for (int i = 0; i < list.Length && i < binds.Length; i++)
                {
                    if (!list[i] || bindRest.ContainsKey(list[i].name)) continue;
                    var m = renderer.transform.localToWorldMatrix * binds[i].inverse;
                    bindRest[list[i].name] = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
                }
            }
        }

        /// <summary>
        /// Lays the swing's clip over the procedural pose: torso and both arms while swinging; otherwise the arm that
        /// carries the weapon (both, two-handed) holds its first frame, the ready carry. Runs after the arms are solved.
        /// </summary>
        void PlaySwingClip(float dt)
        {
            if (PlayCombatClip(dt)) return;
            bool swinging = Swinging;
            clipTorso = Mathf.MoveTowards(clipTorso, swinging ? 1 : 0, dt * 8);
            clipOffHand = Mathf.MoveTowards(clipOffHand, swinging || swingMove != null && swingMove.offHand > 0 ? 1 : 0, dt * 8);
            if (swingMove == null || swingMove.ranged) return;
            string clip = SwingClips.For(swingMove, Held);
            if (!SwingClips.Has(clip) || !SwingClips.Pose(clip, swinging ? swing.time : 0)) return;
            bool mirror = swingSide == 0;
            float free = (1 - crawl) * (1 - dead) * (1 - gatherWeight) * (1 - treatWeight) * (1 - airPose);
            foreach (var bone in Torso) FollowClip(bone, mirror, clipTorso * free);
            string lead = swingSide == 0 ? ".L" : ".R", other = swingSide == 0 ? ".R" : ".L";
            foreach (var bone in ArmChain) FollowClip(bone + lead, mirror, swingWeight * free);
            if (health.Functional(Arm(1 - swingSide))) foreach (var bone in ArmChain) FollowClip(bone + other, mirror, clipOffHand * free);
        }
        void FollowClip(string bone, bool mirror, float weight)
        {
            if (weight <= 0 || !bones.TryGetValue(bone, out var t) || !bindRest.TryGetValue(bone, out var bind)) return;
            t.rotation = Quaternion.Slerp(t.rotation, transform.rotation * SwingClips.Turn(bone, mirror) * bind, weight);
        }

        /// <summary>A weapon sits in the fist exactly as its clip holds it, whatever the arm is doing. False for anything else.</summary>
        bool HoldClipWeapon(Transform hand, int side)
        {
            if (HoldCombatWeapon(hand, side)) return true;
            var move = WeaponMove.For(Held);
            if (move == null || move.ranged || !bindRest.TryGetValue(hand.name, out var bind)) return false;
            string clip = SwingClips.For(move, Held);
            if (!SwingClips.Has(clip)) return false;
            bool playing = Swinging && swingMove == move && swingSide == side;
            SwingClips.Pose(clip, playing ? swing.time : 0);
            SwingClips.Weapon(side == 0, out var grip, out var shaft, out var face);
            var turn = hand.rotation * Quaternion.Inverse(transform.rotation * bind);
            shaft = turn * shaft; face = turn * face;
            float forearm = bones.TryGetValue(side == 0 ? "LowerArm.L" : "LowerArm.R", out var elbow) ? Vector3.Distance(elbow.position, hand.position) : SwingClips.Forearm;
            heldModel.transform.SetPositionAndRotation(hand.position + turn * grip * forearm, Quaternion.LookRotation(Vector3.Cross(face, shaft), shaft));
            return true;
        }

        void LandContact(WeaponContact contact)
        {
            if(struck.Contains(contact.hurtbox.Victim))return;
            struck.Add(contact.hurtbox.Victim);
            swing.Recoil(0);Struck?.Invoke(contact);
        }

        /// <summary>
        /// The weapon's hitbox: points along it (or the fist), each swept from where it was last frame. Runs after the
        /// weapon is posed, so what hurts is what is seen.
        /// </summary>
        readonly RaycastHit[] sweepHits = new RaycastHit[64];
        void SweepWeapon(float dt)
        {
            if (!health.hasStateAuthority || Struck == null || swingMove == null || swingMove.ranged || !Swinging || swing.Rebounding || dt <= 0) { sweeping = false; return; }
            bool striking = swing.Striking(swingMove) && swingWeight >= .3f;
            if (!bones.TryGetValue(swingSide == 0 ? "Hand.L" : "Hand.R", out var hand)) return;
            bool fist = swingMove == WeaponMove.Fist;
            if (!fist && !heldModel) return;
            Vector3 origin = fist ? GripPoint(hand, swingSide) : heldModel.transform.position;
            Vector3 axis = fist ? hand.rotation * handAxes[swingSide] : heldModel.transform.up;
            Vector3 edge = fist ? axis : swingMove.style==BlowStyle.Spike?heldModel.transform.TransformDirection(swingMove.pointAxis):heldModel.transform.right;
            float length = fist ? 0 : heldLength * motor.BodySize;
            WeaponContact best = default; float bestTravel = float.MaxValue;
            bool blocked = false;
            for (int i = 0; i < (fist ? 1 : Samples); i++)
            {
                float along = fist ? 1 : (i + 1f) / Samples;
                bool tip=swingMove.style==BlowStyle.Spike&&i==Samples-1;
                Vector3 now=tip?heldModel.transform.TransformPoint(swingMove.point):origin+axis*(length*along);
                if(swingMove.style==BlowStyle.Spike)along=tip?1:0;
                Vector3 before=sweeping?lastSamples[i]:now;
                lastSamples[i] = now;
                if (!sweeping || !striking) continue;
                Vector3 movement = now - before; float travel = movement.magnitude;
                if (travel < .00001f) continue;
                float radius = fist ? .06f : WeaponProperties.For(Held).radius;
                int count = Physics.SphereCastNonAlloc(before, radius, movement / travel, sweepHits, travel, motor.environmentMask | 1 << 2, QueryTriggerInteraction.Collide);
                float wall = travel + .001f;
                for (int c = 0; c < count; c++)
                {
                    var hit = sweepHits[c]; var collider = hit.collider;
                    if (collider.transform.IsChildOf(motor.transform) || collider.gameObject == heldModel || collider.GetComponent<BodyPartHitbox>() || collider.isTrigger || BodyPartHitbox.OnBody(collider)) continue;
                    wall = Mathf.Min(wall, hit.distance); blocked = true;
                }
                // At-rest overlap is used as well: SphereCast does not report a hurtbox already containing its origin.
                // Cover the gaps between shaft samples and allow a small margin against moving bodies.
                float contactRadius = fist ? .14f : Mathf.Max(.10f, length / Samples * .55f);
                int overlaps = Physics.OverlapCapsuleNonAlloc(before, now, contactRadius, touching, 1 << 2, QueryTriggerInteraction.Collide);
                for (int c = 0; c < overlaps; c++)
                {
                    var box = touching[c].GetComponent<BodyPartHitbox>();
                    if (!box || !box.Victim || box.owner == health || struck.Contains(box.Victim) || box.owner && box.owner.Severed(box.part)) continue;
                    Vector3 point = touching[c].ClosestPoint(before);
                    float distance = Vector3.Distance(point, before);
                    if (distance > wall + radius) continue;
                    Vector3 normal = (point - touching[c].bounds.center).normalized;
                    if (normal.sqrMagnitude < .1f) normal = -movement.normalized;
                    Vector3 victimVelocity = box.Victim.TryGetComponent<PlayerMotor>(out var victim) ? victim.ActualVelocity : Vector3.zero;
                    Vector3 velocity = movement / dt - victimVelocity;
                    if (!Combat.Resolve(swingMove, fist ? ItemId.None : Held, box, along, velocity, axis, edge, point, normal, out var contact)) continue;
                    contact.damage = Mathf.Min(Combat.MaxDamage, contact.damage * motor.Strength);
                    contact.impulse *= motor.Strength;
                    float fraction = distance / travel;
                    if (fraction < bestTravel || best.hurtbox && best.hurtbox.Victim == box.Victim && contact.damage > best.damage)
                    { best = contact; bestTravel = fraction; }
                }
            }
            sweeping = true;
            if (best.hurtbox) LandContact(best);
            else if (blocked) { swing.Rebound(); sweeping = false; } // scenery: the swing plays back the way it came
        }
    }
}

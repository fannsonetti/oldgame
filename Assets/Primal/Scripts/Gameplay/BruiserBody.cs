using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The bruiser leaves people alone until someone hits it, then chases the nearest one and swings until they are
    /// down or have run well away from its spot. Runs on the host; guests only mirror it.
    /// </summary>
    public sealed class BruiserBody : MonoBehaviour
    {
        public const float Reach = 1.05f, Interval = 1.5f, Damage = 14, Leash = 28, RespawnSeconds = 120;
        public GameplaySession session;
        /// <summary>Set by a shared world to deliver a blow to its owner's machine. Unset: apply it here.</summary>
        public System.Action<PlayerMotor, BodyPart, float, Vector3, Vector3> Hit;
        public bool Hostile { get; private set; }
        PlayerMotor motor, target; AnatomicalHealth health; CharacterPresentation body;
        Vector3 home; Quaternion homeFacing;
        float nextSwing, diedAt = -1, stuck;
        int arm;

        void Awake() { motor = GetComponent<PlayerMotor>(); health = GetComponent<AnatomicalHealth>(); }
        void Start() { home = transform.position; homeFacing = transform.rotation; motor.walkSpeed = 2.4f; motor.sprintSpeed = 4.8f; }
        public void Provoke() { if (health.hasStateAuthority && !health.IsDead) Hostile = true; }

        void Update()
        {
            if (health.IsDead)
            {
                Hostile = false;
                if (diedAt < 0) diedAt = Time.time;
                else if (Time.time - diedAt > RespawnSeconds) { diedAt = -1; health.ResetHealth(); motor.Teleport(home, homeFacing); }
                motor.Simulate(default, Time.deltaTime); return;
            }
            target = Hostile ? Nearest() : null;
            if (!target) Hostile = false;
            var to = (target ? target.transform.position : home) - transform.position; to.y = 0;
            float distance = to.magnitude, yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            var command = new PlayerCommand { cameraYaw = yaw };
            bool close = target && distance <= Reach;
            if (!close && distance > (target ? .1f : .7f))
            {
                command.move = Vector2.up; command.sprint = target && distance > 4;
                // ponytail: walks straight and sidesteps when blocked; use a NavMesh if trees defeat it
                stuck = motor.Speed < .4f ? stuck + Time.deltaTime : stuck > .6f ? stuck - Time.deltaTime * .5f : 0;
                if (stuck > .6f) command.move = new Vector2(1, .3f);
                if (stuck > 3) stuck = 0;
            }
            else if (!target) transform.rotation = Quaternion.RotateTowards(transform.rotation, homeFacing, 180 * Time.deltaTime);
            motor.Simulate(command, Time.deltaTime);
            if (!target) return;
            if (close && !health.IsIncapacitated) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0, yaw, 0), 360 * Time.deltaTime);
            if (close && Time.time >= nextSwing) Swing();
        }

        PlayerMotor Nearest()
        {
            PlayerMotor best = null; float closest = float.MaxValue;
            if (!session) return null;
            foreach (var p in session.Players.Values)
            {
                if (!p || p.GetComponent<AnatomicalHealth>().IsDead || Vector3.Distance(p.transform.position, home) > Leash) continue;
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (d < closest) { closest = d; best = p; }
            }
            return best;
        }

        void Swing()
        {
            arm = 1 - arm;
            if (!health.Functional(arm == 0 ? BodyPart.LeftArm : BodyPart.RightArm)) arm = 1 - arm;
            var limb = arm == 0 ? BodyPart.LeftArm : BodyPart.RightArm;
            if (!health.Functional(limb) || health.IsIncapacitated) return;
            if (!body) body = GetComponentInChildren<CharacterPresentation>();
            nextSwing = Time.time + Interval / WeaponSwing.Speed(health.ArmEffectiveness(limb));
            if (!body) return;
            body.Struck = Land;
            // aim for the chest, whatever the slope
            var to = target.transform.position - transform.position;
            body.AimPitch = -Mathf.Atan2(to.y - .2f, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            body.Punch(arm);
        }

        // the fist found a hurtbox: dodging is simply not being there
        void Land(WeaponContact contact)
        {
            var victim = contact.hurtbox.owner.GetComponent<PlayerMotor>();
            if (health.IsIncapacitated || !Hostile || !victim || !session || !session.Players.Values.Contains(victim)) return;
            float damage = Damage * contact.damage / WeaponMove.Fist.damage;
            if (Hit != null) Hit(victim, contact.hurtbox.part, damage, contact.point, contact.impulse);
            else Combat.Strike(contact.hurtbox.owner, contact.hurtbox.part, ItemId.None, damage, contact.point, false, contact.impulse);
        }
    }
}

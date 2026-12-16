using UnityEngine;

namespace Primal.Gameplay
{
    [RequireComponent(typeof(AnatomicalHealth))]
    public sealed class PlayerStamina : MonoBehaviour
    {
        [Min(1)] public float maximum = 100;
        [Min(0)] public float sprintCost = 8, jumpCost = 6, regeneration = 25, regenerationDelay = 1.1f;
        [Min(1)] public float sprintRecovery = 15;
        [SerializeField] float current = 100;
        /// <summary>Survival state and difficulty scale regeneration.</summary>
        [System.NonSerialized] public float regenScale = 1;
        /// <summary>Worn weight, 0..1 (<see cref="Anatomy.Burden"/>): every effort costs more and recovery slows. Set by the motor.</summary>
        [System.NonSerialized] public float burden;
        MushroomEffects reaction;
        float ReactionWeight => (reaction ? reaction : (reaction = GetComponent<MushroomEffects>())) ? reaction.Weight : 1;
        float Effort => Health.StaminaCostMultiplier * Anatomy.BurdenEffort(burden) * ReactionWeight;
        float delay;
        bool exhausted;
        AnatomicalHealth health;
        AnatomicalHealth Health { get { if (!health) health = GetComponent<AnatomicalHealth>(); return health; } }
        public float Maximum => maximum * Health.StaminaCapacity;
        public float Current => current;
        public float Normalized => Mathf.Clamp01(current / Mathf.Max(1, Maximum));
        public bool CanSprint => Health.CanSprint;
        void Awake() { health = GetComponent<AnatomicalHealth>(); current = Maximum; }
        public bool Consume(float amount)
        {
            if (Health.creative) return true;
            amount *= Effort;
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount < 0 || current < amount) return false;
            current = Mathf.Max(0, current - amount); delay = regenerationDelay;
            if (current <= .01f) exhausted = true;
            return true;
        }
        public void Simulate(float dt, bool sprinting, bool carryingLog = false, float logEffort = 1)
        {
            if(float.IsNaN(dt)||float.IsInfinity(dt)||dt<=0)return;
            current = Mathf.Min(current, Maximum);
            if (Health.creative) { current = Maximum; exhausted = false; return; }
            if (carryingLog)
            {
                float drain = 2f * Mathf.Max(.15f, logEffort) * Effort;
                float strainedTime = Mathf.Max(0, dt - current / drain);
                float strain = strainedTime * Mathf.Clamp(logEffort, .15f, 4) * .6f;
                Health.ApplyDamage(BodyPart.LeftLeg, strain);
                Health.ApplyDamage(BodyPart.RightLeg, strain);
            }
            if (sprinting)
            {
                float drain = sprintCost * Effort;
                float strainedTime = drain > 0 ? Mathf.Max(0, dt - current / drain) : 0;
                Health.ApplyDamage(BodyPart.LeftLeg, strainedTime * 2);
                Health.ApplyDamage(BodyPart.RightLeg, strainedTime * 2);
                Health.ApplyDamage(BodyPart.Torso, strainedTime);
            }
            if (sprinting || carryingLog) { current = Mathf.Max(0, current - (carryingLog ? 2f * Mathf.Max(.15f, logEffort) : sprintCost) * Effort * dt); delay = regenerationDelay; if (current <= .01f) exhausted = true; }
            else { float regenerationTime = Mathf.Max(0, dt - Mathf.Max(0, delay)); delay = Mathf.Max(0,delay-dt); if (!Health.IsDead) current = Mathf.MoveTowards(current, Maximum, regeneration * regenScale * Health.StaminaRecoveryMultiplier * Anatomy.BurdenRecovery(burden) * regenerationTime / ReactionWeight); }
            if (exhausted && current >= Mathf.Min(sprintRecovery, Maximum)) exhausted = false;
        }
        public bool TryPhysicalAction(BodyPart arm, float cost, float intensity = 2)
        {
            if ((arm != BodyPart.LeftArm && arm != BodyPart.RightArm) || Health.IsDead || !Health.Functional(arm) || !Health.hasStateAuthority || !Consume(cost * .45f / Mathf.Max(.1f,Health.ArmEffectiveness(arm)))) return false;
            Health.Stress(arm,intensity,1); Health.Stress(BodyPart.Torso,intensity * .5f,1); return true;
        }
        public void SetValue(float value) { if(float.IsNaN(value)||float.IsInfinity(value)) return; current = Mathf.Clamp(value, 0, Maximum); exhausted = current < Mathf.Min(sprintRecovery, Maximum); delay = regenerationDelay; }
    }
}

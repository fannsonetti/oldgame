using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A snake strikes and flinches from the shape it is in. Tells its controller whether it lies stretched out: slithering, or past the middle
    /// of uncoiling, or not yet half coiled up.
    /// </summary>
    public sealed class SnakeAnimationDriver : AnimalAnimationDriver
    {
        public override void Drive(Animal animal, AnimalMotion m, float dt)
        {
            base.Drive(animal, m, dt);
            if (!animator || !animator.enabled) return;
            var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            animator.SetBool("Stretched", state.IsName("Walk") || state.IsName("AttackStretched") || state.IsName("HitStretched")
                || state.IsName("Uncoil") && state.normalizedTime > .5f || state.IsName("Coil") && state.normalizedTime < .5f);
        }
    }
}

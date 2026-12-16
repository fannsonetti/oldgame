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
        Quaternion NeutralWrist(Transform hand,int side)
        {
            var original=rest[hand.name];
            return Quaternion.FromToRotation(original*handAxes[side],hand.localPosition.normalized)*original;
        }
        public float WristJointAngle(int side)=>bones.TryGetValue(side==0?"Hand.L":"Hand.R",out var hand)?Quaternion.Angle(hand.localRotation,NeutralWrist(hand,side)):0;
    }
}

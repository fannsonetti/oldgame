using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A fleece that is shorn and grows back: one skinned coat per stage on the same rig (full fleece .. shorn), the one
    /// for the growth shown, its fleece slot tinted with the wool's colour. Lives on the species prefab.
    /// </summary>
    public sealed class AnimalCoat : MonoBehaviour
    {
        [Tooltip("Coats from the full fleece down to shorn.")]
        public SkinnedMeshRenderer[] coats = new SkinnedMeshRenderer[0];
        [Tooltip("Least growth (0..1) each coat is shown from, in the same order.")]
        public float[] from = { .8f, .45f, .2f, 0 };
        [Tooltip("Material slot of the fleece, tinted with the wool's colour.")]
        public int woolSlot = 1;
        MaterialPropertyBlock block;
        int stage = -1, tint = -1;

        public void Show(float growth, int colour)
        {
            if (coats.Length == 0) return;
            int s = coats.Length - 1;
            for (int i = 0; i < coats.Length && i < from.Length; i++) if (growth >= from[i]) { s = i; break; }
            if (s == stage && colour == tint) return;
            stage = s; tint = colour;
            for (int i = 0; i < coats.Length; i++) if (coats[i]) coats[i].enabled = i == s;
            block ??= new MaterialPropertyBlock();
            block.Clear(); block.SetColor("_Color", Items.Colour(colour));
            if (coats[s] && woolSlot < coats[s].sharedMaterials.Length) coats[s].SetPropertyBlock(block, woolSlot);
        }
    }
}

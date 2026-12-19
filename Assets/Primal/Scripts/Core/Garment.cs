using UnityEngine;

namespace Primal
{
    /// <summary>A worn garment that can be cut to fit a wounded body: shows its whole mesh, or a trimmed copy of it.</summary>
    public sealed class Garment : MonoBehaviour
    {
        public Mesh intact;
        public bool ownsIntact;
        public bool sameRig = true; // false: bones are in the garment's own order, so limb trimming does not apply
        Mesh cut;

        /// <summary>Shows only <paramref name="remaining"/>, taking ownership of it; null shows the whole garment again.</summary>
        public void Wear(Mesh remaining)
        {
            GetComponent<SkinnedMeshRenderer>().sharedMesh = remaining ? remaining : intact;
            if (cut) Destroy(cut);
            cut = remaining;
        }

        void OnDestroy() { if (cut) Destroy(cut); if (ownsIntact && intact) Destroy(intact); }
    }
}

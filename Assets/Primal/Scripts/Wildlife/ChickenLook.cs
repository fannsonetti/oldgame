using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Hen or rooster. Both meshes share one rig in Chicken.fbx; the animal's id picks one, so every machine agrees
    /// without sending anything. About one bird in four is a rooster, a little bigger.
    /// </summary>
    public sealed class ChickenLook : MonoBehaviour
    {
        public Renderer hen, rooster;
        public Material roosterMaterial;
        public float roosterScale = 1.1f;

        void Start()
        {
            var animal = GetComponent<Animal>();
            bool male = animal && animal.id % 4 == 1;
            if (hen) hen.enabled = !male;
            if (rooster) { rooster.enabled = male; if (roosterMaterial) rooster.sharedMaterial = roosterMaterial; }
            if (male && transform.childCount > 0) transform.GetChild(0).localScale *= roosterScale;
        }
    }
}

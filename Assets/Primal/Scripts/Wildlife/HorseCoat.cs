using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Bay, dun, chestnut or grey: one shared UV layout, so the coat is only a material. The animal's id picks it,
    /// so every machine agrees without sending anything (as <see cref="ChickenLook"/>).</summary>
    public sealed class HorseCoat : MonoBehaviour
    {
        public Renderer body;
        public Material[] coats = new Material[0];

        void Start()
        {
            var animal = GetComponent<Animal>();
            if (body && coats.Length > 0 && animal) body.sharedMaterial = coats[((animal.id % coats.Length) + coats.Length) % coats.Length];
        }
    }
}

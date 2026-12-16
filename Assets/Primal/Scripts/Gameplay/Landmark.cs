using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Marks a destructible landmark in the scene (baked by the grassland pass). Everything without one is permanent.
    /// (In its own file: Unity only keeps a component whose class matches its file's name.)</summary>
    public sealed class Landmark : MonoBehaviour
    {
        public int id; public string type; public bool named;
    }
}

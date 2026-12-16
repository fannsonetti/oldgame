using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>One 64 metre cell whose objects are authored in the scene.</summary>
    public sealed class ScatterAuthoringRegion : MonoBehaviour
    {
        public int chunkX, chunkZ;
        [Tooltip("Only large environmental objects are authored; small ground items remain procedural.")]
        public bool environmentOnly;
    }
}

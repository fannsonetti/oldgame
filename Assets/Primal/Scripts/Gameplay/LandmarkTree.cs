using UnityEngine;

namespace Primal.Gameplay
{
    [RequireComponent(typeof(TrunkShape), typeof(CapsuleCollider))]
    public sealed class LandmarkTree : MonoBehaviour
    {
        public int sourceId;
    }
}

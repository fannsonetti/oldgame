using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Identity and original scatter prototype for an editable world object.</summary>
    public sealed class ScatterAuthoringItem : MonoBehaviour
    {
        public enum ResourceKind { Pine, Broadleaf, Dead, Bush, Berry, Rock, Stick, Flint, Acacia, Tall, Fern, Reed, Shrub, Cactus, Roots, Flower, Mushroom, TallGrass, Stump, Log, Bone, Cattail, Sedge, Lily, Herb }
        [HideInInspector] public int id;
        public ResourceKind kind;
        [HideInInspector] public int variant;
        [HideInInspector] public bool hasOriginalPosition;
        [HideInInspector] public Vector3 originalPosition;

    }
}

using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>A landmark trunk lying in the world (a fallen tree, a log bridge), worked like felled timber.</summary>
    public sealed class LandmarkLog : MonoBehaviour
    {
        public int sourceId;
        /// <summary>Its axis, root end to top, in its own frame.</summary>
        public Vector3 start, end;
        /// <summary>Radius at each end (unscaled).</summary>
        public float r0 = .55f, r1 = .22f;
    }
}

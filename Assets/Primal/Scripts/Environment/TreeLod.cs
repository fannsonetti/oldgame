using UnityEngine;

namespace Primal
{
    /// <summary>The LOD1..LOD3 children a tree carries (built by TreeLodBuilder).</summary>
    public static class TreeLod
    {
        public static bool IsLod(string name) => name == "LOD1" || name == "LOD2" || name == "LOD3";

        /// <summary>Leaves only the full-detail parts. A tree about to be notched or felled edits and re-parents those, and the
        /// reduced meshes know nothing of the cut, so it stays at full detail from then on.</summary>
        public static void Strip(Transform tree)
        {
            var group = tree.GetComponent<LODGroup>(); if (!group) return;
            Object.DestroyImmediate(group); // immediately: felling walks the children right after
            for (int i = tree.childCount - 1; i >= 0; i--)
            {
                var child = tree.GetChild(i); if (!IsLod(child.name)) continue;
                child.SetParent(null, false); child.gameObject.SetActive(false); Object.Destroy(child.gameObject);
            }
        }
    }
}

using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>An artifact placed by hand in the world scene (prefabs in Assets/Primal/Prefabs/Artifacts). The save remembers it as
    /// taken under its <see cref="Landmark"/>'s id, which the editor gives every placed copy. It does not come back: everything an
    /// artifact teaches can also be worked out from materials.
    /// (In its own file: Unity only keeps a component whose class matches its file's name.)</summary>
    [SelectionBase, RequireComponent(typeof(Landmark))]
    public sealed class LandmarkArtifact : MonoBehaviour
    {
        public ItemId item;
    }
}

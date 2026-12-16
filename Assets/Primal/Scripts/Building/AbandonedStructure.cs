using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A building piece or furniture left by an older people, placed by hand in the world scene (prefabs in Assets/Primal/Prefabs/
    /// Abandoned; scale is ignored). Each world puts it up once, under <see cref="key"/>; from then on its damage and destruction are the
    /// save's. It stands wherever it is put, at any tilt, and breaks up into a fragment to study. The editor gives every placed copy
    /// its own key. (In its own file: Unity only keeps a component whose class matches its file's name.)
    /// </summary>
    [AddComponentMenu("Primal/Abandoned Structure"), SelectionBase]
    public sealed class AbandonedStructure : MonoBehaviour
    {
        [Tooltip("Identifies this structure in saves. Filled in by the editor; never change it once worlds exist.")] public string key;
        public BuildingDefinition definition;
        [Range(.05f, 1), Tooltip("How much of its strength is left: lower breaks up in fewer blows.")] public float condition = .4f;

        public BuildingRecord Record(uint id)
        {
            var parts = definition.Components;
            return new BuildingRecord
            {
                id = id, def = definition.id, position = transform.position, rotation = transform.rotation, health = Mathf.Max(1, definition.maxHealth * condition),
                placed = parts.Length, seated = parts.Length > 0 ? parts[parts.Length - 1].hits : 0, abandoned = true, separateSpit = definition.fuelled, starterFuel = true,
            };
        }
    }
}

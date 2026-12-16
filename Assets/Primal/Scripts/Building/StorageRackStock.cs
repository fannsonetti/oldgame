using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Put this on an empty object in the world scene to place a finished storage rack with logs and carcasses already on it.
    /// The object's position and yaw are the rack's. Each entry is laid on the shelf in order by the same rules players meet
    /// (an entry that does not fit is skipped and logged). A world seeds each stock once, under <see cref="key"/>; later
    /// changes (taking things off, dismantling the rack) are the save's.
    /// </summary>
    [AddComponentMenu("Primal/Storage Rack Stock")]
    public sealed class StorageRackStock : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("Log, or Carcass.")] public ItemId item;
            [Tooltip("Log: length in metres (0.6 to 2.0).")] public float length;
            [Tooltip("Log: diameter in metres.")] public float diameter;
            [Tooltip("Carcass: species name as in the animal catalogue, for example Wolf.")] public string species;
        }

        [Tooltip("Identifies this stock in saves. Leave unique; never change once worlds exist.")] public string key;
        public Entry[] items = { new Entry { item = ItemId.Log, length = 1.8f, diameter = .22f } };

        public string Key => string.IsNullOrEmpty(key) ? name + "@" + Mathf.RoundToInt(transform.position.x) + "," + Mathf.RoundToInt(transform.position.z) : key;

        public ItemStack Stack(Entry e)
        {
            if (e.item == ItemId.Log)
            {
                float length = Mathf.Max(.1f, e.length), r = Mathf.Max(.02f, e.diameter * .5f);
                return new ItemStack { item = ItemId.Log, count = 1, timber = new TimberData { r0 = r, r1 = r, height = length, y0 = 0, y1 = length } };
            }
            return new ItemStack { item = e.item, count = 1, food = e.item == ItemId.Carcass ? FoodData.Carcass(e.species) : null };
        }

        /// <summary>Authority: adds the rack to the world and lays everything on it.</summary>
        public void Seed(BuildingWorld world, List<BuildingRecord> into, uint id, Func<uint> nextLoadId)
        {
            var def = BuildingDefinition.Find("storage_rack");
            if (!def) return;
            var record = new BuildingRecord { id = id, def = def.id, position = transform.position, rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0), health = def.maxHealth,
                placed = def.Components.Length, seated = def.Components.Length > 0 ? def.Components[def.Components.Length - 1].hits : 0 };
            into.Add(record);
            var piece = world.SpawnSeeded(record);
            if (!piece) return;
            foreach (var e in items)
            {
                var stack = Stack(e);
                if (StorageRack.Add(piece, stack, nextLoadId(), out var why) == null) Debug.LogWarning($"[Primal] Storage rack stock '{Key}': {e.item} {e.length:F2}x{e.diameter:F2} {e.species} skipped: {why}", this);
            }
            piece.Refresh();
        }

        // what the stock will look like: the rack's bay, and each entry's box where it would lie
        void OnDrawGizmosSelected()
        {
            var def = BuildingDefinition.Find("storage_rack"); if (!def) return;
            var bay = def.bay;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0, transform.eulerAngles.y, 0), Vector3.one);
            Gizmos.color = new Color(.4f, .8f, 1f, .5f);
            for (int lv = 0; lv < bay.shelves.Length; lv++)
                Gizmos.DrawWireCube(new Vector3(0, bay.shelves[lv] + bay.Clear(lv) * .5f, 0), new Vector3(bay.maxLength, bay.Clear(lv), bay.shelfHalfDepth * 2));
            var laid = new List<RackLoad>();
            foreach (var e in items)
            {
                var size = StorageRack.Measure(Stack(e), out _, out _);
                bool fits = StorageRack.Fit(bay, laid, size, out int level, out float z, out _);
                Gizmos.color = fits ? new Color(.3f, 1f, .3f, .9f) : new Color(1f, .3f, .3f, .9f);
                if (!fits) continue;
                var centre = new Vector3(0, bay.shelves[level] + size.y * .5f, z);
                Gizmos.DrawWireCube(centre, size);
                laid.Add(new RackLoad { level = level, position = centre, size = size });
            }
        }
    }
}

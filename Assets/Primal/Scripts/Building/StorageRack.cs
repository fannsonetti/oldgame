using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>One log or carcass lying on a storage rack. <see cref="position"/> is the centre of its box in the rack's frame;
    /// the box is <see cref="size"/> = (length along x, height, width along z) once <see cref="rotation"/> lays the mesh down.</summary>
    [Serializable]
    public sealed class RackLoad
    {
        public uint id;
        public ItemId item;
        public TimberData timber;
        public FoodData food;
        public int level;
        public Vector3 position, size;
        public Quaternion rotation = Quaternion.identity;
        public ItemStack Stack => new ItemStack { item = item, count = 1, timber = timber, food = food };
    }

    /// <summary>
    /// Logs and carcasses on a storage rack. Everything is decided from the real size of the thing: it must be long enough to
    /// rest on both supports, thin enough to clear the leaning legs at its own height, and fit in a free stretch of the
    /// shelf. The authority also refuses anything that would overlap the world. The pose is saved with the load, so it never moves.
    /// A log holder keeps its logs the same way, but stacks them (see <see cref="LogHolder"/>).
    /// </summary>
    internal static class StorageRack
    {
        public static bool Supports(ItemId item) => item == ItemId.Log || item == ItemId.Carcass;

        public static RackLoad At(BuildingPiece rack, uint id)
        {
            var all = rack.state.stored;
            if (all != null) foreach (var l in all) if (l != null && l.id == id) return l;
            return null;
        }

        public static List<RackLoad> All(BuildingPiece rack)
        {
            var list = new List<RackLoad>();
            if (rack.state.stored != null) foreach (var l in rack.state.stored) if (l != null && l.id != 0 && Supports(l.item)) list.Add(l);
            return list;
        }

        /// <summary>The stack this rack could hold, or null if the thing is not carryable storage.</summary>
        static bool Valid(ref ItemStack stack)
        {
            stack.count = 1;
            if (stack.item == ItemId.Log) { stack.timber = TimberData.Checked(stack.timber); stack.food = null; return true; }
            if (stack.item != ItemId.Carcass) return false;
            stack.food = FoodData.Checked(stack.food); stack.timber = null;
            return stack.food != null && stack.food.Whole && stack.food.Config.hauled;
        }

        // ------------------------------------------------------------------ the thing's own size
        static object cacheKey; static Vector3 cacheSize; static Quaternion cacheLay; static Vector3 cacheCentre;

        /// <summary>Mesh (and its materials) the rack shows for a load. The caller owns the mesh.</summary>
        public static Mesh Mesh(ItemStack stack, out Material[] materials)
        {
            if (stack.item == ItemId.Log)
            {
                var yard = UnityEngine.Object.FindObjectOfType<TimberYard>();
                materials = yard ? yard.CarryMaterialsFor(stack.timber) : new[] { ItemModels.HeldMaterial(ItemId.Log), ItemModels.HeldMaterial(ItemId.Log), ItemModels.HeldMaterial(ItemId.Log) };
                return TimberData.Checked(stack.timber).Mesh();
            }
            var mesh = FoodLook.ItemMesh(stack, out var material); materials = new[] { material };
            return stack.item == ItemId.Carcass ? Folded(mesh) : mesh;
        }

        const float Fold = .5f;

        /// <summary>The model is in its standing pose; a carcass put on a shelf is limp, legs folded in, so it is squeezed across its length.</summary>
        static Mesh Folded(Mesh mesh)
        {
            var b = mesh.bounds; int a = 0;
            for (int i = 1; i < 3; i++) if (b.size[i] > b.size[a]) a = i;
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++)
                for (int k = 0; k < 3; k++) if (k != a) v[i][k] = b.center[k] + (v[i][k] - b.center[k]) * Fold;
            mesh.vertices = v; mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>How the thing lies on a rack: its longest side along x, its thinnest upright, the rest across. Returns its box (length, height, width).</summary>
        public static Vector3 Measure(ItemStack stack, out Quaternion lay, out Vector3 centre)
        {
            object key = stack.item == ItemId.Log ? (object)stack.timber : stack.food;
            if (key != null && ReferenceEquals(key, cacheKey)) { lay = cacheLay; centre = cacheCentre; return cacheSize; }
            var mesh = Mesh(stack, out _);
            var b = mesh.bounds; var s = b.size; centre = b.center;
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh); else UnityEngine.Object.DestroyImmediate(mesh);
            int a = 0, c = 0;
            for (int i = 1; i < 3; i++) { if (s[i] > s[a]) a = i; if (s[i] < s[c]) c = i; }
            if (a == c) c = (a + 1) % 3;
            int m = 3 - a - c;
            var cols = new Vector3[3]; cols[a] = Vector3.right; cols[c] = Vector3.up; cols[m] = Vector3.forward;
            // a mirror image is not a rotation: turn the long axis the other way round instead
            if (Vector3.Dot(Vector3.Cross(cols[0], cols[1]), cols[2]) < 0) cols[a] = -cols[a];
            lay = Quaternion.LookRotation(cols[2], cols[1]);
            var size = new Vector3(s[a], s[c], s[m]);
            cacheKey = key; cacheSize = size; cacheLay = lay; cacheCentre = centre;
            return size;
        }

        // ------------------------------------------------------------------ the shelf
        /// <summary>Where a box of this size would lie across the shelf, or why it cannot.</summary>
        public static bool Fit(StorageBay bay, IList<RackLoad> loads, Vector3 size, out int level, out float z, out string refusal)
        {
            level = 0; z = 0; refusal = "No room left on the rack";
            float length = size.x, height = size.y, width = size.z;
            if (length > bay.maxLength) { refusal = "Too long for the rack"; return false; }
            bool reachesPosts = length * .5f > bay.postX;
            string why = null;
            for (int lv = 0; lv < bay.shelves.Length; lv++)   // lowest shelf first: heavy things low
            {
                if (height > bay.Clear(lv)) { why = why ?? "Too bulky for the rack"; continue; }
                float clear = bay.shelfHalfDepth;
                if (reachesPosts) clear = Mathf.Min(clear, bay.postHalfDepth - bay.taper * (bay.shelves[lv] + height));
                if (width > 2 * clear) { why = why ?? "Too thick to fit between the posts"; continue; }
                var spans = new List<Vector2>();
                foreach (var l in loads) if (l.level == lv) spans.Add(new Vector2(l.position.z - l.size.z * .5f - bay.gap, l.position.z + l.size.z * .5f + bay.gap));
                // packed from the -z side, so a shelf with room for several never has its first load blocking the rest
                spans.Sort((p, q) => p.x.CompareTo(q.x));
                float start = -clear;
                foreach (var s in spans) { if (start + width <= s.x) break; start = Mathf.Max(start, s.y); }
                if (start + width > clear + 1e-4f) { why = "No room left on the rack"; continue; }
                level = lv; z = start + width * .5f; refusal = null;
                return true;
            }
            refusal = why ?? "No room left on the rack";
            return false;
        }

        /// <summary>The load this stack would become (no id yet), or null and why not.</summary>
        static RackLoad Lay(BuildingPiece rack, ItemStack stack, List<RackLoad> loads, out string refusal)
        {
            refusal = "Nothing to store";
            if (!rack || !rack.Complete || !rack.def.IsStorageRack) return null;
            if (rack.def.IsLogHolder && stack.item != ItemId.Log) { refusal = "Only logs go here"; return null; }
            if (!Valid(ref stack)) return null;
            var bay = rack.def.bay; var load = new RackLoad { item = stack.item, timber = stack.timber, food = stack.food };
            if (rack.def.IsLogHolder)
            {
                if (!LogHolder.Fit(bay, loads, stack.timber, out load.position, out load.rotation, out refusal)) return null;
                load.size = new Vector3(stack.timber.Length, stack.timber.Diameter, stack.timber.Diameter);
                return load;
            }
            load.size = Measure(stack, out load.rotation, out _);
            if (!Fit(bay, loads, load.size, out load.level, out float z, out refusal)) return null;
            load.position = new Vector3(0, bay.shelves[load.level] + load.size.y * .5f, z);
            return load;
        }

        /// <summary>Whether this stack would fit the shelf now (ignores what else is in the world; the authority checks that too).</summary>
        public static bool Fits(BuildingPiece rack, ItemStack stack, out string refusal) => Lay(rack, stack, All(rack), out refusal) != null;

        /// <summary>Lays a log or carcass on the rack. Null (with the reason) when it cannot go.</summary>
        public static RackLoad Add(BuildingPiece rack, ItemStack stack, uint id, out string refusal)
        {
            var loads = All(rack); var load = Lay(rack, stack, loads, out refusal);
            if (load == null) return null;
            load.id = id;
            if (Blocked(rack, load)) { refusal = "Something is in the way"; return null; }
            loads.Add(load);
            rack.state.stored = loads.ToArray();
            return load;
        }

        /// <summary>Whether a load can be taken now: a stacked log under others stays until they are off it.</summary>
        public static bool Free(BuildingPiece rack, RackLoad load) => !rack.def.IsLogHolder || LogHolder.Free(rack.def.bay, All(rack), load);

        public static ItemStack Take(BuildingPiece rack, uint id)
        {
            var load = At(rack, id);
            if (load == null || !Free(rack, load)) return default;
            var loads = All(rack); loads.Remove(load);
            rack.state.stored = loads.Count == 0 ? null : loads.ToArray();
            return load.Stack;
        }

        static readonly Collider[] hits = new Collider[24];
        static bool Blocked(BuildingPiece rack, RackLoad load)
        {
            Physics.SyncTransforms();
            var half = Vector3.Max(load.size * .5f - Vector3.one * .01f, Vector3.one * .01f);
            int n = Physics.OverlapBoxNonAlloc(rack.transform.TransformPoint(load.position), half, hits, rack.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i];
                if (!c || c.GetComponentInParent<BuildingPiece>() == rack || c.GetComponentInParent<AnatomicalHealth>() || c.GetComponentInParent<FoodBody>()) continue;
                return true;
            }
            return false;
        }

        /// <summary>The load the ray rests on, nearest first, or null.</summary>
        public static RackLoad Aimed(BuildingPiece rack, Ray ray)
        {
            var t = rack.transform;
            var local = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformDirection(ray.direction));
            if (rack.def.IsLogHolder) return LogHolder.Aimed(All(rack), local);
            RackLoad best = null; float nearest = float.MaxValue;
            foreach (var l in All(rack))
            {
                var box = new Bounds(l.position, l.size + Vector3.one * .06f);
                if (box.IntersectRay(local, out float d) && d < nearest) { nearest = d; best = l; }
            }
            return best;
        }
    }
}

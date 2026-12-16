using System.Collections.Generic;
using System.Reflection;
using Primal.Gameplay;
using Primal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Adds to the saved MainMenu scene, without regenerating it: the game's meadow grass around the camp, log seats at the fire,
    /// pelts on the drying rack, and a marker for each of the five survivor places. Whatever was moved by hand stays where it is;
    /// "Camp Dressing" (grass, logs, pelts) is replaced on every run, "Camp Seats" markers are only created when missing.
    /// </summary>
    public static class PrimalMenuCampDressing
    {
        const string DressingName = "Camp Dressing", SeatsName = "Camp Seats";
        const int GrassCount = 170;

        [MenuItem("PRIMAL/Menu Camp/Re-scatter meadow grass only")]
        public static void Regrass()
        {
            var props = GameObject.Find("Props")?.transform; var root = GameObject.Find(DressingName)?.transform;
            if (!props || !root) { Debug.LogError("[Primal] Run Dress Saved Scene first."); return; }
            var old = root.Find("Meadow grass"); if (old) Object.DestroyImmediate(old.gameObject);
            Grass(root, props, Seats(props));
            EditorSceneManager.MarkSceneDirty(props.gameObject.scene);
        }

        static Transform Piece(Transform props, string prefix)
        {
            foreach (Transform t in props) if (t.name.StartsWith(prefix)) return t;
            return null;
        }

        [MenuItem("PRIMAL/Menu Camp/Dress Saved Scene (grass, log seats, pelts, seats)")]
        public static void Dress()
        {
            var props = GameObject.Find("Props")?.transform;
            if (!props) { Debug.LogError("[Primal] Open MainMenu first (no Props object)."); return; }
            var old = GameObject.Find(DressingName); if (old) Object.DestroyImmediate(old);
            var root = new GameObject(DressingName).transform; root.SetParent(props.parent, false);

            var seats = Seats(props);
            LogSeats(root, seats);
            Pelts(props);
            Grass(root, props, seats);
            EditorSceneManager.MarkSceneDirty(props.gameObject.scene);
        }

        // ------------------------------------------------------------------ the five places
        static Transform[] Seats(Transform props)
        {
            var group = GameObject.Find(SeatsName)?.transform;
            if (!group) group = new GameObject(SeatsName).transform;
            var made = new Transform[CampSeating.Count];
            foreach (var m in group.GetComponentsInChildren<CampSeatMarker>()) made[m.slot] = m.transform;

            var fire = Vector3.zero;
            var beds = new List<Transform>(); foreach (Transform t in props) if (t.name.StartsWith("Straw bed")) beds.Add(t);
            beds.Sort((a, b) => b.position.z.CompareTo(a.position.z)); // the far one first: it opens toward the camera, so it is the seat the menu sees
            var bench = Piece(props, "Primitive workbench");

            void Mark(int slot, CampActivity what, Vector3 at, float yaw)
            {
                if (made[slot]) return;
                var go = new GameObject($"Seat {slot} {what}"); go.transform.SetParent(group, false);
                go.transform.position = new Vector3(at.x, 0, at.z); go.transform.rotation = Quaternion.Euler(0, yaw, 0);
                go.AddComponent<CampSeatMarker>().slot = slot; go.GetComponent<CampSeatMarker>().activity = what;
                made[slot] = go.transform;
            }
            float Face(Vector3 from, Vector3 to) => Quaternion.LookRotation(new Vector3(to.x - from.x, 0, to.z - from.z)).eulerAngles.y;
            // log seats at the fire: the local player to the left (clear of the menu), another across the fire in the camera's view
            var s0 = new Vector3(-1.45f, 0, .45f); Mark(0, CampActivity.Sit, s0, Face(s0, fire));
            var s4 = new Vector3(.3f, 0, 1.5f); Mark(4, CampActivity.Sit, s4, Face(s4, fire));
            // a worker stands at the bench the way the game's pieces are used: the bench's facing points from them to the table
            if (bench) { var f = bench.rotation * Vector3.forward; Mark(2, CampActivity.Craft, bench.position - f * .75f, bench.eulerAngles.y); }
            // a sleeper stands at the bed's open edge facing away from it, then lies back onto it
            for (int i = 0; i < beds.Count && i < 2; i++)
            {
                var edge = beds[i].rotation * Vector3.right;
                Mark(i == 0 ? 1 : 3, CampActivity.Sleep, beds[i].position + edge * .58f, Quaternion.LookRotation(edge).eulerAngles.y);
            }
            return made;
        }

        // ------------------------------------------------------------------ log seats
        static void LogSeats(Transform root, Transform[] seats)
        {
            var group = new GameObject("Log seats").transform; group.SetParent(root, false);
            foreach (int slot in new[] { 0, 4 })
            {
                var at = seats[slot].position; var facing = Quaternion.Euler(0, seats[slot].eulerAngles.y, 0);
                // a log lying across the way its sitter faces, seat-high, as long as a bench
                var log = MenuCamp.PlaceItem(group, ItemId.Log, at, facing, CampSeating.SeatTop, false, 10 + slot);
                if (log) log.name = $"Log seat {slot}";
            }
            PrimalMenuSceneBuilder.FreezeCamp(group);
        }

        // ------------------------------------------------------------------ pelts on the drying rack
        static void Pelts(Transform props)
        {
            var rack = Piece(props, "Drying rack");
            if (!rack) return;
            for (int i = rack.childCount - 1; i >= 0; i--) if (rack.GetChild(i).name.EndsWith(" on hook")) Object.DestroyImmediate(rack.GetChild(i).gameObject);
            var drape = typeof(ItemStack).Assembly.GetType("Primal.Gameplay.DryingRack").GetMethod("Drape", BindingFlags.NonPublic | BindingFlags.Static);
            const int Hooks = 3; const float Step = .74f, RidgeHeight = 1.835f; // DryingRack (internal): three hooks, ridge pole over them
            var hung = new Transform[Hooks]; var species = new[] { "Wolf", "Rabbit", "Sheep" };
            for (int hook = 0; hook < Hooks; hook++)
            {
                var stack = new ItemStack { item = ItemId.Pelt, count = 1, food = new FoodData { species = species[hook], skinned = true } };
                var mesh = FoodLook.ItemMesh(stack, out var material);
                if (!mesh) continue;
                drape.Invoke(null, new object[] { mesh });   // thrown over the ridge pole, half falling down each side, as the game hangs it
                var go = new GameObject(species[hook] + " pelt on hook", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(rack, false);
                go.transform.localPosition = new Vector3((hook - 1) * Step, RidgeHeight, 0);
                go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = material;
                hung[hook] = go.transform;
            }
            // only these new children are frozen: the rack itself is already saved
            var holder = new GameObject("tmp").transform;
            foreach (var h in hung) if (h) h.SetParent(holder, true);
            PrimalMenuSceneBuilder.FreezeCamp(holder);
            foreach (var h in hung) if (h) h.SetParent(rack, true);
            Object.DestroyImmediate(holder.gameObject);
        }

        // ------------------------------------------------------------------ the game's meadow grass
        static void Grass(Transform root, Transform props, Transform[] seats)
        {
            var group = new GameObject("Meadow grass").transform; group.SetParent(root, false);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Primal/Resources/Vegetation/Seeding Meadow Grass.fbx");
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Primal/Resources/Vegetation/Meadow Grass.mat"); // as GrasslandFeatures.TallGrass dresses it
            if (!model || !material) { Debug.LogError("[Primal] Meadow grass assets missing."); return; }

            // the camp stays clear: keep off every piece, every seat and the ring of ground around the fire
            var keepOut = new List<Bounds>();
            foreach (Transform piece in props)
            {
                var b = new Bounds(piece.position, Vector3.zero);
                foreach (var r in piece.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                b.Expand(new Vector3(1.3f, 0, 1.3f)); keepOut.Add(b);
            }
            var terrain = GameObject.Find("Environment")?.transform.Find("Terrain");
            var hit = terrain ? terrain.gameObject.AddComponent<MeshCollider>() : null;

            var rng = new System.Random(1997); int placed = 0;
            for (int attempt = 0; attempt < 12000 && placed < GrassCount; attempt++)
            {
                float x = Mathf.Lerp(-8f, 8f, (float)rng.NextDouble()), z = Mathf.Lerp(-3.5f, 10f, (float)rng.NextDouble());
                var p = new Vector3(x, 0, z);
                if (Mathf.Sqrt(x * x / 11f + (z - 1.5f) * (z - 1.5f) / 13f) < 1f) continue;  // open ground around the fire: ellipse about 3.3 m by 3.6 m
                bool blocked = false;
                foreach (var b in keepOut) if (x > b.min.x && x < b.max.x && z > b.min.z && z < b.max.z) { blocked = true; break; }
                foreach (var s in seats) if (s && (new Vector3(s.position.x, 0, s.position.z) - p).sqrMagnitude < 1.6f) { blocked = true; break; }
                if (blocked) continue;
                float y = 0;
                if (hit && Physics.Raycast(new Vector3(x, 30, z), Vector3.down, out var ray, 60f)) y = ray.point.y;
                var clump = (GameObject)PrefabUtility.InstantiatePrefab(model, group);
                float height = Mathf.Lerp(.55f, 1.0f, (float)rng.NextDouble());
                clump.transform.SetPositionAndRotation(new Vector3(x, y - .02f, z), Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0));
                clump.transform.localScale *= height;   // on top of the model's own import scale, as GrasslandFeatures.TallGrass does
                foreach (var r in clump.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = material;
                clump.name = "Meadow grass";
                placed++;
            }
            if (hit) Object.DestroyImmediate(hit);
            Debug.Log($"[Primal] Menu camp dressed: {placed} grass clumps");
        }
    }
}

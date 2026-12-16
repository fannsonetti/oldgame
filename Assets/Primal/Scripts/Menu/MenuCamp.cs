using Primal.Gameplay;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// The menu's primitive camp, built from the game's own pieces and item models: fire and spit at this object's origin, a lean-to
    /// with a straw bed, a workbench, a drying rack, log and stone seats, and what a few days of living there leaves lying around
    /// (see CampSeating for where the survivors work, sit and sleep). Everything is placed by hand; nothing here is random.
    /// </summary>
    public sealed class MenuCamp : MonoBehaviour
    {
        uint nextId = 1;

        void Start() { if (transform.childCount == 0) Build(); } // normally saved in the scene already (PrimalMenuSceneBuilder)

        /// <summary>Places every camp piece and item as children. Editor-time; the builder then saves their meshes and materials.</summary>
        public void Build()
        {
            Piece("campfire", Vector3.zero, 0); Piece("cooking_spit_1", Vector3.zero, 0, true);
            Piece("lean_to", CampSeating.FrontLeanTo, CampSeating.TentYaw); Piece("lean_to", CampSeating.BackLeanTo, CampSeating.TentYaw + 180);
            Piece("bed", CampSeating.FrontLeanTo, CampSeating.FrontBedYaw); Piece("bed", CampSeating.BackLeanTo, CampSeating.BackBedYaw);
            Piece("crafting_station", CampSeating.BenchAt, CampSeating.BenchYaw);
            Piece("drying_rack", new Vector3(-2.8f, 0, 5.6f), 10);

            // seats: a log lying across the way its sitter faces, a stone right of the fire
            Item(ItemId.Log, CampSeating.Position(0), CampSeating.Rotation(0), .4f, false, 10);
            Item(ItemId.Stone, CampSeating.Position(4), CampSeating.Rotation(4), CampSeating.SeatTop, true, 2);

            // the chopping log, and the wood already split from one like it
            Item(ItemId.Log, CampSeating.ChopTarget, Quaternion.Euler(0, 160, 0), .42f, false, 13);
            for (int i = 0; i < 4; i++) Item(ItemId.Wood, new Vector3(2.3f + (i % 2) * .08f, (i / 2) * .12f, 2.1f + i * .1f), Quaternion.Euler(0, 75 + i * 19, 0), 0, false, 40 + i);
            for (int i = 0; i < 3; i++) Item(ItemId.Wood, new Vector3(-.4f + i * .07f, i * .1f, 1.6f), Quaternion.Euler(0, 20 + i * 15, 0), 0, false, 50 + i); // fire wood within reach of the stone seat

            // on and around the bench: the work in hand
            Item(ItemId.Stick, CampSeating.BenchAt + new Vector3(-.15f, .98f, .2f), Quaternion.Euler(0, 40, 0), 0, false, 60);
            Item(ItemId.Fiber, new Vector3(-2.3f, 0, 4.7f), Quaternion.Euler(0, 40, 0), 0, false, 61);
            Item(ItemId.Fiber, new Vector3(-2.1f, 0, 4.4f), Quaternion.Euler(0, 200, 0), 0, false, 62);
            Item(ItemId.Flint, new Vector3(-.2f, 0, 3.4f), Quaternion.Euler(0, 15, 0), 0, false, 63);
            Item(ItemId.Stone, new Vector3(-2.4f, 0, 3.6f), Quaternion.Euler(0, 20, 0), .5f, true, 31);

            // the day's food and gear, left where it was last used
            Item(ItemId.Berries, new Vector3(-.4f, 0, 1.5f), Quaternion.identity, 0, false, 70);
            Item(ItemId.RawMeat, new Vector3(.9f, 0, -.9f), Quaternion.Euler(0, 80, 0), 0, false, 71);
            Item(ItemId.Spear, new Vector3(2.5f, 0, -.1f), Quaternion.Euler(0, -35, 0), 0, false, 72);
            Item(ItemId.Club, new Vector3(-1.4f, 0, -.6f), Quaternion.Euler(0, 70, 0), 0, false, 73);
            Item(ItemId.Stone, new Vector3(-.9f, 0, -1.0f), Quaternion.Euler(0, 20, 0), 0, false, 75);
            Item(ItemId.Stick, new Vector3(.5f, 0, 5.4f), Quaternion.Euler(0, 105, 0), 0, false, 76);
        }

        void Piece(string name, Vector3 at, float yaw, bool fuelled = false)
        {
            var def = BuildingDefinition.Find(name);
            if (!def) { Debug.LogWarning("[Primal] Menu camp: no building " + name); return; }
            int n = def.Components.Length;
            var record = new BuildingRecord { id = nextId++, def = def.id, position = transform.TransformPoint(at), rotation = transform.rotation * Quaternion.Euler(0, yaw, 0),
                health = def.maxHealth, separateSpit = fuelled || def.fuelled, placed = n, seated = n > 0 ? def.Components[n - 1].hits : 0 };
            BuildingPiece.Create(def, record, transform);
        }

        /// <summary>One item model resting on the ground at <paramref name="at"/>, scaled so its thickness (or height) is <paramref name="size"/> (0: as is);
        /// its long side lies across the facing of <paramref name="facing"/>.</summary>
        void Item(ItemId item, Vector3 at, Quaternion facing, float size, bool byHeight, int seed) => PlaceItem(transform, item, at, facing, size, byHeight, seed);

        /// <summary>Same placement for any parent (used by the editor tools that dress the saved scene).</summary>
        public static GameObject PlaceItem(Transform parent, ItemId item, Vector3 at, Quaternion facing, float size, bool byHeight, int seed)
        {
            var mesh = ItemModels.Build(item, new System.Random(seed));
            if (!mesh) return null;
            var go = new GameObject(item + " (camp)", typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(item);
            go.transform.SetParent(parent, false);
            var b = mesh.bounds.size;
            Vector3 axis = b.y >= b.x && b.y >= b.z ? Vector3.up : b.x >= b.z ? Vector3.right : Vector3.forward;
            if (size > 0 && byHeight) go.transform.localScale = Vector3.one * size / b.y;
            else if (size > 0) // a seat log: seat-thick, but only as long as a bench
            {
                var s = new Vector3(size / b.x, size / b.y, size / b.z);
                float along = Vector3.Dot(axis, Vector3.one) > 0 ? Vector3.Dot(axis, b) : 0;
                s = Vector3.Scale(s, Vector3.one - axis) + axis * (1.5f / along);
                go.transform.localScale = s;
            }
            // lay the longest axis flat across the facing (a stone is left upright)
            go.transform.rotation = byHeight ? facing : facing * Quaternion.FromToRotation(axis, Vector3.right);
            var r = go.GetComponent<MeshRenderer>().bounds;
            var target = parent.TransformPoint(at);
            go.transform.position += new Vector3(target.x - r.center.x, target.y - r.min.y, target.z - r.center.z);
            return go;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum BuildCategory { Foundations, Walls, Frames, Roofs, Access, Fencing, Camp }
    public enum PartShape { Box, Ramp, Corner }

    /// <summary>Kinds of attachment point. Two sockets join when either one's mates include the other's kind.</summary>
    [Flags] public enum SocketKind { None = 0, FloorSide = 1, Edge = 2, Corner = 4, RoofSide = 8, Door = 16, FenceEnd = 32, Campfire = 64, CookingSpit = 128 }

    /// <summary>
    /// One placeholder solid. Shapes span a unit cube scaled by size: a ramp rises toward +z, a corner toward (+x, +z).
    /// A part starts a component, which takes <see cref="count"/> of <see cref="item"/>; a <see cref="join"/>ed part belongs
    /// to the component before it (a ring of stones, a run of steps) and its own item is ignored.
    /// </summary>
    [Serializable] public struct BuildPart { public PartShape shape; public Vector3 center, size, euler; public Color color; public ItemId item; public int count; public bool join; public float minLogDiameter, maxLogDiameter; }

    /// <summary>
    /// An attachment point in the piece's frame. Forward points out of the joint; joined sockets face opposite ways and,
    /// unless either is anyYaw, run along the same line (their right axes are parallel).
    /// </summary>
    [Serializable] public struct BuildSocket
    {
        public SocketKind kind, mates; public Vector3 position, euler; public bool anyYaw;
        public bool Joins(BuildSocket other) => (mates & other.kind) != 0 || (other.mates & kind) != 0;
    }

    /// <summary>
    /// Where a storage rack lets carried things lie, in the piece's frame. Items lie lengthwise along x on a shelf, side by
    /// side along z. The corner posts lean together going up, so an item long enough to pass between them needs more depth
    /// the higher it sits: a thick log fits a low shelf and not a high one. Edit on the building asset.
    /// </summary>
    [Serializable] public sealed class StorageBay
    {
        [Tooltip("Top surface (y) of each shelf, lowest first.")] public float[] shelves = { .363f, .863f, 1.363f };
        [Tooltip("Thickness of a shelf; the clear height above one is the gap to the underside of the next.")] public float shelfThickness = .093f;
        [Tooltip("Clear height above the top shelf.")] public float topClear = .5f;
        [Tooltip("Half the depth (z) of a shelf.")] public float shelfHalfDepth = .311f;
        [Tooltip("Items longer than twice this reach the posts and must pass between them.")] public float postX = .65f;
        [Tooltip("Half-depth between the posts' inner faces at ground level.")] public float postHalfDepth = .252f;
        [Tooltip("Half-depth lost per metre of height, as the posts lean together.")] public float taper = .0617f;
        [Tooltip("Longest item (along x). Anything longer is refused.")] public float maxLength = 2.6f;
        [Tooltip("Space kept between neighbours.")] public float gap = .02f;
        public Vector3 Centre => new Vector3(0, shelves.Length > 0 ? shelves[shelves.Length / 2] : 0, 0);
        public float Clear(int level) => level + 1 < shelves.Length ? shelves[level + 1] - shelfThickness - shelves[level] : topClear;
    }

    /// <summary>One thing carried to a blueprint and set in place: parts [first, first + parts), the material it takes, and the blows to secure it.</summary>
    public struct BuildComponent
    {
        public int first, parts; public ItemId item; public int amount, hits; public Bounds bounds;
        public float minLogDiameter, maxLogDiameter;
        public bool AcceptsLog(float diameter) => !float.IsNaN(diameter) && !float.IsInfinity(diameter) && diameter >= minLogDiameter && (maxLogDiameter <= 0 || diameter <= maxLogDiameter);
        public string LogRequirement => maxLogDiameter > 0 ? $"Log diameter {minLogDiameter * 100:F0}–{maxLogDiameter * 100:F0} cm" : $"Log diameter at least {minLogDiameter * 100:F0} cm";
    }

    /// <summary>
    /// Everything the building system knows about one structure. Assets live in Resources/Building; adding one adds a
    /// structure to the hammer menu without touching code. Parts are listed in the order they are built.
    /// </summary>
    [CreateAssetMenu(menuName = "Primal/Building Definition")]
    public sealed class BuildingDefinition : ScriptableObject
    {
        [Tooltip("Stable save identifier. Never rename once worlds use it.")] public string id;
        public string displayName; [TextArea] public string description;
        public BuildCategory category; public int order;

        [Header("Components, in building order")]
        [Tooltip("Placeholder solids. Each part that is not joined to the one before starts a component with its own material.")]
        public BuildPart[] parts;
        public float maxHealth = 200;

        [Header("Attachment and placement")]
        public BuildSocket[] sockets;
        public bool allowTerrain = true, allowOnFloors = true, requireSnap, alignToSurface;
        [Tooltip("Steepest ground, in degrees, it may stand on.")] public float maxSlope = 30;
        [Tooltip("How far, in metres, the ground may fall away under its footprint before it floats.")] public float maxGap = .25f;

        [Header("Support")]
        [Tooltip("Stands on the ground by itself when its base touches it.")] public bool groundContact = true;
        [Tooltip("Support lost through this piece: a chain of pieces stands while the sum from the ground stays under 1.")] public float supportCost = .2f;

        [Header("Progression and climate (read by future systems)")]
        [Tooltip("Research key that unlocks it; empty = always known.")] public string research;
        [Range(0, 1)] public float insulation, shelter;
        [Tooltip("Restedness recovery multiplier. Zero means this structure cannot be slept in.")]
        [Range(0, 1)] public float sleepQuality;

        [Header("Doors and gates")]
        public bool openable; public Vector3 hinge;

        /// <summary>A ridge pole over two crossed pairs of posts, with three hooks: hang meat and pelts on it to dry.</summary>
        public bool IsDryingRack => id == "drying_rack";
        /// <summary>Keeps carried things lying on it (see <see cref="bay"/>): the shelved frame takes logs and carcasses, the log holder logs.</summary>
        public bool IsStorageRack => id == "storage_rack" || IsLogHolder;
        /// <summary>Bearers between two rows of stakes: logs only, stacked on one another (see <see cref="LogHolder"/>).</summary>
        public bool IsLogHolder => id == "log_holder";
        [Header("Carry storage (storage rack and log holder)")]
        public StorageBay bay = new StorageBay();
        /// <summary>A storage chest: 15 slots in BuildingRecord.workbench; its last component is the lid, hinged at <see cref="hinge"/> about x.</summary>
        public bool IsChest => id == "storage_chest";
        public bool IsSpit => id == "cooking_spit_1" || id == "cooking_spit_2";
        public int SpitComponent => Components.Length - 1;
        public Vector3 SpitPivot => parts[parts.Length - 1].center;
        public Vector2 SpitLimits => new Vector2(parts[0].center.x + parts[0].size.x * .5f, parts[1].center.x - parts[1].size.x * .5f);

        public bool IsGate => id == "gate" || id == "palisade_gate";
        public bool IsFencing => id == "fence" || id == "palisade" || IsGate;
        /// <summary>How far from a fence joint overlaps with the joined section are ignored: past the rails' crossing at a
        /// right-angle turn (a palisade's rails stand further out). Sharp hairpins still block on the inner logs.</summary>
        public float FenceJointClearance => id == "palisade" || id == "palisade_gate" ? .45f : .18f;

        // Both fence and gate ends connect at the centre of their shared post.
        public Vector3 SocketOffset(int i)
        {
            var socket = sockets[i];
            if (IsFencing && socket.kind == SocketKind.FenceEnd)
                socket.position.x = Components[socket.position.x < 0 ? 0 : 1].bounds.center.x;
            return socket.position;
        }

        [Header("Model (optional)")]
        [Tooltip("Resources path of a model whose children <id>_c<N> (or <id>_c<N>_anything) are each component's mesh. Empty = the placeholder solids. Colliders always come from the parts.")]
        public string model;
        [Tooltip("Resources path of the model's atlas texture.")] public string modelTexture;
        [Tooltip("Burns wood and thatch (a campfire): adds a CampfireFuel once built.")] public bool fuelled;

        [NonSerialized] GameObject modelAsset; [NonSerialized] Texture modelTex;
        public GameObject Model => modelAsset || string.IsNullOrEmpty(model) ? modelAsset : modelAsset = Resources.Load<GameObject>(model);
        public Texture ModelTexture => modelTex || string.IsNullOrEmpty(modelTexture) ? modelTex : modelTex = Resources.Load<Texture2D>(modelTexture);

        /// <summary>A named mesh of the model in the piece's frame, as a new mesh ready for the PS1 shaders (white, no wind).</summary>
        public Mesh ModelMesh(Func<string, bool> pick, Vector3 offset = default, string name = null)
        {
            var root = Model; if (!root) return null;
            var parts = new List<CombineInstance>();
            foreach (var f in root.GetComponentsInChildren<MeshFilter>())
                if (pick(f.name)) parts.Add(new CombineInstance { mesh = f.sharedMesh, transform = Matrix4x4.Translate(offset) * root.transform.worldToLocalMatrix * f.transform.localToWorldMatrix });
            if (parts.Count == 0) return null;
            var m = new Mesh { name = name ?? id };
            m.CombineMeshes(parts.ToArray(), true, true);
            var colors = new Color[m.vertexCount]; for (int i = 0; i < colors.Length; i++) colors[i] = new Color(1, 1, 1, 0); // the PS1 shaders multiply by vertex colour; alpha is wind sway
            m.colors = colors; m.RecalculateBounds();
            return m;
        }

        /// <summary>One model child, about its own origin (for fuel and other moving parts).</summary>
        public Mesh ModelPart(string child, out Vector3 origin)
        {
            origin = Vector3.zero; var root = Model; if (!root) return null;
            var t = root.transform.Find(child); if (!t) return null;
            origin = root.transform.InverseTransformPoint(t.position);
            var at = origin; return ModelMesh(n => n == child, -at, child);
        }

        bool ModelComponent(string n, int c) { if (fuelled && c != 0) return false; var key = id + "_c" + c; return n == key || n.StartsWith(key + "_"); }

        /// <summary>Whether a mesh of the model file belongs to the built piece (a fire's fuel does not).</summary>
        public bool IsModelled(string mesh) { for (int c = 0; c < Components.Length; c++) if (ModelComponent(mesh, c)) return true; return false; }

        public Bounds LocalBounds
        {
            get
            {
                var b = new Bounds(); bool any = false;
                if (parts != null) foreach (var p in parts) Encapsulate(ref b, ref any, p);
                return b;
            }
        }

        static void Encapsulate(ref Bounds b, ref bool any, BuildPart p)
        {
            var r = Quaternion.Euler(p.euler);
            for (int i = 0; i < 8; i++)
            {
                var c = p.center + r * Vector3.Scale(p.size, new Vector3((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2 & 1) - .5f));
                if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else b.Encapsulate(c);
            }
        }

        [NonSerialized] BuildComponent[] components; [NonSerialized] ItemStack[] costs;
        /// <summary>The components in building order.</summary>
        public BuildComponent[] Components
        {
            get
            {
                if (components != null) return components;
                var list = new List<BuildComponent>();
                for (int i = 0; i < parts.Length; i++)
                {
                    var p = parts[i];
                    if (p.join && list.Count > 0) { var last = list[list.Count - 1]; last.parts++; list[list.Count - 1] = last; continue; }
                    list.Add(new BuildComponent { first = i, parts = 1, item = p.item == ItemId.None ? ItemId.Wood : p.item, amount = Mathf.Max(1, p.count),
                        minLogDiameter = p.minLogDiameter > 0 ? p.minLogDiameter : .8f * Mathf.Min(p.size.x, Mathf.Min(p.size.y, p.size.z)), maxLogDiameter = p.maxLogDiameter });
                }
                for (int c = 0; c < list.Count; c++)
                {
                    var k = list[c]; var b = new Bounds(); bool any = false;
                    for (int i = k.first; i < k.first + k.parts; i++) Encapsulate(ref b, ref any, parts[i]);
                    k.bounds = b;
                    // a few blows for anything carried in the hands, one more for a long or heavy member
                    float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    k.hits = longest >= 2 || k.item == ItemId.Stone && k.amount >= 4 ? 3 : 2;
                    list[c] = k;
                }
                return components = list.ToArray();
            }
        }

        /// <summary>Everything it takes, by material, in the order first needed.</summary>
        public ItemStack[] Costs
        {
            get
            {
                if (costs != null) return costs;
                var list = new List<ItemStack>();
                foreach (var c in Components)
                {
                    int at = list.FindIndex(s => s.item == c.item);
                    if (at < 0) list.Add(new ItemStack { item = c.item, count = c.amount }); else { var s = list[at]; s.count += c.amount; list[at] = s; }
                }
                return costs = list.ToArray();
            }
        }

        public int TotalHits { get { int n = 0; foreach (var c in Components) n += c.hits; return n; } }

        void OnValidate() { components = null; costs = null; }

        // ------------------------------------------------------------------ catalog
        static BuildingDefinition[] all;
        static Dictionary<string, BuildingDefinition> byId;
        /// <summary>Every definition under Resources/Building, by category then order.</summary>
        public static BuildingDefinition[] All
        {
            get
            {
                if (all != null) return all;
                all = Resources.LoadAll<BuildingDefinition>("Building");
                Array.Sort(all, (a, b) => a.category != b.category ? a.category.CompareTo(b.category) : a.order.CompareTo(b.order));
                byId = new Dictionary<string, BuildingDefinition>();
                foreach (var d in all) if (!string.IsNullOrEmpty(d.id)) byId[d.id] = d;
                return all;
            }
        }
        public static BuildingDefinition Find(string id) { _ = All; return id != null && byId.TryGetValue(id, out var d) ? d : null; }
        /// <summary>Set by the research system when it exists. Until then everything is known.</summary>
        public static Func<string, bool> Researched;
        public bool Known => string.IsNullOrEmpty(research) || Researched == null || Researched(research);

        // ------------------------------------------------------------------ placeholder meshes
        /// <summary>Flat-shaded mesh of every part, for icons and the placement preview.</summary>
        public Mesh WholeMesh(Vector3 offset = default)
        {
            if (Model) { var m = ModelMesh(IsModelled, offset); if (m) return m; }
            var b = new MeshBuilder();
            if (parts != null) foreach (var p in parts) AddPart(b, p, offset);
            return b.ToMesh(id);
        }

        /// <summary>Flat-shaded mesh of one component's parts, mapped at about a metre per texture tile.</summary>
        public Mesh ComponentMesh(int component, Vector3 offset = default)
        {
            if (Model) { var m = ModelMesh(n => ModelComponent(n, component), offset, id + " component " + component); if (m) return m; }
            var c = Components[component]; var b = new MeshBuilder();
            for (int i = c.first; i < c.first + c.parts; i++) AddPart(b, parts[i], offset);
            return b.ToMesh(id + " component " + component);
        }

        static readonly int[][] BoxFaces = { new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 } };

        /// <summary>The part's corners in the piece's frame, and its faces as corner loops.</summary>
        public static void Shape(BuildPart p, out Vector3[] corners, out int[][] faces)
        {
            var r = Quaternion.Euler(p.euler);
            Vector3 C(float x, float y, float z) => p.center + r * Vector3.Scale(p.size, new Vector3(x, y, z));
            switch (p.shape)
            {
                case PartShape.Ramp: // full base, top edge along the back
                    corners = new[] { C(-.5f, -.5f, -.5f), C(.5f, -.5f, -.5f), C(-.5f, -.5f, .5f), C(.5f, -.5f, .5f), C(-.5f, .5f, .5f), C(.5f, .5f, .5f) };
                    faces = new[] { new[] { 0, 1, 3, 2 }, new[] { 0, 4, 5, 1 }, new[] { 2, 3, 5, 4 }, new[] { 0, 2, 4 }, new[] { 1, 5, 3 } };
                    break;
                case PartShape.Corner: // square base, apex over the back-right corner
                    corners = new[] { C(-.5f, -.5f, -.5f), C(.5f, -.5f, -.5f), C(-.5f, -.5f, .5f), C(.5f, -.5f, .5f), C(.5f, .5f, .5f) };
                    faces = new[] { new[] { 0, 1, 3, 2 }, new[] { 0, 4, 1 }, new[] { 0, 2, 4 }, new[] { 2, 3, 4 }, new[] { 1, 4, 3 } };
                    break;
                default:
                    corners = new Vector3[8];
                    for (int i = 0; i < 8; i++) corners[i] = C((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2 & 1) - .5f);
                    faces = BoxFaces; break;
            }
        }

        static void AddPart(MeshBuilder b, BuildPart p, Vector3 offset)
        {
            Shape(p, out var corners, out var faces);
            var centre = Vector3.zero; foreach (var c in corners) centre += c; centre /= corners.Length;
            foreach (var face in faces)
            {
                var pts = new Vector3[face.Length]; for (int i = 0; i < face.Length; i++) pts[i] = corners[face[i]] + offset;
                var normal = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]);
                if (Vector3.Dot(normal, pts[0] - offset - centre) < 0) Array.Reverse(pts); // outward, whatever order the table lists
                normal = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]).normalized;
                var u = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up).normalized; var v = Vector3.Cross(normal, u);
                Vector2 Uv(Vector3 q) => new Vector2(Vector3.Dot(q, u), Vector3.Dot(q, v)) * .6f;
                // a little shade on faces turned from the sky keeps the blocks readable before any lighting
                var col = p.color * Mathf.Lerp(.82f, 1, normal.y * .5f + .5f); col.a = 0; // alpha is wind sway: structures stand still
                for (int i = 1; i + 1 < pts.Length; i++) b.Tri(pts[0], pts[i], pts[i + 1], Uv(pts[0]), Uv(pts[i]), Uv(pts[i + 1]), col, col, col);
            }
        }
    }
}

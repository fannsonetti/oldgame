using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A placed structure's saved state: how many components have been set in place, and how many blows the newest has
    /// taken toward being secured. Complete once the last component is secured.
    /// </summary>
    [Serializable]
    public class BuildingRecord
    {
        public uint id; public string def;
        public Vector3 position; public Quaternion rotation;
        /// <summary>On a planet, where this lies (see Planet.PlanetRecords); empty elsewhere.</summary>
        public Primal.Planet.Place place;
        public int placed, seated; public float health; public bool open;
        [Tooltip("An open door or gate swung toward its front (+z), away from someone who opened it from behind.")] public bool reverse;
        public TimberData[] timber;
        public bool starterFuel, separateSpit;
        public float spitAngle, spitRemaining;
        public double spitAt;
        public bool spitSpinning;
        public uint leftPostOwner, rightPostOwner;
        [Tooltip("A fuelled piece (campfire): wood and thatch in it (items, fractions while burning), ash 0..1, whether it burns.")] public float wood, thatch, ash; public bool lit;
        [Tooltip("Worlds saved before components: only a finished structure carries over.")] public float progress; public int[] delivered;
        public ItemStack[] workbench;
        [Tooltip("Left by others and placed in the scene (see AbandonedStructure): weathered, stands by itself, broken up for salvage.")] public bool abandoned;
        public DryingLoad[] drying;
        [Tooltip("A storage rack or log holder: the logs and carcasses lying on it.")] public RackLoad[] stored;
    }

    /// <summary>
    /// One structure in the world. Each component is its own object: a dithered blueprint until its material is set in
    /// place, then solid but loose (tilted, lifted, aglow) until the hammer knocks it home. Only <see cref="BuildingWorld"/>
    /// changes its state.
    /// </summary>
    public sealed class BuildingPiece : MonoBehaviour
    {
        public BuildingDefinition def; public BuildingRecord state;
        internal ulong CraftReservation;
        MeshFilter[] hanging;
        uint[] shownLoad;
        ItemId[] shownDryingItem;
        /// <summary>Support left at this piece, 0..1, counting blueprints (planning) and built pieces only.</summary>
        public float Stability, BuiltStability;
        public readonly List<BuildingPiece> links = new List<BuildingPiece>();
        /// <summary>Its base met the ground when it was placed.</summary>
        public bool grounded;
        public uint Id => state.id;
        /// <summary>Socket positions and turns in the world, worked out once: a piece never moves.</summary>
        public Vector3[] socketPositions; public Quaternion[] socketRotations;

        sealed class Shown { public Transform root, frame; public Renderer renderer; public Collider[] colliders; public Vector3 pivot, lift; public Quaternion tilt; public float loose = -1; public int look = -1; }
        public Transform SpitRotor { get; private set; }
        public const float SpitSpeed = 90;
        internal string SpitOperator;
        internal float SpitTimeout;
        const double SpitPlaybackDelay = .18;
        struct SpitMotion
        {
            public double at;
            public float angle, remaining;
            public bool spinning;
        }
        Queue<SpitMotion> spitUpdates;
        SpitMotion spitShown;
        double spitPlayback;
        Transform body; Shown[] shown; Collider[] colliders; Bounds interactionBounds;
        readonly Dictionary<Collider, int> owner = new Dictionary<Collider, int>();
        float openAngle, pulse, lid;
        public const float GateSwingSpeed = 90, DoorSwingSpeed = 120; // degrees a second
        public const float LidOpenAngle = 105, LidOpenTime = .35f, LidCloseTime = .45f; // the lid leans just past upright on its cord hinges

        public BuildComponent[] Components => def.Components;
        public int Count => def.Components.Length;
        public int Hits(int i) => def.Components[i].hits;
        public uint PostOwner(int i) => i == 0 ? state.leftPostOwner : i == 1 ? state.rightPostOwner : 0;
        public bool Secured(int i) => PostOwner(i) == 0 && (i < state.placed - 1 || i == state.placed - 1 && state.seated >= Hits(i));
        public bool Complete => Count > 0 && Loose < 0 && Next < 0;
        /// <summary>The component set in place but not yet hammered home, or -1.</summary>
        public int Loose => state.placed > 0 && PostOwner(state.placed - 1) == 0 && !Secured(state.placed - 1) ? state.placed - 1 : -1;
        /// <summary>The component to bring next, or -1 while one is loose or all are in.</summary>
        public int Next
        {
            get
            {
                if (Loose >= 0) return -1;
                for (int i = state.placed; i < Count; i++) if (PostOwner(i) == 0) return i;
                return -1;
            }
        }
        public bool Damaged => Complete && state.health < def.maxHealth - .5f;

        public static BuildingPiece Create(BuildingDefinition def, BuildingRecord state, Transform parent)
        {
            var go = new GameObject(def.displayName + " #" + state.id);
            go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(state.position, state.rotation);
            var piece = go.AddComponent<BuildingPiece>(); piece.def = def; piece.state = state;
            // worlds from before components: a finished structure stays finished, anything else starts again
            if (state.placed == 0 && state.progress >= 1) { state.placed = def.Components.Length; state.seated = def.Components.Length > 0 ? def.Components[def.Components.Length - 1].hits : 0; }
            state.placed = Mathf.Clamp(state.placed, 0, def.Components.Length); state.progress = 0; state.delivered = null;
            // ponytail: a chest left open by someone who quit closes on the next load; a viewer count on the host if that shows
            if (def.IsChest) state.open = false;
            piece.Build();
            piece.ShowSpit();
            return piece;
        }

        void Build()
        {
            int n = def.sockets?.Length ?? 0; socketPositions = new Vector3[n]; socketRotations = new Quaternion[n];
            for (int i = 0; i < n; i++) { socketPositions[i] = transform.TransformPoint(def.SocketOffset(i)); socketRotations[i] = transform.rotation * Quaternion.Euler(def.sockets[i].euler); }
            // a door's leaf turns about its hinge: the body's origin sits there
            body = new GameObject("Body").transform; body.SetParent(transform, false); body.localPosition = def.openable ? def.hinge : Vector3.zero;
            Vector3 bodyOffset = def.openable ? -def.hinge : Vector3.zero;
            interactionBounds = def.IsGate ? def.Components[2].bounds : def.LocalBounds;
            interactionBounds.center += bodyOffset;
            var all = new List<Collider>(); var comps = def.Components; shown = new Shown[comps.Length];
            var rng = new System.Random(unchecked((int)state.id * 7919 + def.id.GetHashCode()));
            float R() => (float)rng.NextDouble() * 2 - 1;
            for (int c = 0; c < comps.Length; c++)
            {
                var k = comps[c];
                // The posts stay put when the gate leaf swings.
                var frame = def.IsGate && c < 2 ? transform : body;
                var offset = frame == body ? bodyOffset : Vector3.zero;
                if (def.IsSpit && c == def.SpitComponent)
                {
                    SpitRotor = new GameObject("Spit shaft").transform;
                    SpitRotor.SetParent(transform, false);
                    SpitRotor.localPosition = def.SpitPivot;
                    frame = SpitRotor;
                    offset = -def.SpitPivot;
                }
                var go = new GameObject("Component " + c, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(frame, false);
                go.GetComponent<MeshFilter>().sharedMesh = def.ComponentMesh(c, offset);
                if (frame == body) interactionBounds.Encapsulate(go.GetComponent<MeshFilter>().sharedMesh.bounds);
                // how it sits when first set down, before the hammer knocks it true: the same on every machine
                var s = shown[c] = new Shown { root = go.transform, frame = frame, renderer = go.GetComponent<MeshRenderer>(), pivot = k.bounds.center + offset };
                float size = Mathf.Clamp(k.bounds.size.magnitude, .4f, 3);
                s.tilt = Quaternion.Euler(R() * 7, R() * 9, R() * 7 + (R() > 0 ? 3 : -3)) ;
                s.lift = new Vector3(R() * .06f, .07f + .05f * size / 3, R() * .06f);
                var mine = new List<Collider>();
                var holder = new GameObject("Colliders " + c).transform; holder.SetParent(frame, false);
                for (int i = k.first; i < k.first + k.parts; i++)
                {
                    var p = def.parts[i];
                    var part = new GameObject("Part " + i); part.transform.SetParent(holder, false);
                    if (p.shape == PartShape.Box)
                    {
                        part.transform.localPosition = p.center + offset; part.transform.localRotation = Quaternion.Euler(p.euler);
                        var box = part.AddComponent<BoxCollider>(); box.size = p.size; mine.Add(box);
                    }
                    else
                    {
                        BuildingDefinition.Shape(p, out var corners, out var faces);
                        for (int q = 0; q < corners.Length; q++) corners[q] += offset;
                        var tris = new List<int>(); foreach (var f in faces) for (int t = 1; t + 1 < f.Length; t++) tris.AddRange(new[] { f[0], f[t], f[t + 1] });
                        var hull = new Mesh { name = def.id + " part " + i, vertices = corners, triangles = tris.ToArray() };
                        var mesh = part.AddComponent<MeshCollider>(); mesh.sharedMesh = hull; mesh.convex = true; mine.Add(mesh);
                    }
                }
                s.colliders = mine.ToArray(); foreach (var col in mine) owner[col] = c; all.AddRange(mine);
            }
            colliders = all.ToArray();
            interactionBounds.Expand(.06f);
            Refresh();
        }

        /// <summary>Re-reads the state: what is blueprint, loose, secured or finished, whether it is solid, a door's swing.</summary>
        public void Refresh()
        {
            bool complete = Complete; var atlas = def.ModelTexture;
            for (int i = 0; i < shown.Length; i++)
            {
                var s = shown[i]; var item = def.Components[i].item;
                int look = PostOwner(i) != 0 ? 4 : i >= state.placed ? 0 : i == Loose ? 1 : complete ? 3 : 2;
                if (look != s.look)
                {
                    s.look = look;
                    bool starter = def.fuelled && i == 1 && complete;
                    s.renderer.enabled = look != 4 && !starter;
                    s.renderer.sharedMaterial = look == 0 ? BuildingLook.Blueprint(item, atlas) : look == 1 ? BuildingLook.Loose(item, atlas) : look == 2 ? BuildingLook.Secured(item, atlas) : state.abandoned ? BuildingLook.Weathered(item, atlas) : BuildingLook.Solid(item, atlas);
                    s.renderer.shadowCastingMode = look == 0 ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                    // a blueprint only catches the eye and the aim; anything set in place is solid
                    foreach (var c in s.colliders) if (c) { c.enabled = look != 4 && !starter; c.isTrigger = look == 0; }
                }
            }
            if (def.IsDryingRack && complete) RefreshDrying();
            if (def.IsStorageRack && complete) RefreshStored();
            if (complete && state.workbench != null && ResearchTable.Of(this) is ResearchStation station) RefreshResearch(station);
            if (def.fuelled && complete) { var fuel = GetComponent<CampfireFuel>(); if (!fuel) fuel = gameObject.AddComponent<CampfireFuel>(); fuel.Show(this); }
        }

        readonly Dictionary<uint, GameObject> storedShown = new Dictionary<uint, GameObject>();

        /// <summary>Shows each stored log or carcass where its saved pose puts it; the same on every machine.</summary>
        void RefreshStored()
        {
            List<uint> gone = null;
            foreach (var shownLoad in storedShown) if (StorageRack.At(this, shownLoad.Key) == null) (gone ??= new List<uint>()).Add(shownLoad.Key);
            if (gone != null) foreach (var id in gone) { DestroyStored(storedShown[id]); storedShown.Remove(id); }
            foreach (var load in StorageRack.All(this))
            {
                if (storedShown.ContainsKey(load.id)) continue;
                var mesh = StorageRack.Mesh(load.Stack, out var materials);
                if (!mesh) continue;
                var go = new GameObject(Items.Get(load.item).name + " on rack", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.transform.localRotation = load.rotation;
                // a stacked log's place is its axis, whatever the axe left of its ends
                go.transform.localPosition = def.IsLogHolder ? load.position : load.position - load.rotation * mesh.bounds.center;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterials = materials;
                if (def.IsLogHolder) { var round = go.AddComponent<CapsuleCollider>(); round.center = Vector3.zero; round.direction = 1; round.height = load.size.x; round.radius = load.size.y * .5f; }
                else { var box = go.AddComponent<BoxCollider>(); box.center = mesh.bounds.center; box.size = mesh.bounds.size; }
                storedShown[load.id] = go;
            }
        }

        readonly Dictionary<int, (ItemStack stack, GameObject go)> researchShown = new Dictionary<int, (ItemStack stack, GameObject go)>();

        /// <summary>Shows the sample and the installed instruments in their places on a research table.</summary>
        void RefreshResearch(ResearchStation station)
        {
            var slots = Workbench.Slots(this);
            for (int i = ResearchTable.First; i < ResearchTable.End(station); i++)
            {
                var stack = slots[i];
                if (researchShown.TryGetValue(i, out var was))
                {
                    if (!stack.Empty && was.stack.item == stack.item && was.stack.food == stack.food && was.stack.mushroom?.Palette == stack.mushroom?.Palette) continue;
                    DestroyStored(was.go); researchShown.Remove(i);
                }
                if (stack.Empty) continue;
                // looks like the loose copy on the ground (ResourceField.SpawnItem)
                Material material = null;
                var mesh = FoodData.Has(stack.food) ? FoodLook.ItemMesh(stack, out material) : null;
                if (!mesh) mesh = ItemModels.Build(stack.item, new System.Random(1));
                var go = new GameObject(Items.Get(stack.item).name + " on table", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = material ? material : ItemModels.HeldMaterial(stack);
                ResearchTable.Place(station, i, mesh.bounds, go.transform);
                researchShown[i] = (stack, go);
            }
        }

        static void DestroyStored(GameObject go)
        {
            if (!go) return;
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            go.SetActive(false); Destroy(go); if (mesh) Destroy(mesh);
        }

        void RefreshDrying()
        {
            if (state.drying == null && hanging == null) return;
            hanging ??= new MeshFilter[DryingRack.Hooks];
            shownLoad ??= new uint[DryingRack.Hooks];
            shownDryingItem ??= new ItemId[DryingRack.Hooks];
            for (int hook = 0; hook < DryingRack.Hooks; hook++)
            {
                var load = DryingRack.At(this, hook);
                if (load != null && hanging[hook] && shownLoad[hook] == load.id && shownDryingItem[hook] == load.Stack.item) continue;
                if (hanging[hook])
                {
                    hanging[hook].gameObject.SetActive(false);
                    Destroy(hanging[hook].sharedMesh);
                    Destroy(hanging[hook].gameObject);
                    hanging[hook] = null;
                }
                if (load == null || DryingRack.RecipeFor(load.input) == null) continue;
                hanging[hook] = DryingRack.Show(this, hook, load);
                shownLoad[hook] = load.id;
                shownDryingItem[hook] = load.Stack.item;
            }
        }

        internal void ShowSpit()
        {
            if (SpitRotor) SpitRotor.localRotation = Quaternion.AngleAxis(state.spitAngle, Vector3.right);
        }

        internal void QueueSpit(BuildingRecord next)
        {
            if (!def.IsSpit) return;
            if (spitUpdates == null)
            {
                spitUpdates = new Queue<SpitMotion>();
                spitShown.angle = state.spitAngle;
                spitPlayback = next.spitAt - SpitPlaybackDelay;
            }
            else if ((next.spitSpinning || next.spitRemaining > 0) && spitUpdates.Count == 0
                && !spitShown.spinning && (spitPlayback - spitShown.at) * SpitSpeed >= spitShown.remaining)
            {
                spitShown.angle = Mathf.Repeat(spitShown.angle + spitShown.remaining, 360);
                spitShown.remaining = 0;
                spitPlayback = next.spitAt - SpitPlaybackDelay;
            }
            // Keep host transition times so consecutive commands retain their phase under packet jitter.
            spitUpdates.Enqueue(new SpitMotion { at = next.spitAt, angle = next.spitAngle, remaining = next.spitRemaining, spinning = next.spitSpinning });
        }

        internal void AnimateSpit(float dt)
        {
            if (spitUpdates == null) return;
            spitPlayback += dt;
            while (spitUpdates.Count > 0 && spitUpdates.Peek().at <= spitPlayback) spitShown = spitUpdates.Dequeue();
            float step = (float)Math.Max(0, spitPlayback - spitShown.at) * SpitSpeed;
            if (!spitShown.spinning) step = Mathf.Min(step, spitShown.remaining);
            SpitRotor.localRotation = Quaternion.AngleAxis(Mathf.Repeat(spitShown.angle + step, 360), Vector3.right);
        }

        public Vector3 SocketPosition(int i) => socketPositions[i];
        public Quaternion SocketRotation(int i) => socketRotations[i];
        public Collider[] Colliders => colliders;

        // Queried only by building interaction, in the moving body's frame so open doors leave the opening clear.
        public bool InteractionHit(Ray ray, out float distance)
        {
            var local = new Ray(body.InverseTransformPoint(ray.origin), body.InverseTransformDirection(ray.direction));
            if (interactionBounds.Contains(local.origin)) { distance = 0; return false; }
            return interactionBounds.IntersectRay(local, out distance);
        }

        public bool GateDisplaced => def.IsGate && Mathf.Abs(openAngle) > .01f;

        public void ClosedPose(Collider collider, out Vector3 position, out Quaternion rotation)
        {
            position = transform.TransformPoint(def.hinge + body.InverseTransformPoint(collider.transform.position));
            rotation = transform.rotation * Quaternion.Inverse(body.rotation) * collider.transform.rotation;
        }
        /// <summary>The component a collider belongs to, or -1.</summary>
        public int ComponentOf(Collider c) => c && owner.TryGetValue(c, out int i) ? i : -1;
        /// <summary>The middle of a component where it belongs, in the world.</summary>
        public Vector3 ComponentCentre(int i) => shown[i].frame.TransformPoint(shown[i].pivot);

        /// <summary>How far a point is from where component <paramref name="i"/> belongs, in metres.</summary>
        public float DistanceTo(int i, Vector3 point)
        {
            var k = def.Components[i];
            var s = shown[i];
            var local = s.frame.InverseTransformPoint(point) + k.bounds.center - s.pivot;
            return Mathf.Sqrt(k.bounds.SqrDistance(local));
        }

        /// <summary>Someone stands where component <paramref name="i"/> goes. <paramref name="mine"/> is set when it is that player.</summary>
        public bool Occupied(int i, Transform player, out bool mine)
        {
            mine = false; var k = def.Components[i];
            var s = shown[i];
            var centre = s.frame.TransformPoint(s.pivot);
            int n = Physics.OverlapBoxNonAlloc(centre, k.bounds.extents + Vector3.one * .05f, overlaps, s.frame.rotation, ~0, QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int j = 0; j < n; j++)
            {
                var motor = overlaps[j].GetComponentInParent<PlayerMotor>(); if (!motor) continue;
                any = true; if (player && motor.transform == player) mine = true;
            }
            return any;
        }
        static readonly Collider[] overlaps = new Collider[16];

        /// <summary>A hammer blow landed: a small jolt.</summary>
        public void Pulse() => pulse = 1;

        void Update()
        {
            float target = def.openable && state.open ? state.reverse ? -90 : 90 : 0;
            openAngle = Mathf.MoveTowards(openAngle, target, Time.deltaTime * (def.IsGate ? GateSwingSpeed : DoorSwingSpeed));
            pulse = Mathf.MoveTowards(pulse, 0, Time.deltaTime * 8);
            var basis = def.openable ? def.hinge : Vector3.zero;
            body.localPosition = basis + new Vector3(0, -.015f * Mathf.Sin(pulse * Mathf.PI), 0);
            body.localRotation = Quaternion.Euler(0, openAngle, 0);
            // a loose component eases toward true by the share of blows it has taken
            for (int i = 0; i < shown.Length; i++)
            {
                var s = shown[i];
                float goal = i == Loose ? 1 - state.seated / (float)Hits(i) : 0;
                if (i >= state.placed) goal = 0;
                if (s.loose < 0) s.loose = goal;
                if (Mathf.Approximately(s.loose, goal) && s.loose == 0 && s.root.localRotation == Quaternion.identity) continue;
                s.loose = Mathf.MoveTowards(s.loose, goal, Time.deltaTime * 4);
                float k = s.loose * s.loose * (3 - 2 * s.loose);
                var turn = Quaternion.Slerp(Quaternion.identity, s.tilt, k);
                s.root.localRotation = turn; s.root.localPosition = s.pivot - turn * s.pivot + s.lift * k;
            }
            if (def.IsChest && Complete) SwingLid();
        }

        // the lid's mesh turns about the hinge, eased at both ends; its collider stays shut
        void SwingLid()
        {
            lid = Mathf.MoveTowards(lid, state.open ? 1 : 0, Time.deltaTime / (state.open ? LidOpenTime : LidCloseTime));
            var s = shown[shown.Length - 1];
            if (lid <= 0 && s.root.localRotation == Quaternion.identity) return;
            var turn = Quaternion.AngleAxis(LidOpenAngle * lid * lid * (3 - 2 * lid), Vector3.right);
            s.root.localRotation = turn; s.root.localPosition = def.hinge - turn * def.hinge;
        }

        void OnDestroy()
        {
            if (hanging != null) foreach (var mesh in hanging) if (mesh) Destroy(mesh.sharedMesh);
            foreach (var go in storedShown.Values) if (go) Destroy(go.GetComponent<MeshFilter>().sharedMesh);
            foreach (var r in researchShown.Values) if (r.go) Destroy(r.go.GetComponent<MeshFilter>().sharedMesh);
            if (shown != null) foreach (var s in shown) if (s.root) Destroy(s.root.GetComponent<MeshFilter>().sharedMesh);
            if (colliders != null) foreach (var c in colliders) if (c is MeshCollider m && m.sharedMesh) Destroy(m.sharedMesh);
        }
    }

    /// <summary>
    /// The building materials, one set per material texture: a dithered, cool blueprint that keeps the texture; a loose
    /// component's warm glow; a secured component's paler, unweathered look; the finished structure; and the placement preview.
    /// </summary>
    public static class BuildingLook
    {
        static readonly Dictionary<(int, Texture), Material> made = new Dictionary<(int, Texture), Material>();
        static CampsiteEnvironment env; static Texture2D straw;
        static CampsiteEnvironment Env => env ? env : env = UnityEngine.Object.FindObjectOfType<CampsiteEnvironment>();

        public static Texture TextureFor(ItemId item)
        {
            var e = Env;
            if (item == ItemId.Stone) return e ? e.rockTex : null;
            if (item == ItemId.Thatch || item == ItemId.Fiber) return straw ? straw : straw = Straw();
            return e ? e.barkTex : null;
        }

        public static Material Solid(ItemId item, Texture tex = null) => Get(0, item, tex);
        public static Material Secured(ItemId item, Texture tex = null) => Get(1, item, tex);
        public static Material Loose(ItemId item, Texture tex = null) => Get(2, item, tex);
        public static Material Blueprint(ItemId item, Texture tex = null) => Get(3, item, tex);
        public static Material Valid(ItemId item, Texture tex = null) => Get(4, item, tex);
        public static Material Invalid(ItemId item, Texture tex = null) => Get(5, item, tex);

        public static Material Weathered(ItemId item, Texture tex = null) => Get(6, item, tex);

        static Material Get(int kind, ItemId item, Texture atlas)
        {
            var tex = atlas ? atlas : TextureFor(item);
            if (made.TryGetValue((kind, tex), out var m) && m) return m;
            var e = Env;
            m = new Material(e && e.litShader ? e.litShader : Shader.Find("Primal/PS1 Lit")) { name = new[] { "Built", "Secured", "Loose", "Blueprint", "Placement valid", "Placement blocked", "Weathered" }[kind] + " " + (tex ? tex.name : "") };
            m.mainTexture = tex; m.SetFloat("_Wind", 0);
            var lift = atlas ? new Color(1.1f, 1.08f, 1.05f) : item == ItemId.Stone ? new Color(1.1f, 1.1f, 1.08f) : new Color(1.45f, 1.38f, 1.3f); // bark alone reads near black on large flat faces
            switch (kind)
            {
                case 0: m.color = lift; break;
                case 1: m.color = lift * 1.08f; m.SetFloat("_Desaturate", .35f); break; // fresh-cut and unweathered until the whole thing stands
                case 2: m.color = lift * 1.1f; m.SetColor("_Emission", new Color(.16f, .10f, .03f)); break; // warm: still to be knocked home
                case 3: m.color = new Color(.95f, 1.05f, 1.25f); m.SetFloat("_Desaturate", .7f); m.SetFloat("_CameraVisibility", .5f); m.SetColor("_Emission", new Color(.05f, .07f, .10f)); break;
                case 6: m.color = lift * new Color(.66f, .65f, .62f); m.SetFloat("_Desaturate", .45f); break; // years of rain and sun
                case 4: m.color = lift * new Color(1.05f, .95f, .75f); m.SetFloat("_Desaturate", .3f); m.SetFloat("_CameraVisibility", .72f); m.SetColor("_Emission", new Color(.14f, .09f, .02f)); break;
                case 5: m.color = new Color(1.5f, .55f, .45f); m.SetFloat("_Desaturate", .55f); m.SetFloat("_CameraVisibility", .72f); m.SetColor("_Emission", new Color(.22f, .03f, .02f)); break;
            }
            return made[(kind, tex)] = m;
        }

        /// <summary>The loose glow breathes, so a component waiting for the hammer catches the eye.</summary>
        public static void Breathe(float time)
        {
            float k = .5f + .5f * Mathf.Sin(time * 3.2f);
            foreach (var pair in made) if (pair.Key.Item1 == 2 && pair.Value) pair.Value.SetColor("_Emission", Color.Lerp(new Color(.06f, .035f, .01f), new Color(.2f, .12f, .03f), k));
        }

        // Bundled straw: warm stalks running one way, darker gaps; point filtered like everything else.
        static Texture2D Straw()
        {
            const int size = 32; var px = new Color[size * size]; var rng = new System.Random(5);
            for (int x = 0; x < size; x++)
            {
                float stalk = .8f + .2f * Mathf.PerlinNoise(x * .7f, 1.3f) + (rng.NextDouble() < .2 ? -.3f : 0);
                for (int y = 0; y < size; y++) { float k = stalk * (.9f + .1f * Mathf.PerlinNoise(x * .2f, y * .5f)); px[y * size + x] = new Color(.78f * k, .66f * k, .36f * k, 1); }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Straw", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            tex.SetPixels(px); tex.Apply(false, true); return tex;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>How one kind of destructible landmark behaves. Every field can be changed in place (or per save later), e.g. when
    /// better tools or industry should make a material give way faster.</summary>
    [System.Serializable]
    public sealed class LandmarkType
    {
        public string key;
        /// <summary>Effort over the ordinary resource of the same material: an average tree's chopping, an ordinary boulder's blows
        /// at the same size.</summary>
        public float resistance = 1;
        /// <summary>Rock: stone and flint pieces thrown out over the whole destruction (not one per three blows, as a boulder does).</summary>
        public int pieces = 12;
        /// <summary>In-game days, from destruction, before it may grow back; each destruction draws its own delay in this range.</summary>
        public float regrowMinDays = 20, regrowMaxDays = 40;
        /// <summary>Every player must be at least this far away (metres) for it to grow back.</summary>
        public float playerDistance = 150;
        /// <summary>Unnamed formations only: how far from where it stood it may grow back (metres). Named landmarks never move.</summary>
        public float relocate;
    }

    public static class LandmarkRules
    {
        public static readonly Dictionary<string, LandmarkType> Types = new Dictionary<string, LandmarkType>
        {
            // ~1,000 times an ordinary tree with the same tool: a cooperative undertaking
            ["NotableTree"] = new LandmarkType { key = "NotableTree", resistance = 1000, regrowMinDays = 40, regrowMaxDays = 70, playerDistance = 220 },
            ["DeadTree"] = new LandmarkType { key = "DeadTree", resistance = 800, regrowMinDays = 40, regrowMaxDays = 70, playerDistance = 220 },
            ["Tor"] = new LandmarkType { key = "Tor", resistance = 60, pieces = 90, regrowMinDays = 60, regrowMaxDays = 100, playerDistance = 250 },
            ["Arch"] = new LandmarkType { key = "Arch", resistance = 45, pieces = 60, regrowMinDays = 60, regrowMaxDays = 100, playerDistance = 250 },
            ["Split"] = new LandmarkType { key = "Split", resistance = 40, pieces = 50, regrowMinDays = 50, regrowMaxDays = 90, playerDistance = 220 },
            ["Erratics"] = new LandmarkType { key = "Erratics", resistance = 35, pieces = 50, regrowMinDays = 50, regrowMaxDays = 90, playerDistance = 220 },
            ["Boulder"] = new LandmarkType { key = "Boulder", resistance = 4, pieces = 15, regrowMinDays = 5, regrowMaxDays = 10, playerDistance = 100, relocate = 6 },
            ["RiverBoulder"] = new LandmarkType { key = "RiverBoulder", resistance = 2, pieces = 8, regrowMinDays = 4, regrowMaxDays = 8, playerDistance = 80 },
            ["SteppingStone"] = new LandmarkType { key = "SteppingStone", resistance = 1, pieces = 4, regrowMinDays = 2, regrowMaxDays = 4, playerDistance = 60 },
            ["FallenTree"] = new LandmarkType { key = "FallenTree", resistance = 1, regrowMinDays = 6, regrowMaxDays = 12, playerDistance = 100 },
            ["LogBridge"] = new LandmarkType { key = "LogBridge", resistance = 1, regrowMinDays = 6, regrowMaxDays = 12, playerDistance = 100 },
            // placed by hand, taken once: it never comes back
            ["Artifact"] = new LandmarkType { key = "Artifact", resistance = 1, regrowMinDays = 1e9f, regrowMaxDays = 1e9f },
        };
        /// <summary>Nothing grows back within this many metres (beyond its own size) of anything a player has built.</summary>
        public static float SettlementClearance = 12;
        public static float CheckSeconds = 5;
        public static LandmarkType Of(string key) => key != null && Types.TryGetValue(key, out var t) ? t : Types["Boulder"];
    }

    [System.Serializable] public struct LandmarkKerf { public int ring, hits; public Vector2 toward; public bool clean; }

    /// <summary>One landmark's damage, destruction and regrowth, kept in the save.</summary>
    [System.Serializable]
    public sealed class LandmarkState
    {
        public int id;
        /// <summary>Effort or blows put into it (a tree's chopping, a rock's blows).</summary>
        public int damage;
        public bool destroyed; public double destroyedDay, regrowDay; public int regrowths;
        /// <summary>Where an unnamed formation grew back, from where it first stood.</summary>
        public float dx, dz;
        // a notable tree: its notch, then the stump and the fallen top
        public bool hasNotch; public TrunkCut notch; public int notchHits; public bool clean;
        public bool felled, topGone, stumpGone, topRested; public int stumpDamage; public Vector3 topPosition; public Quaternion topRotation;
        // a fallen log or bridge: cuts begun, and how much has been shaved from its ends
        public float y0, y1; public LandmarkKerf[] kerfs;
        public bool Untouched => damage == 0 && !destroyed && !felled && regrowths == 0 && dx == 0 && dz == 0 && (kerfs == null || kerfs.Length == 0) && y1 == 0;
    }

    /// <summary>
    /// The destructible landmarks: notable trees chopped like ordinary trees but ~1,000 times harder, rock formations broken
    /// like boulders, fallen trees and bridges worked like timber. Damage and destruction are kept in the save; destroyed
    /// landmarks grow back after a while when nobody is near and nothing has been built there. The host decides; guests
    /// repeat blows through the shared world and are told when something grows back.
    /// </summary>
    public sealed class LandmarkWorld : MonoBehaviour
    {
        public sealed class Entry
        {
            public int id; public string name; public LandmarkType type; public bool named;
            public GameObject template, live; public Transform parent; public Vector3 home; public float radius;
            public ResourceField.Source source; public LandmarkState state;
            public bool tree, log;
        }
        public static int StumpId(int id) => id + 1;
        public static int TopId(int id) => id + 2;

        ResourceField field; GameplaySession session; Transform templates;
        readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        bool restoring; float nextCheck;
        bool Authority => field.Request == null;
        /// <summary>Host: a landmark grew back at this offset from home; tell the others.</summary>
        public System.Action<int, float, float> Regrown;
        public IEnumerable<Entry> All => entries.Values;
        /// <summary>Whether a piece of timber is a landmark's own: the log or bridge itself, or a notable tree's stump or top.</summary>
        public bool Owns(int piece) => entries.ContainsKey(piece) || entries.TryGetValue(piece - 1, out var e) && e.tree || entries.TryGetValue(piece - 2, out e) && e.tree;
        public Entry Get(int id) => entries.TryGetValue(id, out var e) ? e : null;
        /// <summary>Planets: the scene moved by this much. Homes and fallen tops follow it.</summary>
        public void OriginMoved(Vector3 by) { foreach (var e in entries.Values) { e.home += by; if (e.state != null && e.state.felled) e.state.topPosition += by; } }
        double Today => field.clock != null ? field.clock.Day + field.clock.Phase : 0;

        public void Build(ResourceField owner)
        {
            field = owner; session = GetComponentInParent<GameplaySession>();
            templates = new GameObject("Landmark templates").transform; templates.SetParent(transform, false); templates.gameObject.SetActive(false);
            var saved = new Dictionary<int, LandmarkState>();
            // copies: the save keeps the session's starting state, which a joining guest replays the session's blows onto
            if (SaveSystem.Current?.landmarks != null)
                foreach (var s in SaveSystem.Current.landmarks) if (s != null) saved[s.id] = JsonUtility.FromJson<LandmarkState>(JsonUtility.ToJson(s));
            field.Timber.Retired += OnRetired;
            restoring = true;
            try
            {
                foreach (var mark in FindObjectsOfType<Landmark>())
                {
                    if (entries.ContainsKey(mark.id)) { Debug.LogWarning("[Primal] Duplicate landmark id " + mark.id + " on " + mark.name); continue; }
                    var e = new Entry
                    {
                        id = mark.id, name = mark.name, type = LandmarkRules.Of(mark.type), named = mark.named, parent = mark.transform.parent,
                        home = mark.transform.position, tree = mark.GetComponent<LandmarkTree>(), log = mark.GetComponent<LandmarkLog>(),
                    };
                    e.template = Instantiate(mark.gameObject, templates); e.template.name = mark.name;
                    e.state = saved.TryGetValue(e.id, out var st) ? st : new LandmarkState { id = e.id };
                    entries[e.id] = e;
                    if (e.state.dx != 0 || e.state.dz != 0) mark.transform.position = e.home + new Vector3(e.state.dx, 0, e.state.dz);
                    Register(e, mark.gameObject);
                    Restore(e);
                }
            }
            finally { restoring = false; }
        }

        void Register(Entry e, GameObject go)
        {
            e.live = go;
            if (e.tree)
            {
                var trunk = go.GetComponent<TrunkShape>(); var capsule = go.GetComponent<CapsuleCollider>(); float scale = go.transform.lossyScale.x;
                var s = field.TreeSource(go.transform.position, capsule.radius * scale, trunk.height * scale, go);
                s.id = e.id; s.label = e.name; s.landmark = e;
                s.yield = s.remaining = Mathf.RoundToInt(TimberRules.AverageEffort * e.type.resistance);
                e.source = s; e.radius = s.radius; field.sources.Add(s);
            }
            else if (e.log)
            {
                field.Timber.Adopt(go.GetComponent<LandmarkLog>());
                e.radius = go.GetComponentInChildren<Renderer>().bounds.extents.magnitude;
            }
            else if (go.TryGetComponent(out LandmarkArtifact find))
            {
                var s = field.PickupSource(find.item, go.transform.position, ArtifactVisual(go, find.item));
                s.regrows = true; s.id = e.id; s.label = Items.Get(find.item).name; s.landmark = e;
                e.source = s; e.radius = .5f; field.sources.Add(s);
            }
            else
            {
                var filter = go.GetComponentInChildren<MeshFilter>(); var bounds = filter.GetComponent<Renderer>().bounds;
                float ground = World.Current.GroundAt(bounds.center.x, bounds.center.z, out float g) ? g : bounds.min.y;
                var at = new Vector3(bounds.center.x, Mathf.Clamp(ground, bounds.min.y, bounds.max.y), bounds.center.z);
                float radius = Mathf.Max(.3f, Mathf.Min(bounds.extents.x, bounds.extents.z));
                var s = field.RockSource(at, radius, filter.gameObject);
                s.yield = s.remaining = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(12, 15 * radius) * e.type.resistance));
                s.pieceEvery = Mathf.Max(3, s.yield / Mathf.Max(1, e.type.pieces));
                s.id = e.id; s.label = e.named ? e.name : s.label; s.landmark = e;
                e.source = s; e.radius = radius; field.sources.Add(s);
            }
        }

        /// <summary>The artifact's model, made at load from the item's own model (the scene keeps only where it lies).</summary>
        static GameObject ArtifactVisual(GameObject mark, ItemId item)
        {
            var existing = mark.transform.Find("Find");
            if (existing) return existing.gameObject;
            var go = new GameObject("Find", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(mark.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = ItemModels.Build(item, new System.Random(mark.GetInstanceID()));
            var env = FindObjectOfType<CampsiteEnvironment>();
            go.GetComponent<MeshRenderer>().sharedMaterial = new Material(env && env.litShader ? env.litShader : Shader.Find("Primal/PS1 Lit"))
                { mainTexture = ArtifactModels.Texture(item), name = "Artifact " + item };
            return go;
        }

        /// <summary>Puts the saved damage back on a freshly built landmark.</summary>
        void Restore(Entry e)
        {
            var st = e.state; var s = e.source;
            if (e.tree)
            {
                if (st.felled) { FellSaved(e); return; }
                if (st.damage <= 0) return;
                s.remaining = Mathf.Max(1, s.yield - st.damage);
                if (st.hasNotch) field.RestoreNotch(s, st.notch, st.notchHits, st.clean);
            }
            else if (e.log)
            {
                if (st.destroyed) { field.Timber.Remove(e.id); e.live = null; return; }
                if (!field.Timber.pieces.TryGetValue(e.id, out var p)) return;
                bool changed = false;
                if (st.y1 > st.y0) { p.y0 = st.y0; p.y1 = st.y1; changed = true; }
                if (st.kerfs != null) foreach (var k in st.kerfs) { p.cutting[k.ring] = (k.hits, k.toward, k.clean); changed = true; }
                if (changed) p.Rebuild();
            }
            else
            {
                if (st.destroyed) { s.remaining = 0; s.regrowAt = float.PositiveInfinity; s.visual.SetActive(false); return; }
                if (st.damage <= 0) return;
                s.remaining = Mathf.Max(1, s.yield - st.damage);
                field.RefreshRock(s);
            }
        }

        void FellSaved(Entry e)
        {
            var st = e.state; var s = e.source; var shape = e.live.GetComponent<TrunkShape>();
            field.sources.Remove(s);
            s.notch = new List<TrunkCut> { st.notch }; s.clean = st.clean;
            field.Timber.Fell(s, shape, st.notch, st.clean);
            e.live = null;
            if (st.topGone) field.Timber.Remove(TopId(e.id));
            else if (st.topRested && field.Timber.pieces.TryGetValue(TopId(e.id), out var top)) top.RestAt(st.topPosition, st.topRotation);
            var stump = field.Get(e.id);
            if (st.stumpGone) { if (stump != null) field.sources.Remove(stump); field.Timber.Remove(StumpId(e.id)); }
            else if (stump != null && st.stumpDamage > 0) { stump.remaining = Mathf.Max(1, stump.yield - st.stumpDamage); field.Timber.HitStump(stump); }
        }

        /// <summary>A blow (or chop) landed on a landmark's source, on any machine.</summary>
        public void Struck(ResourceField.Source s)
        {
            var e = s.landmark; if (e == null) return; var st = e.state;
            if (e.tree)
            {
                if (s.IsStump)
                {
                    st.stumpDamage = s.yield - s.remaining;
                    if (s.remaining <= 0) st.stumpGone = true;
                }
                else
                {
                    st.damage = s.yield - s.remaining;
                    if (s.notch != null && s.notch.Count > 0) { st.hasNotch = true; st.notch = s.notch[0]; st.notchHits = s.notchHits; st.clean = s.clean; }
                    if (s.remaining <= 0) { st.felled = true; e.live = null; Destroyed(e); }
                }
            }
            else if (!e.log)
            {
                st.damage = s.yield - s.remaining;
                if (s.remaining <= 0 && !st.destroyed) Destroyed(e);
            }
            session?.MarkDirty();
        }

        void OnRetired(int id)
        {
            if (restoring) return;
            if (entries.TryGetValue(id, out var e) && e.log && !e.state.destroyed) { e.state.kerfs = null; e.live = null; Destroyed(e); }
            else if (entries.TryGetValue(id - 2, out e) && e.tree && id == TopId(e.id)) e.state.topGone = true;
            else if (entries.TryGetValue(id - 1, out e) && e.tree && id == StumpId(e.id)) e.state.stumpGone = true;
        }

        void Destroyed(Entry e)
        {
            var st = e.state; st.destroyed = true; st.destroyedDay = Today;
            var rng = new System.Random(e.id * 7919 + st.regrowths * 31 + 17); // the same draw on every machine
            st.regrowDay = st.destroyedDay + Mathf.Lerp(e.type.regrowMinDays, e.type.regrowMaxDays, (float)rng.NextDouble());
        }

        // ------------------------------------------------------------------ saving
        /// <summary>The live state of every landmark that differs from untouched, for the save file.</summary>
        public List<LandmarkState> Capture()
        {
            var list = new List<LandmarkState>();
            foreach (var e in entries.Values)
            {
                var st = e.state;
                if (e.log && !st.destroyed && field.Timber.pieces.TryGetValue(e.id, out var p) && p)
                {
                    var kerfs = new List<LandmarkKerf>();
                    foreach (var c in p.cutting) kerfs.Add(new LandmarkKerf { ring = c.Key, hits = c.Value.hits, toward = c.Value.toward, clean = c.Value.clean });
                    st.kerfs = kerfs.ToArray();
                    bool shaved = Mathf.Abs(p.y0) > .001f || Mathf.Abs(p.y1 - p.height) > .001f;
                    st.y0 = shaved ? p.y0 : 0; st.y1 = shaved ? p.y1 : 0;
                }
                if (e.tree && st.felled && !st.topGone && field.Timber.pieces.TryGetValue(TopId(e.id), out var top) && top)
                {
                    st.topRested = top.Settled; st.topPosition = top.transform.position; st.topRotation = top.transform.rotation;
                }
                if (!st.Untouched) list.Add(JsonUtility.FromJson<LandmarkState>(JsonUtility.ToJson(st)));
            }
            return list;
        }

        // ------------------------------------------------------------------ growing back
        void Update()
        {
            if (field == null || !Authority || field.clock == null || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + LandmarkRules.CheckSeconds;
            double today = Today;
            foreach (var e in entries.Values)
            {
                if (!e.state.destroyed || today < e.state.regrowDay) continue;
                var offset = Vector2.zero;
                if (!e.named && e.type.relocate > 0)
                {
                    var rng = new System.Random(e.id * 131 + e.state.regrowths);
                    float a = (float)rng.NextDouble() * Mathf.PI * 2, d = (float)rng.NextDouble() * e.type.relocate;
                    offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                }
                var at = e.home + new Vector3(offset.x, 0, offset.y);
                if (!Clear(e, at) && offset != Vector2.zero) { offset = Vector2.zero; at = e.home; }
                if (!Clear(e, at)) continue;
                Regrow(e.id, offset.x, offset.y);
                Regrown?.Invoke(e.id, offset.x, offset.y);
            }
        }

        /// <summary>Nobody near, and nothing built on or beside the spot.</summary>
        bool Clear(Entry e, Vector3 at)
        {
            if (session)
            {
                foreach (var player in session.Players.Values)
                    if (player && Flat(player.transform.position - at) < e.type.playerDistance + e.radius) return false;
                if (session.Buildings)
                    foreach (var piece in session.Buildings.pieces.Values)
                        if (piece && Flat(piece.transform.position - at) < e.radius + LandmarkRules.SettlementClearance) return false;
            }
            return true;
        }
        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        /// <summary>Where a landmark stands when whole.</summary>
        public bool TryHome(int id, out Vector3 home) { home = entries.TryGetValue(id, out var e) ? e.home : default; return e != null; }

        /// <summary>The landmark stands again, whole, at <paramref name="dx"/>, <paramref name="dz"/> from home. Host and guests alike.</summary>
        public void Regrow(int id, float dx, float dz)
        {
            if (!entries.TryGetValue(id, out var e) || !e.state.destroyed) return; // a repeated message must not raise a second copy
            restoring = true;
            try
            {
                var offset = new Vector3(dx, 0, dz);
                if (e.tree)
                {
                    var stump = field.Get(e.id); if (stump != null) field.sources.Remove(stump);
                    if (e.source != null) field.sources.Remove(e.source);
                    field.Timber.Remove(StumpId(e.id)); field.Timber.Remove(TopId(e.id));
                    if (e.live) Destroy(e.live);
                    Register(e, Spawn(e, offset));
                }
                else if (e.log)
                {
                    field.Timber.Remove(e.id);
                    if (e.live) Destroy(e.live);
                    Register(e, Spawn(e, offset));
                }
                else
                {
                    var s = e.source; var root = e.live.transform;
                    s.remaining = s.yield; s.regrowAt = 0;
                    var damage = s.visual.GetComponent<StoneDamage>(); if (damage) { damage.Apply(0, s.yield); DestroyImmediate(damage); }
                    var move = e.home + offset - root.position; move.y = 0;
                    root.position += move; s.position += move;
                    if (move != Vector3.zero) { if (World.Current.GroundAt(s.position.x, s.position.z, out float g)) { float dy = g - s.position.y; root.position += Vector3.up * dy; s.position.y += dy; } }
                    s.visual.SetActive(true);
                }
                e.state = new LandmarkState { id = e.id, regrowths = e.state.regrowths + 1, dx = dx, dz = dz };
            }
            finally { restoring = false; }
            session?.MarkDirty();
        }

        GameObject Spawn(Entry e, Vector3 offset)
        {
            var go = Instantiate(e.template, e.parent, true);
            go.name = e.template.name;
            go.transform.SetPositionAndRotation(e.home + offset, e.template.transform.rotation);
            go.SetActive(true);
            return go;
        }

        void OnDestroy() { if (field && field.Timber) field.Timber.Retired -= OnRetired; }
    }
}

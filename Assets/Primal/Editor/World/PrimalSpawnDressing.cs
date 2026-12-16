using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Scattered trees, small groves, bushes, rocks, sticks and flint around the spawn at world 0,0, added as ordinary
    /// authored scatter objects. Seeded, and a rerun replaces only what it placed (its own id range).</summary>
    public static class PrimalSpawnDressing
    {
        // above the identity check's random range, below TimberYard.FirstId
        const int FirstId = 1400000000, LastId = 1400009999, Seed = 1206;
        const float Camp = 18, Edge = 140; // open ground at the arrival; where the existing landscape takes over

        // open ground kept for building and for walking out of camp (x, z, radius)
        static readonly Vector3[] Glades = { new Vector3(35, -5, 22), new Vector3(-20, 55, 24), new Vector3(75, 55, 20) };

        static System.Random rng;
        static Terrain terrain;
        static Transform world;
        static int nextId;
        static readonly List<Vector3> taken = new List<Vector3>(); // x, z, clearance
        static readonly Dictionary<Vector2Int, ScatterAuthoringRegion> regions = new Dictionary<Vector2Int, ScatterAuthoringRegion>();
        static GameObject stick, flint;

        [MenuItem("PRIMAL/World/Spawn Dressing")]
        public static void Apply()
        {
            terrain = Terrain.activeTerrain;
            var root = GameObject.Find("Primal World");
            if (Application.isPlaying || !terrain || !root) { Debug.LogError("Open the Game scene in edit mode first."); return; }
            world = root.transform; rng = new System.Random(Seed); nextId = FirstId;
            taken.Clear(); regions.Clear(); stick = flint = null;
            foreach (var region in Object.FindObjectsOfType<ScatterAuthoringRegion>())
                regions[new Vector2Int(region.chunkX, region.chunkZ)] = region;
            foreach (var item in Object.FindObjectsOfType<ScatterAuthoringItem>())
            {
                if (item.id >= FirstId && item.id <= LastId) { Object.DestroyImmediate(item.gameObject); continue; }
                var p = item.transform.position;
                if (new Vector2(p.x, p.z).magnitude > Edge + 20) continue;
                bool tree = IsTree(item.kind);
                taken.Add(new Vector3(p.x, p.z, tree ? 3 : 1));
                if (item.kind == ScatterAuthoringItem.ResourceKind.Stick) stick = item.gameObject;
                if (item.kind == ScatterAuthoringItem.ResourceKind.Flint) flint = item.gameObject;
            }
            if (!stick || !flint) { Debug.LogError("No authored stick or flint near spawn to copy."); return; }

            // small irregular groves, denser and larger toward the surrounding grassland
            foreach (var centre in Spread(15, 28, Edge - 10, 30))
            {
                float far = Mathf.InverseLerp(28, Edge, centre.magnitude);
                int trees = 3 + rng.Next(2) + Mathf.RoundToInt(far * 3);
                float radius = Range(8, 13);
                int species = rng.Next(100); // one dominant kind per grove
                for (int n = 0, placed = 0; n < 40 && placed < trees; n++)
                    if (Tree(centre + Disc(radius), rng.Next(100) < 70 ? species : rng.Next(100))) placed++;
                for (int n = 0; n < 2 + rng.Next(3); n++) Place(rng.Next(3) == 0 ? "Berry" : "Bush", 3, centre + Disc(radius + 4), Range(.9f, 1.1f), 1.8f);
                for (int n = 0; n < rng.Next(3); n++) Place("Fern", 3, centre + Disc(radius * .7f), Range(.9f, 1.1f), 1);
                for (int n = 0; n < 2 + rng.Next(2); n++) Loose(stick, centre + Disc(radius));
                if (rng.Next(4) == 0) Place(rng.Next(2) == 0 ? "Log" : "Stump", 2, centre + Disc(radius), Range(.85f, 1.2f), 1.5f);
            }
            // lone trees between the groves
            foreach (var at in Spread(34, Camp + 6, Edge, 14)) Tree(at, rng.Next(100));
            // bush pairs out in the grass
            foreach (var at in Spread(12, Camp, Edge, 18))
                for (int n = 0; n < 1 + rng.Next(3); n++) Place(rng.Next(3) == 0 ? "Berry" : "Bush", 3, at + Disc(4), Range(.9f, 1.1f), 1.8f);
            // stony spots: a boulder or two, smaller stones and the flint that goes with them
            foreach (var at in Spread(7, 24, 110, 35))
            {
                for (int n = 0, count = 2 + rng.Next(3); n < count; n++) Place("Rock", 5, at + Disc(5), n == 0 ? Range(1, 1.7f) : Range(.55f, .9f), 1.5f);
                for (int n = 0; n < 2; n++) Loose(flint, at + Disc(6));
            }
            // a first handful of sticks and flint just outside the camp, whichever way the player sets off
            for (int n = 0; n < 12; n++)
            {
                float angle = (n + Range(-.3f, .3f)) / 12 * Mathf.PI * 2;
                var at = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Range(14, 30);
                Loose(n % 3 == 0 ? flint : stick, at);
            }
            // loose stones (a Rock at 0.45 scale or less becomes a pickup) and more sticks scattered around the camp
            for (int n = 0; n < 24; n++) Place("Rock", 5, Disc(30), Range(.3f, .42f), 1.5f);
            for (int n = 0; n < 30; n++) Loose(stick, Disc(32));

            ScatterIdentityChecks.Check();
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
            Debug.Log($"Spawn dressing: placed {nextId - FirstId} objects.");
        }

        static bool IsTree(ScatterAuthoringItem.ResourceKind k) => k == ScatterAuthoringItem.ResourceKind.Pine || k == ScatterAuthoringItem.ResourceKind.Broadleaf
            || k == ScatterAuthoringItem.ResourceKind.Dead || k == ScatterAuthoringItem.ResourceKind.Acacia || k == ScatterAuthoringItem.ResourceKind.Tall;

        static float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        static Vector2 Disc(float radius)
        {
            float a = Range(0, Mathf.PI * 2), d = radius * Mathf.Sqrt((float)rng.NextDouble());
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
        }

        /// <summary>Random points in the ring around spawn, no two closer than the spacing.</summary>
        static List<Vector2> Spread(int count, float inner, float outer, float spacing)
        {
            var points = new List<Vector2>();
            for (int n = 0; n < 4000 && points.Count < count; n++)
            {
                var p = Disc(outer);
                if (p.magnitude >= inner && !InGlade(p) && points.TrueForAll(q => (q - p).magnitude >= spacing)) points.Add(p);
            }
            return points;
        }

        static bool InGlade(Vector2 p)
        {
            foreach (var g in Glades) if ((p - new Vector2(g.x, g.y)).magnitude < g.z) return true;
            return false;
        }

        // the surrounding grassland's mix: mostly broadleaf, some pine, a few tall and dead
        static bool Tree(Vector2 at, int roll)
        {
            if (at.magnitude < Camp + 6) return false;
            string kind = roll < 55 ? "Broadleaf" : roll < 85 ? "Pine" : roll < 95 ? "Tall" : "Dead";
            return Place(kind, kind == "Pine" ? 5 : kind == "Dead" ? 2 : 4, at, Range(.8f, 1.2f), 5.5f);
        }

        static bool Open(Vector2 at, float clearance, out Vector3 position)
        {
            var data = terrain.terrainData; var origin = terrain.transform.position;
            position = new Vector3(at.x, 0, at.y);
            position.y = terrain.SampleHeight(position) + origin.y;
            if (at.magnitude < 11 || InGlade(at) || WaterMap.Depth(position) > 0) return false;
            if (data.GetSteepness((at.x - origin.x) / data.size.x, (at.y - origin.z) / data.size.z) > 28) return false;
            // trees keep their full spacing from other trees only; undergrowth may sit close beneath them
            foreach (var t in taken)
                if ((new Vector2(t.x, t.y) - at).magnitude < (t.z >= 3 ? clearance : Mathf.Min(clearance, 1.8f))) return false;
            return true;
        }

        static bool Place(string kind, int variants, Vector2 at, float scale, float clearance)
        {
            if (!Open(at, clearance, out var position)) return false;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Primal/World/ScatterPrefabs/{kind}_{rng.Next(variants)}.prefab");
            if (!prefab) { Debug.LogError("Missing scatter prefab for " + kind); return false; }
            string category = kind == "Rock" ? "Rocks" : kind == "Bush" || kind == "Berry" ? "Bushes" : kind == "Fern" ? "Ferns" : kind == "Log" ? "Logs" : kind == "Stump" ? "Stumps" : "Trees";
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, Category(position, category));
            instance.name = kind == "Broadleaf" ? "Broadleaf Tree" : kind == "Berry" ? "Berry Bush" : kind;
            Finish(instance, position, scale, clearance);
            return true;
        }

        static void Loose(GameObject source, Vector2 at)
        {
            if (!Open(at, 1, out var position)) return;
            var copy = Object.Instantiate(source, Category(position, source == stick ? "Sticks" : "Flint"));
            copy.name = source == stick ? "Stick" : "Flint";
            Finish(copy, position, 1, 1);
        }

        static void Finish(GameObject go, Vector3 position, float scale, float clearance)
        {
            go.SetActive(true);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0, Range(0, 360), 0));
            go.transform.localScale = Vector3.one * scale;
            var identity = go.GetComponent<ScatterAuthoringItem>();
            identity.id = nextId++; identity.hasOriginalPosition = false;
            if (PrefabUtility.IsPartOfPrefabInstance(identity)) PrefabUtility.RecordPrefabInstancePropertyModifications(identity);
            taken.Add(new Vector3(position.x, position.z, clearance > 2 ? 3 : 1));
        }

        static Transform Category(Vector3 position, string name)
        {
            var origin = terrain.transform.position;
            var key = new Vector2Int(Mathf.FloorToInt((position.x - origin.x) / WorldScatter.Chunk), Mathf.FloorToInt((position.z - origin.z) / WorldScatter.Chunk));
            if (!regions.TryGetValue(key, out var region))
            {
                var go = new GameObject(WorldScatter.ScatterRegionName(terrain, key.x, key.y));
                go.transform.SetParent(WorldScatter.ScatterRegionParent(world, key.x, key.y), false);
                region = go.AddComponent<ScatterAuthoringRegion>();
                region.chunkX = key.x; region.chunkZ = key.y; region.environmentOnly = true;
                regions[key] = region;
            }
            var category = region.transform.Find(name);
            if (!category) { category = new GameObject(name).transform; category.SetParent(region.transform, false); }
            return category;
        }
    }
}

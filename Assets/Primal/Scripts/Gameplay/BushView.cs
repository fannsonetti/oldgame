using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>A modelled bush (Modeling/World/Vegetation/BERRY_BUSHES.md). Berry bushes keep their fruit in a few cluster groups
    /// whose material shows the growth stage; the plain and dead bushes are a single mesh.</summary>
    public sealed class BushView : MonoBehaviour
    {
        const int Groups = 8;
        /// <summary>Cluster atlas U offsets: ripe, flowering, small green, unripe, partly ripe.</summary>
        public static readonly float[] StageOffsets = { 0, -.75f, -.5625f, -.375f, -.1875f };

        /// <summary>The berry this bush bears; None for the plain and dead bushes.</summary>
        public ItemId item;
        public bool deadwood;
        public string label;
        public GameObject[] groups;
        /// <summary>One cluster material per entry of <see cref="StageOffsets"/>.</summary>
        public Material[] stages;

        /// <summary>Ripe clusters for the berries left; the picked ones show the regrowing stage (0 = bare).</summary>
        public void Show(int ripe, int yield, int stage)
        {
            if (groups == null || groups.Length == 0) return;
            int full = RipeGroups(ripe, yield, groups.Length);
            for (int i = 0; i < groups.Length; i++)
            {
                bool isRipe = i >= groups.Length - full, shown = isRipe || stage > 0; // picked from the first group on
                groups[i].SetActive(shown);
                if (shown) groups[i].GetComponent<Renderer>().sharedMaterial = stages[isRipe ? 0 : Mathf.Min(stage, stages.Length - 1)];
            }
        }

        public static int RipeGroups(int ripe, int yield, int groups) =>
            yield > 0 ? Mathf.CeilToInt(groups * (float)Mathf.Clamp(ripe, 0, yield) / yield) : 0;

        /// <summary>A prototype from Resources/Vegetation/{model}_PS1, its many cluster cards merged into a few meshes.
        /// Meshes made here are added to <paramref name="owned"/>.</summary>
        public static GameObject Build(string model, ItemId item, Material foliage, Material[] clusters, List<Mesh> owned)
        {
            var go = Instantiate(Resources.Load<GameObject>("Vegetation/" + model + "_PS1"));
            var view = go.AddComponent<BushView>();
            view.item = item; view.deadwood = model == "BushDead"; view.stages = clusters;
            view.label = item != ItemId.None ? Items.Get(item).name + " bush" : view.deadwood ? "Dead bush" : "Bush";

            var root = go.GetComponent<MeshFilter>();
            var mesh = Instantiate(root.sharedMesh); owned.Add(mesh); root.sharedMesh = mesh;
            float top = Mathf.Max(.001f, mesh.bounds.max.y);
            Sway(mesh, top);
            root.GetComponent<Renderer>().sharedMaterial = foliage;

            var cards = new List<MeshFilter>();
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true)) if (filter != root) cards.Add(filter);
            if (cards.Count == 0) return go;
            cards.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); // C00 first keeps each group spread over the bush
            var toRoot = go.transform.worldToLocalMatrix;
            view.groups = new GameObject[Groups];
            for (int g = 0; g < Groups; g++)
            {
                var parts = new List<CombineInstance>();
                for (int i = g; i < cards.Count; i += Groups)
                    parts.Add(new CombineInstance { mesh = cards[i].sharedMesh, transform = toRoot * cards[i].transform.localToWorldMatrix });
                var merged = new Mesh { name = model + " clusters " + g }; merged.CombineMeshes(parts.ToArray(), true, true); owned.Add(merged);
                Sway(merged, top);
                var group = new GameObject("Clusters " + g, typeof(MeshFilter), typeof(MeshRenderer));
                group.transform.SetParent(go.transform, false);
                group.GetComponent<MeshFilter>().sharedMesh = merged; group.GetComponent<Renderer>().sharedMaterial = clusters[0];
                view.groups[g] = group;
            }
            foreach (var card in cards) DestroyImmediate(card.gameObject);
            return go;
        }

        /// <summary>The PS1 shaders read wind sway from vertex alpha: none at the ground, full at the crown.</summary>
        static void Sway(Mesh mesh, float top)
        {
            var vertices = mesh.vertices; var colors = new Color[vertices.Length];
            for (int i = 0; i < colors.Length; i++) colors[i] = new Color(1, 1, 1, Mathf.Clamp01(vertices[i].y / top));
            mesh.colors = colors;
        }
    }
}

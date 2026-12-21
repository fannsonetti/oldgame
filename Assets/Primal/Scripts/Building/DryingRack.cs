using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    [Serializable]
    public sealed class DryingLoad
    {
        public uint id;
        public ItemStack input;
        public float remaining;

        public ItemStack Stack => remaining > 0 ? input : new ItemStack
        {
            item = input.item == ItemId.Pelt ? ItemId.DriedPelt : ItemId.DriedMeat,
            count = 1,
            food = input.item == ItemId.RawMeat ? input.food : null
        };
    }

    internal static class DryingRack
    {
        public const int Hooks = 3;
        // measured on the model (Modeling/Places/Camp, drying_rack_c0..c3): the hooks' barbs, and the ridge pole over its cord turns
        public const float Step = .74f, Height = 1.665f, RidgeHeight = 1.835f, RidgeRadius = .062f;
        // the room one load has: clear of its neighbours and the posts, and of the foot rail (.39) below
        const float Width = .7f, Depth = .6f, Drop = 1.15f;

        /// <summary>The hook looked at: the view is carried on from where it met the rack to the plane the hooks hang in.</summary>
        public static int HookAt(BuildingPiece piece, Vector3 point, Vector3 view)
        {
            var at = piece.transform.InverseTransformPoint(point); var along = piece.transform.InverseTransformDirection(view);
            if (at.z * along.z < 0) at += along * Mathf.Min(-at.z / along.z, 1.5f);
            return Mathf.Clamp(Mathf.RoundToInt(at.x / Step) + 1, 0, Hooks - 1);
        }

        public static Vector3 Anchor(int hook) => new Vector3((hook - 1) * Step, Height, 0);

        public static DryingLoad At(BuildingPiece piece, int hook)
        {
            if (hook < 0 || hook >= Hooks || hook >= (piece.state.drying?.Length ?? 0)) return null;
            var load = piece.state.drying[hook];
            return load == null || load.id == 0 || load.input.Empty ? null : load;
        }

        public static Recipe RecipeFor(ItemStack stack)
        {
            var recipe = stack.item == ItemId.Pelt ? CraftingCatalog.Find("dry_pelt")
                : stack.item == ItemId.RawMeat ? CraftingCatalog.Find("dry_meat") : null;
            return recipe != null && FoodData.Has(stack.food) && recipe.Takes(stack, stack.item) ? recipe : null;
        }

        public static bool Hang(BuildingPiece piece, int hook, ItemStack input, uint id)
        {
            if (!piece.Complete || !piece.def.IsDryingRack || hook < 0 || hook >= Hooks || At(piece, hook) != null) return false;
            var recipe = RecipeFor(input);
            var station = recipe == null ? null : CraftingCatalog.Required(recipe);
            if (station?.building != piece.def.id || CraftingRules.Locked(recipe, station) != null) return false;
            if (piece.state.drying?.Length != Hooks)
            {
                var previous = piece.state.drying;
                piece.state.drying = new DryingLoad[Hooks];
                if (previous != null) Array.Copy(previous, piece.state.drying, Mathf.Min(previous.Length, Hooks));
            }
            input.count = 1;
            piece.state.drying[hook] = new DryingLoad { id = id, input = input, remaining = recipe.seconds };
            return true;
        }

        public static ItemStack Take(BuildingPiece piece, int hook, uint id)
        {
            var load = At(piece, hook);
            if (load == null || load.id != id || load.remaining > 0) return default;
            piece.state.drying[hook] = null;
            return load.Stack;
        }

        public static bool Advance(BuildingPiece piece, float dt)
        {
            bool changed = false;
            for (int hook = 0; hook < Hooks; hook++)
            {
                var load = At(piece, hook);
                if (load == null || load.remaining <= 0) continue;
                int before = Mathf.CeilToInt(load.remaining);
                load.remaining = Mathf.Max(0, load.remaining - dt);
                changed |= Mathf.CeilToInt(load.remaining) != before;
            }
            return changed;
        }

        public static MeshFilter Show(BuildingPiece rack, int hook, DryingLoad load)
        {
            var stack = load.Stack;
            bool pelt = load.input.item == ItemId.Pelt;
            if (pelt) stack = load.input;
            var mesh = FoodLook.ItemMesh(stack, out var material);
            var go = new GameObject(Items.Get(load.Stack.item).name + " on hook", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(rack.transform, false);
            go.transform.localPosition = pelt ? new Vector3(Anchor(hook).x, RidgeHeight, 0) : Anchor(hook);
            if (pelt) Drape(mesh); else Hang(mesh);
            var filter = go.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (pelt && load.remaining <= 0)
            {
                var tint = new MaterialPropertyBlock();
                tint.SetColor("_Color", new Color(.78f, .65f, .47f));
                renderer.SetPropertyBlock(tint);
            }
            var hit = go.AddComponent<BoxCollider>();
            hit.center = mesh.bounds.center;
            hit.size = Vector3.Max(mesh.bounds.size, Vector3.one * .12f);
            hit.isTrigger = true;
            return filter;
        }

        /// <summary>Turns a mesh's longest side upright and its thinnest to face along z.</summary>
        static Quaternion Upright(Vector3 size)
        {
            int tall = 0, thin = 2;
            for (int i = 1; i < 3; i++) if (size[i] > size[tall]) tall = i;
            for (int i = 2; i >= 0; i--) if (size[i] < size[thin]) thin = i;
            if (thin == tall) thin = (tall + 1) % 3;
            Vector3 up = default, forward = default; up[tall] = 1; forward[thin] = 1;
            return Quaternion.Inverse(Quaternion.LookRotation(forward, up));
        }

        /// <summary>A cut hangs by its narrower end, its weight straight below the hook (the mesh's origin).</summary>
        static void Hang(Mesh mesh)
        {
            var v = mesh.vertices; var n = mesh.normals;
            var turn = Upright(mesh.bounds.size); var centre = mesh.bounds.center;
            float half = Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.y, mesh.bounds.extents.z);
            Bounds End(int side)
            {
                var b = new Bounds(); bool any = false;
                foreach (var p in v)
                {
                    var q = turn * (p - centre);
                    if (q.y * side < half * .85f) continue;
                    if (any) b.Encapsulate(q); else { b = new Bounds(q, Vector3.zero); any = true; }
                }
                return b;
            }
            Bounds top = End(1), bottom = End(-1);
            if (bottom.size.x * bottom.size.z < top.size.x * top.size.z * .8f) { turn = Quaternion.Euler(0, 0, 180) * turn; top = End(1); }
            var tip = new Vector3(top.center.x, top.max.y, top.center.z);
            turn = Quaternion.FromToRotation(-tip, Vector3.down) * turn;
            tip = Vector3.up * tip.magnitude;
            var box = new Bounds();
            for (int i = 0; i < v.Length; i++) { v[i] = turn * (v[i] - centre) - tip; n[i] = turn * n[i]; box.Encapsulate(v[i]); }
            float wide = 2 * Mathf.Max(box.max.x, -box.min.x), deep = 2 * Mathf.Max(box.max.z, -box.min.z);
            float scale = Mathf.Min(1, Width / wide, Mathf.Min(Depth / deep, Drop / -box.min.y));
            for (int i = 0; i < v.Length; i++) v[i] *= scale;
            mesh.vertices = v; mesh.normals = n; mesh.RecalculateBounds();
        }

        /// <summary>A hide is thrown over the ridge pole (the mesh's origin) fur side out, half falling down each side.</summary>
        static void Drape(Mesh mesh)
        {
            var size = mesh.bounds.size; var turn = Upright(size); var centre = mesh.bounds.center;
            var flat = turn * size; float thick = Mathf.Abs(flat.z);
            const float quarter = Mathf.PI * .5f * RidgeRadius;
            float scale = Mathf.Min(1, Width / Mathf.Abs(flat.x), 2 * (Drop + quarter) / Mathf.Abs(flat.y));
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tint = new List<Color>(); var tris = new List<int>(mesh.triangles);
            foreach (var p in mesh.vertices) v.Add((turn * (p - centre) + Vector3.forward * thick * .5f) * scale);
            foreach (var d in mesh.normals) n.Add(turn * d);
            mesh.GetUVs(0, uv); mesh.GetColors(tint);
            // edges across the hide where it bends, or its long triangles would cut straight through the pole
            for (int k = -2; k <= 2; k++) Split(k * .5f * quarter, v, n, uv, tint, ref tris);
            for (int i = 0; i < v.Count; i++)
            {
                var p = v[i]; float side = p.y < 0 ? -1 : 1, fall = Mathf.Abs(p.y) - quarter, away = RidgeRadius + p.z;
                float angle = Mathf.Clamp(p.y / RidgeRadius, -Mathf.PI * .5f, Mathf.PI * .5f);
                // the loose part ripples a little, always away from the pole
                if (fall > 0) away += .012f * (1 + Mathf.Sin(p.x * 17 + side)) * Mathf.Clamp01(fall / .35f);
                v[i] = new Vector3(p.x, Mathf.Cos(angle) * away - Mathf.Max(0, fall), -Mathf.Sin(angle) * away);
                n[i] = Quaternion.AngleAxis(-90 - angle * Mathf.Rad2Deg, Vector3.right) * n[i]; // flat, the fur faces +z; over the top it faces up
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(tint); mesh.SetTriangles(tris, 0);
        }

        /// <summary>Cuts every triangle that crosses height y along it.</summary>
        static void Split(float y, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color> tint, ref List<int> tris)
        {
            int Mix(int a, int b)
            {
                float t = Mathf.InverseLerp(v[a].y, v[b].y, y);
                v.Add(Vector3.Lerp(v[a], v[b], t)); n.Add(Vector3.Lerp(n[a], n[b], t).normalized);
                if (uv.Count > 0) uv.Add(Vector2.Lerp(uv[a], uv[b], t));
                if (tint.Count > 0) tint.Add(Color.Lerp(tint[a], tint[b], t));
                return v.Count - 1;
            }
            var cut = new List<int>(tris.Count);
            for (int t = 0; t < tris.Count; t += 3)
            {
                bool a = v[tris[t]].y > y, b = v[tris[t + 1]].y > y, c = v[tris[t + 2]].y > y;
                if (a == b && b == c) { cut.Add(tris[t]); cut.Add(tris[t + 1]); cut.Add(tris[t + 2]); continue; }
                int lone = b == c ? 0 : a == c ? 1 : 2;
                int i = tris[t + lone], j = tris[t + (lone + 1) % 3], k = tris[t + (lone + 2) % 3], p = Mix(i, j), q = Mix(i, k);
                cut.AddRange(new[] { i, p, q, p, j, k, p, k, q });
            }
            tris = cut;
        }
    }
}

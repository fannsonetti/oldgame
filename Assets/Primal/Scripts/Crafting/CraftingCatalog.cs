
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    [Serializable] public sealed class CraftAmount
    {
        public string item, copyFoodFrom;
        public int count;
        public ItemId Item => (ItemId)Enum.Parse(typeof(ItemId), item);
    }

    [Serializable] public sealed class CraftTool
    {
        public string item;
        public int wear;
        public ItemId Item => (ItemId)Enum.Parse(typeof(ItemId), item);
    }

    [Serializable] public sealed class CraftStation
    {
        public string id, building, name, research, discovery;
        public int age;
    }

    [Serializable] public sealed class Recipe
    {
        public string id, category, station, research, discovery, preparation;
        public int age;
        public float seconds;
        public CraftAmount[] materials, outputs;
        public CraftTool[] tools;
        public string Name => Items.Get(outputs[0].Item).name;
        public static Recipe[] All => CraftingCatalog.Recipes;

        public bool Takes(ItemStack stack, ItemId item)
        {
            if (stack.Empty || stack.item != item) return false;
            if (item != ItemId.RawMeat || preparation != "fresh_cut") return true;
            var cut = stack.food;
            return Inventory.CanBeDriedMeat(cut) && cut.cooking.Length == 1 && cut.Undercooked >= .99f
                && Array.TrueForAll(cut.cooking[0].brown, side => side <= .01f);
        }
    }

    /// <summary>Stable recipe and station IDs are shared by the menu, saved buildings and co-op requests.</summary>
    public static class CraftingCatalog
    {
        [Serializable] sealed class Catalog { public CraftStation[] stations; public Recipe[] recipes; }

        static readonly Dictionary<string, CraftStation> stations = new Dictionary<string, CraftStation>(StringComparer.Ordinal);
        static readonly Dictionary<string, CraftStation> buildings = new Dictionary<string, CraftStation>(StringComparer.Ordinal);
        static readonly Dictionary<string, Recipe> recipes = new Dictionary<string, Recipe>(StringComparer.Ordinal);
        public static readonly Recipe[] Recipes;

        static CraftingCatalog()
        {
            var catalogs = Resources.LoadAll<TextAsset>("Crafting").OrderBy(asset => asset.name, StringComparer.Ordinal)
                .Select(ReadCatalog).Where(catalog => catalog != null).ToArray();
            foreach (var catalog in catalogs)
                foreach (var station in catalog.stations ?? Array.Empty<CraftStation>())
                {
                    if (station == null) continue;
                    if (station.age < 1 || string.IsNullOrWhiteSpace(station.name) || string.IsNullOrWhiteSpace(station.id)
                        || string.IsNullOrWhiteSpace(station.building) || stations.ContainsKey(station.id) || buildings.ContainsKey(station.building))
                    {
                        Debug.LogError("[Primal] Invalid crafting station " + station.id);
                        continue;
                    }
                    stations.Add(station.id, station);
                    buildings.Add(station.building, station);
                }

            var ordered = new List<Recipe>();
            foreach (var catalog in catalogs)
                foreach (var recipe in catalog.recipes ?? Array.Empty<Recipe>())
                {
                    if (recipe == null) continue;
                    recipe.tools ??= Array.Empty<CraftTool>();
                    if (!Valid(recipe) || recipes.ContainsKey(recipe.id))
                    {
                        Debug.LogError("[Primal] Invalid crafting recipe " + recipe.id);
                        continue;
                    }
                    recipes.Add(recipe.id, recipe);
                    ordered.Add(recipe);
                }
            Recipes = ordered.ToArray();
        }

        static Catalog ReadCatalog(TextAsset asset)
        {
            try { return JsonUtility.FromJson<Catalog>(asset.text); }
            catch (ArgumentException error)
            {
                Debug.LogError($"[Primal] Cannot read crafting catalog {asset.name}: {error.Message}");
                return null;
            }
        }

        static bool Valid(Recipe recipe)
        {
            if (string.IsNullOrWhiteSpace(recipe.id) || string.IsNullOrWhiteSpace(recipe.category) || recipe.age < 1
                || !(recipe.seconds > 0) || float.IsInfinity(recipe.seconds) || recipe.outputs == null || recipe.outputs.Length == 0
                || recipe.materials == null || !string.IsNullOrEmpty(recipe.station) && !stations.ContainsKey(recipe.station)
                || !string.IsNullOrEmpty(recipe.preparation) && recipe.preparation != "fresh_cut") return false;
            if (recipe.materials.Any(a => !ValidAmount(a)) || recipe.outputs.Any(a => !ValidAmount(a))
                || recipe.materials.Select(a => a.Item).Distinct().Count() != recipe.materials.Length
                || recipe.tools.Any(t => t == null || !ValidItem(t.item) || t.wear < 0 || t.wear > Items.CraftDurability(t.Item))
                || recipe.tools.Select(t => t.Item).Distinct().Count() != recipe.tools.Length) return false;
            return recipe.outputs.All(a =>
                string.IsNullOrEmpty(a.copyFoodFrom) ? a.Item != ItemId.DriedMeat
                : a.count == 1 && Items.Get(a.Item).maxStack == 1 && Inventory.HasData(a.Item)
                    && recipe.materials.Any(m => m.item == a.copyFoodFrom && Inventory.HasData(m.Item)));
        }

        static bool ValidAmount(CraftAmount amount) => amount != null && ValidItem(amount.item) && amount.count > 0
            && amount.count <= Items.Get(amount.Item).maxStack * Inventory.Carry;
        static bool ValidItem(string item) => Enum.TryParse(item, out ItemId id) && id.ToString() == item && id != ItemId.None
            && id != ItemId.Log && Items.Known(id);

        public static Recipe Find(string id) => !string.IsNullOrEmpty(id) && recipes.TryGetValue(id, out var recipe) ? recipe : null;
        public static CraftStation Station(string building) => building != null && buildings.TryGetValue(building, out var station) ? station : null;
        internal static CraftStation Required(Recipe recipe) => !string.IsNullOrEmpty(recipe.station) ? stations[recipe.station] : null;
    }

    /// <summary>One player's unlocked keys: their technological age, known research and noticed discoveries (see <see cref="KnowledgeState"/>).</summary>
    internal readonly struct CraftProgress
    {
        /// <summary>Creative mode and test rigs: nothing is locked.</summary>
        public static readonly CraftProgress All = new CraftProgress(int.MaxValue, _ => true, _ => true);

        readonly int age;
        readonly Func<string, bool> researched, discovered;

        public CraftProgress(int age, Func<string, bool> researched = null, Func<string, bool> discovered = null)
        {
            this.age = age;
            this.researched = researched;
            this.discovered = discovered;
        }

        public string Locked(int requiredAge, string research, string discovery)
        {
            if (requiredAge > age) return "Requires technological age " + requiredAge;
            if (!string.IsNullOrEmpty(research) && researched?.Invoke(research) != true) return "Engram required · " + KnowledgeCatalog.Name(research);
            if (!string.IsNullOrEmpty(discovery) && discovered?.Invoke(discovery) != true) return "Discovery required · " + discovery;
            return null;
        }
    }
}

using System;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Every experience number, from Resources/Progression.json. Only the host (or a lone player) awards it.</summary>
    public static class Progression
    {
        [Serializable] public struct Reward { public string id; public double xp; }
        [Serializable] public struct Place { public int id; public string name; public float x, z, radius; public double xp; }
        [Serializable] public sealed class Data
        {
            public double[] levels;
            public int pointsPerLevel;
            public double hand, shareFraction, craftDefault, buildDefault;
            public float shareRadius, discoverRadius;
            public Reward[] tools, craft, build, kill, discover;
            public Place[] places;
        }

        static Data data;
        public static Data Rules => data ??= JsonUtility.FromJson<Data>(Resources.Load<TextAsset>("Progression").text);

        public static int MaxLevel => Rules.levels.Length;
        public static double XpFor(int level) => Rules.levels[Mathf.Clamp(level, 1, MaxLevel) - 1];

        static double Of(Reward[] table, string id, double otherwise = 0)
        {
            foreach (var r in table) if (r.id == id) return r.xp;
            return otherwise;
        }

        public static double Craft(Recipe recipe) => Of(Rules.craft, recipe.id, Rules.craftDefault);
        public static double Build(BuildingDefinition def) => Of(Rules.build, def.id, Rules.buildDefault);
        public static double Kill(Animal animal) => Of(Rules.kill, animal.species.name);
        public static double Tool(ItemId tool) => Of(Rules.tools, tool.ToString());

        /// <summary>The first significant location near <paramref name="at"/> this survivor has not found: records it and
        /// returns its reward, or 0.</summary>
        public static double Discover(KnowledgeState state, Vector3 at, LandmarkWorld landmarks, out string name)
        {
            name = null;
            bool Near(Vector3 there, float radius) => new Vector2(there.x - at.x, there.z - at.z).sqrMagnitude <= radius * radius;
            if (!World.Current.Generated) foreach (var p in Rules.places) // places on the handcrafted map
                if (!state.found.Contains(p.id) && Near(new Vector3(p.x, 0, p.z), p.radius)) { state.found.Add(p.id); name = p.name; return p.xp; }
            if (!landmarks) return 0;
            foreach (var e in landmarks.All)
            {
                if (!e.named || state.found.Contains(e.id) || !Near(e.home, Rules.discoverRadius + e.radius)) continue;
                double xp = Of(Rules.discover, e.type.key);
                if (xp <= 0) continue;
                state.found.Add(e.id); name = e.name; return xp;
            }
            return 0;
        }
    }
}

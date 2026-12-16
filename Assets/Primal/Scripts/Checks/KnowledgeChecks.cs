#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Age I research, checked as data: all of it can be reached from raw materials alone, with no artifact or fragment, so none
    /// can be missed, though artifacts spare much of the work; every instrument can be made before the experiments that take it; what is learned never depends on the order it was learned in; older saves keep what they knew.
    /// </summary>
    public static class KnowledgeChecks
    {
        [UnityEditor.MenuItem("PRIMAL/Validate Age I Research")]
        public static void Run()
        {
            KnowledgeCatalog.Validate();
            Consistent();
            Reachable();
            ArtifactsMatter();
            AnyOrder();
            CarriesOver();
            Migrates();
            Debug.Log("[Primal] Age I research validated.");
        }

        // what bare hands can always gather (wood from beaten stumps, and small rocks are picked up), and the materials that take a tool first.
        // The starter camp's supplies are not counted: progress must not depend on them, nor on finding a loose bone.
        static readonly ItemId[] ByHand = { ItemId.Stick, ItemId.Wood, ItemId.Stone, ItemId.Flint, ItemId.Fiber, ItemId.Thatch, ItemId.Berries, ItemId.Mushroom, ItemId.Wildflower, ItemId.Feather,
            ItemId.Wheat, ItemId.WheatSeeds, ItemId.Carrot, ItemId.CarrotSeeds, ItemId.Potato, ItemId.Onion, ItemId.OnionSeeds };
        static readonly ItemId[] Skinning = { ItemId.HandAxe, ItemId.FlintKnife, ItemId.BoneKnife }; // before Worked, which uses it
        static readonly (ItemId item, ItemId[] by)[] Worked =
        {
            (ItemId.Log, new[] { ItemId.HandAxe, ItemId.StoneAxe }), (ItemId.Wool, new[] { ItemId.Shears }),
            (ItemId.Pelt, Skinning), (ItemId.RawMeat, Skinning), (ItemId.Bone, Skinning), (ItemId.Antler, Skinning), (ItemId.AnimalFat, Skinning), (ItemId.PoisonousPotato, new[] { ItemId.StoneHoe }), // only a farmed plant hides one
        };

        /// <summary>The design's standing rules.</summary>
        static void Consistent()
        {
            var made = new HashSet<ItemId>(Recipe.All.SelectMany(r => r.outputs).Select(o => o.Item));
            foreach (var i in KnowledgeCatalog.Instruments) Require(made.Contains(i.Item) && i.use != "fire", i.item + " is a made tool for one slot");
            foreach (var raw in new[] { ItemId.Stone, ItemId.Flint, ItemId.Bone, ItemId.Stick, ItemId.Wood }) Require(KnowledgeCatalog.InstrumentFor(raw) == null, raw + " is no instrument");
            string Of(ItemId item) => KnowledgeCatalog.InstrumentFor(item)?.use;
            Require(Of(ItemId.WoodHammer) == "percussion" && Of(ItemId.StoneMaul) == "percussion" && Of(ItemId.FlintKnife) == "cutting" && Of(ItemId.BoneKnife) == "cutting"
                && Of(ItemId.HandAxe) == "shaping" && Of(ItemId.StoneAxe) == "shaping" && Of(ItemId.MeasuringCord) == "measuring", "each instrument is in its slot");
            foreach (var e in KnowledgeCatalog.Experiments) Require(e.needs.All(n => n == "fire"), e.id + " asks for tools by name");
            foreach (var g in KnowledgeCatalog.Engrams)
                if (g.known) Require(g.requires.Length > 0 && g.requires.All(d => KnowledgeCatalog.Discovery(d).known) && g.after.All(a => KnowledgeCatalog.Engram(a).known), "everyone understands the starting engram " + g.id);
                else Require(g.requires.Any(d => !KnowledgeCatalog.Discovery(d).known), g.id + " takes something to discover");
            foreach (var d in KnowledgeCatalog.Discoveries)
            {
                // Projectiles is learned by a successful thrown hit, not by a table experiment.
                bool eventDiscovery = d.id == "concept.projectiles";
                Require(d.known || eventDiscovery || KnowledgeCatalog.Revealing(d.id).Any(), d.id + " has an acquisition method");
                Require(!d.known || !KnowledgeCatalog.Revealing(d.id).Any(), d.id + " needs no experiment");
                Require(d.Property || eventDiscovery || FindingIcons.Of(d) != FindingIcons.Category(d.kind), d.id + " has its own picture");
            }
            foreach (var kind in new[] { "material", "artifact", "technique", "concept" }) Require(FindingIcons.Category(kind), "a sign for " + kind);
            Require(!Items.Known(ItemId.FlintFlake) && !Recipe.All.Any(r => r.outputs.Concat(r.materials).Any(m => m.Item == ItemId.FlintFlake)), "flint flakes are gone");
        }

        /// <summary>The order in which a fresh survivor can work through everything.</summary>
        static List<Experiment> Play(KnowledgeState state, HashSet<ItemId> items, HashSet<string> built)
        {
            var order = new List<Experiment>();
            for (bool changed = true; changed;)
            {
                changed = false;
                // A thrown stone can hit a grassland animal, independently of research.
                if (items.Contains(ItemId.Stone) && !state.Discovered("concept.projectiles"))
                { state.discovered.Add("concept.projectiles"); changed = true; }
                foreach (var w in Worked) if (w.by.Any(items.Contains)) changed |= items.Add(w.item);
                foreach (var d in BuildingDefinition.All) if (state.Knows(d.research) && d.Costs.All(c => items.Contains(c.item))) changed |= built.Add(d.id);
                if (KnowledgeCatalog.Stations.Any(s => built.Contains(s.building)))
                    foreach (var e in KnowledgeCatalog.Experiments)
                        if (items.Contains(e.Sample) && !ResearchRules.Done(e, state) && e.Instruments.All(kind => kind.Any(items.Contains)) && (e.needs.Length == 0 || built.Contains("campfire")) && e.requires.All(state.Discovered))
                        {
                            state.Study(e); changed = true; order.Add(e);
                            foreach (var b in e.byproducts) items.Add(b.Item);
                            if (e.Into != ItemId.None) items.Add(e.Into);
                        }
                foreach (var g in KnowledgeCatalog.Engrams) if (state.Status(g) == EngramStatus.Available) { state.learned.Add(g.id); changed = true; }
                foreach (var r in Recipe.All)
                    if (state.Knows(r.research) && (CraftingCatalog.Required(r) is var at && (at == null || built.Contains(at.building)))
                        && r.materials.All(m => items.Contains(m.Item)) && r.tools.All(t => items.Contains(t.Item)))
                        foreach (var o in r.outputs) changed |= items.Add(o.Item);
            }
            return order;
        }

        static void Reachable()
        {
            var items = new HashSet<ItemId>(ByHand); var state = new KnowledgeState(); var built = new HashSet<string>();
            var order = Play(state, items, built);
            Debug.Log("[Primal] Progression without artifacts: " + string.Join(" > ", order.Select(e => e.name)));
            var first = order.SelectMany(e => e.Tools).First();
            Require(first == ItemId.WoodHammer && order.FindIndex(e => e.id == "flint_strike") < order.FindIndex(e => e.Tools.Contains(ItemId.FlintKnife)), "the wooden hammer comes first, then the flint knife");
            void None(string what, IEnumerable<string> lost) { var l = lost.ToArray(); Require(l.Length == 0, what + " out of reach without artifacts: " + string.Join(", ", l)); }
            None("discoveries", KnowledgeCatalog.Discoveries.Where(d => !state.Discovered(d.id)).Select(d => d.id));
            None("engrams", KnowledgeCatalog.Engrams.Where(g => g.age == 1 && !state.Knows(g.id)).Select(g => g.id));
            None("recipes", Recipe.All.Where(r => r.age <= 1 && r.outputs.Any(o => !items.Contains(o.Item))).Select(r => r.id));
            None("buildings", BuildingDefinition.All.Where(d => !built.Contains(d.id)).Select(d => d.id));
            // every find is worth picking up, and every fragment can be recovered from something
            foreach (var item in ArtifactModels.All) Require(KnowledgeCatalog.Artifact(item) && KnowledgeCatalog.Researchable(item), item + " can be studied");
            foreach (var d in BuildingDefinition.All) Require(!string.IsNullOrEmpty(d.research), "building " + d.id + " names its engram");
        }

        /// <summary>The steps a goal takes at the least: what one must study first, from materials alone.</summary>
        static int Steps(string discovery, HashSet<string> seen)
        {
            if (KnowledgeCatalog.Discovery(discovery).known || !seen.Add(discovery)) return 0;
            var e = KnowledgeCatalog.Revealing(discovery).First(x => !KnowledgeCatalog.Artifact(x.Sample));
            foreach (var r in e.reveals) seen.Add(r);
            int n = 1 + e.requires.Sum(r => Steps(r, seen));
            foreach (var kind in e.Instruments) // the tool itself has to be understood, by the cheapest of those that suit
                n += kind.Min(t => KnowledgeCatalog.Engram(Recipe.All.First(r => r.outputs.Any(o => o.Item == t)).research).requires.Sum(r => Steps(r, new HashSet<string>(seen))));
            return n;
        }

        /// <summary>What older peoples invented is one look at what they left, or a long way round without it.</summary>
        static void ArtifactsMatter()
        {
            foreach (var id in new[] { "concept.archery", "concept.clothing", "technique.hafting", "concept.barbs", "concept.shelter", "concept.barriers", "concept.storage", "technique.joinery" })
            {
                Require(KnowledgeCatalog.Revealing(id).Any(e => KnowledgeCatalog.Artifact(e.Sample) && e.requires.Length == 0 && e.Tools.Length == 0), id + " can be read off an artifact at once");
                int steps = Steps(id, new HashSet<string>());
                Require(steps >= 6, id + " takes a long way without an artifact, not " + steps);
            }
        }

        /// <summary>The same discoveries in many orders always show and allow the same engrams.</summary>
        static void AnyOrder()
        {
            var all = KnowledgeCatalog.Discoveries.Where(d => !d.known).Select(d => d.id).ToArray();
            for (int seed = 0; seed < 40; seed++)
            {
                var rng = new System.Random(seed); int take = 1 + rng.Next(all.Length);
                var set = all.OrderBy(_ => rng.Next()).Take(take).ToArray();
                string Learn(IEnumerable<string> order)
                {
                    var s = new KnowledgeState();
                    foreach (var d in order) { s.discovered.Add(d); foreach (var g in KnowledgeCatalog.Engrams) if (s.Status(g) == EngramStatus.Available) s.learned.Add(g.id); }
                    for (int i = 0; i < 4; i++) foreach (var g in KnowledgeCatalog.Engrams) if (s.Status(g) == EngramStatus.Available) s.learned.Add(g.id);
                    return string.Join(",", KnowledgeCatalog.Engrams.Select(g => g.id + s.Status(g)));
                }
                Require(Learn(set) == Learn(set.Reverse()), "knowledge does not depend on its order (seed " + seed + ")");
            }
        }

        /// <summary>The associations the design asks for.</summary>
        static void CarriesOver()
        {
            EngramStatus Of(string engram, params string[] found) => new KnowledgeState { discovered = found.ToList() }.Status(KnowledgeCatalog.Engram(engram));
            foreach (var g in new[] { "wattle_walls", "doorways", "roofing" }) Require(Of(g, "concept.shelter") != EngramStatus.Undiscovered, "shelter shows " + g);
            foreach (var g in new[] { "hide_shirt", "leggings", "hide_boots", "hide_dress" })
                Require(Of(g, "concept.clothing", "technique.stitching", "leather.tough") == EngramStatus.Available, "protective clothing carries over to " + g);
            Require(Of("wool_tunic", "wool.warm") == EngramStatus.Undiscovered, "a warm material alone is not a garment");
            Require(Of("wool_tunic", "concept.clothing", "technique.stitching", "technique.weaving", "wool.warm") == EngramStatus.Available, "knowing garments, wool makes a tunic");
            // how a later age joins in: a cast axe shown by casting, not by melting
            var cast = new Engram { id = "check", name = "check", requires = new[] { "flint.edge", "technique.hafting" }, after = new string[0], reveal = new[] { "technique.hafting" }, legacy = new string[0] };
            Require(new KnowledgeState { discovered = { "flint.edge" } }.Status(cast) == EngramStatus.Undiscovered, "a property alone does not show equipment");
            Require(new KnowledgeState { discovered = { "flint.edge", "technique.hafting" } }.Status(cast) == EngramStatus.Available, "the technique shows what is already understood");
        }

        static void Migrates()
        {
            var old = KnowledgeState.Through(1);
            Require(KnowledgeCatalog.Engrams.Where(g => g.age == 1).All(g => old.Knows(g.id)), "worlds from before research keep every recipe");
            // a version 4 record: the engrams it had stay learned, with whatever they rest on now
            var v4 = new KnowledgeState { learned = { "stone_axe", "bow", "wattle_walls", "hide_shirt" }, discovered = { "flint.glassy", "wood.grain" } };
            v4.Upgrade(4);
            foreach (var id in new[] { "stone_axe", "bow", "wattle_walls", "hide_shirt" })
                Require(v4.Knows(id) && v4.Missing(KnowledgeCatalog.Engram(id)).Count == 0, "migration keeps " + id + " and completes it");
            Require(v4.Discovered("flint.glassy") && v4.Discovered("wood.grain"), "migration keeps discoveries");

            // a whole version 5 world with flakes everywhere they can be
            var bench = new ItemStack[Inventory.Size]; bench[Workbench.First] = new ItemStack { item = ItemId.FlintFlake, count = 30 };
            // the old rack: hand axe, hammer, bone knife, stone
            var rack = new[] { ItemId.HandAxe, ItemId.WoodHammer, ItemId.BoneKnife, ItemId.Stone };
            for (int i = 0; i < rack.Length; i++) bench[Workbench.ToolsStart + i] = new ItemStack { item = rack[i], count = 1, craftWear = i < 3 ? 5 : 0 };
            var desk = new ItemStack[Inventory.Size];
            desk[ResearchTable.First] = new ItemStack { item = ItemId.Bone, count = 2 }; desk[ResearchTable.Instruments] = new ItemStack { item = ItemId.Stone, count = 1 };
            desk[ResearchTable.Instruments + 1] = new ItemStack { item = ItemId.HandAxe, count = 1, craftWear = 7 }; desk[ResearchTable.Instruments + 2] = new ItemStack { item = ItemId.FlintFlake, count = 1 };
            desk[ResearchTable.Instruments + 3] = new ItemStack { item = ItemId.MeasuringCord, count = 1 };
            var pack = new ItemStack[Inventory.Size]; pack[0] = new ItemStack { item = ItemId.FlintFlake, count = 30 }; pack[7] = new ItemStack { item = ItemId.Flint, count = 20 };
            var world = new Primal.SaveData
            {
                version = 5, inventory = pack, knowledge = new KnowledgeState { discovered = { "flake.edge", "pelt.rots" }, learned = { "flint_flakes", "wattle_walls", "fencing" }, studied = { "OldFurVest" } },
                survivors = new List<Primal.Survivor> { new Primal.Survivor { id = "guest", inventory = (ItemStack[])pack.Clone(), knowledge = new KnowledgeState { learned = { "flint_flakes" } } } },
                buildings = new List<BuildingRecord> { new BuildingRecord { id = 1, def = "crafting_station", workbench = bench }, new BuildingRecord { id = 2, def = "research_table", workbench = desk } },
                loose = new List<LooseStack> { new LooseStack { id = -5, stack = new ItemStack { item = ItemId.FlintFlake, count = 4 } } },
            };
            Dictionary<ItemId, int> Count() => world.inventory.Concat(world.survivors[0].inventory).Concat(world.buildings.SelectMany(b => b.workbench)).Concat(world.loose.Select(l => l.stack))
                .Where(s => !s.Empty).GroupBy(s => s.item == ItemId.FlintFlake ? ItemId.Flint : s.item).ToDictionary(g => g.Key, g => g.Sum(s => s.count));
            var had = Count();
            world.Upgrade(); world.Upgrade();
            world = JsonUtility.FromJson<Primal.SaveData>(JsonUtility.ToJson(world));
            var has = Count();
            Require(had.Count == has.Count && had.All(h => has[h.Key] == h.Value), "migration loses no item");
            Require(world.inventory.Concat(world.buildings.SelectMany(b => b.workbench)).Concat(world.loose.Select(l => l.stack)).All(s => s.Empty || Items.Known(s.item) && s.count <= Items.Get(s.item).maxStack), "only whole flint, in stacks that fit");
            for (int i = 0; i < Workbench.Tools.Length; i++) { var s = world.buildings[0].workbench[Workbench.ToolsStart + i]; Require(s.Empty || s.item == Workbench.Tools[i] && s.craftWear == 5, "each tool hangs in its own place, worn as it was"); }
            Require(world.buildings[1].workbench[ResearchTable.Instruments + 2].craftWear == 7, "the hand axe moves to the shaping slot");
            foreach (var k in new[] { world.knowledge, world.survivors[0].knowledge }) Require(k.Knows("flint_knife") && k.Discovered("technique.knapping"), "whoever made flakes can make the knife");
            Require(world.knowledge.Discovered("flint.edge") && world.knowledge.Knows("wattle_walls") && !world.knowledge.Knows("doorways") && world.knowledge.studied.Contains("OldFurVest"), "knowledge carries over, no more and no less");

            var station = KnowledgeCatalog.Stations[0]; var slots = new ItemStack[Inventory.Size]; int at = ResearchTable.First;
            slots[at] = new ItemStack { item = ItemId.Flint, count = 2 }; slots[at + 1] = new ItemStack { item = ItemId.Bone, count = 1 };
            slots[at + 3] = new ItemStack { item = ItemId.FlintFlake, count = 5 }; slots[at + 5] = new ItemStack { item = ItemId.Stone, count = 1 };
            int before = slots.Sum(s => s.Empty ? 0 : s.count);
            var left = ResearchTable.Rearrange(slots, station);
            Require(before == slots.Sum(s => s.Empty ? 0 : s.count) + left.Sum(s => s.count), "nothing on an old table is lost");
            for (int i = at; i < ResearchTable.End(station); i++) Require(slots[i].Empty || ResearchTable.Accepts(station, i, slots[i].item), "an old table's slots are valid");
        }

        internal static void Require(bool ok, string what) { if (!ok) throw new System.Exception("[Primal] Research check failed: " + what); }
    }
}
#endif

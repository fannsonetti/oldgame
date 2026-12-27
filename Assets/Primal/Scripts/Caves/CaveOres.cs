using System;
using System.Collections.Generic;
using Primal.Gameplay;
using UnityEngine;

namespace Primal.Caves
{
    public enum CaveOreSize { Small, Medium, Large }

    public enum CaveRoomSize { Small, Medium, Big }

    /// <summary>An ore deposit in a cave, on one of the <see cref="CaveModuleDef.OreSpots"/> of its room.</summary>
    public sealed class CaveOre
    {
        /// <summary>As in the name of its model: the metal, and the stone it sits in where there is more than one.</summary>
        public string Kind;
        public CaveOreSize Size;
        public int Module;
        public CaveVec2 At;
        public double Floor;
        /// <summary>The heading of its front, into the room.</summary>
        public double Facing;

        /// <summary>Name of its model in Resources/NewWorldArt/Deposits, without the _PS1 at the end.</summary>
        public string Model => "Deposit_" + Kind + (Size == CaveOreSize.Large ? "" : "_" + Size);
    }

    /// <summary>
    /// Puts ore deposits in a cave. They stand only on the ore spots that each module comes with, and the seed picks which of
    /// those are used. The bigger the room, the more ore and the more often a large deposit. Only ores whose own rock is the
    /// cave's stone are used: a cave has a few kinds, and each room one of them. Another stone gives other ores in the same places.
    /// </summary>
    public static class CaveOres
    {
        /// <summary>An ore and how common it is.</summary>
        public struct Chance { public string Kind; public double Weight; }

        /// <summary>What a room of some size holds. The shares are of its deposits; the rest of them are small.</summary>
        struct Amount { public double Floor; public int Least, Most; public double Medium, Large; }

        /// <summary>By <see cref="CaveRoomSize"/>. Floor is where the size starts, in square metres.</summary>
        static readonly Amount[] Amounts =
        {
            new Amount { Floor = 0, Least = 1, Most = 2, Medium = 0.30, Large = 0.05 },
            new Amount { Floor = 50, Least = 1, Most = 3, Medium = 0.35, Large = 0.15 },
            new Amount { Floor = 80, Least = 3, Most = 5, Medium = 0.35, Large = 0.25 },
        };

        /// <summary>Junctions are for walking through: this many have ore. Every chamber and dead end has.</summary>
        const double JunctionOre = 0.5;

        /// <summary>How far each size reaches from its middle, by <see cref="CaveOreSize"/>. Measured from the models.</summary>
        static readonly double[] Reach = { 0.7, 1.02, 1.55 };

        /// <summary>How far its middle stands from the wall. Less than the depth of the shallowest model, so that no gap is left behind it.</summary>
        static readonly double[] Back = { 0.3, 0.42, 0.7 };

        /// <summary>Kept free for walking: from a wall or pillar, and from a deposit. A way past a deposit is as wide as both together.</summary>
        const double Walk = 0.45, Beside = 0.65;
        const double Cell = 0.25;
        /// <summary>How far into the room the way through an opening is kept free, at the opening's full width.</summary>
        const double Doorway = 1.0;
        const string Models = "NewWorldArt/Deposits/";
        static readonly Dictionary<string, Material> Looks = new Dictionary<string, Material>();
        const int PlaceSalt = 0x0E5, KindSalt = 0x0E6;

        public static double ReachOf(CaveOreSize size) => Reach[(int)size];

        public static CaveRoomSize SizeOf(CaveModuleDef room)
        {
            double floor = 0;
            for (int i = 0; i < room.Outline.Length; i++)
            {
                CaveVec2 a = room.Outline[i], b = room.Outline[(i + 1) % room.Outline.Length];
                floor += (a.X * b.Y - b.X * a.Y) * 0.5;
            }
            foreach (double r in room.PillarRadii) floor -= Math.PI * r * r;
            return floor >= Amounts[2].Floor ? CaveRoomSize.Big : floor >= Amounts[1].Floor ? CaveRoomSize.Medium : CaveRoomSize.Small;
        }

        public static string Metal(string kind)
        {
            int cut = kind.IndexOf('_');
            return cut < 0 ? kind : kind.Substring(0, cut);
        }

        /// <summary>How many pieces a deposit gives, by <see cref="CaveOreSize"/>: of a common ore, of a precious one, and of the stone round it.</summary>
        static readonly int[] Common = { 2, 5, 10 }, Precious = { 1, 3, 6 }, Rubble = { 3, 6, 12 };

        /// <summary>What a deposit leaves when it breaks: its ore, and the cave's stone. The items are named as the metals and the stones are.</summary>
        public static ItemStack[] Drops(CaveOre ore, CaveStone stone)
        {
            string metal = Metal(ore.Kind);
            ItemId item, rock;
            if (!Enum.TryParse(metal + "Ore", out item) && !Enum.TryParse(metal, out item)) Debug.LogError("No item for cave ore " + metal);
            if (!Enum.TryParse(stone.ToString(), out rock)) Debug.LogError("No item for cave stone " + stone);
            bool precious = item == ItemId.GoldOre || item == ItemId.SilverOre || item == ItemId.PlatinumOre || item == ItemId.TitaniumOre;
            int size = (int)ore.Size;
            return new[] { new ItemStack { item = item, count = (precious ? Precious : Common)[size] }, new ItemStack { item = rock, count = Rubble[size] } };
        }

        /// <summary>The ores that sit in a stone.</summary>
        public static Chance[] In(CaveStone stone)
        {
            switch (stone)
            {
                case CaveStone.GreyStone: return List("Iron", 4, "Copper", 3, "Tin", 2, "Quartz", 2, "Zinc", 1.5, "Lead_GreyStone", 1.5, "Nickel", 1, "Silver", 0.6, "Titanium", 0.5, "Gold_GreyStone", 0.3);
                case CaveStone.Sandstone: return List("Copper_Sandstone", 3, "Gold", 1);
                case CaveStone.Basalt: return List("Iron_Basalt", 3, "Sulfur", 2, "Nickel_Basalt", 1, "Silver_Basalt", 0.6, "Titanium_Basalt", 0.6, "Platinum", 0.3);
                case CaveStone.Limestone: return List("Lead", 2, "Zinc_Limestone", 2);
                case CaveStone.CoalShale: return List("Coal", 1);
                default: return List("Obsidian", 1);
            }
        }

        static Chance[] List(params object[] pairs)
        {
            var list = new Chance[pairs.Length / 2];
            for (int i = 0; i < list.Length; i++) list[i] = new Chance { Kind = (string)pairs[2 * i], Weight = Convert.ToDouble(pairs[2 * i + 1]) };
            return list;
        }

        public static List<CaveOre> Place(CaveLayout layout, int seed, int caveIndex, CaveStone stone)
        {
            var found = new List<CaveOre>();
            int rooms = 0;
            foreach (var room in layout.Modules)
            {
                if (room.Def.Kind == CaveModuleKind.Passage) continue;
                rooms++;
                var rng = new CaveRandom(CaveRandom.Derive(seed ^ (caveIndex * 7919), room.Index, PlaceSalt));
                Fill(room, Near(layout, room), Wanted(room.Def, rng), rng, found);
            }

            // Which ores there are is drawn apart from the places.
            var pick = new CaveRandom(CaveRandom.Derive(seed, caveIndex, KindSalt + 16 * (int)stone));
            var left = new List<Chance>(In(stone));
            var kinds = new List<Chance>();
            for (int n = 2 + rooms / 8; n > 0 && left.Count > 0; n--)
            {
                var kind = pick.WeightedPick(left, k => k.Weight);
                kinds.Add(kind);
                left.Remove(kind);
            }
            int last = -1;
            string here = null;
            foreach (var ore in found)
            {
                if (ore.Module != last) { last = ore.Module; here = pick.WeightedPick(kinds, k => k.Weight).Kind; }
                ore.Kind = here;
            }
            return found;
        }

        /// <summary>
        /// Puts one of the existing deposit models in the scene, in the cave's own space. Null when it is missing. The models are
        /// imported as readable, because StoneDamage dents a copy of the mesh.
        /// </summary>
        public static GameObject Create(CaveOre ore, Transform cave)
        {
            var model = Resources.Load<GameObject>(Models + ore.Model + "_PS1");
            if (model == null) { Debug.LogError("No model for cave ore " + ore.Model); return null; }
            var go = UnityEngine.Object.Instantiate(model, cave);
            go.name = ore.Model;
            go.transform.localPosition = new Vector3((float)ore.At.X, (float)ore.Floor, (float)ore.At.Y);
            go.transform.localRotation = Quaternion.Euler(0f, (float)ore.Facing + 180f, 0f); // the models face backwards
            var part = go.GetComponentInChildren<MeshFilter>();
            part.GetComponent<MeshRenderer>().sharedMaterial = MaterialOf(ore);
            part.gameObject.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh; // StoneDamage keeps it in step with the dents
            return go;
        }

        /// <summary>The deposit's own texture on the game's shader, lit as the cave's rock. The models come with Unity's standard shader.</summary>
        /// <summary>The colour of an ore in its pictures. Where it is nearer to this than to the rock's colour, it shines by torchlight.</summary>
        static Color32 MetalColour(string metal)
        {
            switch (metal)
            {
                case "Iron": return new Color32(150, 72, 48, 255);
                case "Copper": return new Color32(78, 118, 96, 255);
                case "Tin": return new Color32(98, 64, 44, 255);
                case "Quartz": return new Color32(205, 200, 200, 255);
                case "Zinc": return new Color32(130, 152, 164, 255);
                case "Lead": return new Color32(84, 86, 108, 255);
                case "Nickel": return new Color32(126, 142, 66, 255);
                case "Silver": return new Color32(190, 190, 200, 255);
                case "Titanium": return new Color32(78, 66, 104, 255);
                case "Gold": return new Color32(214, 166, 54, 255);
                case "Sulfur": return new Color32(200, 180, 66, 255);
                case "Platinum": return new Color32(172, 160, 140, 255);
                case "Coal": return new Color32(34, 34, 36, 255);
                default: return new Color32(36, 28, 48, 255); // obsidian
            }
        }

        static Color32 RockColour(CaveStone stone)
        {
            switch (stone)
            {
                case CaveStone.GreyStone: return new Color32(100, 97, 88, 255);
                case CaveStone.Sandstone: return new Color32(176, 96, 54, 255);
                case CaveStone.Basalt: return new Color32(58, 54, 56, 255);
                case CaveStone.Limestone: return new Color32(172, 160, 122, 255);
                case CaveStone.CoalShale: return new Color32(98, 90, 78, 255);
                default: return new Color32(104, 99, 80, 255); // tuff
            }
        }

        /// <summary>The stone that an ore sits in.</summary>
        static CaveStone HostOf(string kind)
        {
            foreach (CaveStone stone in Enum.GetValues(typeof(CaveStone)))
                if (Array.Exists(In(stone), c => c.Kind == kind)) return stone;
            return CaveStone.GreyStone;
        }

        static Material MaterialOf(CaveOre ore)
        {
            string picture = "ore_" + ore.Model.Substring("Deposit_".Length).ToLowerInvariant();
            Material material;
            if (Looks.TryGetValue(picture, out material) && material != null) return material;
            material = new Material(Shader.Find("Primal/PS1 Lit")) { name = picture, mainTexture = Resources.Load<Texture2D>(Models + picture), hideFlags = HideFlags.DontSave };
            material.SetColor("_Emission", new Color(0.09f, 0.09f, 0.09f, 1f));
            material.SetFloat("_Shine", 1f);
            material.SetColor("_ShineOre", MetalColour(Metal(ore.Kind)));
            material.SetColor("_ShineStone", RockColour(HostOf(ore.Kind)));
            Looks[picture] = material;
            return material;
        }

        /// <summary>The sizes to put in a room, largest first.</summary>
        static List<CaveOreSize> Wanted(CaveModuleDef room, CaveRandom rng)
        {
            var sizes = new List<CaveOreSize>();
            if (room.Kind == CaveModuleKind.Junction && !rng.Chance(JunctionOre)) return sizes;
            var amount = Amounts[(int)SizeOf(room)];
            for (int n = rng.Range(amount.Least, amount.Most + 1); n > 0; n--)
            {
                double roll = rng.NextDouble();
                sizes.Add(roll < amount.Large ? CaveOreSize.Large : roll < amount.Large + amount.Medium ? CaveOreSize.Medium : CaveOreSize.Small);
            }
            sizes.Sort((a, b) => b.CompareTo(a));
            return sizes;
        }

        /// <summary>The other modules a deposit in this room could reach through the wall.</summary>
        static List<CavePlacedModule> Near(CaveLayout layout, CavePlacedModule room)
        {
            var near = new List<CavePlacedModule>();
            double floor = room.Floor[0];
            foreach (var m in layout.Modules)
            {
                if (m.Index == room.Index || CaveVec2.Distance(m.Centre, room.Centre) > m.Radius + room.Radius + 2.0) continue;
                double low = double.MaxValue, high = double.MinValue;
                foreach (double f in m.Floor) { low = Math.Min(low, f); high = Math.Max(high, f); }
                if (low - 1.0 < floor + 2.0 && high + m.Def.Height + 1.0 > floor) near.Add(m);
            }
            return near;
        }

        static void Fill(CavePlacedModule room, List<CavePlacedModule> near, List<CaveOreSize> sizes, CaveRandom rng, List<CaveOre> found)
        {
            var left = new List<CaveOreSpot>(room.Def.OreSpots);
            rng.Shuffle(left);
            foreach (var wanted in sizes)
            {
                // Where no spot has room for a deposit, one size smaller goes there.
                bool placed = false;
                for (var size = wanted; !placed && size >= CaveOreSize.Small; size--)
                    for (int i = 0; i < left.Count && !placed; i++)
                    {
                        if (left[i].Largest < size) continue;
                        var at = room.ToWorld(Middle(left[i], size));
                        if (!Clear(at, ReachOf(size), near)) continue;
                        found.Add(new CaveOre { Size = size, Module = room.Index, At = at, Floor = room.Floor[0], Facing = CaveHeading.Normalise(left[i].Facing + room.Rotation) });
                        left.RemoveAt(i);
                        placed = true;
                    }
            }
        }

        /// <summary>Where the middle of a deposit goes, in the module's own space.</summary>
        internal static CaveVec2 Middle(CaveOreSpot spot, CaveOreSize size) => spot.Wall + CaveVec2.FromHeading(spot.Facing) * Back[(int)size];

        /// <summary>Whether it stays out of the next passage, on the other side of the wall.</summary>
        static bool Clear(CaveVec2 at, double reach, List<CavePlacedModule> near)
        {
            foreach (var m in near)
                if (CaveGeometry.PointInPolygon(at, m.Outline) || CaveGeometry.BoundaryDistance(at, m.Outline) <= reach) return false;
            return true;
        }

        /// <summary>
        /// Everything wrong with a module's ore spots. With the largest deposit on every one of them it must still be possible to
        /// walk between all openings and up to each deposit.
        /// </summary>
        public static List<string> Problems(CaveModuleDef d)
        {
            var problems = new List<string>();
            if (d.OreSpots.Length == 0)
            {
                if (d.Kind != CaveModuleKind.Passage) problems.Add("no ore spots");
                return problems;
            }
            if (d.OreSpots.Length < Amounts[(int)SizeOf(d)].Least) problems.Add("fewer ore spots than it must have deposits");
            var free = new Free(d);
            for (int i = 0; i < d.OreSpots.Length; i++)
            {
                var spot = d.OreSpots[i];
                for (var size = CaveOreSize.Small; size <= spot.Largest; size++)
                {
                    var middle = Middle(spot, size);
                    if (!CaveGeometry.PointInPolygon(middle, d.Outline) || free.WallDistance(middle) < Back[(int)size] * 0.8) problems.Add("ore spot " + i + " is too deep in a corner");
                }
                var at = Middle(spot, spot.Largest);
                double reach = ReachOf(spot.Largest);
                foreach (var s in d.Sockets)
                {
                    // Off the way in and out: the opening, and the first steps into the room.
                    var inside = s.Position - CaveVec2.FromHeading(s.Heading) * Doorway;
                    if (CaveGeometry.PointSegmentDistance(at, s.Position, inside) < reach + CaveSpec.WidthMetres(s.Width) * 0.5) problems.Add("ore spot " + i + " is in an opening");
                }
                for (int k = 0; k < d.PillarCentres.Length; k++)
                    if (CaveVec2.Distance(at, d.PillarCentres[k]) < reach + d.PillarRadii[k] + 2 * Walk) problems.Add("ore spot " + i + " is too close to a pillar");
                for (int k = 0; k < i; k++)
                    if (CaveVec2.Distance(at, Middle(d.OreSpots[k], d.OreSpots[k].Largest)) < reach + ReachOf(d.OreSpots[k].Largest) + 2 * Walk) problems.Add("ore spots " + k + " and " + i + " are too close");
                free.Take(at, reach + Beside);
            }
            var fronts = Array.ConvertAll(d.OreSpots, s => Middle(s, s.Largest) + CaveVec2.FromHeading(s.Facing) * (ReachOf(s.Largest) + Beside + Cell));
            if (!free.AllOpen(fronts)) problems.Add("ore closes the way");
            return problems;
        }

        /// <summary>Where someone can stand in a room, on a fine lattice.</summary>
        sealed class Free
        {
            readonly bool[] mouth;
            readonly CaveModuleDef room;
            readonly CaveVec2 low;
            readonly int wide, deep;
            readonly bool[] open;
            readonly CaveVec2[] starts;

            public Free(CaveModuleDef room)
            {
                this.room = room;
                mouth = new bool[room.Outline.Length];
                starts = new CaveVec2[room.Sockets.Length];
                for (int i = 0; i < room.Sockets.Length; i++)
                {
                    var s = room.Sockets[i];
                    int edge = CaveOutline.MouthEdge(room.Outline, s.Position, s.Heading, s.Width);
                    if (edge >= 0) mouth[edge] = true;
                    starts[i] = s.Position - CaveVec2.FromHeading(s.Heading) * 0.5;
                }
                var high = low = room.Outline[0];
                foreach (var p in room.Outline)
                {
                    low = new CaveVec2(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y));
                    high = new CaveVec2(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y));
                }
                wide = (int)((high.X - low.X) / Cell) + 1;
                deep = (int)((high.Y - low.Y) / Cell) + 1;
                open = new bool[wide * deep];
                for (int i = 0; i < open.Length; i++)
                {
                    var p = At(i);
                    open[i] = CaveGeometry.PointInPolygon(p, room.Outline) && WallDistance(p) >= Walk;
                    for (int k = 0; k < room.PillarCentres.Length; k++) open[i] &= CaveVec2.Distance(p, room.PillarCentres[k]) >= room.PillarRadii[k] + Walk;
                }
            }

            CaveVec2 At(int i) => new CaveVec2(low.X + (i % wide) * Cell, low.Y + (i / wide) * Cell);

            /// <summary>Distance to the nearest wall. Openings are not walls.</summary>
            public double WallDistance(CaveVec2 p)
            {
                double best = double.MaxValue;
                for (int i = 0; i < room.Outline.Length; i++)
                    if (!mouth[i]) best = Math.Min(best, CaveGeometry.PointSegmentDistance(p, room.Outline[i], room.Outline[(i + 1) % room.Outline.Length]));
                return best;
            }

            public void Take(CaveVec2 at, double reach)
            {
                for (int i = 0; i < open.Length; i++) if (open[i] && CaveVec2.Distance(At(i), at) < reach) open[i] = false;
            }

            /// <summary>Whether all openings of the room lead to each other and to these places.</summary>
            public bool AllOpen(CaveVec2[] places)
            {
                var todo = new Stack<int>();
                var seen = new bool[open.Length];
                int first = Nearest(starts[0]);
                if (first < 0) return false;
                seen[first] = true;
                todo.Push(first);
                while (todo.Count > 0)
                {
                    int i = todo.Pop(), x = i % wide, y = i / wide;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0), n = ny * wide + nx;
                        if (nx < 0 || ny < 0 || nx >= wide || ny >= deep || seen[n] || !open[n]) continue;
                        seen[n] = true;
                        todo.Push(n);
                    }
                }
                foreach (var group in new[] { starts, places })
                    foreach (var p in group)
                    {
                        int i = Nearest(p);
                        if (i < 0 || !seen[i]) return false;
                    }
                return true;
            }

            int Nearest(CaveVec2 p)
            {
                int best = -1;
                double least = 0.6;
                for (int i = 0; i < open.Length; i++)
                {
                    double d = CaveVec2.Distance(At(i), p);
                    if (d < least && open[i]) { least = d; best = i; }
                }
                return best;
            }
        }
    }
}

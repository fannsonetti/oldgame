using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>A source of a generated world that was used up: when it grows back (growth ticks), or 0 for never.</summary>
    [System.Serializable]
    public struct SpentSource { public int id; public long regrow; public int remaining; } // remaining: what is left of a part-chopped tree or part-broken boulder, 0 when it is all gone
    [System.Serializable]
    public sealed class LooseStack { public int id; public ItemStack stack; public Vector3 at; public float yaw; public Primal.Planet.Place place; }

    [System.Serializable]
    public sealed class BushState
    {
        public int id, stage, berries;
        public long nextGrowth;
        /// <summary>Pieces left to harvest from a bush with no berries on it: fibre, then sticks. Gone when both are gone.</summary>
        public int fiber, sticks;
        public bool hasPosition;
        public int x, z;
    }

    /// <summary>Gatherable timber, berry bushes, boulders and loose items. The host owns state changes.</summary>
    public sealed class ResourceField : MonoBehaviour
    {
        public const float FlintPrototypeScale = 2.6f;
        public const float DroppedFlintMultiplier = .95f;
        public const float StrewnFlintScale = FlintPrototypeScale * DroppedFlintMultiplier * .7f;
        public sealed class Source
        {
            public int id; // build order; identical on every machine in a shared world
            public Vector3 position; public float radius, gatherTime, regrowAt;
            public ItemId item; public int remaining, yield;
            public string verb, label; public GameObject visual;
            public bool punch, regrows, harvestPlant;
            public int fiberYield; public bool berryBush, deadwood; public BushState bush;
            /// <summary>A dropped stack, handed back whole; empty for the world's own sources.</summary>
            public ItemStack stack;
            public bool IsBush => bush != null;
            public bool IsStone => item == ItemId.Stone;
            internal ItemStack PickupStack => stack.Empty ? new ItemStack { item = item, count = 1 } : stack;
            public bool IsPickup => verb == "Pick up";
            public bool RequiresStrike => punch || IsStone && !IsPickup;
            /// <summary>Paid out when a punched source gives way. Trees pay nothing: they fall as timber.</summary>
            public ItemStack[] felled;
            /// <summary>Felled timber this source is: a stump to break, or a piece to pick up.</summary>
            public TimberPiece timber;
            public bool IsStump => timber && timber.stump;
            internal Mesh bark; internal Vector3[] barkVerts; internal int[] barkTris; internal Vector2[] barkUv; internal Color[] barkColours;
            internal Material notchMaterial; internal float[] notchIn, notchOut; internal float notchReach, notchSpan = 1; internal List<TrunkCut> notch; internal int notchHits; internal bool clean;
            internal float rustle; internal Quaternion rest;
            /// <summary>The named or unnamed landmark this is (a notable tree, a rock formation), or null for ordinary resources.</summary>
            public LandmarkWorld.Entry landmark;
            /// <summary>The ore of a cave deposit, or null. It breaks as a boulder does, but its place is the cave's business. So is that of what fell from it.</summary>
            public string ore;
            /// <summary>The cave's stone, shown on the broken faces of a deposit.</summary>
            public Material inside;
            /// <summary>What a cave deposit leaves when it breaks.</summary>
            public ItemStack[] drops;
            /// <summary>A broken boulder throws out one piece per this many points of damage.</summary>
            public int pieceEvery = 3;
            /// <summary>The part of a boulder blow not yet a whole point of damage.</summary>
            // ponytail: not saved, so a reload forgets less than one point on a part-broken boulder
            internal float carry;
        }
        /// <summary>Destructible landmarks: their effort, saved damage and regrowth.</summary>
        public LandmarkWorld Landmarks { get; private set; }
        public float regrowSeconds = 240;
        public float yieldScale = 1;
        internal WorldClock clock;
        internal float GrowthSeconds => clock != null ? (float)clock.Elapsed : Time.time;
        internal long GrowthTicks => clock?.GrowthTicks ?? System.DateTime.UtcNow.Ticks;
        public readonly List<Source> sources = new List<Source>();
        /// <summary>Felled trunks, stumps and the pieces cut from them.</summary>
        public TimberYard Timber { get; private set; }

        /// <summary>Set on guests: ask the host instead of changing the field here. The point is where a blow landed.</summary>
        public System.Action<Source, Vector3, float> Request;
        /// <summary>A hand or fist changed a source through <see cref="Use"/>: from where, and where it landed.</summary>
        public event System.Action<Source, Vector3, Vector3> Used;

        public System.Action<int, bool> BushRequest;
        public event System.Action<BushState, ItemStack> BushChanged;
        readonly Dictionary<int, BushState> bushes = new Dictionary<int, BushState>();
        long growthStart;
        long BerryDelay => System.TimeSpan.FromSeconds(Mathf.Max(1, regrowSeconds * .5f)).Ticks;
        public bool BushRemoved(int id) => bushes.TryGetValue(id, out var state) && state.stage < 0;
        public bool BushRemoved(int id, Vector3 position) => bushes.TryGetValue(id, out var state) && state.stage < 0 &&
            (id < 100000000 || World.Current.Endless || state.hasPosition && state.x == Mathf.RoundToInt(position.x * 1000) && state.z == Mathf.RoundToInt(position.z * 1000));

        public System.Action<Vector3, TimberData, bool> DropLogRequest;
        public event System.Action<int, Vector3, TimberData, bool> LogDropped;
        int nextDroppedLog = -1000000000;
        int nextStonePiece = -1;
        CampsiteEnvironment environment;
        public void DropLog(Vector3 at, TimberData timber = null, bool upright = false)
        {
            timber = TimberData.Checked(timber);
            if (DropLogRequest != null) { DropLogRequest(at, timber, upright); return; }
            if (upright)
            {
                if (Timber.StandPosition(at, timber, out var bottom)) at = bottom;
                else upright = false;
            }
            int id = nextDroppedLog--;
            SpawnDroppedLog(id, at, timber, upright);
            LogDropped?.Invoke(id, at, timber, upright);
        }
        public void SpawnDroppedLog(int id, Vector3 at, TimberData timber = null, bool upright = false)
        {
            if (Timber.pieces.ContainsKey(id) || sources.Exists(s => s.id == id)) return;
            Timber.Drop(id, at, TimberData.Checked(timber), upright);
        }

        public event System.Action<int, ItemStack, Vector3, float> ItemSpawned;
        /// <summary>Set on guests: a stack they let go of is laid down by the host.</summary>
        public System.Action<ItemStack, Vector3, float> DropItemRequest;
        const int FirstSpawnedItem = -500000000;
        int nextSpawnedItem = FirstSpawnedItem;
        /// <summary>Experience for one gathering action or tool hit. None for items put down and picked up again.</summary>
        public static double XpFor(Source source, ItemId tool)
        {
            if (source == null || source.id <= FirstSpawnedItem || source.item == ItemId.Log && source.IsPickup) return 0;
            return source.IsBush || source.IsPickup ? Progression.Rules.hand : Progression.Tool(tool);
        }
        /// <summary>Lays one loose item on the ground under (or at the surface above) <paramref name="at"/>.</summary>
        public void DropItem(ItemId item, Vector3 at, float yaw) => DropStack(new ItemStack { item = item, count = 1 }, at, yaw);
        /// <summary>Lays a stack on the ground as one object.</summary>
        public void DropStack(ItemStack stack, Vector3 at, float yaw)
        {
            if (stack.Empty) return;
            if (DropItemRequest != null && stack.item != ItemId.Log) { DropItemRequest(stack, at, yaw); return; }
            float ground = environment ? environment.GroundHeight(at.x, at.z) : 0;
            // like Minecraft it falls: onto whatever is below, or back up to the ground if named underneath it
            at.y = Physics.Raycast(at + Vector3.up * .5f, Vector3.down, out var hit, 10000, 1, QueryTriggerInteraction.Ignore) ? hit.point.y : Mathf.Max(at.y, ground);
            if (stack.item == ItemId.Log) { DropLog(at + Vector3.up * .3f, stack.timber); return; }
            int id = nextSpawnedItem--;
            SpawnItem(id, stack, at, yaw);
            ItemSpawned?.Invoke(id, stack, at, yaw);
        }
        readonly Dictionary<int, LooseStack> loose = new Dictionary<int, LooseStack>();
        /// <summary>Every stack still lying where it was dropped, for the save file.</summary>
        public List<LooseStack> CaptureLoose()
        {
            var list = new List<LooseStack>();
            foreach (var s in sources) if (s.remaining > 0 && loose.TryGetValue(s.id, out var l)) list.Add(l);
            return list;
        }
        /// <summary>Generated worlds keep what came off the timber too; the preset map's saves stay as they are.</summary>
        internal void Remember(int id, ItemId item, Vector3 at, float yaw)
        {
            if (World.Current.Generated) loose[id] = new LooseStack { id = id, stack = new ItemStack { item = item, count = 1 }, at = at, yaw = yaw };
        }
        // ponytail: dropped stacks stay for good and each keeps its own mesh until the scene unloads; let plain materials rot away if worlds fill up
        public void SpawnItem(int id, ItemStack stack, Vector3 at, float yaw)
        {
            if (sources.Exists(s => s.id == id)) return;
            loose[id] = new LooseStack { id = id, stack = stack, at = at, yaw = yaw };
            GetComponentInParent<GameplaySession>()?.MarkDirty();
            var item = stack.item;
            if (!FoodData.Has(stack.food)) stack.food = null;
            var go = new GameObject("Spawned " + (ForageArt.IsMushroom(item) ? "Mushroom" : item.ToString()), typeof(MeshFilter), typeof(MeshRenderer));
            Material material = null;
            var mesh = stack.food != null ? FoodLook.ItemMesh(stack, out material) : null;
            go.GetComponent<MeshFilter>().sharedMesh = mesh ? mesh : ItemModels.Build(item, new System.Random(id));
            go.GetComponent<MeshRenderer>().sharedMaterial = material ? material : ItemModels.HeldMaterial(stack);
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(ItemModels.IsTool(item) || Items.IsTorch(item) ? 90 : 0, yaw, 0) * Quaternion.Euler(0, item == ItemId.Slingshot ? -90 : 0, 0)); // weapons lie flat, a slingshot on the face of its fork
            var bounds = go.GetComponent<MeshRenderer>().bounds; // models have different origins: centre it and rest it on the point
            go.transform.position += at - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var source = PickupSource(item, at, go); source.id = id; source.stack = stack; sources.Add(source);
            source.label = Items.Name(stack) + (stack.count > 1 ? " ×" + stack.count : "");
        }

        void Awake() { Timber = gameObject.AddComponent<TimberYard>(); Timber.field = this; growthStart = System.DateTime.UtcNow.Ticks; }
        /// <summary>Registers the environment's own trees, bushes and boulders; the open world beyond them is <see cref="WorldScatter"/>'s.</summary>
        public void Build(CampsiteEnvironment env)
        {
            environment = env;
            growthStart = GrowthTicks;
            if (SaveSystem.Current?.bushes != null)
                foreach (var state in SaveSystem.Current.bushes)
                    if (state.id < 100000000 || state.hasPosition) bushes[state.id] = state;
            var t = env.transform;
            for (int i = 0; i < env.TreeSites.Count; i++)
            {
                var s = env.TreeSites[i]; var tree = i < env.Trees.Count ? env.Trees[i] : null;
                if (!tree) continue; // menu-style worlds have no separate trees to fell
                sources.Add(TreeSource(t.TransformPoint(s), s.w, tree.GetComponent<CapsuleCollider>().height, tree));
            }
            for (int i = 0; i < env.BushSites.Count && i < env.Bushes.Count; i++)
            {
                var s = env.BushSites[i];
                sources.Add(BushSource(t.TransformPoint(s), s.w, env.BerryBushes[i], env.Bushes[i]));
            }
            int boulder = 0;
            foreach (var s in env.RockSites)
                if (s.w > .5f) sources.Add(RockSource(t.TransformPoint(s), s.w, boulder < env.Boulders.Count ? env.Boulders[boulder++] : null));
            int small = 0;
            var rng = new System.Random(env.seed+71);
            foreach (var site in env.RockSites)
            {
                var position = t.TransformPoint(site);
                if (site.w <= .5f && small < env.LooseRocks.Count)
                    sources.Add(PickupSource(ItemId.Stone, position, env.LooseRocks[small++]));
                if (site.w <= .5f || !env.harvestable) continue;
                for (int k=0; k<4; k++) // ponytail: four strewn flints per rock site, up from two; tune by eye
                {
                    float angle = (float)rng.NextDouble()*Mathf.PI*2;
                    var at = position+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*(site.w*1.4f+.6f);
                    if (env.worldTerrain) at.y = env.worldTerrain.SampleHeight(at)+env.worldTerrain.transform.position.y;
                    var go = LoosePrototype(ItemId.Flint,env,rng);
                    go.transform.SetParent(transform,false); go.transform.position=at;
                    go.transform.localScale = Vector3.one * StrewnFlintScale;
                    go.transform.rotation=Quaternion.Euler(0,angle*Mathf.Rad2Deg,0);
                    sources.Add(PickupSource(ItemId.Flint,at,go));
                }
            }
            for (int i = 0; i < sources.Count; i++) sources[i].id = i;
            Landmarks = gameObject.AddComponent<LandmarkWorld>(); Landmarks.Build(this);
            if (SaveSystem.Current?.loose != null)
                foreach (var l in SaveSystem.Current.loose)
                    if (!l.stack.Empty && Items.Known(l.stack.item)) { SpawnItem(l.id, l.stack, l.at, l.yaw); nextSpawnedItem = Mathf.Min(nextSpawnedItem, l.id - 1); }
            if (World.Current.Generated && SaveSystem.Current != null)
            {
                Timber.Restore(SaveSystem.Current.timber, SaveSystem.Current.nextTimber);
                foreach (int id in Timber.pieces.Keys) if (id < 0) nextDroppedLog = Mathf.Min(nextDroppedLog, id - 1);
            }
            for (int i = sources.Count - 1; i >= 0; i--)
                if (sources[i].IsBush && !InitBush(sources[i])) sources.RemoveAt(i);
        }

        int Scaled(int n) => Mathf.Max(1, Mathf.RoundToInt(n * yieldScale));

        public Source TreeSource(Vector3 position, float radius, float height, GameObject tree)
        {
            // effort of an average section; the first blow sets the real figure from the thickness where it lands (see Punch)
            int hits = TimberRules.AverageEffort;
            return new Source
            {
                position = position, radius = radius, item = ItemId.Wood, remaining = hits, yield = hits,
                verb = "Punch", label = "Tree", visual = tree, punch = true, felled = new ItemStack[0],
            };
        }

        public Source BushSource(Vector3 position, float width, bool berries, GameObject bush)
        {
            int amount = Scaled(Mathf.Max(1, Mathf.RoundToInt(4 * width)));
            var view = bush ? bush.GetComponent<BushView>() : null;
            bool dead = view && view.deadwood;
            return new Source { position = position, radius = width * .7f, item = view && view.item != ItemId.None ? view.item : ItemId.Berries, remaining = 1, yield = amount,
                bush = new BushState { berries = berries ? amount : 0 }, deadwood = dead,
                berryBush = berries, fiberYield = Scaled(dead ? 5 : Mathf.Max(3, Mathf.RoundToInt(6 * width))), gatherTime = .7f, verb = "Pick",
                label = view ? view.label : berries ? "Berry bush" : "Bush", visual = bush };
        }

        public Source RockSource(Vector3 position, float radius, GameObject visual = null)
        {
            int amount = Scaled(Mathf.Max(12, Mathf.RoundToInt(15 * radius))); // blows to break it
            return new Source { position = position, radius = radius, visual = visual, item = ItemId.Stone, remaining = amount, yield = amount, verb = "Break", label = "Boulder", regrows = true };
        }

        /// <summary>An ore deposit in a cave: a boulder in every way but what it is called, what comes out of it, and that it never grows back. The position is on the cave's floor.</summary>
        public Source OreSource(Vector3 position, float radius, string ore, GameObject visual, Material inside, ItemStack[] drops)
        {
            var s = RockSource(position, radius, visual); s.ore = ore; s.inside = inside; s.drops = drops; s.label = ore + " deposit"; s.regrows = false;
            return s;
        }

        public bool InitBush(Source s)
        {
            if (s.id >= 100000000 && bushes.TryGetValue(s.id, out var saved) &&
                (!saved.hasPosition || saved.x != Mathf.RoundToInt(s.position.x * 1000) || saved.z != Mathf.RoundToInt(s.position.z * 1000)))
                bushes.Remove(s.id);
            if (BushRemoved(s.id)) { Destroy(s.visual); return false; }
            if (bushes.TryGetValue(s.id, out var state))
            {
                s.bush = state;
                if (state.fiber + state.sticks <= 0) Stock(s, state); // saved before pieces existed
                if (!s.berryBush)
                {
                    state.berries = 0; state.stage = 0; state.nextGrowth = 0;
                }
                if (s.deadwood)
                {
                    state.sticks += state.fiber; state.fiber = 0;
                }
            }
            else
            {
                s.bush.id = s.id;
                s.bush.hasPosition = true;
                s.bush.x = Mathf.RoundToInt(s.position.x * 1000); s.bush.z = Mathf.RoundToInt(s.position.z * 1000);
                Stock(s, s.bush);
                if (s.berryBush && s.id >= 100000000) Scatter(s);
                else if (s.berryBush && s.bush.berries == 0) s.bush.nextGrowth = growthStart + GrowthStep;
            }
            RefreshBush(s);
            return true;
        }

        /// <summary>Dead bushes are all sticks.</summary>
        static void Stock(Source s, BushState state)
        {
            state.sticks = s.deadwood ? s.fiberYield : SticksOf(s.fiberYield); state.fiber = s.fiberYield - state.sticks;
        }

        /// <summary>A world bush not yet saved starts somewhere in its cycle, the same on every machine (from its id).</summary>
        void Scatter(Source s)
        {
            var rng = new System.Random(s.id); var b = s.bush; int roll = rng.Next(100);
            b.stage = roll < 40 ? 0 : roll < 55 ? 4 : rng.Next(5);
            b.berries = roll < 40 ? s.yield : roll < 55 ? 1 + rng.Next(Mathf.Max(1, s.yield - 1)) : 0;
            b.nextGrowth = b.berries >= s.yield ? 0 : growthStart + (long)(GrowthStep * (.3 + .7 * rng.NextDouble()));
        }

        /// <summary>Time in each of the four growth stages: flowering, small green, unripe, partly ripe.</summary>
        long GrowthStep => BerryDelay * 2 / 5;

        void RefreshBush(Source s)
        {
            if (!s.visual) return;
            var view = s.visual.GetComponent<BushView>();
            if (view) view.Show(s.bush.berries, s.yield, s.bush.stage);
            else if (environment) s.visual.GetComponent<Renderer>().sharedMaterial = environment.BushGrowthMaterial(s.bush.berries > 0 ? 2 : s.bush.stage > 0 ? 1 : 0);
        }

        public void ApplyBush(BushState state)
        {
            bushes[state.id] = state;
            var s = Get(state.id);
            if (s == null || !s.IsBush) return;
            s.bush = state;
            Rustle(s, 1);
            if (state.stage < 0)
            {
                s.remaining = 0;
                sources.Remove(s);
                if (s.visual) StartCoroutine(Wither(s.visual));
            }
            else RefreshBush(s);
        }

        void ShareBush(BushState state, ItemStack reward = default)
        {
            bool first = !bushes.ContainsKey(state.id);
            bushes[state.id] = state;
            var save = SaveSystem.Current;
            if (save != null)
            {
                save.bushes ??= new List<BushState>();
                if (first) save.bushes.Add(state);
                GetComponentInParent<GameplaySession>()?.MarkDirty();
            }
            BushChanged?.Invoke(state, reward);
        }

        /// <summary>Every bush yields 20% sticks and 80% fibre. Minimum one stick. ponytail: rounding, so tiny bushes drift from 20%.</summary>
        static int SticksOf(int pieces) => Mathf.Max(1, Mathf.RoundToInt(pieces * .2f));

        /// <summary>Picking takes one berry. Harvesting a bush with no berries takes one piece (fibre or a stick) per call; the bush goes when its last piece does.</summary>
        public ItemStack UseBush(Source s, bool harvest)
        {
            if (s == null || !s.IsBush || !sources.Contains(s) || s.bush.stage < 0) return default;
            var state = s.bush;
            ItemStack reward;
            if (harvest)
            {
                if (state.berries > 0) return default; // a bush still hanging with berries is only picked
                bool stick = Random.Range(0, state.fiber + state.sticks) >= state.fiber;
                if (stick) { --state.sticks; reward = new ItemStack { item = ItemId.Stick, count = 1 }; }
                else { --state.fiber; reward = new ItemStack { item = ItemId.Fiber, count = 1 }; }
                if (state.fiber + state.sticks <= 0) { state.stage = -1; state.berries = 0; state.nextGrowth = 0; }
            }
            else
            {
                if (!s.berryBush || state.berries <= 0) return default;
                reward = new ItemStack { item = s.item, count = 1 };
                --state.berries;
                state.stage = 0; state.nextGrowth = GrowthTicks + GrowthStep; // picked clusters start over; the ripe ones stay
            }
            ShareBush(state, reward);
            ApplyBush(state);
            return reward;
        }

        /// <summary>
        /// Every third point of damage knocks a piece out of the struck spot, landing on that side, and the break throws
        /// out three more. A hand axe flakes out two flints to each stone; a stone axe the other way round, in bigger pieces.
        /// </summary>
        void DropStone(Source s, Vector3 from, Vector3 hit, ItemId tool, int before)
        {
            if (s.ore != null) { if (s.remaining <= 0) Spill(s, from); return; }
            if (!environment) return;
            int every = Mathf.Max(1, s.pieceEvery), last = (s.yield - s.remaining) / every + (s.remaining <= 0 ? 3 : 0);
            for (int n = before / every + 1; n <= last; n++) Knock(s, from, hit, tool, n);
        }

        void Knock(Source s, Vector3 from, Vector3 hit, ItemId tool, int number)
        {
            var item = (number % 3 != 0) == (tool == ItemId.HandAxe) ? ItemId.Flint : ItemId.Stone;
            var outward = (hit != default ? hit : from) - s.position; outward.y = 0;
            outward = outward.sqrMagnitude > .001f ? outward.normalized : Vector3.forward;
            if (hit == default) hit = s.position + outward * s.radius + Vector3.up * .5f;
            var rng = new System.Random(s.id * 31 + number); // same on every machine
            var direction = Quaternion.Euler(0, (float)rng.NextDouble() * 70 - 35, 0) * outward;
            var at = hit + direction * (.6f + (float)rng.NextDouble() * .8f); at.y = environment.GroundHeight(at.x, at.z);
            var go = LoosePrototype(item, environment, rng);
            go.transform.SetParent(transform, false); go.transform.position = hit;
            if (item == ItemId.Flint) go.transform.localScale *= DroppedFlintMultiplier;
            go.transform.localScale *= Mathf.Lerp(.6f, 1.4f, (float)rng.NextDouble()) * (tool == ItemId.StoneAxe ? 1.25f : 1); // no two alike
            var piece = PickupSource(item, at, go); piece.id = nextStonePiece--; sources.Add(piece);
            StartCoroutine(Leap(piece, hit, at, (float)rng.NextDouble() * 360));
        }

        const int PileSize = 3;
        const float MinedScale = 1.6f; // a little over life size, to be seen on a dark floor
        static readonly Dictionary<ItemId, Mesh> minedMeshes = new Dictionary<ItemId, Mesh>();

        /// <summary>A broken deposit throws out all it held, in piles of up to three. They land on the cave's floor in a fan on the side the blow came from.</summary>
        void Spill(Source s, Vector3 from)
        {
            if (s.drops == null) return;
            var piles = new List<ItemStack>();
            var left = System.Array.ConvertAll(s.drops, d => d.count);
            for (bool more = true; more;)
            {
                more = false;
                for (int k = 0; k < left.Length; k++) // ore and stone by turns
                {
                    if (left[k] <= 0) continue;
                    int count = Mathf.Min(PileSize, left[k]); left[k] -= count; more = true;
                    piles.Add(new ItemStack { item = s.drops[k].item, count = count });
                }
            }
            var outward = from - s.position; outward.y = 0;
            outward = outward.sqrMagnitude > .001f ? outward.normalized : Vector3.forward;
            var start = s.position + Vector3.up * .4f;
            for (int i = 0; i < piles.Count; i++)
            {
                var rng = new System.Random(s.id * 31 + i); // same on every machine
                float across = piles.Count > 1 ? i / (piles.Count - 1f) * 2 - 1 : 0;
                var direction = Quaternion.Euler(0, across * 75, 0) * outward;
                float far = s.radius * .5f + .3f + i % 2 * .45f + (float)rng.NextDouble() * .2f;
                if (Physics.Raycast(start, direction, out var wall, far + .3f, 1, QueryTriggerInteraction.Ignore)) far = Mathf.Max(0, wall.distance - .3f);
                var at = start + direction * far;
                at.y = Physics.Raycast(at, Vector3.down, out var ground, 2, 1, QueryTriggerInteraction.Ignore) ? ground.point.y : s.position.y;
                var piece = PickupSource(piles[i].item, at, MinedPile(piles[i], rng)); piece.stack = piles[i]; piece.ore = s.ore; piece.id = nextStonePiece--;
                piece.label = Items.Name(piles[i]) + (piles[i].count > 1 ? " ×" + piles[i].count : "");
                sources.Add(piece);
                StartCoroutine(Leap(piece, start, at, (float)rng.NextDouble() * 360));
            }
        }

        /// <summary>As many pieces as are in the stack, lying together.</summary>
        GameObject MinedPile(ItemStack stack, System.Random rng)
        {
            if (!minedMeshes.TryGetValue(stack.item, out var mesh) || !mesh) minedMeshes[stack.item] = mesh = ItemModels.Build(stack.item, rng);
            var pile = new GameObject("Mined " + stack.item);
            pile.transform.SetParent(transform, false);
            float apart = stack.count > 1 ? Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.z) * MinedScale * 1.15f : 0;
            for (int i = 0; i < stack.count; i++)
            {
                var part = new GameObject(stack.item.ToString(), typeof(MeshFilter), typeof(MeshRenderer));
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                part.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(stack);
                var turn = Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0);
                part.transform.SetParent(pile.transform, false);
                part.transform.localRotation = turn;
                part.transform.localScale = Vector3.one * MinedScale;
                var middle = new Vector3(mesh.bounds.center.x, mesh.bounds.min.y, mesh.bounds.center.z); // models have different origins: rest it on the floor
                part.transform.localPosition = Quaternion.Euler(0, i * 360f / stack.count, 0) * Vector3.forward * apart - turn * middle * MinedScale;
            }
            return pile;
        }

        IEnumerator Leap(Source piece, Vector3 from, Vector3 to, float yaw)
        {
            const float time = .45f;
            for (float t = 0; t < time && piece.visual && sources.Contains(piece); t += Time.deltaTime)
            {
                float k = t / time;
                piece.visual.transform.SetPositionAndRotation(Vector3.Lerp(from, to, k) + Vector3.up * (2.4f * k * (1 - k)), Quaternion.Euler(360 * k, yaw, 0));
                yield return null;
            }
            if (piece.visual && sources.Contains(piece)) piece.visual.transform.SetPositionAndRotation(to, Quaternion.Euler(0, yaw, 0));
        }

        public static bool CanBreakStone(ItemId tool) => tool == ItemId.HandAxe || tool == ItemId.StoneAxe;

        public void RefreshRock(Source s, Vector3 hit = default)
        {
            if (s.item != ItemId.Stone || s.verb == "Pick up" || !s.visual) return;
            var damage = s.visual.GetComponent<StoneDamage>();
            if (!damage && s.remaining == s.yield) return;
            if (!damage) damage = s.visual.AddComponent<StoneDamage>();
            damage.Apply(s.yield - s.remaining, s.yield, hit);
        }

        public Source PickupSource(ItemId item, Vector3 position, GameObject visual) => new Source { stack = item == ItemId.Stick ? new ItemStack { item = item, count = 3 } : default, position = position, radius = item == ItemId.Flint ? .5f : .3f, item = item, remaining = 1, yield = 1, gatherTime = .65f, verb = "Pick up", label = Items.Get(item).name, visual = visual };

        /// <summary>A stick or flint lying on the ground, the same model the HUD icon renders.</summary>
        public GameObject LoosePrototype(ItemId item, CampsiteEnvironment env, System.Random rng)
        {
            bool stick = item == ItemId.Stick;
            var go = new GameObject(stick ? "Loose stick" : item == ItemId.Stone ? "Stone piece" : "Loose flint", typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = ItemModels.Build(item, rng);
            go.GetComponent<MeshRenderer>().sharedMaterial = new Material(env.litShader) { mainTexture = ItemModels.ItemsTexture, name = go.name };
            if (item != ItemId.Stick) go.transform.localScale = Vector3.one * (item == ItemId.Stone ? 3.2f : FlintPrototypeScale); // scales for the shared models
            return go;
        }

        public Source Get(int id) => sources.Find(s => s.id == id);

        /// <summary>Loose stacks that worked ground has moved, and how high they lie now: for players who join later.</summary>
        internal readonly Dictionary<int, float> Moved = new Dictionary<int, float>();

        /// <summary>The ground was worked: everything here that lies on it goes with it. The scatter's own and timber are moved by their owners.</summary>
        internal void Reworked(System.Func<Vector3, float> by)
        {
            foreach (var s in sources)
            {
                if (s.timber || s.landmark != null || s.ore != null || WorldScatter.Owns(s)) continue; float up = by(s.position); if (up != 0) Rest(s, s.position.y + up);
            }
        }

        /// <summary>A guest who has just joined: where the host's copy lies.</summary>
        internal void Rest(int id, float y) { var s = Get(id); if (s != null) Rest(s, y); }

        void Rest(Source s, float y)
        {
            var step = Vector3.up * (y - s.position.y); s.position += step; if (s.visual) s.visual.transform.position += step;
            if (loose.TryGetValue(s.id, out var l)) { l.at += step; Moved[s.id] = y; }
        }

        /// <summary>
        /// Planets: the scene moved by this much. Sources and loose stacks follow it. A loose stack or a piece of timber that has come round
        /// the planet moves to its nearest copy, and so does the camp with everything that grew with it. Returns how the camp moved, if it did.
        /// </summary>
        public bool OriginMoved(Vector3 by, out Recopied camp)
        {
            foreach (var s in sources) s.position += by;
            foreach (var l in loose.Values) l.at += by;
            if (Landmarks) Landmarks.OriginMoved(by);
            var env = environment ? environment.transform : null;
            camp = default; bool moved = env && World.Current.Recopy(env.position, out camp);
            foreach (var s in sources)
            {
                if (s.timber || s.ore != null || WorldScatter.Owns(s)) continue; // the timber yard moves its own below; the scatter's go with their chunks, ores with their cave
                Recopied m;
                if (loose.TryGetValue(s.id, out var l)) { if (!World.Current.Recopy(s.position, out m)) continue; l.at = m.Point(l.at); l.yaw = m.Yaw(l.yaw); }
                else if (moved) m = camp; else continue;
                s.position = m.Point(s.position);
                if (s.visual && !(env && s.visual.transform.IsChildOf(env))) s.visual.transform.SetPositionAndRotation(m.Point(s.visual.transform.position), m.Rotation(s.visual.transform.rotation));
            }
            if (moved) env.SetPositionAndRotation(camp.Point(env.position), camp.Rotation(env.rotation));
            Timber.Recopy();
            return moved;
        }

        /// <summary>One gather, pickup or strike landing at <paramref name="point"/>. Stone requires an axe; a tree pays nothing, it falls as timber.</summary>
        /// <summary>The tool of the use being announced through <see cref="Used"/>, so other machines repeat it with the same tool.</summary>
        public ItemId LastTool { get; private set; }
        /// <summary>How keen that tool was, 1 .. 0.</summary>
        public float LastKeen { get; private set; } = 1;
        public bool Use(Source s, Vector3 from, out ItemStack[] reward, ItemId tool = ItemId.None, Vector3 point = default, float keen = 1)
        {
            reward = null;
            if (s == null || s.remaining <= 0 || !sources.Contains(s) || (s.punch && !s.visual)) return false;
            if ((s.IsPickup || s.IsBush) && tool != ItemId.None) return false;
            if (s.IsStone && !s.IsPickup && !CanBreakStone(tool)) return false;
            if (s.timber && !s.timber.stump && !s.timber.Settled && Request == null) return false; // still rolling
            if (s.IsBush)
            {
                var berry = UseBush(s, false);
                if (berry.Empty) return false;
                reward = new[] { berry };
                return true;
            }
            LastTool = tool; LastKeen = keen;
            if (s.punch) Punch(s, from, point, tool, keen);
            else { bool rock = s.IsStone && !s.IsPickup; if (!rock) reward = new[] { s.stack.Empty ? new ItemStack { item = s.item, count = 1, timber = s.item == ItemId.Log && s.timber ? s.timber.Data : null } : s.stack }; var struck = rock && s.visual ? StoneDamage.Surface(s.visual, from, point) : default; int before = s.yield - s.remaining; Harvest(s, tool, struck, keen); if (rock) DropStone(s, from, struck, tool, before); }
            if (s.landmark != null) Landmarks.Struck(s);
            Used?.Invoke(s, from, point);
            return true;
        }

        /// <summary>Best source within reach of the body's edge, favouring what the player faces.</summary>
        public bool WithinReach(Source s, Vector3 origin, float reach)
        {
            if (s == null || s.remaining <= 0 || Mathf.Abs(s.position.y - origin.y) > 2.5f) return false;
            var d = s.position - origin; d.y = 0;
            return d.magnitude - s.radius <= reach;
        }

        public Source Find(Vector3 origin, Vector3 forward, float reach)
        {
            Source best = null; float bestScore = float.MaxValue;
            foreach (var s in sources)
            {
                if (!WithinReach(s, origin, reach)) continue;
                var d = s.position - origin; d.y = 0;
                float gap = d.magnitude - s.radius;
                float facing = d.sqrMagnitude > .0001f ? Vector3.Dot(d.normalized, forward) : 1;
                if (facing < .2f && gap > .15f) continue;
                float score = gap - facing * .6f;
                if (score < bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        /// <summary>The middle of what is seen of a source, and how big a target it makes.</summary>
        public static Vector3 Centre(Source s, out float size)
        {
            var parts = s.visual ? s.visual.GetComponentsInChildren<Renderer>() : null;
            if (parts == null || parts.Length == 0) { size = Mathf.Clamp(s.radius, .25f, 1); return s.position + Vector3.up * s.radius * .5f; }
            var bounds = parts[0].bounds;
            foreach (var part in parts) bounds.Encapsulate(part.bounds);
            size = Mathf.Clamp(bounds.extents.magnitude * .8f, .25f, 1); // small things get a forgiving margin
            return bounds.center;
        }

        /// <summary>The collectable within reach that the view points straight at, or null. Trees and boulders are not collected.</summary>
        // ponytail: no occlusion test; everything in reach is next to the player. Raycast if prompts show through walls.
        public Source LookedAt(Ray view, Vector3 origin, float reach)
        {
            Source best = null; float closest = 1;
            foreach (var s in sources)
            {
                if (s.RequiresStrike || !WithinReach(s, origin, reach) || s.timber && !s.timber.Settled) continue;
                float size = .45f; var centre = s.timber ? s.timber.Nearest(view) : Centre(s, out size);
                float along = Vector3.Dot(centre - view.origin, view.direction);
                float off = along > 0 ? Vector3.Distance(view.GetPoint(along), centre) / size : 1;
                if (off < closest) { closest = off; best = s; }
            }
            return best;
        }

        /// <summary>Gathers a pickup or berries, or chips a boulder with an axe.</summary>
        static float BoulderPower(ItemId tool, float keen) => (tool == ItemId.StoneAxe ? 2 : 1) * Anatomy.WorkingEdge(tool, keen); // a hafted axe bites twice as deep

        /// <summary>The damage a blow with this tool is about to do to a trunk, stump or boulder. Ask before <see cref="Use"/>.</summary>
        public int Preview(Source s, ItemId tool, float keen) => s == null ? 0
            : Mathf.Min(s.remaining, s.punch ? TimberRules.Power(tool, keen) : (int)(s.carry + BoulderPower(tool, keen)));

        public void Harvest(Source s, ItemId tool = ItemId.None, Vector3 hit = default, float keen = 1)
        {
            if (s.IsBush) { UseBush(s, false); return; }
            if (s.punch || s.remaining <= 0) return;
            if (s.IsStone && !s.IsPickup && !CanBreakStone(tool)) return;
            Rustle(s, 1); // every machine sees the pluck
            bool boulder = s.IsStone && !s.IsPickup;
            int taken = 1;
            if (boulder) { s.carry += BoulderPower(tool, keen); taken = (int)s.carry; s.carry -= taken; }
            s.remaining = Mathf.Max(0, s.remaining - taken);
            RefreshRock(s, hit);
            if (boulder && (environment || s.ore != null) && s.visual)
            {
                var at = hit != default ? hit : Centre(s, out _);
                BuildingFx.Stone(at, s.remaining <= 0);
                if (s.remaining <= 0) StartCoroutine(StoneDamage.Shatter(s.visual, transform, environment, s.ore != null ? s.position.y : (float?)null, s.inside));
                else if (s.visual.TryGetComponent(out StoneDamage dents)) dents.Jolt(at); // a blunt first blow may not have dented it yet
            }
            if (s.remaining > 0) return;
            if (s.regrows) { s.regrowAt = s.landmark != null ? float.PositiveInfinity : GrowthSeconds + regrowSeconds; /* landmarks grow back on their own terms (LandmarkWorld) */ if (s.visual) { if (s.rustle > 0) s.visual.transform.localRotation = s.rest; s.rustle = 0; s.visual.SetActive(false); } return; }
            sources.Remove(s);
            if (s.ore != null && s.visual) s.visual.SetActive(false); // out of the way of what spills from it this frame
            if (s.visual && s.visual.name == "Bush") StartCoroutine(Wither(s.visual));
            else if (s.visual) Destroy(s.visual);
        }

        /// <summary>
        /// One blow from <paramref name="from"/> landing at <paramref name="point"/> (default: fist height). On a tree it carves
        /// the notch where the first blow landed, facing the blows; when the notch is deep enough the top goes over toward it.
        /// A stump is beaten down. Returns true when the tree falls.
        /// </summary>
        public bool Punch(Source s, Vector3 from, Vector3 point = default, ItemId tool = ItemId.None, float keen = 1)
        {
            if (!s.punch || s.remaining <= 0 || !s.visual) return false;
            if (s.IsStump) { s.remaining = Mathf.Max(0, s.remaining - TimberRules.Power(tool, keen)); Timber.HitStump(s); return false; }
            var toward = from - s.position; toward.y = 0; toward = toward.sqrMagnitude > .0001f ? toward.normalized : Vector3.back;
            var shape = s.visual.GetComponent<TrunkShape>();
            if (!shape) { s.remaining = Mathf.Max(0, s.remaining - TimberRules.Power(tool, keen)); if (s.remaining > 0) return false; sources.Remove(s); Destroy(s.visual); return true; }
            // the first blow chooses where to cut, and so how thick the trunk is there: that sets the whole effort
            if (s.notch == null && s.remaining == s.yield && s.landmark == null) s.yield = s.remaining = TimberRules.Effort(shape.Radius(NotchY(s, shape, point)) * s.visual.transform.lossyScale.x);
            s.clean = (s.notch == null || s.clean) && tool == ItemId.StoneAxe;
            s.remaining = Mathf.Max(0, s.remaining - TimberRules.Power(tool, keen));
            Notch(s, shape, toward, 1 - s.remaining / (float)s.yield, point);
            if (s.remaining > 0) return false;
            sources.Remove(s);
            Timber.Fell(s, shape, s.notch[0], s.clean);
            return true;
        }

        /// <summary>Height up the trunk of the cut a first blow makes: where it landed, to the nearest ring.</summary>
        float NotchY(Source s, TrunkShape shape, Vector3 point)
        {
            var root = s.visual.transform; var frame = root.rotation * shape.rot; var basePoint = root.TransformPoint(shape.basePos);
            float y = point == default ? CampsiteEnvironment.NotchHeight + .2f : Vector3.Dot(point - basePoint, frame * Vector3.up) / root.lossyScale.x;
            return Mathf.Clamp(Mathf.Round(y / TrunkShape.Ring) * TrunkShape.Ring, TrunkShape.NotchLow, Mathf.Min(TrunkShape.NotchHigh, shape.height - .6f));
        }

        // Pulls the trunk toward its axis around the notch, deepest on the struck side (TrunkShape.Deform). Faces of the V cut
        // deep enough lose their bark: they move to a second submesh drawn with a pale, fibrous wood texture.
        void Notch(Source s, TrunkShape shape, Vector3 worldToward, float depth, Vector3 point)
        {
            var root = s.visual.transform; if (!root.Find("Tree Bark")) return;
            var frame = root.rotation * shape.rot;
            var t = Quaternion.Inverse(frame) * worldToward; var toward = new Vector2(t.x, t.z); toward = toward.sqrMagnitude > 1e-6f ? toward.normalized : Vector2.right;
            if (s.notch == null)
            {
                // the first blow decides the height; later blows deepen the same cut
                s.notch = new List<TrunkCut> { new TrunkCut { y = NotchY(s, shape, point), toward = toward } };
            }
            var cut = s.notch[0]; s.notchHits++;
            cut.toward = (cut.toward * (s.notchHits - 1) + toward).normalized; // blows from another side swing the notch round
            cut.depth = depth * .85f; cut.stone = s.clean; s.notch[0] = cut;
            Carve(s, shape);
        }

        /// <summary>Puts back a notch saved part-way through (a notable tree between sessions).</summary>
        internal void RestoreNotch(Source s, TrunkCut cut, int hits, bool clean)
        {
            var shape = s.visual ? s.visual.GetComponent<TrunkShape>() : null; if (!shape) return;
            s.notch = new List<TrunkCut> { cut }; s.notchHits = hits; s.clean = clean;
            Carve(s, shape);
        }

        void Carve(Source s, TrunkShape shape)
        {
            var root = s.visual.transform; var part = root.Find("Tree Bark"); if (!part) return;
            TreeLod.Strip(root);
            if (s.notchMaterial || !s.bark && CutWood.Known(CutWood.Of(part.GetComponent<MeshRenderer>().sharedMaterial))) { CarveShaded(s, shape, part); return; }
            if (!s.bark)
            {
                s.bark = part.GetComponent<MeshFilter>().mesh; // a private copy: scattered trees share their prototype's mesh
                s.barkVerts = s.bark.vertices; s.barkTris = s.bark.triangles;
                var r = part.GetComponent<MeshRenderer>();
                r.sharedMaterials = new[] { r.sharedMaterial, CutWood.Notch(r.sharedMaterial, WoodMaterial(r.sharedMaterial), 2 * shape.Radius(TrunkShape.NotchLow) * root.lossyScale.x) ?? WoodMaterial(r.sharedMaterial) };
            }
            var inverse = Quaternion.Inverse(shape.rot);
            var verts = (Vector3[])s.barkVerts.Clone(); var cuts = new float[verts.Length];
            for (int i = 0; i < verts.Length && i < shape.trunkVerts; i++)
            {
                var q = inverse * (verts[i] - shape.basePos);
                cuts[i] = TrunkShape.Deform(ref q, s.notch);
                verts[i] = shape.basePos + shape.rot * q;
            }
            var bark = new List<int>(s.barkTris.Length); var wood = new List<int>();
            for (int i = 0; i < s.barkTris.Length; i += 3)
            {
                int a = s.barkTris[i], b = s.barkTris[i + 1], c = s.barkTris[i + 2];
                var into = Mathf.Max(cuts[a], Mathf.Max(cuts[b], cuts[c])) > .08f ? wood : bark;
                into.Add(a); into.Add(b); into.Add(c);
            }
            if (part.GetComponent<MeshRenderer>().sharedMaterials[1].name.EndsWith(" notch"))
            {
                // a modelled species (CutWood.Notch): the notch's faces get corners of their own, placed on the top's end picture by where
                // they stand across the trunk, so the cut shows the rings as a top does; the bark keeps its own corners and coordinates
                s.barkUv ??= s.bark.uv; s.barkColours ??= s.bark.colors; bool coloured = s.barkColours.Length == verts.Length;
                var all = new List<Vector3>(verts); var uv = new List<Vector2>(s.barkUv); var colours = new List<Color>(s.barkColours);
                var own = new Dictionary<int, int>();
                for (int i = 0; i < wood.Count; i++)
                {
                    int a = wood[i];
                    if (!own.TryGetValue(a, out int copy))
                    {
                        var q = inverse * (verts[a] - shape.basePos);
                        copy = own[a] = all.Count; all.Add(verts[a]); uv.Add(TrunkShape.EndUv(q, 2 * shape.Radius(q.y)));
                        if (coloured) colours.Add(s.barkColours[a]);
                    }
                    wood[i] = copy;
                }
                s.bark.subMeshCount = 1; s.bark.triangles = bark.ToArray(); // so the corners can change in number
                s.bark.SetVertices(all); s.bark.SetUVs(0, uv); if (coloured) s.bark.SetColors(colours);
            }
            else s.bark.vertices = verts;
            s.bark.subMeshCount = 2; s.bark.SetTriangles(bark, 0); s.bark.SetTriangles(wood, 1);
            s.bark.RecalculateNormals(); s.bark.RecalculateBounds();
        }

        /// <summary>A copy of a bark material that PS1 Lit cuts into (PRIMAL_NOTCH), showing the end picture on its cut faces.
        /// <paramref name="span"/>: how many trunk widths the picture covers (the wide pictures run on over the roots).</summary>
        internal static Material Notched(Material bark, float across, out float span)
        {
            var m = new Material(bark) { name = bark.name + " notched" }; m.EnableKeyword("PRIMAL_NOTCH"); m.SetFloat("_Cull", 0);
            var wide = CutWood.WideEnd(CutWood.Of(bark), across);
            if (wide) { m.SetTexture("_NotchTex", wide); span = CutWood.WideSpan; }
            else { var end = CutWood.Notch(bark, WoodMaterial(bark), across); if (end) m.SetTexture("_NotchTex", end.mainTexture); span = 1; }
            return m;
        }

        /// <summary>A modelled species' notch, cut by its bark's shader (PS1 Lit, PRIMAL_NOTCH) rather than by moving vertices: the trunk
        /// and its root flare keep their plain meshes, the cut-out and its faces cost nothing in triangles, and the V is the same shape
        /// as <see cref="TrunkShape.Deform"/>'s. Its faces show the top's end picture (CutWood.Notch), the root flare's too.</summary>
        void CarveShaded(Source s, TrunkShape shape, Transform trunk)
        {
            var cut = s.notch[0]; float k = trunk.lossyScale.x, across = 2 * shape.Radius(cut.y) * k;
            if (!s.notchMaterial)
            {
                var r = trunk.GetComponent<MeshRenderer>(); var bark = r.sharedMaterial;
                var m = Notched(bark, across, out s.notchSpan);
                var mats = r.sharedMaterials; mats[0] = m; r.sharedMaterials = mats;
                var roots = s.visual.transform.Find("Stump Roots"); var rr = roots ? roots.GetComponent<MeshRenderer>() : null;
                if (rr) { var rm = rr.sharedMaterials; for (int i = 0; i < rm.Length; i++) if (rm[i] == bark) rm[i] = m; rr.sharedMaterials = rm; }
                NotchProfile(shape, trunk, roots, cut.y, out var inner, out var outer);
                for (int i = 0; i < inner.Length; i++) { inner[i] *= k; outer[i] *= k; }
                s.notchIn = inner; s.notchOut = outer; s.notchReach = Mathf.Max(outer);
                m.SetFloatArray("_NotchIn", inner); m.SetFloatArray("_NotchOut", outer);
                s.notchMaterial = m;
            }
            Vector3 Dir(Vector3 v) => trunk.TransformDirection(shape.rot * v).normalized;
            var o = trunk.TransformPoint(shape.basePos + shape.rot * new Vector3(0, cut.y, 0));
            Vector4 V(Vector3 v, float w) => new Vector4(v.x, v.y, v.z, w);
            var n = s.notchMaterial;
            n.SetVector("_NotchO", V(o, (cut.stone ? TrunkShape.HalfWidth * .8f : TrunkShape.HalfWidth) * k));
            n.SetVector("_NotchU", V(Dir(Vector3.up), cut.depth));
            n.SetVector("_NotchX", V(Dir(Vector3.right), 1 / (across * s.notchSpan)));
            n.SetVector("_NotchZ", V(Dir(Vector3.forward), cut.stone ? 1 : 0));
            n.SetVector("_NotchT", V(Dir(new Vector3(cut.toward.x, 0, cut.toward.y)), s.notchReach));
        }

        /// <summary>The wood a notch at <paramref name="y"/> cuts through, round the axis in 16 directions (in the trunk's frame): the
        /// trunk's narrowest radius, which the V is measured against, and how far the trunk or its root flare reaches, which bounds it.
        /// Taken where the trunk's and the roots' triangles cross the band's bottom, middle and top, and from their corners within it.</summary>
        static void NotchProfile(TrunkShape shape, Transform trunk, Transform roots, float y, out float[] inner, out float[] outer)
        {
            const int Bins = 16; float w = TrunkShape.HalfWidth;
            var lo = new float[Bins]; var hi = new float[Bins]; for (int i = 0; i < Bins; i++) lo[i] = float.MaxValue;
            var unturn = Quaternion.Inverse(shape.rot);
            void Take(Vector3 q, bool core)
            {
                float rho = new Vector2(q.x, q.z).magnitude, th = Mathf.Atan2(q.z, q.x); if (th < 0) th += 2 * Mathf.PI;
                int b = Mathf.RoundToInt(th / (2 * Mathf.PI) * Bins) % Bins;
                if (core) lo[b] = Mathf.Min(lo[b], rho); hi[b] = Mathf.Max(hi[b], rho);
            }
            void Slice(Mesh mesh, Matrix4x4 toTrunk, int limit, bool core)
            {
                var v = mesh.vertices; var t = mesh.triangles; var q = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) q[i] = unturn * (toTrunk.MultiplyPoint3x4(v[i]) - shape.basePos);
                for (int i = 0; i < v.Length && i < limit; i++) if (Mathf.Abs(q[i].y - y) <= w) Take(q[i], core);
                var cross = new List<Vector3>(2);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2]; if (a >= limit || b >= limit || c >= limit) continue;
                    for (int h = -1; h <= 1; h++)
                    {
                        float at = y + h * w; cross.Clear();
                        void Edge(Vector3 p, Vector3 e) { if ((p.y - at) * (e.y - at) < 0) cross.Add(Vector3.Lerp(p, e, (at - p.y) / (e.y - p.y))); }
                        Edge(q[a], q[b]); Edge(q[b], q[c]); Edge(q[c], q[a]);
                        if (cross.Count == 2) for (int j = 0; j <= 4; j++) Take(Vector3.Lerp(cross[0], cross[1], j / 4f), core);
                    }
                }
            }
            Slice(trunk.GetComponent<MeshFilter>().sharedMesh, Matrix4x4.identity, shape.trunkVerts, true);
            if (roots) Slice(roots.GetComponent<MeshFilter>().sharedMesh, trunk.worldToLocalMatrix * roots.localToWorldMatrix, int.MaxValue, false);
            inner = new float[Bins]; outer = new float[Bins];
            for (int i = 0; i < Bins; i++)
            {
                float best = float.MaxValue;
                for (int d = 0; d < Bins / 2 && best == float.MaxValue; d++) best = Mathf.Min(lo[(i + d) % Bins], lo[(i - d + Bins) % Bins]);
                inner[i] = best == float.MaxValue ? shape.Radius(y) : best;
            }
            // a little past the farthest wood either side, so faces between the samples are still cut
            for (int i = 0; i < Bins; i++) outer[i] = Mathf.Max(inner[i], Mathf.Max(hi[i], Mathf.Max(hi[(i + 1) % Bins], hi[(i + Bins - 1) % Bins]))) * 1.03f + .03f;
        }

        /// <summary>The pale cut-wood material that goes with a bark material.</summary>
        public static Material WoodMaterial(Material bark)
        {
            if (!woodMat) { woodMat = new Material(bark) { name = "Cut wood", mainTexture = WoodTexture(), mainTextureScale = new Vector2(6, 8) }; }
            return woodMat;
        }

        static Material woodMat;
        // Cream sapwood with darker vertical fibres and torn splinter streaks; point filtered like everything else.
        static Texture2D WoodTexture()
        {
            const int size = 32; var px = new Color[size * size]; var rng = new System.Random(11);
            for (int x = 0; x < size; x++)
            {
                float fibre = .82f + .18f * Mathf.PerlinNoise(x * .45f, 3.7f) + (rng.NextDouble() < .15 ? -.22f : 0);
                for (int y = 0; y < size; y++)
                {
                    float k = fibre * (.92f + .08f * Mathf.PerlinNoise(x * .3f, y * .12f));
                    px[y * size + x] = new Color(.86f * k, .68f * k, .44f * k, 1);
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Cut wood", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            tex.SetPixels(px); tex.Apply(false, true); return tex;
        }

        /// <summary>Shakes a bush that hands are working in. Call every frame while gathering; it settles on its own.</summary>
        public void Rustle(Source s, float strength)
        {
            if (s == null || !s.visual || s.visual.name != "Bush") return;
            if (s.rustle <= 0) s.rest = s.visual.transform.localRotation;
            s.rustle = Mathf.Max(s.rustle, strength);
        }

        IEnumerator Wither(GameObject bush)
        {
            var scale = bush.transform.localScale;
            for (float t = 0; t < .5f && bush; t += Time.deltaTime) { bush.transform.localScale = new Vector3(scale.x, scale.y * (1 - t / .5f), scale.z) * Mathf.Lerp(1, .6f, t / .5f); yield return null; }
            if (bush) Destroy(bush);
        }

        void Update()
        {
            // ponytail: linear scan of ~1000 sources; bucket by grid cell if counts reach tens of thousands.
            long now = GrowthTicks;
            foreach (var s in sources)
            {
                if (Request == null && s.berryBush && s.bush.nextGrowth > 0 && now >= s.bush.nextGrowth)
                {
                    var state = s.bush; long step = GrowthStep;
                    // overdue time (an unloaded chunk, a long sleep) is caught up in one go
                    while (state.nextGrowth > 0 && now >= state.nextGrowth)
                    {
                        if (state.stage < 4) { state.stage++; state.nextGrowth += step; }
                        else { state.berries++; state.nextGrowth += step / 2; } // then ripens a cluster at a time
                        if (state.berries >= s.yield) { state.berries = s.yield; state.stage = 0; state.nextGrowth = 0; }
                    }
                    RefreshBush(s);
                    ShareBush(state);
                }
                if (s.rustle > 0 && s.visual)
                {
                    // A gentle rustle while hands work, then settle back to rest.
                    s.rustle = Mathf.MoveTowards(s.rustle, 0, Time.deltaTime * 2.5f); float t = Time.time, k = s.rustle;
                    s.visual.transform.localRotation = s.rest * Quaternion.Euler(Mathf.Sin(t * 18) * 2 * k, Mathf.Sin(t * 11) * 1.25f * k, Mathf.Cos(t * 15) * 2 * k);
                }
                if (s.regrows && s.remaining <= 0 && GrowthSeconds >= s.regrowAt) { s.remaining = s.yield; RefreshRock(s); if (s.visual) s.visual.SetActive(true); }
            }
        }
    }
}

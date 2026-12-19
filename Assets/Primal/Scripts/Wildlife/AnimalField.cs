using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The world's animals: keeps each species' population around whoever is out there, moves them, applies blows,
    /// and turns the dead into ordinary <see cref="ResourceField"/> sources. In a shared world the host runs them.
    /// </summary>
    /// <summary>A living animal in the save file.</summary>
    [System.Serializable] public class AnimalRecord
    {
        public string species; public int id, pack;
        public Vector3 position, home; public float heading, wool = -1; public int tint;
        /// <summary>On a planet, where this lies (see Planet.PlanetRecords); empty elsewhere.</summary>
        public Primal.Planet.Place place;
        /// <summary>On a planet, the canonical tile whose quota it belongs to; -1 elsewhere.</summary>
        public int tile = -1;
        public AnimalAnatomy.RegionState[] regions;
    }

    public sealed partial class AnimalField : MonoBehaviour
    {
        public const int CorpseIds = 100000; // source ids no gathered thing uses
        public readonly List<Animal> animals = new List<Animal>();
        public AnimalSpecies[] species;
        /// <summary>False on guests, who only mirror the host.</summary>
        public bool authority = true;
        /// <summary>False stops new ones appearing (checks).</summary>
        [System.NonSerialized] public bool populate = true;
        /// <summary>Set on guests: ask the host to apply this blow.</summary>
        public System.Action<Blow> Request;
        /// <summary>Set by a shared world's host: deliver a bite to whichever machine owns the victim.</summary>
        public System.Action<PlayerMotor, BodyPart, float, ItemId, Vector3, Vector3> Bit;
        /// <summary>Where the LegBite clip holds its jaws, metres ahead of and above the wolf's feet.</summary>
        public const float MouthAhead = .92f, MouthHeight = .31f;

        public struct Blow { public int id, hitbox; public ItemId weapon; public float damage; public Vector3 offset, impulse; public bool piercing, thrown, wild; public string guest; }

        sealed class Stock { public int spawned; public float next; }
        readonly Dictionary<AnimalSpecies, Stock> stock = new Dictionary<AnimalSpecies, Stock>();
        readonly List<Vector3> people = new List<Vector3>();
        GameplaySession session; ResourceField field; WaterMap water;
        int nextId, nextPack;

        public void Begin(GameplaySession owner, ResourceField resources, AnimalSpecies[] kinds = null)
        {
            session = owner; field = resources;
            species = (kinds ?? Resources.LoadAll<AnimalSpecies>("Wildlife")).Where(s => s && s.prefab).OrderBy(s => s.networkId).ToArray();
            water = new WaterMap(owner.environment);
            field.Used += Butchered;
            BeginPlanet();
            var save = SaveSystem.Current;
            if (save != null && !save.remote) Restore(save.animals);
        }

        void OnDestroy() { if (field) field.Used -= Butchered; }

        public AnimalSpecies Species(string name) => System.Array.Find(species, s => s.displayName == name);
        public Animal Find(int id) => animals.Find(a => a && a.id == id);

        void Update()
        {
            if (!field || !session || !session.environment) return;
            float dt = Time.deltaTime;
            animals.RemoveAll(a => !a); // butchered
            // by index: a death in Simulate can hit the carcass cap, which removes the oldest body mid-loop
            for (int i = 0; i < animals.Count; i++)
            {
                var a = animals[i]; if (!a) continue;
                if (a.dead) { FollowCarcass(a); continue; }
                if (authority) Simulate(a, dt); else Mirror(a, dt);
            }
            if (!authority) return;
            if (OnPlanet) { Tend(); return; } // per tile, near players only
            if (!populate) return;
            foreach (var kind in species)
            {
                if (!stock.TryGetValue(kind, out var s)) stock[kind] = s = new Stock();
                var rules = kind.population;
                // the first batch arrives at once, replacements one at a time; no dry ground: try again next frame
                if (s.spawned < rules.count) { while (s.spawned < rules.count && Settle(kind, out var p)) s.spawned += SpawnGroup(kind, p, rules.count - s.spawned); continue; }
                int alive = 0; foreach (var a in animals) if (a.species == kind && !a.dead) alive++;
                if (alive >= rules.count) s.next = Time.time + rules.respawnSeconds;
                else if (Time.time >= s.next) { if (Settle(kind, out var p)) SpawnGroup(kind, p, rules.count - alive); s.next = Time.time + rules.respawnSeconds; }
            }
        }

        public Animal Spawn(AnimalSpecies kind, Vector3 position, float yaw) { var a = Add(nextId++, kind, position, yaw); Fleece(a); return a; }

        /// <summary>A newly appeared animal's fleece: part grown, in one of its species' colours.</summary>
        static void Fleece(Animal a)
        {
            var w = a.species.wool; if (!w.Grows) return;
            a.wool = Random.Range(w.spawnMin, w.spawnMax);
            a.woolTint = w.colours.Length > 0 ? Items.Tint(w.colours[Random.Range(0, w.colours.Length)]) : 0;
            a.ShowWool();
        }

        /// <summary>A spot where a group may appear: dry ground from <see cref="Ground"/>, kept with its biome's weight (a few tries).
        /// <paramref name="near"/>: within reach of a person even for a species that spreads, so one moving up is not left behind again at once.</summary>
        bool Settle(AnimalSpecies kind, out Vector3 p, bool near = false)
        {
            for (int tries = 0; tries < 8; tries++)
            {
                if (!Ground(kind, out p, near)) return false;
                if (Lives(kind, p) && Random.value < kind.population.ForBiome(BiomeName(p)).weight) return true;
            }
            p = default; return false;
        }

        /// <summary>A generated world is open everywhere, so a species keeps to the biomes its data lists, or to grassland if it lists none.</summary>
        bool Lives(AnimalSpecies kind, Vector3 p)
        {
            var world = World.Current; if (!world.Generated || !world.Ready) return true;
            int region = world.RegionAt(p); if (region >= Biomes.Count) return false;
            if (kind.population.biomes.Length == 0) return region == Biomes.Grassland;
            foreach (var rule in kind.population.biomes) if (rule.biome == Biomes.All[region].name) return true;
            return false;
        }

        string BiomeName(Vector3 p) => World.Current.BiomeAt(p)?.name;

        /// <summary>Spawns a pack (or, now and then, a lone animal) at p, no more than <paramref name="room"/>. Returns how many appeared.</summary>
        int SpawnGroup(AnimalSpecies kind, Vector3 p, int room)
        {
            var rule = kind.population.ForBiome(BiomeName(p));
            int size = rule.packMax <= 1 || Random.value < rule.loneChance ? 1 : Random.Range(rule.packMin, rule.packMax + 1);
            size = Mathf.Clamp(size, 1, room);
            int pack = size > 1 ? ++nextPack : 0;
            float yaw = Random.Range(0f, 360f);
            var leader = kind.population.herdLeader;   // a ram among the ewes: its own species, in the same pack
            bool led = size > 1 && leader && leader.prefab && Random.value < kind.population.leaderChance;
            for (int i = 0; i < size; i++)
            {
                var at = p;
                if (i > 0) { at += new Vector3(Random.insideUnitCircle.x, 0, Random.insideUnitCircle.y) * 3; at.y = session.environment.GroundHeight(at.x, at.z); if (!Dry(at)) at = p; }
                var a = Spawn(i == 0 && led ? leader : kind, at, yaw); a.pack = pack; a.home = p;
            }
            return size;
        }

        Animal Add(int id, AnimalSpecies kind, Vector3 position, float yaw)
        {
            var go = Instantiate(kind.prefab, position, Quaternion.Euler(0, yaw, 0), transform); go.name = kind.displayName;
            var a = go.GetComponent<Animal>(); if (!a) a = go.AddComponent<Animal>();
            a.Initialize(kind, id);
            a.brain.FindWater = water.Nearest;
            animals.Add(a); return a;
        }

        /// <summary>Open dry ground near a random living person (the camp when there is none).</summary>
        bool Ground(AnimalSpecies kind, out Vector3 p, bool moveUp = false)
        {
            var centre = session.environment.transform.position;
            people.Clear(); foreach (var player in session.Players.Values) if (player) people.Add(player.transform.position);
            if (people.Count > 0) centre = people[Random.Range(0, people.Count)];
            if (kind.population.spread && !moveUp && MapWide(kind, out p)) return true;
            if (Random.value < .7f && Habitat(kind, centre, out p)) return true;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float a = Random.value * Mathf.PI * 2, d = Random.Range(kind.population.spawnMin, kind.population.spread && moveUp ? kind.population.leftBehind * .9f : kind.population.spawnMax);
                p = centre + new Vector3(Mathf.Sin(a) * d, 0, Mathf.Cos(a) * d);
                p.y = session.environment.GroundHeight(p.x, p.z);
                if (Dry(p) && (!Nearest(p, out _, out float near) || near > kind.population.spawnMin - 1)) return true;
            }
            p = default; return false;
        }

        /// <summary>A dry spot anywhere on the developed regions, out of sight of every person (for species with <c>spread</c>).</summary>
        bool MapWide(AnimalSpecies kind, out Vector3 p)
        {
            p = default; var world = World.Current; if (!world.Extent(out var land)) return false;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                var at = new Vector3(land.min.x + Random.value * land.size.x, 0, land.min.z + Random.value * land.size.z);
                if (!WorldRegions.IsDeveloped(world.RegionAt(at))) continue;
                at.y = session.environment.GroundHeight(at.x, at.z);
                if (Dry(at) && (!Nearest(at, out _, out float near) || near > kind.population.spawnMin - 1)) { p = at; return true; }
            }
            return false;
        }

        /// <summary>A spot at one of the species' homes in the grassland plan (rabbit warrens, wolf dens) that lies within a few
        /// spawn reaches of <paramref name="centre"/> but out of sight range of every player.</summary>
        bool Habitat(AnimalSpecies kind, Vector3 centre, out Vector3 p)
        {
            p = default; var plan = GrasslandPlan.Current; if (plan == null) return false;
            string home = kind.displayName == "Rabbit" ? "warren" : kind.displayName == "Wolf" ? "den" : null; if (home == null) return false;
            float reach = kind.population.spawnMax * 3; int seen = 0;
            foreach (var zone in plan.zones)
            {
                if (zone.kind != home) continue;
                float d = Vector2.Distance(new Vector2(zone.x, zone.z), new Vector2(centre.x, centre.z));
                if (d > reach || Random.Range(0, ++seen) != 0) continue; // a fair pick among the homes in reach
                var a = Random.value * Mathf.PI * 2; float r = Random.value * zone.r;
                var at = new Vector3(zone.x + Mathf.Cos(a) * r, 0, zone.z + Mathf.Sin(a) * r); at.y = session.environment.GroundHeight(at.x, at.z);
                if (Dry(at) && (!Nearest(at, out _, out float near) || near > kind.population.spawnMin - 1)) p = at; else p = default;
            }
            return p != default;
        }

        // ponytail: only the sea stops them; rivers and lakes are shallow enough to wade
        static bool Dry(Vector3 p)
        {
            var world = World.Current;
            if (!world.Ready) return true;
            return world.Covers(p) && p.y > MapPanel.SeaLevel + .8f && WorldRegions.IsDeveloped(world.RegionAt(p));
        }

        bool Nearest(Vector3 from, out PlayerMotor player, out float distance)
        {
            player = null; distance = float.MaxValue;
            foreach (var p in session.Players.Values)
            {
                if (!p || p.GetComponent<AnatomicalHealth>().IsDead) continue;
                float d = Vector3.Distance(p.transform.position, from);
                if (d < distance) { distance = d; player = p; }
            }
            return player;
        }

        // A target id is only a lock. Only current, visible contacts supply a damage recipient.
        Threat Sense(Animal a, Vector3 at, out PlayerMotor person, out Animal prey)
        {
            var rules = a.species.behaviour;
            var brain = a.brain;
            Threat best = default;
            PlayerMotor human = null;
            Animal game = null;
            float score = float.NegativeInfinity;
            int shared = 0, rank = 0;
            if (a.pack != 0 && brain.CanHunt)
                foreach (var b in animals)
                {
                    if (!b || b == a || b.dead || b.pack != a.pack || Vector3.Distance(at, b.transform.position) > rules.callRange) continue;
                    if (b.id < a.id) rank++;
                    if (b.brain.Engaged && b.brain.Phase != Encounter.Search) shared = b.brain.Target;
                }
            brain.Wing = rank == 0 ? 0 : rank % 2 == 1 ? -1 : 1;
            var facing = Quaternion.Euler(0, a.heading, 0) * Vector3.forward;
            var eye = at + Vector3.up * a.species.movement.castHeight;
            void Consider(Transform subject, PlayerMotor player, Animal other, bool predator)
            {
                int id = subject.GetInstanceID();
                if (brain.Engaged && id != brain.Target) return;
                var delta = subject.position - at;
                float d = delta.magnitude;
                if (d > Mathf.Max(rules.sight, rules.hearing)) return;
                if (predator && d > rules.predatorRange) return;
                float speed = player ? player.Speed : other.motion.speed;
                bool low = player && player.Crouching;
                bool heard = speed > .2f && d < rules.hearing * (low ? .12f : speed > 3.5f ? 1 : .45f);
                bool seen = d <= rules.sight * (low ? .5f : 1) &&
                    (d < 3 || Vector3.Dot(facing, delta.normalized) >= Mathf.Cos(rules.viewAngle * Mathf.Deg2Rad * .5f));
                if (seen)
                {
                    var centre = subject.position + Vector3.up * (player ? low ? .65f : 1 : other.species.movement.castHeight);
                    if (Physics.Linecast(eye, centre, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        seen = hit.transform == subject || hit.transform.IsChildOf(subject);
                }
                if (!seen && !heard) return;
                bool rush = player && speed > 3.5f && Vector3.Dot(player.ActualVelocity.normalized, delta.normalized) < -.55f;
                float priority = (predator ? 100 : rush && !brain.CanHunt ? 50 : 0) + (seen ? 25 : 0)
                    + (id == shared ? 4 : 0) - d;
                if (priority <= score) return;
                score = priority;
                best = new Threat { id = id, seen = seen, heard = heard, position = subject.position,
                    distance = d, speed = speed, crouching = low, rushing = rush, predator = predator };
                human = seen ? player : null;
                game = seen ? other : null;
            }

            foreach (var p in session.Players.Values)
                if (p && !p.GetComponent<AnatomicalHealth>().IsDead) Consider(p.transform, p, null, false);
            if (rules.fleesPredators || (rules.huntsWildlife && brain.CanHunt))
                foreach (var b in animals)
                {
                    if (!b || b.dead || b.species == a.species || (a.pack != 0 && a.pack == b.pack)) continue;
                    var other = b.species.behaviour;
                    bool danger = rules.fleesPredators && other.huntsWildlife && other.aggroRadius > 0 && b.anatomy.Stage != MobilityStage.Downed;
                    if (danger || (rules.huntsWildlife && brain.CanHunt && other.hunted)) Consider(b.transform, null, b, danger);
                }
            person = human; prey = game;
            return best;
        }

        static float Condition(Animal a)
        {
            float condition = a.anatomy.Mobility;
            for (int i = 0; i < a.anatomy.Count; i++)
                if (a.anatomy.Region(i).vital) condition = Mathf.Min(condition, a.anatomy.Normalized(i));
            return condition;
        }

        void Move(Animal a, Vector3 at, float step, float dt, bool lunging)
        {
            var brain = a.brain;
            var move = a.species.movement;
            var home = a.home - at; home.y = 0;
            if (brain.Phase == Encounter.Calm && !brain.Seeking && !lunging && home.magnitude > a.species.population.territory)
                brain.Yaw = Mathf.Atan2(home.x, home.z) * Mathf.Rad2Deg;
            float desired = a.detourUntil > Time.time ? a.detourYaw : brain.Yaw;
            var push = a.pack != 0 ? Separation(a, at) * (4 * dt) : Vector3.zero;
            int side = a.id % 2 == 0 ? 1 : -1;
            for (int i = 0; i <= 7; i++)
            {
                float yaw = desired + ((i + 1) / 2) * 45 * (i % 2 == 1 ? side : -side);
                var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var next = at + forward * step + push;
                next.y = session.environment.GroundHeight(next.x, next.z);
                if (!Dry(next) || Mathf.Abs(next.y - at.y) > .16f + step * .85f) continue;
                var travel = next - at; travel.y = 0;
                if (Physics.SphereCast(at + Vector3.up * move.castHeight, move.castRadius, travel.normalized,
                    out var hit, Mathf.Max(move.castDistance, travel.magnitude), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.normal.y < .6f && !(brain.Engaged && hit.collider.GetComponentInParent<PlayerMotor>())) continue;
                if (i > 0)
                {
                    a.detourYaw = yaw; a.detourUntil = Time.time + .4f;
                    brain.Blocked();
                }
                brain.Yaw = yaw;
                if (!move.arcTurns || Mathf.Abs(Mathf.DeltaAngle(a.heading, yaw)) < 45) a.transform.position = next;
                return;
            }
            brain.Blocked();
        }

        void Simulate(Animal a, float dt)
        {
            var at = a.transform.position; var move = a.species.movement;
            a.anatomy.Tick(dt);
            if (a.anatomy.Dead) { Die(a, -1, default, default); return; } // bled out
            var brain = a.brain;
            if (!OnPlanet && Nearest(at, out _, out float distance) && distance > a.species.population.leftBehind && Random.value < .1f && Settle(a.species, out var fresh, true))
            {
                if (a.pack != 0) Gather(a, fresh);
                else { a.transform.position = a.home = fresh; brain.ResetEncounter(); }
                return;
            }
            bool downed = a.anatomy.Stage == MobilityStage.Downed;
            Grow(a);
            brain.Home = a.home;
            brain.Condition = Condition(a);
            PlayerMotor person = null;
            Animal prey = null;
            if (downed || a.heldUntil > Time.time) brain.Hold();
            else
            {
                var threat = Sense(a, at, out person, out prey);
                brain.Think(at, threat, dt);
                if (threat.id != brain.Target) { person = null; prey = null; }
            }
            if (brain.Bite)
            {
                brain.Bite = false;
                var custom = a.species.behaviour.behaviourOverride;
                if (!custom || !custom.ResolveAttack(this, a, person, prey))
                {
                    if (prey) BiteAnimal(a, prey);
                    else if (person && brain.Activity == AnimalActivity.LegBite) Clench(a, person);
                    else if (person) Bite(a, person);
                }
            }
            if (!downed && a.heldUntil <= Time.time && a.pack != 0 && PackCentre(a, out var middle) && Vector3.Distance(middle, at) > a.species.population.packSpacing)
            { var toPack = middle - at; brain.Regroup(Mathf.Atan2(toPack.x, toPack.z) * Mathf.Rad2Deg); }
            Latch(a, person, dt); at = a.transform.position;
            bool run = brain.Running && a.anatomy.CanRun;
            float speed = brain.Moving ? a.anatomy.Speed(brain.Running) : 0; bool lunging = false;
            // game on the run is not bitten from a standstill: the hunter lunges along with it until its jaws are on it
            if (prey && (brain.Activity == AnimalActivity.Attack || brain.Activity == AnimalActivity.LegBite) && Vector3.Distance(prey.transform.position, at) > 1.25f && a.anatomy.CanRun)   // mouth at the fleece, not in it
            { speed = a.anatomy.Speed(true); run = lunging = true; }
            if (speed > 0 && !downed)
            {
                Move(a, at, speed * dt, dt, lunging);
                if (a.transform.position == at) speed = 0;
            }
            if (!downed) a.heading = Mathf.MoveTowardsAngle(a.heading, brain.Yaw, move.turnSpeed * dt);
            Face(a);
            a.motion = new AnimalMotion { speed = speed, run = run, activity = brain.Shown, injury = a.anatomy.InjuryBlend, downed = downed };
            a.driver.Drive(a, a.motion, dt);
        }

        /// <summary>A bite on hunted game: an ordinary blow to its trunk, from the side the hunter stands.</summary>
        void BiteAnimal(Animal a, Animal prey)
        {
            var rules = a.species.behaviour; var to = prey.transform.position - a.transform.position; to.y = 0;
            if (to.magnitude > rules.biteReach + .6f || Vector3.Dot(Quaternion.Euler(0, a.heading, 0) * Vector3.forward, to.normalized) < .4f) return;
            float damage = a.brain.Activity == AnimalActivity.LegBite ? rules.legBiteDamage : rules.biteDamage;
            Strike(new Blow { id = prey.id, hitbox = -1, weapon = ItemId.BoneKnife, damage = damage, offset = Vector3.up * .5f - to.normalized * .3f, impulse = to.normalized * 4, wild = true });
        }

        /// <summary>Fleece grows back over <see cref="AnimalSpecies.WoolConfig.regrowDays"/> of world time.</summary>
        void Grow(Animal a)
        {
            var w = a.species.wool;
            if (!w.Grows || a.wool < 0) return;
            if (a.wool < 1)
            {
                float day = (session.clock.dayMinutes + session.clock.nightMinutes) * 60;
                a.wool = Mathf.Min(1, a.wool + session.clock.Delta / (w.regrowDays * day));
            }
            a.ShowWool();
        }

        public const float ShearReach = 2.2f;
        /// <summary>
        /// Authority: shears at a living animal's fleece; <paramref name="amount"/> is this stroke's share of the work. Holds it
        /// still while the work goes on. The finished fleece is the wool handed back, one item per share of a full fleece.
        /// </summary>
        public List<ItemStack> Shear(int id, float amount, Vector3 from)
        {
            var got = new List<ItemStack>(); var a = Find(id);
            if (!authority || !a || a.dead || !a.species.wool.Grows || float.IsNaN(amount) || Vector3.Distance(a.transform.position, from) > ShearReach + 1) return got;
            var w = a.species.wool;
            if (a.wool < w.minimumShear) return got;
            a.heldUntil = Time.time + 1.5f;
            a.shorn += Mathf.Clamp(amount, 0, .34f);
            if (a.shorn < .999f) return got;
            int count = Mathf.RoundToInt(w.fullYield * a.wool);
            a.wool = 0; a.shorn = 0; a.ShowWool();
            if (count > 0) got.Add(new ItemStack { item = ItemId.Wool, count = count, tint = a.woolTint });
            return got;
        }

        /// <summary>Why it cannot be shorn now, or null.</summary>
        public static string Unshearable(Animal a) => !a || a.dead || !a.species.wool.Grows ? "" : a.wool < a.species.wool.minimumShear ? "Fleece too short to shear" : null;

        void Bite(Animal a, PlayerMotor victim)
        {
            var rules = a.species.behaviour;
            var from = a.transform.position; var to = victim.transform.position - from;
            float rise = to.y; to.y = 0;
            // dodged: out of reach, above it, or no longer in front
            if (to.magnitude > rules.biteReach + .3f || Mathf.Abs(rise) > 1.2f || Vector3.Dot(Quaternion.Euler(0, a.heading, 0) * Vector3.forward, to.normalized) < .5f) return;
            if (Walled(from, victim)) return;
            float roll = Random.value;
            var part = roll < .3f ? BodyPart.LeftLeg : roll < .6f ? BodyPart.RightLeg : roll < .725f ? BodyPart.LeftArm : roll < .85f ? BodyPart.RightArm : BodyPart.Torso;
            var point = victim.transform.position + Vector3.up * (part >= BodyPart.LeftLeg ? .5f : 1.1f) - to.normalized * .2f;
            Wound(victim, part, rules.biteDamage, ItemId.BoneKnife, point, to.normalized * 4); // slashes: it bleeds
        }

        static bool Walled(Vector3 from, PlayerMotor victim) =>
            Physics.Linecast(from + Vector3.up * .6f, victim.transform.position + Vector3.up * .6f, out var wall, 1, QueryTriggerInteraction.Ignore) && !wall.collider.GetComponentInParent<PlayerMotor>();

        void Wound(PlayerMotor victim, BodyPart part, float damage, ItemId like, Vector3 point, Vector3 impulse)
        {
            if (Bit != null) Bit(victim, part, damage, like, point, impulse);
            else Combat.Strike(victim.GetComponent<AnatomicalHealth>(), part, like, damage, point, false, impulse);
        }

        // the leg hurtbox the jaws go for: the one nearest, at mouth height (the shin, standing)
        static Vector3 Shin(PlayerMotor victim, Vector3 from, out BodyPart part)
        {
            part = BodyPart.LeftLeg; var best = victim.transform.position + Vector3.up * MouthHeight; float score = float.MaxValue;
            foreach (var box in victim.GetComponentsInChildren<BodyPartHitbox>())
            {
                if (box.part != BodyPart.LeftLeg && box.part != BodyPart.RightLeg) continue;
                var collider = box.GetComponent<Collider>(); if (!collider || !collider.enabled) continue;
                var p = collider.bounds.center; var flat = p - from; flat.y = 0;
                float s = Mathf.Abs(p.y - victim.transform.position.y - MouthHeight) * 3 + flat.magnitude;
                if (s < score) { score = s; best = p; part = box.part; }
            }
            return best;
        }

        // the leg bite: lunge until the mouth is on the leg, then hang on to it
        void Latch(Animal a, PlayerMotor person, float dt)
        {
            var brain = a.brain;
            if (!brain.Clenched) a.grip = null;
            var victim = brain.Lunging ? person : a.grip;
            a.PassThrough(brain.Activity == AnimalActivity.LegBite && (a.grip || person) ? (a.grip ? a.grip : person).GetComponent<CharacterController>() : null);
            if (!victim) return;
            var at = a.transform.position; var leg = Shin(victim, at, out _);
            var to = leg - at; to.y = 0;
            if (to.magnitude > a.species.behaviour.biteReach + .8f || Walled(at, victim)) { a.grip = null; return; } // torn free
            brain.Yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            var forward = a.grip ? Quaternion.Euler(0, a.heading, 0) * Vector3.forward : to.normalized;
            var next = Vector3.MoveTowards(at, leg - forward * MouthAhead, (a.grip ? 6 : 3.5f) * dt);
            next.y = session.environment.GroundHeight(next.x, next.z);
            if (Dry(next)) a.transform.position = next;
        }

        void Clench(Animal a, PlayerMotor victim)
        {
            var from = a.transform.position; var forward = Quaternion.Euler(0, a.heading, 0) * Vector3.forward;
            var leg = Shin(victim, from, out var part);
            var miss = from + forward * MouthAhead - leg; float rise = leg.y - from.y - MouthHeight; miss.y = 0;
            if (miss.magnitude > .35f || Mathf.Abs(rise) > .45f || Walled(from, victim)) return; // snapped on air
            a.grip = victim;
            // a fang wound on each side of the leg; teeth puncture like a spear point, which bleeds hardest
            var side = Vector3.Cross(Vector3.up, forward) * .07f; float damage = a.species.behaviour.legBiteDamage * .5f;
            Wound(victim, part, damage, ItemId.Spear, leg + side, -forward * 2);
            Wound(victim, part, damage, ItemId.Spear, leg - side, -forward * 2);
        }


        // upright on small animals; long bodies pitch with the ground under them
        void Face(Animal a)
        {
            float length = a.species.movement.slopeLength, pitch = 0;
            if (length > 0)
            {
                var at = a.transform.position; var half = Quaternion.Euler(0, a.heading, 0) * Vector3.forward * length * .5f;
                float rise = session.environment.GroundHeight(at.x + half.x, at.z + half.z) - session.environment.GroundHeight(at.x - half.x, at.z - half.z);
                pitch = Mathf.Clamp(-Mathf.Atan2(rise, length) * Mathf.Rad2Deg, -30, 30);
            }
            a.transform.rotation = Quaternion.Euler(pitch, a.heading, 0);
        }

        void Mirror(Animal a, float dt)
        {
            float k = 1 - Mathf.Exp(-18 * dt);
            a.transform.position = Vector3.Lerp(a.transform.position, a.netPosition, k);
            a.heading = Mathf.LerpAngle(a.heading, a.netYaw, k);
            Face(a);
            a.driver.Drive(a, a.motion, dt);
        }

        // ------------------------------------------------------------------ packs

        /// <summary>The middle of the living members of a's pack; false when it has fewer than two.</summary>
        bool PackCentre(Animal a, out Vector3 middle)
        {
            middle = Vector3.zero; int n = 0;
            foreach (var b in animals) if (b && !b.dead && b.pack == a.pack) { middle += b.transform.position; n++; }
            if (n > 0) middle /= n;
            return n > 1;
        }

        /// <summary>Pushes a packmate out of the way when they come within a body's width (horizontal, metres).</summary>
        Vector3 Separation(Animal a, Vector3 at)
        {
            var push = Vector3.zero;
            foreach (var b in animals)
            {
                if (b == a || !b || b.dead || b.pack != a.pack) continue;
                var d = at - b.transform.position; d.y = 0; float m = d.magnitude;
                if (m < 1.2f) push += (m > .01f ? d / m : Vector3.right) * (1.2f - m);
            }
            return push;
        }

        // An alarm conveys a location, never a reference to an unseen attacker.
        void Alarm(Animal victim)
        {
            if (victim.pack == 0) return;
            foreach (var b in animals)
            {
                if (b == victim || !b || b.dead || b.pack != victim.pack) continue;
                var where = victim.transform.position;
                if (Vector3.Distance(b.transform.position, where) > b.species.behaviour.callRange) continue;
                b.brain.Hurt(b.transform.position, where);
            }
        }

        /// <summary>Moves a whole pack to a fresh spot, as a lone animal would be moved.</summary>
        void Gather(Animal a, Vector3 spot)
        {
            foreach (var b in animals)
            {
                if (!b || b.dead || b.pack != a.pack) continue;
                var p = spot + new Vector3(Random.insideUnitCircle.x, 0, Random.insideUnitCircle.y) * 2;
                p.y = session.environment.GroundHeight(p.x, p.z);
                b.transform.position = b.home = Dry(p) ? p : spot; b.brain.ResetEncounter();
            }
        }

        // ------------------------------------------------------------------ blows

        /// <summary>The living animal without hurtboxes a swing from <paramref name="origin"/> would land on, or null.</summary>
        public Animal Target(Vector3 origin, Vector3 forward, float reach)
        {
            Animal best = null; float closest = float.MaxValue;
            foreach (var a in animals)
            {
                if (!a || a.dead || a.species.body.LocalHits) continue;
                var d = a.transform.position - origin;
                if (Mathf.Abs(d.y) > 1.5f) continue;
                d.y = 0; float m = d.magnitude;
                if (m > reach + .3f || m >= closest || (m > .5f && Vector3.Dot(d / m, forward) < .75f)) continue;
                best = a; closest = m;
            }
            return best;
        }

        /// <summary>The living animal without hurtboxes that an arrow flying from a to b passes through, or null.</summary>
        public Animal Struck(Vector3 from, Vector3 to)
        {
            var path = to - from;
            foreach (var a in animals)
            {
                if (!a || a.dead || a.species.body.LocalHits) continue;
                var centre = a.transform.position + Vector3.up * a.species.body.hitHeight; float radius = a.species.body.hitRadius;
                var nearest = from + path * Mathf.Clamp01(Vector3.Dot(centre - from, path) / Mathf.Max(1e-6f, path.sqrMagnitude));
                if ((centre - nearest).sqrMagnitude < radius * radius) return a;
            }
            return null;
        }

        public bool Within(int id, Vector3 from, float reach)
        {
            var a = Find(id);
            return a && Vector3.Distance(a.transform.position, from) <= reach;
        }

        /// <summary>A weapon or arrow met an animal's hurtbox.</summary>
        public float Strike(BodyPartHitbox box, ItemId weapon, float damage, Vector3 point, bool piercing, Vector3 impulse, bool thrown = false) =>
            Strike(new Blow { id = box.animal.id, hitbox = box.index, weapon = weapon, damage = damage, offset = point - box.animal.transform.position, piercing = piercing, impulse = impulse, thrown = thrown });

        /// <summary>A hit on an animal without hurtboxes.</summary>
        public float Strike(int id, ItemId weapon = ItemId.None, float damage = Combat.MaxDamage, Vector3 impulse = default, bool thrown = false) => Strike(new Blow { id = id, hitbox = -1, weapon = weapon, damage = damage, impulse = impulse, thrown = thrown });

        /// <summary>A blow landed: applies it here, or asks the host to.</summary>
        /// <returns>The health taken off the animal; -1 if nothing was applied here.</returns>
        public float Strike(Blow blow)
        {
            if (!authority) { Request?.Invoke(blow); return -1; }
            var a = Find(blow.id);
            if (!a || a.dead) return -1;
            var boxes = a.species.body.hitboxes;
            if (blow.hitbox >= boxes.Length) return -1;
            int region = blow.hitbox >= 0 ? boxes[blow.hitbox].region : a.anatomy.Find(AnimalRegionKind.Torso);
            var point = a.transform.position + Vector3.ClampMagnitude(blow.offset, 3);
            var impulse = Vector3.ClampMagnitude(blow.impulse, 25);
            float lost = a.anatomy.Damage(region, blow.damage, Combat.KindOf(blow.weapon, blow.piercing));
            if (!blow.wild && lost > 0) { a.hunted = true; a.hunter = blow.guest; } // whoever drew blood last gets the kill
            Alarm(a);
            if (a.anatomy.Dead) { Die(a, blow.hitbox, point, impulse); return lost; }
            a.Recoil(blow.hitbox, point, impulse);
            var hurtFrom = impulse.sqrMagnitude > .01f ? a.transform.position - impulse.normalized
                : a.transform.position - a.transform.forward;
            a.heldUntil = 0;
            a.brain.Condition = Condition(a);
            a.brain.Hurt(a.transform.position, hurtFrom);
            if (a.species.animation.hitClipDamage > 0 && lost >= a.species.animation.hitClipDamage) { a.driver.Hit(); a.brain.Stagger(); }
            return lost;
        }

        /// <summary>Kills outright on the machine that runs the animals (console, checks).</summary>
        public void Kill(int id)
        {
            var a = Find(id);
            if (!authority || !a || a.dead) return;
            a.anatomy.Kill(); Die(a, -1, default, default);
        }

        /// <summary>Host or alone: an animal some survivor hunted has died. Raised once.</summary>
        public event System.Action<Animal> Slain;

        void Die(Animal a, int hitbox, Vector3 point, Vector3 impulse)
        {
            a.dead = true; a.motion = new AnimalMotion { dead = true };
            if (authority && a.hunted) Slain?.Invoke(a);
            a.driver.Drive(a, a.motion, 1);   // the Death clip starts...
            if (a.species.body.ragdoll && a.species.body.hitboxes.Length > 0) a.CollapseAfter(a.species.body.ragdollAfter, hitbox, point, impulse); // ...and the ragdoll takes it on
            var loot = a.species.yield;
            // a body that can be carried off stays as it is; the rest are butchered where they lie
            if (a.species.carcass.Valid) { if (session.Food) session.Food.Corpse(a); }
            else if (loot.amount > 0)
                field.sources.Add(a.corpse = new ResourceField.Source
                {
                    id = CorpseIds + a.id, position = a.transform.position, radius = loot.radius, item = loot.item, remaining = loot.amount, yield = loot.amount,
                    gatherTime = loot.gatherTime, verb = "Butcher", label = a.species.displayName, visual = a.gameObject,
                });
            // ponytail: unbutchered bodies are only cleared by this cap, never by age
            if (!authority) return;
            var bodies = animals.FindAll(x => x && x.dead && x.species == a.species);
            if (bodies.Count > a.species.population.maximumBodies) Remove(bodies[0]);
        }

        // a carcass slides where momentum takes it; butchering follows
        void FollowCarcass(Animal a)
        {
            if (a.corpse == null || !a.Ragdolled || a.Settled) return;
            var p = a.Centre; p.y = session.environment.GroundHeight(p.x, p.z); a.corpse.position = p;
        }

        void Butchered(ResourceField.Source source, Vector3 from, Vector3 point)
        {
            if (source.id < CorpseIds || source.remaining > 0) return;
            var a = Find(source.id - CorpseIds); if (a) DropArrows(a); // still alive this frame: Destroy is deferred
        }

        void DropArrows(Animal a)
        {
            foreach (var arrow in a.GetComponentsInChildren<ArrowShot>())
            {
                arrow.transform.SetParent(null, true);
                var p = arrow.transform.position; p.y = session.environment.GroundHeight(p.x, p.z) + .06f; arrow.transform.position = p;
            }
        }

        public void Remove(Animal a)
        {
            if (!a) { animals.Remove(a); return; }
            DropArrows(a);
            field.sources.RemoveAll(s => s.id == CorpseIds + a.id);
            animals.Remove(a); a.gameObject.SetActive(false); Destroy(a.gameObject);
            if (session.Food) session.Food.Forget(a.id);
        }

        /// <summary>Lays a saved body back where it was. False if its species is gone.</summary>
        public bool RestoreCorpse(FoodRecord record)
        {
            var kind = Species(record.food.species); if (!kind) return false;
            var a = Find(record.animal) ?? Add(record.animal, kind, record.position, record.rotation.eulerAngles.y);
            nextId = Mathf.Max(nextId, record.animal + 1);
            a.dead = true; a.anatomy.Kill(); a.motion = new AnimalMotion { dead = true };
            if (!record.settled || !a.Restore(record.at, record.turns)) a.Collapse(-1, default, default);
            return true;
        }

        // ------------------------------------------------------------------ save

        /// <summary>Authority: every living animal, for the save file (bodies are saved as food).</summary>
        public List<AnimalRecord> Capture()
        {
            var list = new List<AnimalRecord>();
            foreach (var a in animals)
                if (a && !a.dead)
                    list.Add(new AnimalRecord { species = a.species.displayName, id = a.id, pack = a.pack, position = a.transform.position, home = a.home,
                        heading = a.heading, wool = a.wool, tint = a.woolTint, regions = a.anatomy.Save(), tile = a.tile });
            if (OnPlanet) CaptureSleeping(list);
            return list;
        }

        /// <summary>Planets: an animal that has come round the planet goes to its nearest copy, with its home and, if it is a carcass,
        /// its food record. Runs after the animals have heard of the origin's move.</summary>
        public void Recopy()
        {
            foreach (var a in animals)
            {
                if (!a || !World.Current.Recopy(a.transform.position, out var m)) continue;
                var was = a.transform.position; var home = a.home;
                a.transform.SetPositionAndRotation(m.to, m.Rotation(a.transform.rotation));
                a.OriginMoved(m.to - was);
                if (m.turned) { var fix = m.Point(home) - a.home; a.home += fix; a.brain?.OriginMoved(fix); a.heading = m.Yaw(a.heading); }
                var food = session && session.Food ? session.Food.CorpseOf(a.id) : null;
                if (food == null) continue;
                food.position = m.Point(food.position); food.rotation = m.Rotation(food.rotation);
                if (food.at != null) for (int i = 0; i < food.at.Length; i++) food.at[i] = m.Point(food.at[i]);
                if (food.turns != null) for (int i = 0; i < food.turns.Length; i++) food.turns[i] = m.Rotation(food.turns[i]);
            }
        }

        /// <summary>Puts saved living animals back, and counts them toward their species' population.</summary>
        void Restore(List<AnimalRecord> saved)
        {
            if (saved == null) return;
            foreach (var r in saved)
            {
                var kind = r != null ? Species(r.species) : null;
                if (!kind || Find(r.id) || float.IsNaN(r.position.sqrMagnitude + r.home.sqrMagnitude + r.heading + r.wool)) continue;
                nextId = Mathf.Max(nextId, r.id + 1); nextPack = Mathf.Max(nextPack, r.pack);
                if (OnPlanet) { Store(r); continue; }
                var a = Add(r.id, kind, r.position, r.heading);
                a.home = r.home; a.pack = r.pack; a.anatomy.Load(r.regions);
                if (kind.wool.Grows) { a.wool = Mathf.Clamp01(r.wool); a.woolTint = r.tint & 0xFFFFFF; a.ShowWool(); }
                nextId = Mathf.Max(nextId, r.id + 1); nextPack = Mathf.Max(nextPack, r.pack);
                if (!stock.TryGetValue(kind, out var s)) stock[kind] = s = new Stock();
                s.spawned++;
            }
        }

        // ------------------------------------------------------------------ shared world

        public void Write(BinaryWriter w) => Write(w, null);

        /// <summary>The animals <paramref name="shown"/> (by position; all when null), where every machine understands them (see World.Send).</summary>
        public void Write(BinaryWriter w, System.Func<Vector3, bool> shown)
        {
            int count = Mathf.Min(255, animals.Count(a => a && (shown == null || shown(a.transform.position)))); w.Write((byte)count);
            foreach (var a in animals)
            {
                if (!a || shown != null && !shown(a.transform.position) || count-- <= 0) continue;
                var p = World.Current.Send(a.transform.position, out bool turned); var m = a.motion;
                w.Write(a.id); w.Write(a.species.networkId); w.Write((byte)m.activity);
                w.Write((byte)((a.dead ? 1 : 0) | (m.run ? 2 : 0) | (m.downed ? 4 : 0)));
                w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(HalfTurn.Yaw(a.heading, turned)); w.Write(m.speed); w.Write((byte)Mathf.RoundToInt(m.injury * 100));
                // the fleece: growth (255 none) and colour
                w.Write((byte)(a.wool < 0 ? 255 : Mathf.RoundToInt(Mathf.Clamp01(a.wool) * 250))); w.Write((byte)(a.woolTint >> 16)); w.Write((byte)(a.woolTint >> 8)); w.Write((byte)a.woolTint);
            }
        }

        public void Read(BinaryReader reader)
        {
            if (!field) return;
            int count = reader.ReadByte();
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int id = reader.ReadInt32(); byte kind = reader.ReadByte(); var activity = (AnimalActivity)reader.ReadByte(); byte flags = reader.ReadByte();
                var p = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                float yaw = reader.ReadSingle(), speed = reader.ReadSingle(), injury = reader.ReadByte() / 100f;
                byte grown = reader.ReadByte(); int tint = reader.ReadByte() << 16 | reader.ReadByte() << 8 | reader.ReadByte();
                float check = p.sqrMagnitude + yaw + speed;
                var type = System.Array.Find(species, s => s.networkId == kind);
                if (!type || activity > AnimalActivity.LegBite || float.IsNaN(check) || float.IsInfinity(check)) continue;
                var known = Find(id); // beside its own copy, if this machine has one, so that it walks on smoothly
                p = known ? World.Current.Receive(p, known.transform.position, out bool turned) : World.Current.Receive(p, out turned); yaw = HalfTurn.Yaw(yaw, turned);
                seen.Add(id);
                var a = known ? known : Add(id, type, p, yaw);
                a.missing = 0;
                a.wool = grown == 255 ? -1 : grown / 250f; a.woolTint = tint; a.ShowWool();
                if (a.dead) continue;
                a.netPosition = p; a.netYaw = yaw;
                a.motion = new AnimalMotion { activity = activity, run = (flags & 2) != 0, downed = (flags & 4) != 0, speed = Mathf.Clamp(speed, 0, 20), injury = Mathf.Clamp(injury, 0, 2) };
                if ((flags & 1) != 0) { if (!a.Ragdolled) a.transform.position = p; Die(a, -1, default, default); }
                else a.driver.Drive(a, a.motion, Time.deltaTime);
            }
            // a couple of seconds' grace, so a state that overtakes the reward for the last cut of meat cannot swallow it
            for (int i = animals.Count - 1; i >= 0; i--)
            {
                var a = animals[i];
                if (!a || seen.Contains(a.id)) continue;
                if (a.missing <= 0) a.missing = Time.time;
                else if (Time.time - a.missing > 2) Remove(a);
            }
        }

        /// <summary>Where fresh water is: the covered points of the world's river and lake meshes.</summary>
        sealed class WaterMap
        {
            const float Cell = 20;
            readonly Dictionary<Vector2Int, List<Vector3>> cells = new Dictionary<Vector2Int, List<Vector3>>();
            static Vector2Int Key(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));

            public WaterMap(CampsiteEnvironment ground)
            {
                if (!ground) return;
                foreach (var filter in FindObjectsOfType<MeshFilter>())
                {
                    if ((filter.name != "Rivers" && filter.name != "Lakes" && filter.name != "Grassland Streams" && filter.name != "Grassland Ponds") || !filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                    foreach (var vertex in filter.sharedMesh.vertices)
                    {
                        var p = filter.transform.TransformPoint(vertex);
                        if (ground.GroundHeight(p.x, p.z) > p.y - .03f) continue; // under the bank
                        var key = Key(p); if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<Vector3>();
                        list.Add(p);
                    }
                }
            }

            public Vector3? Nearest(Vector3 from, float range)
            {
                Vector3? best = null; float closest = range * range; var centre = Key(from); int span = Mathf.CeilToInt(range / Cell);
                for (int x = -span; x <= span; x++)
                    for (int y = -span; y <= span; y++)
                    {
                        if (!cells.TryGetValue(centre + new Vector2Int(x, y), out var list)) continue;
                        foreach (var p in list)
                        {
                            float dx = p.x - from.x, dz = p.z - from.z, d = dx * dx + dz * dz;
                            if (d < closest) { closest = d; best = p; }
                        }
                    }
                return best;
            }
        }
    }
}

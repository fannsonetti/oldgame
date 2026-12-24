using System;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>What a health pool is. Head and Torso decide wounds; Mobility and Limb decide how well the animal moves.</summary>
    public enum AnimalRegionKind { Body, Head, Neck, Torso, Mobility, Limb }

    /// <summary>
    /// One species. Anatomy, hitboxes, movement, animation and behaviour are separate blocks, so any mix is allowed:
    /// the "tiers" are only presets (one pool and a death clip; pools, hitboxes and a ragdoll; ...).
    /// Assets live in Resources/Wildlife; every one found there is populated by <see cref="AnimalField"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Primal/Animal Species")]
    public sealed class AnimalSpecies : ScriptableObject
    {
        public string displayName = "Animal";
        [Tooltip("Saved in network messages: unique per species.")]
        public byte networkId;
        public GameObject prefab;
        public PopulationConfig population = new PopulationConfig();
        public AnatomyConfig anatomy = new AnatomyConfig();
        public BodyConfig body = new BodyConfig();
        public MovementConfig movement = new MovementConfig();
        public AnimationConfig animation = new AnimationConfig();
        public BehaviourConfig behaviour = new BehaviourConfig();
        public YieldConfig yield = new YieldConfig();
        public WoolConfig wool = new WoolConfig();
        public VoiceConfig voice = new VoiceConfig();
        [Tooltip("What the dead animal becomes: carried, skinned, butchered and cooked. Empty: butchered on the spot for its yield.")]
        public Gameplay.CarcassConfig carcass = new Gameplay.CarcassConfig();
        /// <summary>Tier I: one health pool and no wounds. Its carcass is butchered by cutting anywhere, in a few big pieces.</summary>
        public bool SmallGame => !anatomy.wounds && anatomy.regions.Length <= 1;

        [Serializable] public class PopulationConfig
        {
            [Min(0)] public int count = 4, maximumBodies = 5;
            [Min(1)] public float respawnSeconds = 120;
            [Tooltip("Metres from a person at which one appears.")]
            public float spawnMin = 10, spawnMax = 45;
            [Tooltip("Wandering stays this close to where it appeared; one left this far behind by everybody moves up.")]
            public float territory = 40, leftBehind = 150;
            [Tooltip("Appear in groups of packMin to packMax (clamped to the count still due). 1: always alone.")]
            [Min(1)] public int packMin = 1, packMax = 1;
            [Tooltip("Share of appearances that are a lone animal even when packs are on.")]
            [Range(0, 1)] public float loneChance = .2f;
            [Tooltip("Packmates roaming further than this from the pack's middle head back to it.")]
            [Min(1)] public float packSpacing = 8;
            [Tooltip("How readily a group appears in a biome with no rule below: the share of spots kept (0..1).")]
            [Range(0, 1)] public float spawnWeight = 1;
            [Tooltip("Per-biome rules, by the biome's name (Biomes.All). Biomes not listed use the fields above.")]
            public BiomeRule[] biomes = Array.Empty<BiomeRule>();
            [Tooltip("A group of two or more may be led by one of this species (a ram among ewes), in the same pack.")]
            public AnimalSpecies herdLeader;
            [Range(0, 1)] public float leaderChance;
            [Tooltip("Appear anywhere on the developed regions, out of sight of people, rather than around a person.")]
            public bool spread;

            public BiomeRule ForBiome(string biome)
            {
                foreach (var rule in biomes) if (rule.biome == biome) return rule;
                return new BiomeRule { biome = biome, weight = spawnWeight, packMin = packMin, packMax = packMax, loneChance = loneChance };
            }
        }

        [Serializable] public class BiomeRule
        {
            public string biome;
            [Tooltip("Share of spots in this biome that are kept (0..1): rarity.")]
            [Range(0, 1)] public float weight = 1;
            [Min(1)] public int packMin = 1, packMax = 1;
            [Range(0, 1)] public float loneChance;
        }

        [Serializable] public class Region
        {
            public string name = "Body";
            public AnimalRegionKind kind;
            [Min(1)] public float health = 100;
            [Tooltip("Incoming damage is divided by this.")]
            [Min(.1f)] public float resistance = 1;
            [Tooltip("Death when this pool is empty.")]
            public bool vital = true;
            [Tooltip("A single blunt blow of at least this much (after resistance) breaks a bone here. 0: never.")]
            [Min(0)] public float fractureDamage;
        }

        [Serializable] public class AnatomyConfig
        {
            public Region[] regions = { new Region() };
            [Tooltip("Incoming damage multipliers by kind of blow.")]
            [Min(0)] public float blunt = 1, cut = 1, pierce = 1;
            [Header("Wounds (same strengths as the player's)")]
            public bool wounds;
            [Min(0)] public float bleedDrain = .6f;
            [Range(0, 1)] public float stabBleed = .5f, cutBleed = .35f;
            [Tooltip("Share of a full bleed that closes by itself each second: animals have no bandages.")]
            [Min(0)] public float clotRate = .004f;
            [Header("Mobility")]
            [Tooltip("Mobility capacity left once a leg bone is broken.")]
            [Range(0, 1)] public float fracturedMobility = .35f;
            [Tooltip("Mobility lost to a completely bruised leg; fades with the bruise.")]
            [Range(0, 1)] public float bruisedMobilityLoss = .3f;
            [Tooltip("With individual limbs: fewer working ones than this and it cannot stand.")]
            [Min(0)] public int minimumSupportingLimbs = 3;
            [Header("Recovery")]
            [Min(0)] public float restTime = 20, recoveryRate = .2f;
        }

        [Serializable] public class Hitbox
        {
            [Tooltip("Bone the hitbox rides, and the bone it reaches to.")]
            public string bone, to;
            [Min(.01f)] public float radius = .1f;
            [Tooltip("Index into the anatomy's regions.")]
            public int region;
            [Tooltip("Stretches the hitbox along that line, for tips with no bone of their own.")]
            [Min(.1f)] public float reach = 1;
            [Header("Ragdoll")]
            [Min(.1f)] public float mass = 3;
            public float twist = 20, swing = 35;
            [Tooltip("A hinge: how far a leg's lower end may fold back (negative) and forward (positive), or a neck hang down and tip back, from how it stands, in degrees. Swing is then sideways only. 0, 0: not a hinge.")]
            public Vector2 bend;
            [Tooltip("The bone whose part it hangs from. Empty: the nearest one above it in the skeleton.")]
            public string on;
        }

        [Serializable] public class BodyConfig
        {
            [Tooltip("The body's parts: hurtboxes (see localHits) and the ragdoll. Empty: no localised hits and no ragdoll.")]
            public Hitbox[] hitboxes = Array.Empty<Hitbox>();
            [Tooltip("The hitboxes are hurtboxes: blows and arrows must meet one. Off: they only make the ragdoll, and hits only need to come close (small animals).")]
            public bool localHits = true;
            [Tooltip("Proximity hits (no local hits): how near an arrow must pass, and how high the middle of the body is.")]
            public float hitRadius = .25f, hitHeight = .15f;
            [Tooltip("Go limp on death and settle on the ground as a ragdoll. Needs hitboxes.")]
            public bool ragdoll;
            [Tooltip("Seconds of the Death clip that play before the ragdoll takes over, carrying the clip's motion on. 0: at once.")]
            [Min(0)] public float ragdollAfter;
            [Tooltip("The limp body's parts rest on each other: for a body that lies over itself (a snake).")]
            public bool selfCollision;
            [Tooltip("The limp body is solid out to its skin (horns, hooves, feathers, tail), not just its hitboxes.")]
            public bool solidSkin;
            public bool LocalHits => localHits && hitboxes.Length > 0;
            [Tooltip("Degrees a struck bone may jolt.")]
            public float recoil = 14;
        }

        [Serializable] public class MovementConfig
        {
            public float walkSpeed = .7f, runSpeed = 4.2f, crawlSpeed = .15f, turnSpeed = 540;
            [Header("Injury stages (mobility 0..1)")]
            [Range(0, 1)] public float injuredBelow = .75f, canRunAbove = .4f, crippledBelow = .15f;
            [Tooltip("Share of full speed left as mobility approaches zero.")]
            [Range(0, 1)] public float injuredSpeedFloor = .3f;
            [Header("Obstacles")]
            public float castHeight = .35f, castRadius = .12f, castDistance = .6f;
            [Tooltip("Metres between the front and rear ground samples that pitch a long body to the slope. 0: stay level.")]
            public float slopeLength;
            [Tooltip("Travel where the body points, turning in arcs, instead of heading off at once.")]
            public bool arcTurns;
        }

        [Serializable] public class AnimationConfig
        {
            [Tooltip("Ground speeds the walk and run clips were authored for.")]
            public float walkClipSpeed = .7f, runClipSpeed = 4.2f;
            [Tooltip("Ground speeds of the injured and crawling clips. 0: the species has none, so the previous gait's speed.")]
            public float injuredWalkClipSpeed, injuredRunClipSpeed, crawlClipSpeed;
            /// <summary>Ground speed the blended gait covers at playback 1; injury is 0 healthy, 1 injured, 2 crawling.</summary>
            public float GroundSpeed(bool run, float injury)
            {
                float healthy = run ? runClipSpeed : walkClipSpeed, hurt = run ? injuredRunClipSpeed : injuredWalkClipSpeed;
                if (hurt <= 0) hurt = healthy;
                return injury <= 1 ? Mathf.Lerp(healthy, hurt, injury) : Mathf.Lerp(hurt, crawlClipSpeed > 0 ? crawlClipSpeed : hurt, injury - 1);
            }
            [Tooltip("Damage from one blow that plays the Hit clip. 0: never.")]
            public float hitClipDamage;
        }

        [Serializable] public class Pastime
        {
            [Min(0)] public float weight, minimum = 1.5f, maximum = 5;
            public Pastime() { }
            public Pastime(float weight, float minimum = 1.5f, float maximum = 5) { this.weight = weight; this.minimum = minimum; this.maximum = maximum; }
        }

        public enum Temperament { Docile, Skittish, Curious, Defensive, Territorial, Opportunistic, Aggressive, Ambush }

        [Serializable] public class BehaviourConfig
        {
            public Temperament temperament;
            [Tooltip("Optional host behaviour for species with custom activities or attacks.")]
            public AnimalBehaviour behaviourOverride;
            [Tooltip("Hunts living game flagged as prey. Independent of hostility to people.")]
            public bool huntsWildlife;
            [Header("Perception (metres and degrees)")]
            public float sight = 22, hearing = 12, predatorRange = 12, rushRange = 4;
            [Range(0, 360)] public float viewAngle = 215;
            [Header("Encounter limits (seconds unless marked)")]
            [Min(0)] public float stalkSeconds = 1.4f, memorySeconds = 5, pursuitSeconds = 16, endurance = 10, recovery = 9;
            [Min(0)] public float aggressionDecay = .17f;
            [Range(0, 1)] public float retreatHealth = .28f;
            [Tooltip("Metres from the start of the encounter, flank width and pack call range.")]
            public float leash = 48, flank = 4, callRange = 18;
            [Header("Ordinary activities")]
            public Pastime idle = new Pastime(1), wander = new Pastime(1), rest = new Pastime(0), eat = new Pastime(1), drink = new Pastime(0);
            [Tooltip("Degrees a new wander may turn.")]
            public float wanderTurn = 100;
            [Tooltip("How far it will walk to water.")]
            public float drinkSearch = 40;
            [Header("Skittish flight distances")]
            public float crouching = 2.2f;
            public float still = 3.5f, walking = 6, sprinting = 10;
            [Tooltip("Watches warily out to this multiple of the flee distance. 1 or less: never.")]
            public float alertRange;
            [Tooltip("Flee nearby predators even when a human is closer.")]
            public bool fleesPredators;
            [Tooltip("Hunting animals chase and bite it as they would a person.")]
            public bool hunted;
            [Header("Hostility")]
            [Tooltip("Hostility range in metres. Zero disables hunting.")]
            [Min(0)] public float aggroRadius;
            [Tooltip("A chase ends once they are this far off.")]
            public float giveUpRadius = 28;
            [Tooltip("Metres from the animal's middle at which it stops to bite.")]
            public float biteReach = 1.7f;
            public float biteDamage = 10, biteCooldown = 2;
            [Tooltip("Share of attacks that clamp onto a leg instead (needs a LegBite clip).")]
            [Range(0, 1)] public float legBiteChance;
            public float legBiteDamage = 14;
            [Header("Fleeing")]
            public float fleeMinimum = 2;
            public float fleeMaximum = 3.5f, fleeScatter = 35;
        }

        /// <summary>A fleece that grows back after shearing. The coat shown follows the growth (see <see cref="AnimalCoat"/>).</summary>
        [Serializable] public class WoolConfig
        {
            public bool grows;
            [Tooltip("Wool items a full fleece gives, shorn or cut from the hide.")]
            [Min(0)] public int fullYield = 4;
            [Tooltip("Game days from shorn to a full fleece.")]
            [Min(.1f)] public float regrowDays = 3;
            [Tooltip("Growth (0..1) below which it cannot be shorn.")]
            [Range(0, 1)] public float minimumShear = .35f;
            [Tooltip("Seconds of shearing with bare skill and good arms.")]
            [Min(.5f)] public float shearSeconds = 6;
            [Tooltip("Growth of a newly appeared animal, at random between these.")]
            [Range(0, 1)] public float spawnMin = .55f, spawnMax = 1;
            [Tooltip("Natural fleece colours; white (no tint) is the texture's own. Listed more than once to be more common.")]
            public Color[] colours = { Color.white };
            public bool Grows => grows && fullYield > 0;
        }

        [Serializable] public class VoiceConfig
        {
            [Tooltip("Calls made now and then while calm, at random.")]
            public AudioClip[] calls = Array.Empty<AudioClip>();
            [Tooltip("Cried out on taking fright or being hurt.")]
            public AudioClip alarm;
            [Tooltip("Seconds between calls, at random between these.")]
            public float callMin = 10, callMax = 30;
            [Range(0, 1)] public float volume = .7f;
            public float pitchMin = .94f, pitchMax = 1.06f, maxDistance = 30;
        }

        [Serializable] public class YieldConfig
        {
            public ItemId item = ItemId.RawMeat;
            [Min(0)] public int amount = 2;
            public float gatherTime = .9f, radius = .3f;
        }
    }
}

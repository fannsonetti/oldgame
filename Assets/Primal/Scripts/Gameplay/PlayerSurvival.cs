using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Hunger and thirst: drain at the world's difficulty rate, sap stamina when low, hurt when empty.</summary>
    [RequireComponent(typeof(AnatomicalHealth), typeof(PlayerStamina))]
    public sealed class PlayerSurvival : MonoBehaviour
    {
        public const float Low = .2f, BerryFood = .09f, BerryWater = .07f;
        [Range(0, 1)] public float hunger = 1, thirst = 1;
        /// <summary>Breath left, 0..1. It lasts <see cref="BreathSeconds"/> under water, half as long swimming hard, and comes back in a few breaths.</summary>
        [System.NonSerialized] public float air = 1;
        public const float BreathSeconds = 45, BreathBack = 4;
        /// <summary>Harm a second to every part once the breath is gone.</summary>
        public const float DrownDamage = 8;
        /// <summary>The mouth is under water.</summary>
        public bool Submerged { get; private set; }
        PlayerMotor motor;
        void Breathe(float dt)
        {
            if (!motor) motor = GetComponent<PlayerMotor>();
            Submerged = motor && World.Current.DepthAt(motor.transform.position + Vector3.up * motor.MouthHeight) > 0;
            if (health.creative) { air = 1; return; }
            air = Mathf.Clamp01(air + (Submerged ? -dt / BreathSeconds * (motor.Sprinting ? 2 : 1) : dt / BreathBack));
            if (air <= 0) health.ApplySystemicDamage(DrownDamage * dt);
        }
        /// <summary>Seconds of illness left from bad meat.</summary>
        public float sickness;
        public const float MaxSickness = 180;
        public bool Sick => sickness > 0;
        Difficulty rules = Difficulty.Of(1);
        AnatomicalHealth health; PlayerStamina stamina;
        PlayerRest rest; PlayerTemperature climate;

        void Awake() { health = GetComponent<AnatomicalHealth>(); stamina = GetComponent<PlayerStamina>(); rest = GetComponent<PlayerRest>(); climate = GetComponent<PlayerTemperature>(); }
        void Update() => Simulate(Time.deltaTime);

        /// <summary>Call once, after spawn.</summary>
        public void Apply(Difficulty difficulty)
        {
            Awake();
            rules = difficulty;
            health.damageScale = rules.damage; health.minorRecoveryRate *= rules.healing; health.healingScale = rules.healing;
        }

        /// <summary>Water at <paramref name="p"/>: its surface height and how clean it is, 1 running river .. .3 still pond (sea .85).</summary>
        public static bool WaterAt(Vector3 p, out float level, out float quality)
        {
            bool wet = World.Current.SurfaceAt(p, out level, out bool fresh, out float speed); quality = fresh ? Mathf.Lerp(.3f, 1, speed / .1f) : .85f; // salt water rinses well enough
            return wet && level > p.y;
        }

        /// <summary>Fresh (not sea) water the feet stand in, with its cleanliness 0.3 still .. 1 running.</summary>
        public static bool FreshWaterAt(Vector3 p, out float quality)
        {
            quality = 0;
            if (!World.Current.SurfaceAt(p, out float level, out bool fresh, out float speed) || !fresh || level <= p.y) return false;
            quality = Mathf.Lerp(.3f, 1, speed / .1f); return true;
        }

        /// <summary>One sip: a fifth of the thirst bar. Dirty water can make you ill (ponytail: flat 40 s, no dose scaling).</summary>
        public const float SipAmount = .2f;
        public bool CanDrink => !health.IsIncapacitated && thirst <= .995f;
        public bool Drink(float quality)
        {
            if (!CanDrink) return false;
            thirst = Mathf.Min(1, thirst + SipAmount);
            if (Roll() < (1 - quality) * .5f) sickness = Mathf.Min(MaxSickness, Mathf.Max(sickness, 40));
            return true;
        }

        /// <summary>Washes bare wounds on whatever parts are under water: running water cleans them in a few seconds, still water leaves them dirty.</summary>
        void Rinse(float dt)
        {
            if (hitboxes == null || hitboxes.Length == 0) hitboxes = GetComponentsInChildren<BodyPartHitbox>();
            if (!WaterAt(transform.position, out _, out _)) return; // feet dry: nothing is in the water
            submerged = 0;
            foreach (var box in hitboxes)
            {
                if (!box || box.owner != health || (submerged & 1 << (int)box.part) != 0 || !box.TryGetComponent(out Collider c)) continue;
                var centre = c.bounds.center;
                if (WaterAt(centre, out _, out float quality)) { submerged |= 1 << (int)box.part; health.Wash(box.part, quality, WashRate * dt); }
            }
        }
        BodyPartHitbox[] hitboxes; int submerged;
        /// <summary>Contamination running water carries off a submerged wound per second.</summary>
        public const float WashRate = .25f;

        public void Simulate(float dt)
        {
            if (!health.hasStateAuthority || health.IsDead || float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0) return;
            Breathe(dt); if (health.IsDead) return;
            if (health.creative) { hunger = thirst = 1; sickness = 0; return; }
            // an upset stomach wastes food and water, slows recovery of breath and hurts a little
            float purge = Sick ? 3 : 1;
            // cold burns food, heat burns water and both slow the breath (PlayerTemperature)
            float burnFood = climate ? climate.HungerScale : 1, burnWater = climate ? climate.ThirstScale : 1;
            float fever = health.Fever, infected = health.WorstInfection;
            hunger = Mathf.Max(0, hunger - dt * purge * burnFood / (rules.hungerMinutes * 60));
            thirst = Mathf.Max(0, thirst - dt * purge * burnWater * (1 + fever) / (rules.thirstMinutes * 60)); // a fever sweats water away
            // Hunger, thirst, illness and stamina stay on player time, including while asleep.
            float rested = rest ? Mathf.Lerp(1, 1.25f, rest.Restedness) : 1;
            stamina.regenScale = rules.staminaRegen * rested * (Mathf.Min(hunger, thirst) < Low ? .5f : 1) * (Sick ? .45f : 1) * (climate ? climate.StaminaScale : 1)
                * (1 - .5f * infected); // infection tires the body
            // the body mends on food, water, warmth and sleep; a fever takes from all of it
            health.recovery = Mathf.Lerp(.2f, 1, hunger / .5f) * Mathf.Lerp(.2f, 1, thirst / .5f) * (climate ? 1 - .6f * climate.Strain : 1)
                * (rest && rest.Sleeping ? 2 : rest ? Mathf.Lerp(.8f, 1.1f, rest.Restedness) : 1) * (1 - .5f * fever) * (Sick ? .6f : 1);
            Rinse(dt);
            // an infection left to run brings a fever that wears the whole body down (never on Abundance)
            if (fever > 0 && rules.starveDamage > 0) health.ApplySystemicDamage(rules.starveDamage * .3f * fever * dt);
            if (Sick) { sickness = Mathf.Max(0, sickness - dt); if (rules.starveDamage > 0) health.ApplySystemicDamage(.04f * dt); }
            float empty = (hunger <= 0 ? 1 : 0) + (thirst <= 0 ? 1 : 0);
            if (empty > 0 && rules.starveDamage > 0) health.ApplySystemicDamage(rules.starveDamage * empty * dt);
            // extreme cold or heat that has worn the body down harms it like hunger does, and never on Abundance
            if (climate && climate.exposure > 0 && climate.Beyond > 0 && rules.starveDamage > 0) health.ApplySystemicDamage(rules.starveDamage * .6f * climate.exposure * dt);
        }

        /// <summary>White berries are not food: they are kept for medicinal extracts.</summary>
        static bool Fruit(ItemId id) => id == ItemId.Berries || id == ItemId.BerriesBlue || id == ItemId.BerriesBlack;
        public const float BlueFood = .14f, BlueWater = .08f, BlackFood = .07f, BlackWater = .06f;
        /// <summary>Poison in one black berry: four in quick succession drop their eater.</summary>
        public const float BlackToxin = .25f;

        /// <summary>Food and water in one piece of a crop; false for anything that is not a vegetable.</summary>
        static bool Vegetable(ItemId id, out float food, out float water)
        {
            (food, water) = id switch
            {
                ItemId.Wheat => (.05f, 0f), ItemId.Carrot => (.13f, .06f), ItemId.Onion => (.10f, .06f),
                ItemId.Potato => (.15f, .02f), ItemId.PoisonousPotato => (.08f, .02f), _ => (0f, 0f)
            };
            return food > 0;
        }
        /// <summary>A poisonous potato: toxin enough to set the head swimming (two at once drop the eater), and seconds of sickness.</summary>
        public const float PotatoToxin = .45f, PotatoSickness = 120;

        public static bool Edible(ItemStack stack) => !stack.Empty && (Fruit(stack.item) || Vegetable(stack.item, out _, out _) || ForageArt.IsMushroom(stack.item)
            || (stack.item == ItemId.RawMeat || stack.item == ItemId.Carcass || stack.item == ItemId.DriedMeat)
                && FoodData.Has(stack.food) && stack.food.Edible);

        /// <summary>The chance a bite of this makes its eater ill: the rawer the middle, the likelier.</summary>
        public static float IllnessRisk(FoodData food) => Mathf.Clamp01((food.Undercooked - .1f) / .9f) * .75f;

        /// <summary>Overridable by checks: 0..1, below the risk means ill.</summary>
        public System.Func<float> Roll = () => Random.value;

        /// <summary>Raised after a firsthand dose, for future research consumers.</summary>
        public event System.Action<MushroomStrain> MushroomConsumed;
        public MushroomExposure MushroomDoses { get; } = new MushroomExposure();

        void ApplyMushroomDose(MushroomDose dose, string strain = null)
        {
            MushroomDoses.Record(dose, Time.timeAsDouble, strain);
            if (dose.property == MushroomProperty.Nourishing) hunger = Mathf.Min(1, hunger + dose.potency);
        }

        public bool CanEat(Inventory inventory, int slot)
        {
            var stack = inventory.slots[slot];
            return !health.IsIncapacitated && !inventory.Reserved(slot) && Edible(stack)
                && (stack.mushroom != null || hunger <= .995f || Fruit(stack.item) && thirst <= .995f);
        }

        /// <summary>
        /// Eats one berry, a mouthful of a cut, or a whole small animal. False if it is not food or nothing it gives is
        /// missing. Meat gives less when burnt or dried out, and raw meat can make you ill.
        /// </summary>
        public bool Eat(Inventory inventory, int slot)
        {
            if (!CanEat(inventory, slot)) return false;
            var stack = inventory.slots[slot];
            if (ForageArt.IsMushroom(stack.item))
            {
                if (!inventory.Take(slot)) return false;
                var strain = stack.mushroom;
                if (strain == null) hunger = Mathf.Min(1, hunger + .08f); // food from older saves
                else
                {
                    foreach (var dose in strain.Doses) ApplyMushroomDose(dose, strain.id);
                    MushroomConsumed?.Invoke(strain);
                }
                return true;
            }
            if (Fruit(stack.item))
            {
                if (!inventory.Take(slot)) return false;
                bool blue = stack.item == ItemId.BerriesBlue, black = stack.item == ItemId.BerriesBlack;
                hunger = Mathf.Min(1, hunger + (blue ? BlueFood : black ? BlackFood : BerryFood));
                thirst = Mathf.Min(1, thirst + (blue ? BlueWater : black ? BlackWater : BerryWater));
                if (black) health.Poison(BlackToxin);
                return true;
            }
            if (Vegetable(stack.item, out float fills, out float quenches))
            {
                if (!inventory.Take(slot)) return false;
                hunger = Mathf.Min(1, hunger + fills); thirst = Mathf.Min(1, thirst + quenches);
                if (stack.item == ItemId.PoisonousPotato) { health.Poison(PotatoToxin); sickness = Mathf.Min(MaxSickness, Mathf.Max(sickness, PotatoSickness)); }
                return true;
            }
            var food = stack.food; var c = food.Config;
            float total = food.TotalMeat, bite = food.Whole ? total : Mathf.Min(FoodData.Bite, total);
            bool dried = stack.item == ItemId.DriedMeat;
            hunger = Mathf.Min(1, hunger + bite * c.nutrition * (1 + food.Fat) * (dried ? .8f : food.Quality));
            float risk = dried ? 0 : IllnessRisk(food) * Mathf.Clamp(bite / FoodData.Bite, .5f, 1);
            if (risk > 0 && Roll() < risk) sickness = Mathf.Min(MaxSickness, Mathf.Max(sickness, 45 + 90 * food.Undercooked));
            if (total - bite < .02f)
            {
                bool whole = food.Whole; inventory.Take(slot);
                if (whole) inventory.Add(ItemId.Bone, 2);
            }
            else { food.fraction *= 1 - bite / total; inventory.Touch(); }
            return true;
        }
    }
}

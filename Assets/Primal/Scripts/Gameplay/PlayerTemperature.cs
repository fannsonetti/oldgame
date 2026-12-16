using System.Collections.Generic;

using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// What one worn piece does against the weather. Each material wins somewhere: hide keeps out wind and rain but chills
    /// once soaked, wool stays warm wet but lets the wind through, woven fibre shades and breathes but holds no heat, and
    /// steel turns blows but bakes in the sun.
    /// </summary>
    public readonly struct ClothingClimate
    {
        /// <summary>Degrees C of warmth while dry.</summary>
        public readonly float warmth;
        /// <summary>Shares of the body's wind chill, rain and sun heat this piece keeps off (a whole outfit sums to under 1).</summary>
        public readonly float wind, shed, shade;
        /// <summary>Share of the warmth kept once soaked.</summary>
        public readonly float damp;
        /// <summary>Degrees C a full sun adds through it (metal heats).</summary>
        public readonly float sun;
        public ClothingClimate(float warmth, float wind, float shed, float damp, float shade, float sun = 0)
        { this.warmth = warmth; this.wind = wind; this.shed = shed; this.damp = damp; this.shade = shade; this.sun = sun; }

        public static ClothingClimate Of(ItemId item)
        {
            switch (item)
            {
                //                                               warmth wind  shed  damp  shade sun
                case ItemId.Loincloth: return new ClothingClimate(.5f, .05f, .05f, .4f, .05f);
                case ItemId.HideDress: return new ClothingClimate(3, .3f, .3f, .4f, .3f);
                case ItemId.Headband: return new ClothingClimate(.3f, 0, 0, .3f, .15f);
                case ItemId.HideVest: return new ClothingClimate(3.5f, .35f, .35f, .4f, .35f);
                case ItemId.HandWraps: return new ClothingClimate(.4f, .03f, 0, .3f, .03f);
                case ItemId.Leggings: return new ClothingClimate(3, .3f, .25f, .4f, .25f);
                case ItemId.HideBoots: return new ClothingClimate(1.5f, .12f, .1f, .4f, .05f);
                case ItemId.WoolTunic: return new ClothingClimate(6, .12f, .1f, .75f, .35f);
                case ItemId.HeavyAssaultHelmet: return new ClothingClimate(1, .1f, .1f, .5f, .1f, 1);
                case ItemId.HeavyAssaultChestplate: return new ClothingClimate(3.5f, .43f, .43f, .5f, .43f, 3);
                case ItemId.HeavyAssaultGauntlets: return new ClothingClimate(.5f, .04f, .03f, .5f, .03f, .3f);
                case ItemId.HeavyAssaultLeggings: return new ClothingClimate(2.5f, .3f, .25f, .5f, .25f, 1.5f);
                case ItemId.HeavyAssaultBoots: return new ClothingClimate(1.5f, .12f, .1f, .5f, .05f, .3f);
                default: return AgeIClothing.TryGet(item, out var piece) ? piece.climate : default;
            }
        }

        /// <summary>Everything in the equipment slots together; <paramref name="wet"/> 0..1 takes warmth away piece by piece.</summary>
        public static ClothingClimate Worn(Inventory worn, float wet = 0)
        {
            float warmth = 0, wind = 0, shed = 0, shade = 0, sun = 0;
            if (worn)
                for (int slot = Inventory.Carry; slot < Inventory.Size; slot++)
                {
                    if (worn.slots[slot].Empty) continue;
                    var c = Of(worn.slots[slot].item);
                    warmth += c.warmth * Mathf.Lerp(1, c.damp, wet); wind += c.wind; shed += c.shed; shade += c.shade; sun += c.sun;
                }
            return new ClothingClimate(warmth, Mathf.Clamp01(wind), Mathf.Clamp01(shed), 1, Mathf.Clamp01(shade), sun);
        }
    }

    /// <summary>
    /// The survivor's own climate: the air where they stand (WeatherSystem: biome, height, hour and weather), sun, wind, rain
    /// and water on the skin, the clothes worn, campfires and cover overhead, eased into one felt temperature. Runs on the
    /// survivor's own machine, from the weather and campfires everyone shares; wetness and exposure are saved with the survivor.
    /// PlayerSurvival turns the result into hunger, thirst, stamina and, at the extremes, harm.
    /// </summary>
    public sealed class PlayerTemperature : MonoBehaviour
    {
        /// <summary>Felt degrees C a survivor is comfortable in; the starting grassland stays inside it on most days and nights.</summary>
        public const float ComfortLow = 10, ComfortHigh = 27;
        /// <summary>Degrees outside the comfort band where the body starts to suffer harm, not just strain.</summary>
        public const float Extreme = 15;
        const float SampleEvery = .5f, Ease = 20;

        /// <summary>0 dry .. 1 soaked through.</summary>
        [Range(0, 1)] public float wetness;
        /// <summary>0..1: how far extreme cold or heat has worn the body down. Harm grows with it; it ebbs once the body is comfortable.</summary>
        [Range(0, 1)] public float exposure;

        /// <summary>The felt temperature, degrees C, eased.</summary>
        public float Felt { get; private set; } = 18;
        /// <summary>Air temperature where the survivor stands, degrees C.</summary>
        public float Air { get; private set; } = 18;
        /// <summary>Degrees C below (negative) or above (positive) the comfort band; 0 inside it.</summary>
        public float Stress => Felt < ComfortLow ? Felt - ComfortLow : Felt > ComfortHigh ? Felt - ComfortHigh : 0;
        /// <summary>0 comfortable .. 1 at the edge of harm.</summary>
        public float Strain => Mathf.Clamp01(Mathf.Abs(Stress) / Extreme);
        public bool Cold => Stress < 0;
        public float Warmth { get; private set; }
        public float FireWarmth { get; private set; }
        public float Shelter { get; private set; }
        public float Rain { get; private set; }

        /// <summary>Multipliers PlayerSurvival applies: cold burns food, heat burns water, both slow the breath's recovery.</summary>
        public float HungerScale => Cold ? 1 + Strain : 1;
        public float ThirstScale => Cold ? 1 : 1 + 1.5f * Strain;
        public float StaminaScale => 1 - .5f * Strain;
        /// <summary>Degrees past the extreme: past it, harm builds.</summary>
        public float Beyond => Mathf.Max(0, Mathf.Abs(Stress) - Extreme);

        /// <summary>Lit campfires, for warmth and drying (CampfireFuel adds and removes itself).</summary>
        public static readonly List<CampfireFuel> Fires = new List<CampfireFuel>();

        AnatomicalHealth health; Inventory inventory;
        float nextSample, target = 18, soak, dry; bool settled;

        void Awake() { health = GetComponent<AnatomicalHealth>(); inventory = GetComponent<Inventory>(); }

        void Update() => Simulate(Time.deltaTime);

        public void Simulate(float dt)
        {
            if (!health || !health.hasStateAuthority || health.IsDead || !(dt > 0) || float.IsInfinity(dt)) return;
            if (health.creative) { wetness = exposure = 0; Felt = target = 18; return; }
            if (Time.time >= nextSample) { nextSample = Time.time + SampleEvery; Sample(); }
            wetness = Mathf.Clamp01(wetness + (soak - dry) * dt);
            // the body warms and cools over tens of seconds, never at once
            Felt = settled ? Mathf.Lerp(Felt, target, 1 - Mathf.Exp(-dt / Ease)) : target; settled = true;
            exposure = Beyond > 0 ? Mathf.Min(1, exposure + Beyond / 10 * dt / 60) : Mathf.Max(0, exposure - dt / 60);
        }

        void Sample()
        {
            var weather = WeatherSystem.Instance;
            var at = transform.position;
            if (!weather || weather.State == null) { target = Air = 18; soak = 0; dry = 1f / 240; return; }
            var head = at + Vector3.up * 1.6f;
            var w = weather.Sample(head, true);
            Air = w.temperature; Shelter = 1 - w.exposure;
            var worn = ClothingClimate.Worn(inventory, wetness);
            Warmth = worn.warmth;

            // fires: the heat the pit gives, falling off with distance; a big fire reaches further
            float fire = 0;
            foreach (var f in Fires)
            {
                if (!f || !f.Piece) continue;
                float heat = CampfireFuel.Heat(f.Piece.state); if (heat <= 0) continue;
                float d = Vector3.Distance(f.transform.position, at), reach = 1.5f + 4 * heat;
                fire = Mathf.Max(fire, heat * Mathf.SmoothStep(0, 1, 1 - Mathf.Clamp01((d - .8f) / reach)));
            }
            fire = Mathf.Max(fire, TorchFire.Warmth(at + Vector3.up * 1.2f)); // a torch in this hand or a neighbour's
            FireWarmth = 14 * fire;

            // water: rain and snow where it reaches, a river or the sea up to the chest
            float depth = Mathf.Max(WaterMap.Depth(at), MapPanel.SeaLevel - at.y);
            Rain = (w.rain + .3f * w.snow) * w.exposure;
            soak = Rain * (1 - worn.shed) / 60 + (depth > .05f ? Mathf.Clamp01(depth / 1.3f) / 3 : 0);
            if (depth > .05f && wetness >= Mathf.Clamp01(depth / 1.3f)) soak = Rain * (1 - worn.shed) / 60; // wading wets only so far
            dry = Rain > .02f || depth > .05f ? 0
                : (.6f + .04f * Mathf.Max(0, w.temperature) + .06f * w.windSpeed + .8f * w.sunlight) / 240 * (1 + 4 * fire);

            float sun = w.sunlight * (6 * (1 - worn.shade) + worn.sun) * Mathf.Lerp(.3f, 1, w.exposure);
            float wind = -.35f * w.windSpeed * (1 - worn.wind) * Mathf.Lerp(.25f, 1, w.exposure);
            float still = 1.5f * Shelter; // out of the wind and the open sky, air holds what heat there is
            float bare = Air + sun + wind + still - 5 * wetness + FireWarmth;
            // clothes hold heat in: in the cold all of it counts, in the heat half (sweat still gets out)
            target = bare + Warmth * Mathf.Lerp(1, .5f, Mathf.InverseLerp(18, 26, bare));
        }

        /// <summary>One line on the felt temperature, for the survivor's tab and the console.</summary>
        public string Describe()
        {
            string feel = Stress <= -Extreme ? "Freezing" : Stress < -6 ? "Cold" : Stress < 0 ? "Chilly"
                : Stress >= Extreme ? "Overheating" : Stress > 6 ? "Hot" : Stress > 0 ? "Warm" : "Comfortable";
            string wet = wetness > .75f ? "Soaked" : wetness > .4f ? "Wet" : wetness > .08f ? "Damp" : "";
            return feel + (wet.Length > 0 ? " · " + wet : "");
        }
    }
}

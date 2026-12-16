namespace Primal
{
    /// <summary>Survival presets. A world stores the index; gameplay reads every number from here.</summary>
    public sealed class Difficulty
    {
        public string name, summary, effects;
        /// <summary>Real minutes from full to empty.</summary>
        public float hungerMinutes, thirstMinutes;
        /// <summary>Torso damage per second for each empty need (before <see cref="damage"/>). 0 = never lethal.</summary>
        public float starveDamage;
        public float damage, yield, staminaRegen, healing, regrow;
        public bool interactionHints;

        public static readonly Difficulty[] All =
        {
            new Difficulty { name = "Abundance", interactionHints = true, summary = "A generous valley. Hunger weakens you but never kills.",
                effects = "SLOW HUNGER  \u00b7  +50% GATHERING  \u00b7  FAST HEALING",
                hungerMinutes = 45, thirstMinutes = 30, starveDamage = 0, damage = .6f, yield = 1.5f, staminaRegen = 1.2f, healing = 1.8f, regrow = .7f },
            new Difficulty { name = "The Hunt", summary = "Keep yourself fed and watered, or you will die.",
                effects = "STEADY HUNGER  \u00b7  NORMAL GATHERING  \u00b7  LETHAL STARVATION",
                hungerMinutes = 28, thirstMinutes = 18, starveDamage = .35f, damage = 1, yield = 1, staminaRegen = 1, healing = 1, regrow = 1 },
            new Difficulty { name = "Long Winter", summary = "Lean land and deep wounds. Every berry counts.",
                effects = "FAST HUNGER  \u00b7  \u221235% GATHERING  \u00b7  +50% INJURY",
                hungerMinutes = 17, thirstMinutes = 11, starveDamage = .8f, damage = 1.5f, yield = .65f, staminaRegen = .8f, healing = .5f, regrow = 1.8f },
        };

        public static Difficulty Of(int index) => All[index < 0 ? 0 : index >= All.Length ? All.Length - 1 : index];
    }
}

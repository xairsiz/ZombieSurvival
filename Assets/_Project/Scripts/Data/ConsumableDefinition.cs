using UnityEngine;

namespace ZS
{
    public enum UseSound { Eat, Drink, Bandage, Pills }

    /// <summary>What a medical item does to wounds (rework 2). Flags combine: a first aid kit does several.</summary>
    [System.Flags]
    public enum Treatment
    {
        None = 0,
        /// <summary>Dresses the worst bleeding wound (every wound with <see cref="ConsumableDefinition.treatsAllWounds"/>).</summary>
        Bandage = 1,
        /// <summary>Cleans wounds: clears wound infection and keeps it away for a while.</summary>
        Disinfect = 2,
        /// <summary>Splints a fracture.</summary>
        Splint = 4,
        /// <summary>Clears wound infection from the inside and keeps it away for longer.</summary>
        Antibiotic = 8,
        /// <summary>Holds the zombie infection back for a while. Never a cure.</summary>
        Antiviral = 16,
        /// <summary>Takes pain away for a few hours.</summary>
        Painkiller = 32,
    }

    [CreateAssetMenu(menuName = "Zombie Survival/Consumable", fileName = "Consumable")]
    public class ConsumableDefinition : ItemDefinition
    {
        [Header("Effects")]
        public float hunger;
        public float thirst;
        public float health;
        public float stamina;
        [Tooltip("Tiredness taken away (coffee, energy drinks); negative makes you drowsy")]
        public float fatigue;
        public bool stopsBleeding;
        [Tooltip("Wound care (rework 2). Bandage is implied by stopsBleeding")]
        public Treatment treatment;
        [Tooltip("Treats every wound at once instead of the worst one (first aid kit)")]
        public bool treatsAllWounds;
        public UseSound useSound = UseSound.Eat;
        [Tooltip("Seconds to use it; 0 = the default for its use sound")]
        [Min(0)] public float useSeconds;
        [Tooltip("First-person arms that eat, drink, take pills or bandage an arm (ViewmodelImporter.BuildUse); none: used at once")]
        public GameObject useViewModel;

        /// <summary>Everything this item does to wounds, with the old stopsBleeding flag folded in.</summary>
        public Treatment Treats => treatment | (stopsBleeding ? Treatment.Bandage : Treatment.None);

        /// <summary>How long using it takes, seconds: the hand to the mouth and back, a few gulps, a bandage wound round
        /// the forearm (sixth playtest: "eating, drinking and bandaging need animations"). A splint takes longer, and
        /// the First Aid skill makes any treatment quicker.</summary>
        public float UseTime
        {
            get
            {
                float t = useSeconds > 0f ? useSeconds : useSound switch { UseSound.Drink => 2.0f, UseSound.Bandage => 3.0f, UseSound.Pills => 1.6f, _ => 2.4f };
                // First Aid: 0.3 s quicker a level (master plan SUR13), never under a second
                if (Treats != Treatment.None && PlayerSkills.Local) t = Mathf.Max(1f, t - PlayerSkills.Local.TreatmentTimeSaving);
                return t;
            }
        }

        public override string GetStatsText()
        {
            var sb = new System.Text.StringBuilder();
            if (hunger != 0) sb.Append($"Food {hunger:+0;-0}   ");
            if (thirst != 0) sb.Append($"Water {thirst:+0;-0}   ");
            if (health != 0) sb.Append($"Health {health:+0;-0}   ");
            if (stamina != 0) sb.Append($"Stamina {stamina:+0;-0}   ");
            if (fatigue > 0) sb.Append($"Tiredness -{fatigue:0}   ");
            var t = Treats;
            if ((t & Treatment.Bandage) != 0) sb.Append(treatsAllWounds ? "Dresses every wound   " : "Stops bleeding   ");
            if ((t & Treatment.Disinfect) != 0) sb.Append("Cleans wounds   ");
            if ((t & Treatment.Splint) != 0) sb.Append("Sets a broken bone   ");
            if ((t & Treatment.Antibiotic) != 0) sb.Append("Fights wound infection   ");
            if ((t & Treatment.Antiviral) != 0) sb.Append("Slows the infection   ");
            if ((t & Treatment.Painkiller) != 0) sb.Append("Dulls pain   ");
            return sb.ToString().TrimEnd();
        }
    }
}

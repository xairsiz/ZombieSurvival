using UnityEngine;

namespace ZS
{
    public enum UseSound { Eat, Drink, Bandage, Pills }

    [CreateAssetMenu(menuName = "Zombie Survival/Consumable", fileName = "Consumable")]
    public class ConsumableDefinition : ItemDefinition
    {
        [Header("Effects")]
        public float hunger;
        public float thirst;
        public float health;
        public float stamina;
        public bool stopsBleeding;
        public UseSound useSound = UseSound.Eat;
        [Tooltip("First-person arms that eat, drink, take pills or bandage an arm (ViewmodelImporter.BuildUse); none: used at once")]
        public GameObject useViewModel;

        /// <summary>How long using it takes, seconds: the hand to the mouth and back, a few gulps, a bandage wound round
        /// the forearm (sixth playtest: "eating, drinking and bandaging need animations").</summary>
        public float UseTime => useSound switch { UseSound.Drink => 2.0f, UseSound.Bandage => 3.2f, UseSound.Pills => 1.6f, _ => 2.4f };

        public override string GetStatsText()
        {
            var sb = new System.Text.StringBuilder();
            if (hunger != 0) sb.Append($"Food {hunger:+0;-0}   ");
            if (thirst != 0) sb.Append($"Water {thirst:+0;-0}   ");
            if (health != 0) sb.Append($"Health {health:+0;-0}   ");
            if (stamina != 0) sb.Append($"Stamina {stamina:+0;-0}   ");
            if (stopsBleeding) sb.Append("Stops bleeding");
            return sb.ToString();
        }
    }
}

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

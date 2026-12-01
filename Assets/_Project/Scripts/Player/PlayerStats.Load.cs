using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Carried weight (rework 2, master plan SUR6: real kilograms that drain stamina, DayZ's model). The first 8 kg
    /// cost nothing; every kg over that takes 1.75% of usable stamina (never below 30%); over 30 kg no sprinting, over
    /// 40 kg a slower walk, and at 50 kg nothing more is picked up. Everything carried counts fully: no bag weight
    /// reduction (the backpack's field stays as a data switch at 0).
    /// </summary>
    public partial class PlayerStats
    {
        Inventory inventory;
        bool weightDirty = true;
        float carried, weightAt = -1f;

        void AwakeLoad()
        {
            inventory = GetComponent<Inventory>();
            if (inventory) inventory.Changed += MarkWeightDirty;
        }

        void OnDestroy() { if (inventory) inventory.Changed -= MarkWeightDirty; }

        void MarkWeightDirty() => weightDirty = true;

        /// <summary>Weight of everything you carry, kg.</summary>
        public float CarriedWeight
        {
            get
            {
                // a backpack or a slot can change without a Changed event: recount at least twice a second
                if (weightDirty || Time.unscaledTime - weightAt > 0.5f)
                {
                    carried = inventory ? inventory.CarriedWeight() : 0f;
                    weightAt = Time.unscaledTime;
                    weightDirty = false;
                }
                return carried;
            }
        }

        /// <summary>Weight carried with no effect, kg (Pack Mule adds 3 a rank).</summary>
        public float FreeLoad => SurvivalRules.FreeLoad + (PlayerSkills.Local ? PlayerSkills.Local.CarryBonus : 0f);

        /// <summary>Share of stamina the load leaves usable (1 at or under the free load, 0.3 at worst).</summary>
        public float LoadStaminaCap => Mathf.Max(SurvivalRules.LoadStaminaFloor, 1f - SurvivalRules.StaminaPerKg * Mathf.Max(0f, EffectiveLoad - FreeLoad));

        /// <summary>The weight the rules count: what you carry, or nothing with encumbrance switched off (WorldRules RC8).</summary>
        public float EffectiveLoad => SurvivalRules.EncumbranceOn ? CarriedWeight : 0f;

        /// <summary>0 = fine, 1 over 20 kg, 2 over 30 (no sprint), 3 over 40 (slow), 4 at 50 (no more pickups).</summary>
        public int LoadLevel => SurvivalRules.LoadLevel(EffectiveLoad);

        /// <summary>Whether picking this up is allowed (false at 50 kg and over).</summary>
        public bool CanPickUp(ItemStack s) => s == null || EffectiveLoad < SurvivalRules.RefuseKg;

        /// <summary>Extra footstep noise radius from the load, metres (+1 to +4).</summary>
        public float LoadNoise => LoadLevel;
    }
}

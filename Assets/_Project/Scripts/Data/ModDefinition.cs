using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    // new values go at the end: assets store the index. Upgrade = a workbench upgrade tier (rework 2, not an item you fit by hand)
    public enum ModSlot { Sight, Muzzle, Magazine, MeleeHead, MeleeGrip, Light, Upgrade }

    /// <summary>A weapon attachment. Installing one needs the "Gunsmith/Craftsman" mastery unlock for that weapon.</summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Weapon Mod", fileName = "Mod")]
    public class ModDefinition : ItemDefinition
    {
        public ModSlot slot;
        public List<WeaponDefinition> compatibleWeapons = new List<WeaponDefinition>();

        [Header("Multipliers (1 = no change)")]
        public float recoilMultiplier = 1f;
        public float hipSpreadMultiplier = 1f;
        public float adsSpreadMultiplier = 1f;
        public float adsSpeedMultiplier = 1f;
        public float noiseMultiplier = 1f;
        public float damageMultiplier = 1f;
        public float magMultiplier = 1f;
        public float swingSpeedMultiplier = 1f;
        public float staminaMultiplier = 1f;
        public float extraAdsZoom = 0f;
        [Tooltip("Melee head mods rename the weapon, e.g. 'Spiked' Baseball Bat")]
        public string namePrefix = "";
        [Tooltip("Upgrade slot only: the tier (1-3) this upgrade stands for")]
        [Range(0, 3)] public int upgradeTier;

        public bool IsCompatible(WeaponDefinition w) => w != null && compatibleWeapons.Contains(w);

        public override string GetStatsText()
        {
            var sb = new System.Text.StringBuilder($"Slot: {slot}\n");
            void P(string n, float v)
            {
                if (Mathf.Approximately(v, 1f)) return;
                float pct = (v - 1f) * 100f;
                sb.Append($"{n} {pct:+0;-0}%   ");
            }
            P("Recoil", recoilMultiplier); P("Hip spread", hipSpreadMultiplier); P("ADS spread", adsSpreadMultiplier);
            P("ADS speed", adsSpeedMultiplier); P("Noise", noiseMultiplier); P("Damage", damageMultiplier);
            P("Magazine", magMultiplier); P("Swing speed", swingSpeedMultiplier); P("Stamina use", staminaMultiplier);
            if (compatibleWeapons.Count > 0)
            {
                sb.Append("\nFits: ");
                for (int i = 0; i < compatibleWeapons.Count; i++)
                    if (compatibleWeapons[i]) sb.Append(i == 0 ? "" : ", ").Append(compatibleWeapons[i].displayName);
            }
            return sb.ToString();
        }
    }
}

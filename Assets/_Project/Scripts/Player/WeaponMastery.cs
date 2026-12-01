using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Per-weapon mastery. Using a weapon (hits, kills) earns XP for that weapon type.
    /// Higher levels: less recoil, tighter spread, faster reloads/ADS, steadier aim.
    /// Unlocks: field repair (level 4), mods (level 7), master perks (level 10).
    /// Progress is saved to persistentDataPath/mastery.json.
    /// </summary>
    public class WeaponMastery : MonoBehaviour
    {
        public MasteryConfig config;
        public bool saveToDisk = true;

        [Serializable] class Entry { public string id; public int xp; }
        [Serializable] class SaveData { public List<Entry> entries = new List<Entry>(); }

        readonly Dictionary<string, int> xp = new Dictionary<string, int>();

        /// <summary>(weapon, amount, reason)</summary>
        public event Action<WeaponDefinition, int, string> XpGained;
        /// <summary>(weapon, newLevel)</summary>
        public event Action<WeaponDefinition, int> LeveledUp;

        string SavePath => Path.Combine(Application.persistentDataPath, "mastery.json");

        void Awake()
        {
            if (!config) config = ScriptableObject.CreateInstance<MasteryConfig>();
            Load();
        }

        void OnApplicationQuit() => Save();

        public int GetXp(WeaponDefinition w) => w != null && xp.TryGetValue(w.id, out int v) ? v : 0;
        public int GetLevel(WeaponDefinition w) => config.LevelFromXp(GetXp(w));
        public float T(WeaponDefinition w) => config.T(GetLevel(w));

        public void GetProgress(WeaponDefinition w, out int level, out int into, out int needed)
        {
            int total = GetXp(w);
            level = config.LevelFromXp(total);
            into = total - config.TotalXpForLevel(level);
            needed = config.XpForNextLevel(level);
        }

        public void AddXp(WeaponDefinition w, int amount, string reason)
        {
            if (w == null || amount <= 0) return;
            int before = GetLevel(w);
            xp[w.id] = GetXp(w) + amount;
            XpGained?.Invoke(w, amount, reason);
            int after = GetLevel(w);
            if (after > before)
            {
                for (int l = before + 1; l <= after; l++) LeveledUp?.Invoke(w, l);
                Save();
            }
        }

        public void SetLevel(WeaponDefinition w, int level)
        {
            if (w == null) return;
            xp[w.id] = config.TotalXpForLevel(Mathf.Clamp(level, 1, config.maxLevel));
            Save();
        }

        // ---------------------------------------------------------------- bonuses
        float Lerp(WeaponDefinition w, float atMax) => Mathf.Lerp(1f, atMax, T(w));

        public float RecoilMultiplier(WeaponDefinition w) => Lerp(w, config.recoilAtMax);
        public float SpreadMultiplier(WeaponDefinition w) => Lerp(w, config.spreadAtMax);
        public float ReloadTimeMultiplier(WeaponDefinition w) => Lerp(w, config.reloadTimeAtMax);
        public float SwayMultiplier(WeaponDefinition w) => Lerp(w, config.swayAtMax);
        public float AdsSpeedMultiplier(WeaponDefinition w) => Lerp(w, config.adsSpeedAtMax);
        public float RecoilRecoveryMultiplier(WeaponDefinition w) => Lerp(w, config.recoilRecoveryAtMax);
        public float SwingSpeedMultiplier(WeaponDefinition w) => Lerp(w, config.swingSpeedAtMax);
        public float MeleeStaminaMultiplier(WeaponDefinition w) => Lerp(w, config.meleeStaminaAtMax);
        public float MeleeDamageMultiplier(WeaponDefinition w) => Lerp(w, config.meleeDamageAtMax);
        public float KnockbackMultiplier(WeaponDefinition w) => Lerp(w, config.knockbackAtMax);

        public float FumbleChance(WeaponDefinition w)
        {
            int lvl = GetLevel(w);
            float k = Mathf.InverseLerp(config.repairUnlockLevel, 1f, lvl);
            return config.fumbleChanceAtLevel1 * k;
        }

        public bool CanRepair(WeaponDefinition w) => GetLevel(w) >= config.repairUnlockLevel;
        public bool CanModify(WeaponDefinition w) => GetLevel(w) >= config.modUnlockLevel;
        public bool IsMaster(WeaponDefinition w) => GetLevel(w) >= config.masterLevel;

        public float HeadshotMultiplier(WeaponDefinition w) => IsMaster(w) ? config.masterHeadshotBonus : 1f;
        public float DurabilityLossMultiplier(WeaponDefinition w) => IsMaster(w) ? config.masterDurabilityLoss : 1f;

        public float RepairAmount(WeaponDefinition w)
        {
            int lvl = GetLevel(w);
            return Mathf.Clamp01(config.repairBaseAmount + (lvl - config.repairUnlockLevel) * config.repairPerLevel);
        }

        /// <summary>Short summary of what the current level gives, for the HUD.</summary>
        public string BonusSummary(WeaponDefinition w)
        {
            if (w == null) return "";
            if (w.IsMelee)
                return $"Swing +{(SwingSpeedMultiplier(w) - 1f) * 100f:0}%   Stamina -{(1f - MeleeStaminaMultiplier(w)) * 100f:0}%   Damage +{(MeleeDamageMultiplier(w) - 1f) * 100f:0}%";
            return $"Recoil -{(1f - RecoilMultiplier(w)) * 100f:0}%   Spread -{(1f - SpreadMultiplier(w)) * 100f:0}%   Reload -{(1f - ReloadTimeMultiplier(w)) * 100f:0}%";
        }

        public string UnlockText(WeaponDefinition w, int level)
        {
            // repairing is open to everyone now; this level ends fumbled reloads for guns
            if (level == config.repairUnlockLevel) return w.IsMelee ? null : "Steady hands: no more fumbled reloads";
            if (level == config.modUnlockLevel) return w.IsMelee ? "Unlocked: Craftsman (melee mods)" : "Unlocked: Gunsmith (weapon mods)";
            if (level == config.masterLevel) return "MASTER: bonus headshot damage, slower wear";
            return null;
        }

        // ---------------------------------------------------------------- death & persistence
        public void ApplyDeathPenalty()
        {
            var keys = new List<string>(xp.Keys);
            foreach (var k in keys) xp[k] = Mathf.RoundToInt(xp[k] * (1f - config.xpLossOnDeath));
            Save();
        }

        public void ResetAll()
        {
            xp.Clear();
            Save();
        }

        public void Save()
        {
            if (!saveToDisk) return;
            try
            {
                var data = new SaveData();
                foreach (var kv in xp) data.entries.Add(new Entry { id = kv.Key, xp = kv.Value });
                SaveFile.WriteText(SavePath, JsonUtility.ToJson(data, true));   // crash-proof write (rework 2)
            }
            catch (Exception e) { Debug.LogWarning("Mastery save failed: " + e.Message); }
        }

        public void Load()
        {
            xp.Clear();
            if (!saveToDisk) return;
            try
            {
                string text = SaveFile.ReadText(SavePath);   // falls back to the .bak if the save is damaged
                if (text == null) return;
                var data = JsonUtility.FromJson<SaveData>(text);
                if (data?.entries == null) return;
                foreach (var e in data.entries) if (!string.IsNullOrEmpty(e.id)) xp[e.id] = Mathf.Max(0, e.xp);
            }
            catch (Exception e) { Debug.LogWarning("Mastery load failed: " + e.Message); }
        }
    }
}

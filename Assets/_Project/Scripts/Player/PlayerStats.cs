using System;
using UnityEngine;

namespace ZS
{
    /// <summary>Health, hunger, thirst, stamina and bleeding.</summary>
    public class PlayerStats : MonoBehaviour
    {
        public float maxHealth = 100f;
        public float health = 100f;
        [Range(0, 100)] public float hunger = 100f;
        [Range(0, 100)] public float thirst = 100f;
        public float maxStamina = 100f;
        public float stamina = 100f;
        public bool bleeding;

        [Header("Rates")]
        [Tooltip("Food lost per minute (a full stomach lasts about 50 minutes, a little more than a day)")] public float hungerPerMinute = 2.0f;
        [Tooltip("Water lost per minute (about 36 minutes)")] public float thirstPerMinute = 2.8f;
        public float starvingDamagePerSecond = 0.6f;
        public float bleedDamagePerSecond = 0.9f;
        public float regenPerSecond = 0.35f;
        public float staminaRegenPerSecond = 20f;
        public float sprintStaminaPerSecond = 10f;   // 10 s of sprinting from full

        public bool IsDead { get; private set; }
        public bool GodMode { get; set; }
        public float HurtFlash { get; private set; }
        public Vector3 LastDamageFrom { get; private set; }
        public event Action Died;

        float staminaDelay;
        bool exhausted;

        public bool CanSprint => !exhausted && stamina > 1f;

        void Update()
        {
            float dt = Time.deltaTime;
            HurtFlash = Mathf.MoveTowards(HurtFlash, 0f, dt * 1.6f);
            if (IsDead) return;

            float needs = PlayerSkills.Local ? PlayerSkills.Local.NeedsMultiplier : 1f;
            hunger = Mathf.Max(0f, hunger - hungerPerMinute * needs / 60f * dt);
            thirst = Mathf.Max(0f, thirst - thirstPerMinute * needs / 60f * dt);

            float dmg = 0f;
            if (hunger <= 0f) dmg += starvingDamagePerSecond;
            if (thirst <= 0f) dmg += starvingDamagePerSecond * 1.3f;
            if (bleeding) dmg += bleedDamagePerSecond;
            if (dmg > 0f && !GodMode)
            {
                health -= dmg * dt;
                if (health <= 0f) Die();
            }
            else if (hunger > 60f && thirst > 60f && !bleeding)
            {
                health = Mathf.Min(maxHealth, health + regenPerSecond * dt);
            }

            staminaDelay -= dt;
            if (staminaDelay <= 0f)
            {
                float regen = staminaRegenPerSecond * (hunger < 20f || thirst < 20f ? 0.5f : 1f);
                stamina = Mathf.Min(maxStamina, stamina + regen * dt);
            }
            if (exhausted && stamina > 25f) exhausted = false;
        }

        public void DrainSprint(float dt)
        {
            if (GodMode) return;
            stamina = Mathf.Max(0f, stamina - sprintStaminaPerSecond * dt);
            staminaDelay = 0.9f;
            if (stamina <= 0.5f) exhausted = true;
        }

        public bool TrySpendStamina(float amount)
        {
            if (GodMode) return true;
            if (stamina < amount * 0.5f) return false;
            stamina = Mathf.Max(0f, stamina - amount);
            staminaDelay = 1f;
            if (stamina <= 0.5f) exhausted = true;
            return true;
        }

        public void TakeDamage(float amount, Vector3 from, float bleedChance)
        {
            if (IsDead || GodMode || amount <= 0f) return;
            if (PlayerSkills.Local) amount *= PlayerSkills.Local.DamageTakenMultiplier;
            health -= amount;
            HurtFlash = Mathf.Clamp01(HurtFlash + 0.35f + amount / 40f);
            LastDamageFrom = from;
            AudioFX.Play2D("hurt", 0.8f);
            var pc = GetComponent<PlayerController>();
            if (pc) { pc.Punch(UnityEngine.Random.Range(-4f, 4f)); pc.Slow(0.7f, 0.55f); }
            if (!bleeding && UnityEngine.Random.value < bleedChance)
            {
                bleeding = true;
                GameManager.Notify("You are bleeding! Use a bandage.", UIStyles.Red);
            }
            if (health <= 0f) Die();
        }

        public void Consume(ConsumableDefinition c)
        {
            hunger = Mathf.Clamp(hunger + c.hunger, 0f, 100f);
            thirst = Mathf.Clamp(thirst + c.thirst, 0f, 100f);
            health = Mathf.Clamp(health + c.health * (c.health > 0f && PlayerSkills.Local ? PlayerSkills.Local.HealMultiplier : 1f), 0f, maxHealth);
            stamina = Mathf.Clamp(stamina + c.stamina, 0f, maxStamina);
            if (c.stopsBleeding) bleeding = false;
        }

        public void ResetStats()
        {
            health = maxHealth;
            hunger = 85f;
            thirst = 85f;
            stamina = maxStamina;
            bleeding = false;
            exhausted = false;
            IsDead = false;
            HurtFlash = 0f;
        }

        void Die()
        {
            if (IsDead) return;
            health = 0f;
            IsDead = true;
            bleeding = false;
            Died?.Invoke();
        }
    }
}

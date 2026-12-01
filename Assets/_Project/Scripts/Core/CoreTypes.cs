using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>Physics layers used by the prototype (names are assigned by the scene builder).</summary>
    public static class Layers
    {
        public const int Default = 0;
        public const int IgnoreRaycast = 2;
        public const int Player = 6;
        public const int Zombie = 7;
        public const int Interactable = 8;
        public const int Ragdoll = 9;      // dead bodies and gibs: hit the world, ignore the player and zombies
        public const int Vehicle = 10;     // cars you can drive: solid like the world, but not baked into the navmesh (they move)

        public const int WorldMask = (1 << Default) | (1 << Vehicle);
        public const int BulletMask = (1 << Default) | (1 << Vehicle) | (1 << Zombie);
        public const int InteractMask = (1 << Default) | (1 << Vehicle) | (1 << Interactable);
        public const int MeleeMask = 1 << Zombie;
    }

    public struct DamageInfo
    {
        public float amount;
        public Vector3 point;
        public Vector3 direction;
        public bool headshot;
        public bool melee;
        public float knockback;
        public WeaponDefinition weapon;
    }

    public interface IDamageable
    {
        /// <returns>true when this hit killed the target.</returns>
        bool TakeDamage(in DamageInfo info);
        bool IsDead { get; }
    }

    public interface IInteractable
    {
        string GetPrompt();
        /// <summary>0 = instant on key press, otherwise seconds the key must be held.</summary>
        float HoldTime { get; }
        bool CanInteract { get; }
        void Interact(PlayerInteractor interactor);
    }

    /// <summary>A stack of items in an inventory slot or lying in the world.</summary>
    [Serializable]
    public class ItemStack
    {
        public ItemDefinition def;
        public int amount = 1;
        [Range(0, 1)] public float durability = 1f;
        public int ammo;
        public List<ModDefinition> mods = new List<ModDefinition>();
        /// <summary>Best condition a bench repair can bring it back to: each bench repair costs 2% of it, never below
        /// 70% (rework 2, <see cref="WeaponCare"/>).</summary>
        [Range(0, 1)] public float maxDurability = 1f;
        /// <summary>Field repairs (tape, no bench) since the last bench repair; at most two (rework 2).</summary>
        public int fieldRepairs;

        public ItemStack(ItemDefinition def, int amount = 1)
        {
            this.def = def;
            this.amount = Mathf.Max(1, amount);
        }

        public WeaponDefinition Weapon => def as WeaponDefinition;
        public bool IsWeapon => def is WeaponDefinition;
        public bool IsFirearm => Weapon != null && Weapon.IsFirearm;
        public bool IsMelee => Weapon != null && Weapon.IsMelee;
        public bool IsBroken => IsWeapon && durability <= 0.0001f;

        public ModDefinition GetMod(ModSlot slot)
        {
            foreach (var m in mods) if (m != null && m.slot == slot) return m;
            return null;
        }

        public float ModMult(Func<ModDefinition, float> selector)
        {
            float m = 1f;
            foreach (var mod in mods) if (mod != null) m *= selector(mod);
            return m;
        }

        public int MagSize => Weapon != null ? Mathf.Max(1, Mathf.RoundToInt(Weapon.magSize * ModMult(m => m.magMultiplier))) : 0;

        /// <summary>Workbench upgrade tier, 0-3 (rework 2).</summary>
        public int UpgradeTier => GetMod(ModSlot.Upgrade) is ModDefinition u ? u.upgradeTier : 0;

        /// <summary>Weight of the whole stack in kg.</summary>
        public float Weight => def != null ? def.Weight * amount : 0f;

        public string DisplayName
        {
            get
            {
                if (def == null) return "?";
                string n = def.displayName;
                if (IsMelee && GetMod(ModSlot.MeleeHead) is ModDefinition head && !string.IsNullOrEmpty(head.namePrefix))
                    n = head.namePrefix + " " + n;
                int tier = UpgradeTier;
                return tier > 0 ? $"{n} +{tier}" : n;
            }
        }

        public ItemStack Clone()
        {
            var c = new ItemStack(def, amount) { durability = durability, ammo = ammo, maxDurability = maxDurability, fieldRepairs = fieldRepairs };
            c.mods = new List<ModDefinition>(mods);
            return c;
        }
    }
}

using UnityEngine;

namespace ZS
{
    public enum WeaponClass { Pistol, SMG, Rifle, Shotgun, Melee, Unarmed }
    // Revolver took the Beretta's slot (same index, so old assets keep their value)
    public enum WeaponModelKind { Fists, AK47, Glock, Deagle, Revolver, Uzi, PumpShotgun, BaseballBat, Wrench, Crowbar, Machete, Flashlight }

    [CreateAssetMenu(menuName = "Zombie Survival/Weapon", fileName = "Weapon")]
    public class WeaponDefinition : ItemDefinition
    {
        [Header("Weapon")]
        public WeaponClass weaponClass = WeaponClass.Pistol;
        public WeaponModelKind model = WeaponModelKind.Glock;
        [Tooltip("First-person arms and gun, animated (ViewmodelImporter). When set it replaces modelPrefab in the hands; " +
                 "modelPrefab still shows the gun on the ground and in icons")]
        public GameObject viewModelPrefab;
        public float damage = 25f;
        public float headshotMultiplier = 2.2f;
        public float range = 120f;
        [Tooltip("Durability lost per shot / per hit (1 = whole bar)")]
        public float durabilityPerUse = 0.004f;   // guns: about 250 shots from new to broken

        [Header("Firearm")]
        public float fireInterval = 0.15f;
        public bool automatic;
        [Min(1)] public int pellets = 1;
        [Min(1)] public int magSize = 15;
        public float reloadTime = 1.8f;
        public AmmoDefinition ammo;
        [Tooltip("Cone half-angle in degrees when hip firing")]
        public float hipSpread = 2.5f;
        public float adsSpreadMultiplier = 0.3f;
        public float moveSpread = 2.5f;
        public float spreadPerShot = 0.5f;
        public float spreadRecovery = 6f;
        [Tooltip("Degrees the view kicks up per shot")]
        public float recoilVertical = 1.2f;
        public float recoilHorizontal = 0.45f;
        [Tooltip("How fast the view settles back after recoil")]
        public float recoilRecovery = 6f;
        public float adsFov = 48f;
        public float adsTime = 0.18f;
        [Tooltip("Zombies inside this radius hear the shot")]
        public float noiseRadius = 50f;
        [Tooltip("How many extra bodies a bullet can pass through (0 = stops in the first zombie). Walls always stop it.")]
        [Min(0)] public int penetration;
        [Tooltip("Damage kept after each body the bullet passes through")]
        [Range(0, 1)] public float penetrationFalloff = 0.6f;

        [Header("Melee")]
        public float swingTime = 0.6f;
        public float hitTime = 0.24f;
        public float reach = 2f;
        public float hitRadius = 0.55f;
        public float staminaCost = 10f;
        public float knockback = 1f;
        public bool twoHanded = true;

        public bool IsMelee => weaponClass == WeaponClass.Melee || weaponClass == WeaponClass.Unarmed;
        public bool IsFirearm => !IsMelee;

        public override string GetStatsText()
        {
            if (IsMelee)
                return $"Damage {damage:0}   Swing {swingTime:0.00}s   Reach {reach:0.0}m   Stamina {staminaCost:0}";
            string ammoName = ammo ? ammo.displayName : "-";
            float rpm = 60f / Mathf.Max(0.01f, fireInterval);
            string dmg = pellets > 1 ? $"{damage:0}x{pellets}" : $"{damage:0}";
            return $"Damage {dmg}   {(automatic ? "Auto" : "Semi")} {rpm:0} rpm   Mag {magSize}   Ammo {ammoName}\n" +
                   $"Recoil {recoilVertical:0.0}   Spread {hipSpread:0.0}°   Noise {noiseRadius:0}m" + (penetration > 0 ? $"   Pierces {penetration}" : "");
        }
    }
}

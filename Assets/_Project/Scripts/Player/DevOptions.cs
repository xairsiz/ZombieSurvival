namespace ZS
{
    /// <summary>
    /// The developer toggles that sit with god mode (F5, kept on <see cref="PlayerStats.GodMode"/> because every test
    /// sets it there). Rework 3 (PLR006, ninth playtest item 9: "add an infinite-ammo feature for the developer"):
    /// Shift+F5 switches infinite ammo, which stops the magazine and the reserve from being used. The HUD shows what is
    /// on in its top-left corner (<see cref="HudText"/>).
    /// </summary>
    public static class DevOptions
    {
        /// <summary>Shots don't use rounds (WeaponHandler.Fire) and the held gun's magazine is kept full without a
        /// reload, so the reserve is never touched either.</summary>
        public static bool InfiniteAmmo { get; set; }

        public static void ToggleInfiniteAmmo()
        {
            InfiniteAmmo = !InfiniteAmmo;
            GameManager.Notify("Infinite ammo " + (InfiniteAmmo ? "ON" : "OFF"), UIStyles.Orange);
        }

        /// <summary>Once a frame (GameManager.Update): with infinite ammo on, the gun in hand is topped up to a full
        /// magazine, so one picked up half-empty never needs a reload from the reserve.</summary>
        public static void Tick(WeaponHandler weapons)
        {
            if (!InfiniteAmmo || !weapons) return;
            var s = weapons.EquippedStack;
            if (s == null || !s.IsFirearm || weapons.IsReloading) return;
            if (s.ammo < s.MagSize) s.ammo = s.MagSize;
        }

        /// <summary>The HUD's developer line: "GOD MODE", "INFINITE AMMO", both, or null when neither is on.</summary>
        public static string HudText(PlayerStats stats)
        {
            bool god = stats && stats.GodMode;
            if (god && InfiniteAmmo) return "GOD MODE   ·   INFINITE AMMO";
            if (god) return "GOD MODE";
            return InfiniteAmmo ? "INFINITE AMMO" : null;
        }
    }
}

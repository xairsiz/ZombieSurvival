using UnityEngine;

namespace ZS
{
    /// <summary>Using, dropping, repairing, upgrading and modding items. Called by the hotbar and the inventory screen.</summary>
    public static class ItemActions
    {
        static GameManager GM => GameManager.I;

        public static void Use(int slot)
        {
            var inv = GM.Inventory;
            var s = inv.Get(slot);
            if (s == null) return;
            switch (s.def)
            {
                case WeaponDefinition _:
                    GM.Weapons.ToggleSlot(slot);
                    break;
                case ConsumableDefinition c:
                    // a bandage with no wound, a splint with nothing broken: say so and keep it (never for the antiviral)
                    string why = GM.Stats.WhyNotUse(c);
                    if (why != null)
                    {
                        GameManager.Notify(why, UIStyles.Muted);
                        return;
                    }
                    // shown being eaten, drunk or wound round the arm; used up when the motion ends (ItemUser)
                    var user = ItemUser.Local;
                    if (user && c.useViewModel)
                    {
                        if (!user.Busy) user.Begin(c);
                        return;
                    }
                    GM.Stats.Consume(c);
                    inv.TakeAt(slot, 1);
                    string clip = c.useSound == UseSound.Drink ? "drink" : c.useSound == UseSound.Bandage ? "bandage" : c.useSound == UseSound.Pills ? "pickup" : "eat";
                    AudioFX.Play2D(clip, 0.7f);
                    GameManager.Notify($"Used {c.displayName}", UIStyles.Green);
                    break;
                case PlaceableDefinition p:
                    var placer = GM.player.GetComponent<PlacementController>();
                    if (!placer) placer = GM.player.gameObject.AddComponent<PlacementController>();
                    placer.Begin(slot, p);
                    break;
                case BackpackDefinition _:
                    if (inv.WearBackpack(slot))
                    {
                        AudioFX.Play2D("bandage", 0.6f);
                        GameManager.Notify($"Wearing {inv.backpack.displayName} ({inv.Capacity} slots)", UIStyles.Green);
                    }
                    break;
                case BlueprintDefinition bp:
                {
                    int learned = GM.Skills ? GM.Skills.Learn(bp) : 0;
                    AudioFX.Play2D("pickup", 0.5f);
                    if (learned > 0)
                    {
                        inv.TakeAt(slot, 1);
                        GameManager.Notify($"Learned from {bp.displayName}: {RecipeNames(bp)}", UIStyles.Gold);
                    }
                    else GameManager.Notify($"You already know everything on {bp.displayName}.", UIStyles.Muted);
                    break;
                }
                case NoteDefinition note:
                {
                    bool fresh = GM.Skills && GM.Skills.Read(note);
                    AudioFX.Play2D("pickup", 0.5f);
                    GameManager.Notify(fresh ? $"Kept in your journal: {note.displayName}" : note.displayName, fresh ? UIStyles.Gold : UIStyles.Muted);
                    if (!string.IsNullOrEmpty(note.body)) GameManager.Notify(FirstLine(note.body), UIStyles.Text);
                    break;
                }
                case ToolDefinition tool when tool.kind == ToolKind.SleepingBag:
                    GM.Stats.Sleep();
                    break;
                // rework 3 (PLR004): the torch's quick-slot key or Use does what F does
                case ToolDefinition tool when tool.kind == ToolKind.Flashlight:
                    if (Flashlight.I) Flashlight.I.Toggle();
                    break;
                default:
                    GameManager.Notify($"{s.def.displayName} can't be used directly.", UIStyles.Muted);
                    break;
            }
        }

        static string RecipeNames(BlueprintDefinition bp)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var r in bp.teaches) if (r) sb.Append(sb.Length > 0 ? ", " : "").Append(r.DisplayName);
            return sb.ToString();
        }

        static string FirstLine(string text)
        {
            int nl = text.IndexOf('\n');
            string line = nl > 0 ? text.Substring(0, nl) : text;
            return line.Length > 140 ? line.Substring(0, 137) + "..." : line;
        }

        public static void Drop(int slot, bool all = true)
        {
            var inv = GM.Inventory;
            var s = inv.Get(slot);
            if (s == null) return;
            var taken = inv.TakeAt(slot, all ? int.MaxValue : 1);
            var cam = GM.Player.cam.transform;
            Vector3 pos = GM.Player.transform.position + GM.Player.transform.forward * 1.1f + Vector3.up * 0.8f;
            WorldItem.Spawn(taken, pos, Quaternion.Euler(0, cam.eulerAngles.y, 0), true);
            AudioFX.Play2D("ui", 0.5f);
        }

        // ------------------------------------------------------------------ repair (rules in WeaponCare)
        /// <summary>What a repair would use right now and how many you have (a bench repair may need several).</summary>
        public static ItemDefinition RepairMaterialFor(ItemStack s, out int have)
        {
            var p = WeaponCare.Plan(s);
            have = p.have;
            return p.material;
        }

        public static bool CanRepair(ItemStack s, out string reason)
        {
            var p = WeaponCare.Plan(s);
            reason = p.blocker;
            return p.blocker == null;
        }

        public static void Repair(int slot) => WeaponCare.Repair(GM.Inventory.Get(slot));

        // ------------------------------------------------------------------ upgrade (rework 2, at a workbench)
        public static bool CanUpgrade(ItemStack s, out string reason)
        {
            reason = WeaponCare.UpgradeBlocker(s, out _, out _);
            return reason == null;
        }

        public static void Upgrade(int slot) => WeaponCare.Upgrade(GM.Inventory.Get(slot));

        /// <summary>Breaks a weapon down at a bench for half its upgrade parts plus one (rework 2, the workbench's Scrap action, SUR14).</summary>
        public static bool CanScrap(ItemStack s, out string reason)
        {
            reason = WeaponCare.ScrapBlocker(s);
            return reason == null;
        }

        public static void Scrap(int slot) => WeaponCare.Scrap(slot);

        // ------------------------------------------------------------------ mods
        public static bool CanInstall(ItemStack weapon, ModDefinition mod, out string reason)
        {
            reason = null;
            if (weapon == null || !weapon.IsWeapon || mod == null) { reason = "Invalid"; return false; }
            if (mod.slot == ModSlot.Upgrade) { reason = "Upgrades are done at a workbench"; return false; }
            if (!mod.IsCompatible(weapon.Weapon)) { reason = $"Doesn't fit the {weapon.Weapon.displayName}"; return false; }
            var m = GM.Mastery;
            // taping a torch to a gun takes no skill; everything else needs the gunsmith unlock
            if (mod.slot != ModSlot.Light && !m.CanModify(weapon.Weapon)) { reason = $"Needs {weapon.Weapon.displayName} mastery {m.config.modUnlockLevel}"; return false; }
            return true;
        }

        public static void InstallMod(int weaponSlot, int modSlotIndex)
        {
            var inv = GM.Inventory;
            var weapon = inv.Get(weaponSlot);
            var modStack = inv.Get(modSlotIndex);
            var mod = modStack?.def as ModDefinition;
            if (!CanInstall(weapon, mod, out string reason)) { GameManager.Notify(reason, UIStyles.Muted); return; }
            var old = weapon.GetMod(mod.slot);
            inv.TakeAt(modSlotIndex, 1);
            if (old != null)
            {
                weapon.mods.Remove(old);
                if (inv.TryAdd(new ItemStack(old)) > 0) WorldItem.Spawn(new ItemStack(old), GM.Player.transform.position + Vector3.up, Quaternion.identity, true);
            }
            weapon.mods.Add(mod);
            if (weapon.ammo > weapon.MagSize) weapon.ammo = weapon.MagSize;
            AudioFX.Play2D("equip", 0.6f, 0.9f);
            GameManager.Notify($"Installed {mod.displayName} on {weapon.DisplayName}", UIStyles.Green);
            if (GM.Weapons.EquippedStack == weapon) GM.Weapons.RefreshModel();
            inv.NotifyChanged();
        }

        public static void RemoveMod(int weaponSlot, ModDefinition mod)
        {
            var inv = GM.Inventory;
            var weapon = inv.Get(weaponSlot);
            if (weapon == null || mod == null || !weapon.mods.Contains(mod)) return;
            if (mod.slot == ModSlot.Upgrade) { GameManager.Notify("An upgrade is part of the weapon now.", UIStyles.Muted); return; }
            if (mod.slot != ModSlot.Light && !GM.Mastery.CanModify(weapon.Weapon)) { GameManager.Notify($"Needs mastery {GM.Mastery.config.modUnlockLevel} to remove mods", UIStyles.Muted); return; }
            if (!inv.HasSpaceFor(mod)) { GameManager.Notify("No space for the mod", UIStyles.Muted); return; }
            weapon.mods.Remove(mod);
            inv.TryAdd(new ItemStack(mod));
            if (weapon.ammo > weapon.MagSize) { int extra = weapon.ammo - weapon.MagSize; weapon.ammo = weapon.MagSize; if (weapon.Weapon.ammo) inv.TryAdd(new ItemStack(weapon.Weapon.ammo, extra)); }
            AudioFX.Play2D("mag_out", 0.6f);
            if (GM.Weapons.EquippedStack == weapon) GM.Weapons.RefreshModel();
            inv.NotifyChanged();
        }

        public static void Unload(int weaponSlot)
        {
            var inv = GM.Inventory;
            var w = inv.Get(weaponSlot);
            if (w == null || !w.IsFirearm || w.ammo <= 0 || !w.Weapon.ammo) return;
            int left = inv.TryAdd(new ItemStack(w.Weapon.ammo, w.ammo));
            w.ammo = left;
            inv.NotifyChanged();
        }
    }
}

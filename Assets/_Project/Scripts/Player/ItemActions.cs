using UnityEngine;

namespace ZS
{
    /// <summary>Using, dropping, repairing and modding items. Called by the hotbar and the inventory screen.</summary>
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
                    if (c.stopsBleeding && !GM.Stats.bleeding && c.health <= 0f)
                    {
                        GameManager.Notify("You are not bleeding.", UIStyles.Muted);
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
                default:
                    GameManager.Notify($"{s.def.displayName} can't be used directly.", UIStyles.Muted);
                    break;
            }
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

        // ------------------------------------------------------------------ repair
        public static ItemDefinition RepairMaterialFor(ItemStack s, out int have)
        {
            have = 0;
            var db = GM.database;
            if (s == null || !s.IsWeapon) return null;
            if (s.IsFirearm)
            {
                var parts = db.Get("weapon_parts");
                have = GM.Inventory.Count(parts);
                return parts;
            }
            var tape = db.Get("duct_tape");
            var scrap = db.Get("scrap_metal");
            int t = GM.Inventory.Count(tape), sc = GM.Inventory.Count(scrap);
            if (t > 0) { have = t; return tape; }
            have = sc;
            return sc > 0 ? scrap : tape;
        }

        public static bool CanRepair(ItemStack s, out string reason)
        {
            reason = null;
            if (s == null || !s.IsWeapon) { reason = "Not a weapon"; return false; }
            // anyone can repair (weapons wear fast enough that locking it behind mastery left people stuck);
            // mastery still makes each repair restore more and the weapon wear slower
            if (s.durability >= 0.999f) { reason = "Already in perfect condition"; return false; }
            var mat = RepairMaterialFor(s, out int have);
            if (have <= 0) { reason = $"Needs {(mat ? mat.displayName : "materials")}"; return false; }
            return true;
        }

        public static void Repair(int slot)
        {
            var s = GM.Inventory.Get(slot);
            if (!CanRepair(s, out string reason)) { GameManager.Notify(reason, UIStyles.Muted); return; }
            var mat = RepairMaterialFor(s, out _);
            GM.Inventory.Remove(mat, 1);
            float amount = GM.Mastery.RepairAmount(s.Weapon) * (GM.Skills ? GM.Skills.RepairMultiplier : 1f);
            if (GM.Skills) GM.Skills.AddXp(Progression.RepairXp);
            s.durability = Mathf.Min(1f, s.durability + amount);
            AudioFX.Play2D("rack", 0.6f, 0.8f);
            GameManager.Notify($"Repaired {s.DisplayName} to {s.durability * 100f:0}%", UIStyles.Green);
            GM.Inventory.NotifyChanged();
        }

        // ------------------------------------------------------------------ mods
        public static bool CanInstall(ItemStack weapon, ModDefinition mod, out string reason)
        {
            reason = null;
            if (weapon == null || !weapon.IsWeapon || mod == null) { reason = "Invalid"; return false; }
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

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Slot-based inventory. Slots 0-4 are the hotbar (keys 1-5). A worn backpack adds extra slots.
    /// All changes go through methods here so they can be made network-authoritative later.
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        public const int HotbarSize = 5;
        public const int MaxCapacity = 40;

        public int baseSlots = 15;
        public BackpackDefinition backpack;
        // NonSerialized: Unity can't store null entries of a [Serializable] class, it would fill
        // every slot with an empty ItemStack and the inventory would look full.
        [NonSerialized] public ItemStack[] slots = new ItemStack[MaxCapacity];

        public event Action Changed;

        void Awake()
        {
            if (slots == null || slots.Length != MaxCapacity) slots = new ItemStack[MaxCapacity];
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && slots[i].def == null) slots[i] = null;
        }

        /// <summary>Slots from the Pack Mule skill.</summary>
        [System.NonSerialized] public int bonusSlots;
        public int Capacity => Mathf.Min(MaxCapacity, baseSlots + (backpack ? backpack.extraSlots : 0) + bonusSlots);

        public ItemStack Get(int i) => i >= 0 && i < slots.Length ? slots[i] : null;

        /// <summary>First slot that is inside the worn backpack (rework 2 encumbrance); the ones before are pockets and hands.</summary>
        public int BagSlotsStart => Mathf.Min(MaxCapacity, baseSlots + bonusSlots);
        public bool InBackpack(int i) => backpack && i >= BagSlotsStart && i < Capacity;

        /// <summary>Felt weight in kg: items packed in the worn backpack count less by its weight reduction, plus the
        /// bag itself (rework 2; `contents x (1 - WR) + bag`, with WR 0 by the master plan).</summary>
        public float CarriedWeight()
        {
            float total = 0f;
            float wr = backpack ? Mathf.Clamp01(backpack.weightReduction) : 0f;
            for (int i = 0; i < Capacity; i++)
            {
                var s = slots[i];
                if (s == null || s.def == null) continue;
                total += s.Weight * (InBackpack(i) ? 1f - wr : 1f);
            }
            if (backpack) total += backpack.Weight;
            return total;
        }

        public void NotifyChanged() => Changed?.Invoke();

        /// <summary>Adds as much of the stack as fits. Returns how many items did NOT fit.</summary>
        public int TryAdd(ItemStack stack)
        {
            if (stack == null || stack.def == null) return 0;
            int remaining = stack.amount;
            var def = stack.def;
            if (def.Stackable)
            {
                for (int i = 0; i < Capacity && remaining > 0; i++)
                {
                    var s = slots[i];
                    if (s == null || s.def != def || s.amount >= def.maxStack) continue;
                    int add = Mathf.Min(def.maxStack - s.amount, remaining);
                    s.amount += add;
                    remaining -= add;
                }
            }
            while (remaining > 0)
            {
                int slot = FindEmptySlot(def is WeaponDefinition);
                if (slot < 0) break;
                var copy = stack.Clone();
                copy.amount = def.Stackable ? Mathf.Min(def.maxStack, remaining) : 1;
                slots[slot] = copy;
                remaining -= copy.amount;
            }
            if (remaining != stack.amount) Changed?.Invoke();
            return remaining;
        }

        int FindEmptySlot(bool preferHotbar)
        {
            if (preferHotbar)
                for (int i = 0; i < HotbarSize && i < Capacity; i++) if (slots[i] == null) return i;
            for (int i = HotbarSize; i < Capacity; i++) if (slots[i] == null) return i;
            for (int i = 0; i < HotbarSize && i < Capacity; i++) if (slots[i] == null) return i;
            return -1;
        }

        public bool HasSpaceFor(ItemDefinition def)
        {
            if (def.Stackable)
                for (int i = 0; i < Capacity; i++) if (slots[i] != null && slots[i].def == def && slots[i].amount < def.maxStack) return true;
            return FindEmptySlot(false) >= 0;
        }

        public int Count(ItemDefinition def)
        {
            if (!def) return 0;
            int n = 0;
            for (int i = 0; i < Capacity; i++) if (slots[i] != null && slots[i].def == def) n += slots[i].amount;
            return n;
        }

        /// <summary>Removes up to amount of an item type. Returns how many were removed.</summary>
        public int Remove(ItemDefinition def, int amount)
        {
            int removed = 0;
            for (int i = Capacity - 1; i >= 0 && removed < amount; i--)
            {
                var s = slots[i];
                if (s == null || s.def != def) continue;
                int take = Mathf.Min(s.amount, amount - removed);
                s.amount -= take;
                removed += take;
                if (s.amount <= 0) slots[i] = null;
            }
            if (removed > 0) Changed?.Invoke();
            return removed;
        }

        public ItemStack TakeAt(int index, int amount = int.MaxValue)
        {
            var s = Get(index);
            if (s == null) return null;
            if (amount >= s.amount)
            {
                slots[index] = null;
                Changed?.Invoke();
                return s;
            }
            var part = s.Clone();
            part.amount = amount;
            s.amount -= amount;
            Changed?.Invoke();
            return part;
        }

        public void Swap(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= Capacity || b >= Capacity) return;
            var sa = slots[a];
            var sb = slots[b];
            // merge same stackables
            if (sa != null && sb != null && sa.def == sb.def && sa.def.Stackable && sb.amount < sb.def.maxStack)
            {
                int add = Mathf.Min(sb.def.maxStack - sb.amount, sa.amount);
                sb.amount += add;
                sa.amount -= add;
                if (sa.amount <= 0) slots[a] = null;
            }
            else
            {
                slots[a] = sb;
                slots[b] = sa;
            }
            Changed?.Invoke();
        }

        public int IndexOf(ItemStack s)
        {
            if (s == null) return -1;
            for (int i = 0; i < slots.Length; i++) if (slots[i] == s) return i;
            return -1;
        }

        /// <summary>Wear the backpack in this slot. The old one swaps into its place.</summary>
        public bool WearBackpack(int index)
        {
            var s = Get(index);
            if (s == null || !(s.def is BackpackDefinition bp)) return false;
            if (backpack && backpack.extraSlots >= bp.extraSlots)
            {
                GameManager.Notify("Your current backpack is already as big.", UIStyles.Muted);
                return false;
            }
            slots[index] = backpack ? new ItemStack(backpack) : null;
            backpack = bp;
            Changed?.Invoke();
            return true;
        }

        public List<ItemStack> TakeAll()
        {
            var list = new List<ItemStack>();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) list.Add(slots[i]);
                slots[i] = null;
            }
            if (backpack) list.Add(new ItemStack(backpack));
            backpack = null;
            Changed?.Invoke();
            return list;
        }
    }
}

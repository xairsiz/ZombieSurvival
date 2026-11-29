using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    [CreateAssetMenu(menuName = "Zombie Survival/Loot Table", fileName = "LootTable")]
    public class LootTable : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public ItemDefinition item;
            public float weight = 1f;
            public int minAmount = 1;
            public int maxAmount = 1;
        }

        public List<Entry> entries = new List<Entry>();

        public ItemStack Roll()
        {
            float total = 0f;
            foreach (var e in entries) if (e.item) total += Mathf.Max(0f, e.weight);
            if (total <= 0f) return null;
            float r = UnityEngine.Random.value * total;
            foreach (var e in entries)
            {
                if (!e.item) continue;
                r -= Mathf.Max(0f, e.weight);
                if (r <= 0f) return CreateStack(e);
            }
            return CreateStack(entries[entries.Count - 1]);
        }

        public static ItemStack CreateStack(Entry e)
        {
            int amount = Mathf.Clamp(UnityEngine.Random.Range(e.minAmount, e.maxAmount + 1), 1, Mathf.Max(1, e.item.maxStack));
            var stack = new ItemStack(e.item, amount);
            if (e.item is WeaponDefinition w)
            {
                // scavenged weapons are worn and partly loaded
                stack.durability = UnityEngine.Random.Range(0.3f, 0.9f);
                stack.ammo = w.IsFirearm ? UnityEngine.Random.Range(0, w.magSize / 2 + 1) : 0;
            }
            return stack;
        }
    }
}

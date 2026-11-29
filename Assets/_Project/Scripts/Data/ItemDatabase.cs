using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    [CreateAssetMenu(menuName = "Zombie Survival/Item Database", fileName = "ItemDatabase")]
    public class ItemDatabase : ScriptableObject
    {
        public List<ItemDefinition> items = new List<ItemDefinition>();
        public WeaponDefinition fists;

        Dictionary<string, ItemDefinition> lookup;

        public ItemDefinition Get(string id)
        {
            if (lookup == null || lookup.Count == 0)
            {
                lookup = new Dictionary<string, ItemDefinition>();
                foreach (var i in items) if (i != null && !string.IsNullOrEmpty(i.id)) lookup[i.id] = i;
            }
            return id != null && lookup.TryGetValue(id, out var d) ? d : null;
        }

        public T Get<T>(string id) where T : ItemDefinition => Get(id) as T;

        public IEnumerable<WeaponDefinition> Weapons
        {
            get { foreach (var i in items) if (i is WeaponDefinition w) yield return w; }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Anything you can search: cabinets, fridges, car trunks, zombie bodies...
    /// Hold E to search the first time (rolls the loot), then it opens a storage tab next to your inventory.
    /// Items stay inside until taken. The container refills after respawnSeconds while you're away.
    /// </summary>
    public class LootContainer : MonoBehaviour, IInteractable
    {
        public LootTable table;
        public string containerName = "Cabinet";
        public int minItems = 1;
        public int maxItems = 3;
        [Range(0, 1)] public float emptyChance = 0.15f;
        [Tooltip("Extra chance that a search also turns up Weapon Parts (for crafting/repairs)")]
        [Range(0, 1)] public float weaponPartsChance = 0.07f;
        public float searchTime = 1.2f;
        public float respawnSeconds = 600f;
        [Min(1)] public int capacity = 12;
        public bool respawns = true;
        [Tooltip("Always in here on the first search, before any random rolls (the safehouse starter crate)")]
        public List<ItemDefinition> alwaysContains = new List<ItemDefinition>();

        [NonSerialized] public List<ItemStack> items = new List<ItemStack>();

        public bool Searched { get; private set; }
        public event Action Changed;
        float searchedAt;
        int restocks;

        public float HoldTime => Searched ? 0f : searchTime * (PlayerSkills.Local ? PlayerSkills.Local.SearchTimeMultiplier : 1f);
        public virtual bool CanInteract => true;

        public string GetPrompt()
        {
            if (!Searched) return $"Hold [E] Search {containerName}";
            return items.Count == 0 ? $"[E] {containerName} (empty)" : $"[E] Open {containerName} ({items.Count})";
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!Searched) Generate();
            if (GameManager.I) GameManager.I.OpenContainer(this);
        }

        /// <summary>Rolls the contents. Called on first search (and again after a respawn).</summary>
        public virtual void Generate()
        {
            Searched = true;
            searchedAt = Time.time;
            items.Clear();
            NoiseSystem.Emit(transform.position, 3f);
            if (restocks == 0) foreach (var def in alwaysContains) if (def) Add(new ItemStack(def, 1));
            int count = !table || UnityEngine.Random.value < emptyChance ? 0 : UnityEngine.Random.Range(minItems, maxItems + 1);
            // the preset's loot dial (Story x1.5, Hardcore x0.6), rounded by chance so small counts still scale
            if (count > 0 && !Mathf.Approximately(LootRules.CountMultiplier, 1f))
            {
                float scaled = count * LootRules.CountMultiplier;
                count = Mathf.FloorToInt(scaled) + (UnityEngine.Random.value < scaled - Mathf.Floor(scaled) ? 1 : 0);
            }
            var skills = PlayerSkills.Local;
            if (table && skills && UnityEngine.Random.value < skills.ExtraFindChance) count++;    // Keen Eye
            // a restock is a thin one (rework 2: 30% of a first search)
            if (restocks > 0 && count > 0) count = Mathf.Max(1, Mathf.RoundToInt(count * LootRules.RestockShare));
            // search XP only for the first search (rework 2: 1, not 3, and no farming restocks)
            if (skills && restocks == 0) skills.AddXp(Progression.SearchXp);
            for (int i = 0; i < count; i++)
            {
                var s = table.Roll();
                if (s != null) Add(s);
            }
            // the part of the map has its own finds (rework 2: the funfair's holiday-camp keepsakes)
            if (!(this is CorpseLoot) && RegionLoot.RollExtra(transform.position) is ItemStack local) Add(local);
            var gm = GameManager.I;
            if (gm && gm.database && UnityEngine.Random.value < weaponPartsChance)
            {
                var parts = gm.database.Get("weapon_parts");
                if (parts) Add(new ItemStack(parts, 1));
            }
            if (items.Count == 0) GameManager.NotifyThrottled($"{containerName}: nothing useful.", UIStyles.Muted);
            Changed?.Invoke();
        }

        /// <summary>Puts a stack in (merging with matching stacks). Returns how many did not fit.</summary>
        public int Add(ItemStack s)
        {
            if (s == null || s.def == null) return 0;
            int remaining = s.amount;
            if (s.def.Stackable)
            {
                foreach (var e in items)
                {
                    if (remaining <= 0) break;
                    if (e.def != s.def || e.amount >= e.def.maxStack) continue;
                    int add = Mathf.Min(e.def.maxStack - e.amount, remaining);
                    e.amount += add;
                    remaining -= add;
                }
            }
            while (remaining > 0 && items.Count < capacity)
            {
                var c = s.Clone();
                c.amount = s.def.Stackable ? Mathf.Min(s.def.maxStack, remaining) : 1;
                items.Add(c);
                remaining -= c.amount;
            }
            Changed?.Invoke();
            return remaining;
        }

        public ItemStack TakeAt(int index)
        {
            if (index < 0 || index >= items.Count) return null;
            var s = items[index];
            items.RemoveAt(index);
            Changed?.Invoke();
            return s;
        }

        public void NotifyChanged() => Changed?.Invoke();

        protected void MarkSearched()
        {
            Searched = true;
            searchedAt = Time.time;
        }

        protected virtual void Update()
        {
            // rework 2 (master plan SUR7): homes never restock; shops, stations and bases do after 7 in-game days if
            // you are not near (it was 10 real minutes for everything)
            if (!respawns || !Searched || (table && !LootRules.Restocks(table.tier)) || Time.time < searchedAt + LootRules.RestockDelay(respawnSeconds)) return;
            var gm = GameManager.I;
            if (gm && gm.Player && Vector3.Distance(gm.Player.transform.position, transform.position) < 50f) return;
            if (gm && gm.OpenedContainer == this) return;
            Searched = false;
            restocks++;
            items.Clear();
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.5f, Vector3.one * 0.6f);
        }
    }
}

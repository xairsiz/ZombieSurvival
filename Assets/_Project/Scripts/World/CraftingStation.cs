using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A workbench (or better) in the world. Press E to open crafting at this station's tier.
    /// Standing near one also unlocks its recipes in the inventory's crafting tab.
    /// </summary>
    public class CraftingStation : MonoBehaviour, IInteractable
    {
        public static readonly List<CraftingStation> All = new List<CraftingStation>();

        public StationTier tier = StationTier.Workbench;
        public string stationName = "Workbench";
        [Tooltip("How close you have to be to use it")] public float useRange = 3.5f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public string GetPrompt() => $"[E] Use {stationName}";
        public float HoldTime => 0f;
        public bool CanInteract => true;

        public void Interact(PlayerInteractor interactor)
        {
            var gm = GameManager.I;
            if (gm) gm.OpenStation(this);
        }

        /// <summary>Best station tier within reach of a position.</summary>
        public static StationTier BestTierNear(Vector3 pos, out CraftingStation best)
        {
            best = null;
            var tier = StationTier.Hands;
            foreach (var s in All)
            {
                if (!s) continue;
                if ((s.transform.position - pos).sqrMagnitude > s.useRange * s.useRange) continue;
                if (s.tier >= tier) { tier = s.tier; best = s; }
            }
            return tier;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, useRange);
        }
    }
}

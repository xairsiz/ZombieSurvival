using UnityEngine;

namespace ZS
{
    public enum ToolKind { SleepingBag }

    /// <summary>A kept tool with one job (rework 2): the sleeping bag. Used from the inventory, never used up.</summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Tool", fileName = "Tool")]
    public class ToolDefinition : ItemDefinition
    {
        public ToolKind kind;

        public override string GetStatsText() => kind == ToolKind.SleepingBag
            ? "Use it to sleep where you are, when nothing is close. You wake where you last slept after you die."
            : "";
    }
}

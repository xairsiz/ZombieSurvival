using UnityEngine;

namespace ZS
{
    // new values go at the end: assets store the index
    public enum ToolKind { SleepingBag, Flashlight }

    /// <summary>A kept tool with one job (rework 2): the sleeping bag; and since rework 3 the torch (PLR004), which
    /// was a melee weapon before. Used from the inventory, never used up.</summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Tool", fileName = "Tool")]
    public class ToolDefinition : ItemDefinition
    {
        public ToolKind kind;

        public override string GetStatsText()
        {
            switch (kind)
            {
                case ToolKind.SleepingBag: return "Use it to sleep where you are, when nothing is close. You wake where you last slept after you die.";
                case ToolKind.Flashlight: return "Clipped to your jacket while you carry it. F switches it on or off, whatever is in your hands.";
                default: return "";
            }
        }
    }
}

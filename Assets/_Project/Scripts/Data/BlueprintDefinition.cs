using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A blueprint found in the world (rework 2): reading it teaches its recipes for good, like the blueprints that sit
    /// on a shelf next to a workbench in Dead Island. The knowledge stays with the character through death (it is saved
    /// in skills.json); the paper is used up.
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Blueprint", fileName = "Blueprint")]
    public class BlueprintDefinition : ItemDefinition
    {
        public List<RecipeDefinition> teaches = new List<RecipeDefinition>();

        public override string GetStatsText()
        {
            var sb = new System.Text.StringBuilder("Read it to learn: ");
            bool first = true;
            foreach (var r in teaches)
            {
                if (!r) continue;
                sb.Append(first ? "" : ", ").Append(r.DisplayName);
                first = false;
            }
            return sb.ToString();
        }
    }
}

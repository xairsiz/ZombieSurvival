using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>Every recipe in the game. Lives at Resources/RecipeBook so the crafting system can load it.</summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Recipe Book", fileName = "RecipeBook")]
    public class RecipeBook : ScriptableObject
    {
        public List<RecipeDefinition> recipes = new List<RecipeDefinition>();
    }
}

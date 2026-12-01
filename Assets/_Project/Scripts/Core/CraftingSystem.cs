using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Crafting rules: what you can craft right now (station tier nearby, ingredients, mastery) and the one
    /// active craft. Ingredients are taken when a craft starts and refunded if it's cancelled (or you walk
    /// away from the station it needs). Recipes come from Resources/RecipeBook.
    /// </summary>
    public class CraftingSystem : MonoBehaviour
    {
        public static CraftingSystem I { get; private set; }

        public RecipeBook book;
        [Tooltip("Crafting speed multiplier (1 = recipe time)")] public float speed = 1f;

        public RecipeDefinition Active { get; private set; }
        public float Progress => Active ? Mathf.Clamp01(timer / Duration(Active)) : 0f;

        /// <summary>Seconds a recipe takes for you now (the Crafting skill speeds it up).</summary>
        public static float Duration(RecipeDefinition r) => r ? r.craftSeconds * (PlayerSkills.Local ? PlayerSkills.Local.CraftTimeMultiplier(r) : 1f) : 0f;
        public IReadOnlyList<RecipeDefinition> Recipes => book ? book.recipes : (IReadOnlyList<RecipeDefinition>)System.Array.Empty<RecipeDefinition>();

        float timer;
        CraftingStation activeStation;

        void Awake()
        {
            I = this;
            if (!book) book = Resources.Load<RecipeBook>("RecipeBook");
        }

        void OnDestroy() { if (I == this) I = null; }

        GameManager GM => GameManager.I;

        /// <summary>Best station tier you can use right now: the opened station, or any station within reach.</summary>
        public StationTier AvailableTier(out CraftingStation station)
        {
            station = null;
            if (!GM || !GM.player) return StationTier.Hands;
            var tier = CraftingStation.BestTierNear(GM.player.transform.position, out station);
            if (GM.OpenedStation && GM.OpenedStation.tier >= tier) { tier = GM.OpenedStation.tier; station = GM.OpenedStation; }
            return tier;
        }

        public int HighestMastery()
        {
            int best = 0;
            if (GM && GM.Mastery && GM.database)
                foreach (var w in GM.database.Weapons) best = Mathf.Max(best, GM.Mastery.GetLevel(w));
            return best;
        }

        /// <summary>Mastery, a found blueprint and the level of its trade (rework 2) all have to allow it.</summary>
        public bool Knows(RecipeDefinition r) => (r.requiredMastery <= 0 || HighestMastery() >= r.requiredMastery) && HasBlueprint(r) && HasSkill(r);

        // both gates have a WorldRules switch (RC17)
        public static bool HasBlueprint(RecipeDefinition r) => !r.needsBlueprint || !WorldRules.Active.blueprintGatesOn || (PlayerSkills.Local && PlayerSkills.Local.KnowsBlueprintFor(r));
        public static bool HasSkill(RecipeDefinition r) => r.requiredSkill <= 0 || !WorldRules.Active.tradeGatesOn || (PlayerSkills.Local ? PlayerSkills.Local.PracticeLevel(PlayerSkills.TradeOf(r)) : 0) >= r.requiredSkill;

        public bool HasIngredients(RecipeDefinition r)
        {
            foreach (var ing in r.ingredients)
                if (ing.item && GM.Inventory.Count(ing.item) < ing.amount) return false;
            return true;
        }

        /// <summary>Why a recipe can't be crafted right now (null = it can).</summary>
        public string Blocker(RecipeDefinition r)
        {
            if (!r || !r.output) return "Broken recipe";
            if (Active) return "Already crafting";
            if (!HasBlueprint(r)) return "Needs its blueprint: look near workbenches";
            if (!HasSkill(r)) return $"Needs {PlayerSkills.PracticeName(PlayerSkills.TradeOf(r))} {r.requiredSkill}";
            if (!Knows(r)) return $"Needs mastery {r.requiredMastery} with any weapon";
            if (AvailableTier(out _) < r.station) return $"Needs a {RecipeDefinition.TierName(r.station)}";
            if (!HasIngredients(r)) return "Missing materials";
            return null;
        }

        public bool Begin(RecipeDefinition r)
        {
            string why = Blocker(r);
            if (why != null)
            {
                GameManager.NotifyThrottled(why, UIStyles.Red);
                AudioFX.Play2D("ui_error", 0.6f);
                return false;
            }
            foreach (var ing in r.ingredients) if (ing.item) GM.Inventory.Remove(ing.item, ing.amount);
            Active = r;
            timer = 0f;
            AvailableTier(out activeStation);
            if (r.station == StationTier.Hands) activeStation = null;
            AudioFX.Play2D(r.station == StationTier.Hands ? "craft_hands" : "craft_bench", 0.7f);
            return true;
        }

        public void Cancel(string reason = null)
        {
            if (!Active) return;
            foreach (var ing in Active.ingredients)
                if (ing.item) Give(ing.item, ing.amount);
            if (reason != null) GameManager.Notify(reason, UIStyles.Muted);
            Active = null;
            timer = 0f;
        }

        void Update()
        {
            if (!Active || !GM || !GM.player) return;
            if (GM.Stats && GM.Stats.IsDead) { Cancel(); return; }
            // station recipes need you to stay at the station
            if (activeStation && Vector3.Distance(activeStation.transform.position, GM.player.transform.position) > activeStation.Reach + 1f)
            {
                Cancel($"Crafting cancelled: you left the {activeStation.stationName}");
                return;
            }
            timer += Time.deltaTime * speed;
            if (timer < Duration(Active)) return;
            var done = Active;
            Active = null;
            timer = 0f;
            var skills = PlayerSkills.Local;
            // Gunsmithing 2 and 4: a round or two more from every batch (SUR13)
            int bonus = skills && done.category == RecipeCategory.Ammo ? skills.AmmoBonus : 0;
            Give(done.output, done.outputAmount + bonus);
            AudioFX.Play2D("craft_done", 0.8f);
            GameManager.Notify($"Crafted {done.DisplayName}", UIStyles.Green);
            if (skills)
            {
                skills.AddXp(Progression.CraftXp);
                skills.Practice(PlayerSkills.TradeOf(done), done.PracticeXp);
            }
        }

        /// <summary>Adds items to the inventory; whatever doesn't fit is dropped at your feet.</summary>
        void Give(ItemDefinition def, int amount)
        {
            while (amount > 0)
            {
                int n = Mathf.Min(amount, Mathf.Max(1, def.maxStack));
                amount -= n;
                var s = new ItemStack(def, n) { durability = 1f };
                if (def is WeaponDefinition w && w.IsFirearm) s.ammo = 0;
                int left = GM.Inventory.TryAdd(s);
                if (left > 0)
                {
                    var p = GM.player.transform.position + GM.player.transform.forward * 0.8f + Vector3.up * 0.8f;
                    WorldItem.Spawn(new ItemStack(def, left) { durability = 1f }, p, Quaternion.identity, true);
                    GameManager.NotifyThrottled("Inventory full: dropped on the ground", UIStyles.Orange);
                }
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// What you carried when you died, in one bag where you fell (rework 2: the corpse run made better, not harsher).
    /// It never refills, never despawns while it holds anything, and goes once emptied. If the zombie infection
    /// killed you, one of them gets up beside it half a minute later.
    /// </summary>
    public class DeathStash : LootContainer
    {
        public static readonly List<DeathStash> All = new List<DeathStash>();

        public string diedOf = "";
        public int day;
        float turnAt = -1f, emptySince = -1f, bornClock, bornTime;

        /// <summary>In-game hours since the clock started: day and hour together.</summary>
        static float ClockHours => DayNightCycle.I ? DayNightCycle.I.Day * 24f + DayNightCycle.I.Hour : Time.time * SurvivalRules.FallbackHoursPerSecond;

        /// <summary>In-game hours this body has lain here.</summary>
        public float AgeHours => DayNightCycle.I ? ClockHours - bornClock : (Time.time - bornTime) * SurvivalRules.FallbackHoursPerSecond;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public override bool CanInteract => true;
        public override void Generate() { MarkSearched(); NotifyChanged(); }

        public static DeathStash Create(Vector3 at, List<ItemStack> stacks, string cause, bool turned)
        {
            var gm = GameManager.I;
            Vector3 p = at;
            if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) p = hit.point;
            var go = new GameObject("Your body");
            go.layer = Layers.Interactable;
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            // the bag you dropped: the worn backpack if there was one
            BackpackDefinition look = null;
            foreach (var s in stacks) if (s?.def is BackpackDefinition b) { look = b; break; }
            if (!look && gm && gm.database) look = gm.database.Get<BackpackDefinition>("backpack_daypack");
            if (look)
            {
                var visual = ItemModelFactory.Build(look);
                foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Destroy(c);
                visual.transform.SetParent(go.transform, false);
                visual.transform.localRotation = Quaternion.Euler(0f, 0f, 80f);
                ModelBuilder.SetLayerRecursive(visual, Layers.Interactable);
            }
            var col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(0.7f, 0.5f, 0.7f);
            col.center = new Vector3(0f, 0.25f, 0f);
            var st = go.AddComponent<DeathStash>();
            st.containerName = "Your body";
            st.respawns = false;
            st.capacity = 64;
            st.emptyChance = 0f;
            st.weaponPartsChance = 0f;
            st.diedOf = cause;
            st.day = DayNightCycle.I ? DayNightCycle.I.Day : 1;
            foreach (var s in stacks) if (s != null && s.def) st.Add(s);
            st.MarkSearched();
            st.bornClock = ClockHours;
            st.bornTime = Time.time;
            if (turned) st.turnAt = Time.time + SurvivalRules.TurnSeconds;
            return st;
        }

        protected override void Update()
        {
            if (turnAt > 0f && Time.time >= turnAt)
            {
                turnAt = -1f;
                if (NavMesh.SamplePosition(transform.position, out var nh, 3f, NavMesh.AllAreas))
                {
                    Zombie.Spawn(ZombieVariant.Walker, nh.position, transform.rotation, null);
                    GameManager.Notify("Something got up where you fell.", UIStyles.Red);
                }
            }
            var gm = GameManager.I;
            // the body lasts three in-game days (Story: for good, Hardcore: a week), then it and what's on it are gone
            if (AgeHours > SurvivalRules.BodyPersistHours && !(gm && gm.OpenedContainer == this)) { Destroy(gameObject); return; }
            // emptied and closed: the bag goes after a little while
            if (items.Count == 0 && turnAt < 0f && !(gm && gm.OpenedContainer == this))
            {
                if (emptySince < 0f) emptySince = Time.time;
                else if (Time.time - emptySince > 5f) Destroy(gameObject);
            }
            else emptySince = -1f;
        }
    }
}

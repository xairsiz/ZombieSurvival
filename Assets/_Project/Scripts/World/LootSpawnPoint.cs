using UnityEngine;

namespace ZS
{
    /// <summary>Spawns a random item from a loot table here, and respawns it later when the player is away.</summary>
    public class LootSpawnPoint : MonoBehaviour
    {
        public LootTable table;
        [Range(0, 1)] public float spawnChance = 0.7f;
        public float respawnSeconds = 420f;
        public float minPlayerDistanceToRespawn = 45f;
        [Tooltip("Keep the item exactly here (on a shelf) instead of dropping it to the floor below")] public bool exact;
        [Tooltip("Random turn in degrees either way")] public float yawJitter = 40f;

        WorldItem current;
        float respawnAt;
        float nextCheck;

        void Start()
        {
            nextCheck = Time.time + Random.Range(0f, 3f);
            TrySpawn();
        }

        void Update()
        {
            if (current || Time.time < nextCheck) return;
            nextCheck = Time.time + 4f;
            // rework 2 (master plan SUR7): a home's shelf never refills; others after 7 in-game days, thinly
            if (rolled && table && !LootRules.Restocks(table.tier)) return;
            if (Time.time < respawnAt) return;
            var gm = GameManager.I;
            if (gm && gm.Player && Vector3.Distance(gm.Player.transform.position, transform.position) < minPlayerDistanceToRespawn) return;
            TrySpawn();
        }

        bool rolled;

        public void OnTaken()
        {
            current = null;
            respawnAt = Time.time + LootRules.RestockDelay(respawnSeconds);
        }

        void TrySpawn()
        {
            float chance = rolled ? spawnChance * LootRules.RestockShare : spawnChance;
            rolled = true;
            if (!table || Random.value > chance)
            {
                respawnAt = Time.time + LootRules.RestockDelay(respawnSeconds);
                return;
            }
            var s = table.Roll();
            if (s == null) return;
            current = WorldItem.Spawn(s, transform.position, transform.rotation * Quaternion.Euler(0, Random.Range(-yawJitter, yawJitter), 0), false, !exact);
            if (current) current.origin = this;
            if (current && exact) LayAlong(current.transform);
        }

        /// <summary>
        /// Turns a long item so it lies along this spot's forward axis (the length of the shelf). Guns are modelled
        /// along Z and bats, crowbars and machetes along X, so the same turn does not suit both: measure, don't assume.
        /// </summary>
        static void LayAlong(Transform item)
        {
            float x = 0f, z = 0f;
            foreach (var mf in item.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.sharedMesh) continue;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 local = item.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    x = Mathf.Max(x, Mathf.Abs(local.x));
                    z = Mathf.Max(z, Mathf.Abs(local.z));
                }
            }
            if (x > z * 1.1f) item.rotation *= Quaternion.Euler(0f, 90f, 0f);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.1f, Vector3.one * 0.2f);
        }
    }
}

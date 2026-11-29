using System.Collections;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A body that was already lying in the street when you got there. The map used to bake these from the old
    /// box-model zombie (fourth playtest: "the corpses on the ground use the old models"). Now the marker spawns a
    /// real zombie model when you come near and drops it as a ragdoll, so it looks like every zombie you kill and
    /// rests on the road like they do. It stays for the rest of the session and can be searched.
    /// </summary>
    public class CorpseProp : MonoBehaviour
    {
        public ZombieVariant variant = ZombieVariant.Walker;
        public float spawnDistance = 90f;

        static float nextSpawnAt;   // at most one body per frame-ish, so walking into a street full of them doesn't hitch
        bool spawned;
        float nextCheck;

        void Update()
        {
            if (spawned || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.75f + Random.value * 0.5f;
            var gm = GameManager.I;
            if (!gm || !gm.Player || gm.InMenu) return;
            if ((gm.Player.transform.position - transform.position).sqrMagnitude > spawnDistance * spawnDistance) return;
            if (Time.unscaledTime < nextSpawnAt) return;
            nextSpawnAt = Time.unscaledTime + 0.05f;
            spawned = true;
            StartCoroutine(SpawnBody());
        }

        IEnumerator SpawnBody()
        {
            var z = Zombie.Spawn(variant, transform.position + Vector3.up * 0.05f, transform.rotation, null);
            if (!z) yield break;
            yield return null;   // let the zombie set itself up before it dies
            if (z && !z.IsDead) z.LieDead(transform.forward * Random.Range(0.3f, 1.2f));
            enabled = false;
        }
    }
}

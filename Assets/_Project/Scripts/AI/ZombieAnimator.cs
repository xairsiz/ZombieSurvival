using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>Procedural shamble: swinging legs, reaching arms, lurching torso, lolling head.</summary>
    public class ZombieAnimator : MonoBehaviour
    {
        public Zombie zombie;
        public CharacterRig rig;

        NavMeshAgent agent;
        float phase, seed, armBlend;
        Vector3 bodyBase;

        void Start()
        {
            agent = GetComponent<NavMeshAgent>();
            seed = Random.value * 100f;
            if (rig) bodyBase = rig.body.localPosition;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        void LateUpdate()
        {
            if (!rig || !zombie) return;
            float dt = Time.deltaTime;
            var cam = Camera.main;
            if (cam && (cam.transform.position - transform.position).sqrMagnitude > 80f * 80f) return;

            if (zombie.IsDead && GetComponent<ZombieRagdoll>()) return; // physics owns the body now
            if (zombie.IsDead)
            {
                rig.armL.localRotation = Quaternion.Slerp(rig.armL.localRotation, Quaternion.Euler(-160f, 0f, -20f), dt * 4f);
                rig.armR.localRotation = Quaternion.Slerp(rig.armR.localRotation, Quaternion.Euler(-160f, 0f, 20f), dt * 4f);
                return;
            }

            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            bool runner = zombie.variant == ZombieVariant.Runner;
            bool brute = zombie.variant == ZombieVariant.Brute;
            float move = Mathf.Clamp01(speed / 1.2f);
            float t = Time.time + seed;

            phase += dt * (2.6f + speed * (runner ? 2.6f : 2.2f)) * (brute ? 0.8f : 1f);
            float s = Mathf.Sin(phase);

            // legs
            float legAmp = (runner ? 42f : 32f) * move;
            rig.legL.localRotation = Quaternion.Euler(s * legAmp, 0f, 0f);
            rig.legR.localRotation = Quaternion.Euler(-s * legAmp, 0f, 0f);
            rig.body.localPosition = bodyBase + Vector3.up * (Mathf.Abs(Mathf.Cos(phase)) * 0.05f * move - 0.02f * move);

            // torso
            float lean = 8f + move * (runner ? 26f : 12f) + Mathf.Sin(t * 0.7f) * 3f;
            float sway = Mathf.Sin(phase) * 7f * move + Mathf.Sin(t * 0.8f) * 4f;
            float twist = s * 9f * move;
            lean -= zombie.StaggerAnim * 32f;
            rig.torso.localRotation = Quaternion.Euler(lean, twist, sway);

            // arms
            bool chasing = zombie.IsChasing;
            armBlend = Mathf.MoveTowards(armBlend, chasing || move > 0.3f ? 1f : 0.35f, dt * 2f);
            float reachL, reachR, spreadL = -8f, spreadR = 8f;
            if (runner && chasing)
            {
                reachL = -45f + s * 55f;
                reachR = -45f - s * 55f;
            }
            else
            {
                reachL = Mathf.Lerp(-15f, -82f + Mathf.Sin(t * 1.3f) * 10f, armBlend);
                reachR = Mathf.Lerp(-10f, -76f + Mathf.Cos(t * 1.1f) * 10f, armBlend);
            }
            if (zombie.AttackAnim >= 0f)
            {
                float a = zombie.AttackAnim;
                float target;
                if (a < 0.42f) target = Mathf.Lerp(-80f, -165f, Ease(a / 0.42f));          // raise arms
                else if (a < 0.62f) target = Mathf.Lerp(-165f, -35f, Ease((a - 0.42f) / 0.2f)); // slam down
                else target = Mathf.Lerp(-35f, -80f, Ease((a - 0.62f) / 0.38f));            // recover
                reachL = reachR = target;
                spreadL = -4f; spreadR = 4f;
            }
            rig.armL.localRotation = Quaternion.Euler(reachL, 0f, spreadL);
            rig.armR.localRotation = Quaternion.Euler(reachR, 0f, spreadR);

            // head lolls around
            float tilt = Mathf.Sin(t * 0.9f) * 14f + 6f;
            float nod = Mathf.Sin(t * 1.7f) * 6f + 6f - lean * 0.4f;
            rig.head.localRotation = Quaternion.Euler(nod, Mathf.Sin(t * 0.5f) * 15f, tilt);
        }
    }
}

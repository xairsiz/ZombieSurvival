using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// How a zombie's body answers being hit (remaster; research "Character animation" E15-E17 and actions 5, 7, 8):
    ///  - a wound where the hit landed, parented to that bone (up to six; the oldest goes);
    ///  - a procedural flinch on top of the animation: the torso is pushed along the shot, a head shot snaps the head,
    ///    a shoulder hit twists the torso, a leg hit buckles it; an underdamped spring brings it back (never drifts:
    ///    the bones go back to what the Animator wrote before each frame's offset, also while it is culled);
    ///  - all hits of one frame are added up (nine shotgun pellets are one blast): a close shotgun blast or a heavy
    ///    shove knocks it down, a heavy hit on an arm can tear the arm off;
    ///  - the last two frames of the body's bones are remembered near the camera, so the death ragdoll starts with the
    ///    motion the animation had (no pop between the last animated frame and the first physics one).
    /// Added to every zombie by Zombie.Awake. Costs nothing while nothing is happening.
    /// </summary>
    [DisallowMultipleComponent]
    public class ZombieReactions : MonoBehaviour
    {
        public enum Region { Torso, Head, ArmL, ArmR, LegL, LegR, Hips }

        Zombie zombie;
        RagdollProfile profile;
        Animator animator;
        bool ready;
        Transform hips, spine, chest, upperChest, neck, head;
        readonly List<GameObject> wounds = new List<GameObject>();
        public const int MaxWounds = 6;

        /// <summary>Bones whose limb has been torn off (the ragdoll leaves them out).</summary>
        public readonly HashSet<Transform> Torn = new HashSet<Transform>();
        public int WoundCount => wounds.Count;
        public float LastFlinch { get; private set; }

        // --------------------------------------------------------- frame aggregation
        float frameDamage; int framePellets; Vector3 frameDir; Vector3 framePoint; WeaponDefinition frameWeapon;
        bool frameMelee; float frameKnock; int frameArmPellets; int frameArmPart = -1; bool frameHead;

        // --------------------------------------------------------- flinch springs (degrees, world axes)
        Vector3 lean, leanVel, headLean, headVel;
        float twist, twistVel;
        bool springing;
        const float Stiffness = 170f, Damping = 2f * 0.42f * 13.04f;   // zeta 0.42 at sqrt(170)
        Transform[] bent;
        readonly Quaternion[] animated = new Quaternion[6], written = new Quaternion[6];
        readonly bool[] known = new bool[6];

        void Awake() { zombie = GetComponent<Zombie>(); }

        void Setup()
        {
            if (ready) return;
            ready = true;
            profile = GetComponentInChildren<RagdollProfile>();
            animator = GetComponentInChildren<Animator>();
            hips = ZombieMecanim.Bone(this, HumanBodyBones.Hips) ?? ZombieMecanim.Bone(this, "Hips");
            spine = ZombieMecanim.Bone(this, HumanBodyBones.Spine);
            chest = ZombieMecanim.Bone(this, HumanBodyBones.Chest) ?? ZombieMecanim.Bone(this, "Torso");
            upperChest = ZombieMecanim.Bone(this, HumanBodyBones.UpperChest);
            neck = ZombieMecanim.Bone(this, HumanBodyBones.Neck);
            head = ZombieMecanim.Bone(this, HumanBodyBones.Head) ?? ZombieMecanim.Bone(this, "Head");
            bent = new[] { spine, chest, upperChest, neck, head, hips };
        }

        public Transform Head { get { Setup(); return head; } }
        public Transform Neck { get { Setup(); return neck ? neck : (head ? head.parent : null); } }

        /// <summary>Which part of the body a world point is nearest to (from the ragdoll profile's segments).</summary>
        public int NearestPart(Vector3 p, out Region region, out Vector3 onAxis, out float radius)
        {
            Setup();
            region = Region.Torso; onAxis = transform.position + Vector3.up; radius = 0.15f;
            if (!profile || profile.parts.Count == 0) return -1;
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < profile.parts.Count; i++)
            {
                var part = profile.parts[i];
                if (!part.bone || Torn.Contains(part.bone)) continue;
                Vector3 a = part.bone.position, b = part.bone.TransformPoint(part.center * 2f);
                float r = PartRadius(part);
                Vector3 c = Closest(a, b, p);
                float d = Vector3.Distance(c, p) - r;
                if (d < bd) { bd = d; best = i; onAxis = c; radius = r; }
            }
            if (best >= 0) region = RegionOf(profile.parts[best].bone);
            return best;
        }

        static float PartRadius(RagdollProfile.Part part)
        {
            var s = part.size;
            float scale = Mathf.Abs(part.bone.lossyScale.x);
            // the size is |tip| + 2r on each axis: the smallest axis is about the diameter
            float r = Mathf.Min(s.x, Mathf.Min(s.y, s.z)) * 0.5f * scale;
            return part.sphere ? r * 0.85f : r;
        }

        static Vector3 Closest(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return a + ab * t;
        }

        Region RegionOf(Transform bone)
        {
            if (!bone) return Region.Torso;
            if (bone == head) return Region.Head;
            if (bone == hips) return Region.Hips;
            Transform B(HumanBodyBones hb) => ZombieMecanim.Bone(this, hb);
            if (bone == B(HumanBodyBones.LeftUpperArm) || bone == B(HumanBodyBones.LeftLowerArm)) return Region.ArmL;
            if (bone == B(HumanBodyBones.RightUpperArm) || bone == B(HumanBodyBones.RightLowerArm)) return Region.ArmR;
            if (bone == B(HumanBodyBones.LeftUpperLeg) || bone == B(HumanBodyBones.LeftLowerLeg)) return Region.LegL;
            if (bone == B(HumanBodyBones.RightUpperLeg) || bone == B(HumanBodyBones.RightLowerLeg)) return Region.LegR;
            return Region.Torso;
        }

        // --------------------------------------------------------- hits
        /// <summary>Called by Zombie.TakeDamage for every hit (before it dies of it).</summary>
        public void OnHit(in DamageInfo info, bool lethal)
        {
            Setup();
            Vector3 dir = info.direction; dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -transform.forward;
            int part = NearestPart(info.point, out var region, out var onAxis, out float radius);
            if (info.headshot) region = Region.Head;

            // the wound: on the side facing the shot, at the bone's skin
            var gore = ZombieGore.I;
            if (gore && part >= 0)
            {
                var bone = profile.parts[part].bone;
                Vector3 axis = (profile.parts[part].bone.TransformPoint(profile.parts[part].center * 2f) - bone.position);
                Vector3 n = -info.direction;
                if (axis.sqrMagnitude > 1e-6f) n = Vector3.ProjectOnPlane(n, axis.normalized);
                if (n.sqrMagnitude < 1e-4f) n = -dir;
                n.Normalize();
                // the torso is deeper side to side than front to back
                float r = radius * (region == Region.Torso || region == Region.Hips ? Mathf.Lerp(0.72f, 1f, Mathf.Abs(Vector3.Dot(n, transform.right))) : 1f);
                bool heavy = info.amount >= 40f || info.melee;
                float size = info.melee ? 0.15f : heavy ? 0.11f : (info.weapon && info.weapon.pellets > 1 ? 0.055f : 0.075f);
                if (region != Region.Head || !lethal)
                {
                    Vector3 at = onAxis + n * r * 0.92f;
                    if (wounds.Count >= MaxWounds) { if (wounds[0]) Destroy(wounds[0]); wounds.RemoveAt(0); }
                    wounds.Add(gore.WoundBlob(bone, at, n, size, size * 0.42f));
                }
                if (heavy) gore.Mist(info.point, -dir * 0.6f + Vector3.up * 0.2f, 0.28f, 2);
                // the exit spray carries on along the shot
                gore.Spray(onAxis - n * r, info.direction + Vector3.up * 0.1f, heavy ? 16 : 6, heavy ? 4.2f : 3f, 16f);
            }

            // add to this frame's total (shotgun pellets arrive as separate hits)
            if (frameDamage <= 0f) { frameDir = Vector3.zero; frameArmPellets = 0; frameArmPart = -1; frameHead = false; framePellets = 0; frameKnock = 0f; frameMelee = false; }
            frameDamage += info.amount;
            framePellets++;
            frameDir += dir;
            framePoint = info.point;
            frameWeapon = info.weapon;
            frameMelee |= info.melee;
            frameKnock = Mathf.Max(frameKnock, info.knockback);
            frameHead |= info.headshot;
            if (region == Region.ArmL || region == Region.ArmR) { frameArmPellets++; if (frameArmPart < 0 && part >= 0) frameArmPart = part; }

            if (lethal || (zombie && zombie.KnockedDown)) return;      // lying on the ground the fall clip owns the body
            // the flinch
            float resist = zombie ? Mathf.Max(0.1f, zombie.staggerResist) : 0.3f;
            float f = Mathf.Clamp(info.amount / 26f, 0.25f, 2.2f) * (info.melee ? 1.4f : 1f) / (0.7f + resist);
            Vector3 axisPush = Vector3.Cross(Vector3.up, dir);
            switch (region)
            {
                case Region.Head:
                    headVel += axisPush * 360f * f;
                    leanVel += axisPush * 60f * f;
                    break;
                case Region.ArmL:
                case Region.ArmR:
                {
                    Vector3 s = (region == Region.ArmL ? -transform.right : transform.right);
                    float sign = Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, s), dir));
                    twistVel += sign * 260f * f;
                    leanVel += axisPush * 70f * f;
                    break;
                }
                case Region.LegL:
                case Region.LegR:
                {
                    // the leg gives: it folds forward and sags towards that side
                    Vector3 side = region == Region.LegL ? -transform.right : transform.right;
                    leanVel += Vector3.Cross(Vector3.up, transform.forward) * 110f * f + Vector3.Cross(Vector3.up, side) * 90f * f;
                    break;
                }
                default:
                    leanVel += axisPush * 170f * f;
                    headVel += axisPush * 90f * f;
                    break;
            }
            springing = true;
            LastFlinch = Time.time;
        }

        /// <summary>Remembers a bone of a torn-off limb (the ragdoll and later hits leave it out).</summary>
        public void MarkTorn(Transform bone)
        {
            if (!bone) return;
            foreach (var t in bone.GetComponentsInChildren<Transform>(true)) Torn.Add(t);
        }

        // --------------------------------------------------------- end of frame
        static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("ZS.ZombieReactions");

        void LateUpdate()
        {
            using (Marker.Auto()) Late();
        }

        void Late()
        {
            if (frameDamage > 0f)
            {
                EvaluateFrame();
                frameDamage = 0f;
            }
            if (springing) Spring();
            RecordMotion();
        }

        void EvaluateFrame()
        {
            if (!zombie || zombie.IsDead) return;
            Vector3 dir = frameDir.sqrMagnitude > 1e-4f ? frameDir.normalized : -transform.forward;
            var player = GameManager.I && GameManager.I.Player ? GameManager.I.Player.transform : null;
            float dist = player ? Vector3.Distance(player.position, transform.position) : 99f;
            bool shotgun = frameWeapon && frameWeapon.IsFirearm && frameWeapon.pellets > 1;
            bool down = false;
            float resist = zombie.staggerResist;
            if (resist < 1f && zombie.variant != ZombieVariant.Crawler)
            {
                // a close shotgun blast takes it off its feet; a strong melee blow sometimes does
                if (shotgun && framePellets >= 4 && dist < 7f && frameDamage >= 45f) down = Random.value < 0.7f;
                else if (frameMelee && frameKnock - resist >= 0.95f) down = Random.value < 0.3f;
            }
            // a heavy hit on an arm can take the arm off (a living zombie keeps coming)
            if (frameArmPart >= 0 && profile && profile.weightedSkin)
            {
                bool heavyArm = (shotgun && frameArmPellets >= 3 && dist < 6f)
                                || (frameWeapon && frameWeapon.IsMelee && frameWeapon.id == "machete")
                                || (!shotgun && frameDamage >= 45f && !frameMelee);
                if (heavyArm && Random.value < 0.35f) ZombieRagdoll.TearLimbAlive(zombie, profile, profile.parts[frameArmPart], dir);
            }
            if (down) zombie.Knockdown(dir, Mathf.Clamp(frameDamage / 60f, 0.6f, 2f));
        }

        void Spring()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            leanVel += (-Stiffness * lean - Damping * leanVel) * dt; lean += leanVel * dt;
            headVel += (-Stiffness * 1.3f * headLean - Damping * 1.1f * headVel) * dt; headLean += headVel * dt;
            twistVel += (-Stiffness * twist - Damping * twistVel) * dt; twist += twistVel * dt;
            lean = Vector3.ClampMagnitude(lean, 32f);
            headLean = Vector3.ClampMagnitude(headLean, 45f);
            twist = Mathf.Clamp(twist, -30f, 30f);
            bool rest = lean.sqrMagnitude < 0.04f && leanVel.sqrMagnitude < 1f && headLean.sqrMagnitude < 0.04f && headVel.sqrMagnitude < 1f
                        && Mathf.Abs(twist) < 0.2f && Mathf.Abs(twistVel) < 1f;
            if (zombie && zombie.IsDead) rest = true;
            ApplyBend(rest);
            if (rest) { springing = false; lean = leanVel = headLean = headVel = Vector3.zero; twist = twistVel = 0f; }
        }

        /// <summary>Puts the bones back to the Animator's pose (unless it has written a fresh one), then adds the flinch.</summary>
        void ApplyBend(bool clear)
        {
            if (bent == null || (animator && !animator.enabled)) return;
            for (int i = 0; i < bent.Length; i++)
            {
                var b = bent[i];
                if (!b) continue;
                if (!known[i] || b.localRotation != written[i]) { animated[i] = b.localRotation; known[i] = true; }
                else b.localRotation = animated[i];
            }
            if (clear) { for (int i = 0; i < bent.Length; i++) known[i] = false; return; }
            float ll = lean.magnitude;
            Vector3 la = ll > 1e-3f ? lean / ll : Vector3.right;
            Rot(spine, la, ll * 0.35f); Rot(chest, la, ll * 0.35f); Rot(upperChest, la, ll * 0.3f);
            Rot(spine, Vector3.up, twist * 0.5f); Rot(chest, Vector3.up, twist * 0.5f);
            float hl = headLean.magnitude;
            if (hl > 1e-3f) { Vector3 ha = headLean / hl; Rot(neck, ha, hl * 0.4f); Rot(head, ha, hl * 0.6f); }
            for (int i = 0; i < bent.Length; i++) if (bent[i]) written[i] = bent[i].localRotation;
        }

        static void Rot(Transform bone, Vector3 worldAxis, float degrees)
        {
            if (bone && Mathf.Abs(degrees) > 1e-3f) bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }

        // --------------------------------------------------------- motion for the ragdoll hand-off
        Vector3[] prevPos, curPos;
        float prevTime, curTime;
        int recorded;

        void RecordMotion()
        {
            if (!zombie || zombie.IsDead || !profile) return;
            var cam = Camera.main;
            if (!cam || (cam.transform.position - transform.position).sqrMagnitude > 35f * 35f) { recorded = 0; return; }
            int n = profile.parts.Count;
            if (prevPos == null || prevPos.Length != n) { prevPos = new Vector3[n]; curPos = new Vector3[n]; recorded = 0; }
            var tmp = prevPos; prevPos = curPos; curPos = tmp;
            prevTime = curTime; curTime = Time.time;
            for (int i = 0; i < n; i++) { var b = profile.parts[i].bone; curPos[i] = b ? b.position : Vector3.zero; }
            recorded = Mathf.Min(recorded + 1, 2);
        }

        /// <summary>The velocity a body part had over the last animated frame, if it was recorded (near the camera).</summary>
        public bool PartVelocity(Transform bone, out Vector3 v)
        {
            v = Vector3.zero;
            if (recorded < 2 || !profile || curTime - prevTime < 1e-4f) return false;
            for (int i = 0; i < profile.parts.Count; i++)
                if (profile.parts[i].bone == bone)
                {
                    v = (curPos[i] - prevPos[i]) / (curTime - prevTime);
                    return true;
                }
            return false;
        }

        void OnDestroy()
        {
            foreach (var w in wounds) if (w) Destroy(w);
        }
    }
}

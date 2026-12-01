using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The camera's cosmetic layers of a shot or a blow (remaster WC2, research "Gunplay and melee feel" finding 15):
    /// a view kick that springs back in about a tenth of a second, and rotation-only trauma (trauma squared times
    /// noise, decaying). It turns the camera inside its pivot; bullets and melee rays fly from the unshaken pivot
    /// (WeaponHandler.AimFrom), so the shake never moves a shot.
    /// </summary>
    [DisallowMultipleComponent]
    public class ViewKick : MonoBehaviour
    {
        Vector2 kick, kickVel;                  // pitch, yaw, degrees
        float trauma, seed;
        const float Stiff = 420f, Zeta = 0.62f;  // back in ~0.12 s with a whisper of overshoot
        const float MaxPitch = 1.8f, MaxYaw = 1.8f, MaxRoll = 2.6f, Decay = 1.9f;

        public float Trauma => trauma;
        public Vector2 Offset => kick;

        public static ViewKick On(Camera cam)
        {
            if (!cam) return null;
            var k = cam.GetComponent<ViewKick>();
            return k ? k : cam.gameObject.AddComponent<ViewKick>();
        }

        void Awake() => seed = Random.value * 100f;

        /// <summary>The view jumps up (and sideways) at once and springs back.</summary>
        public void Kick(float up, float side) => kick += new Vector2(-up, side);

        /// <summary>Adds shake (0..1, capped at 1); the shake is trauma squared.</summary>
        public void AddTrauma(float t) => trauma = Mathf.Clamp01(trauma + t);

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector2 acc = -Stiff * kick - 2f * Zeta * Mathf.Sqrt(Stiff) * kickVel;
            kickVel += acc * dt;
            kick += kickVel * dt;
            trauma = Mathf.Max(0f, trauma - Decay * dt);
            float s = trauma * trauma, t = Time.time * 22f;
            float p = (Mathf.PerlinNoise(seed, t) * 2f - 1f) * MaxPitch * s;
            float y = (Mathf.PerlinNoise(seed + 17f, t) * 2f - 1f) * MaxYaw * s;
            float r = (Mathf.PerlinNoise(seed + 41f, t) * 2f - 1f) * MaxRoll * s;
            if (kick.sqrMagnitude < 1e-6f && kickVel.sqrMagnitude < 1e-4f && s < 1e-5f)
            {
                kick = kickVel = Vector2.zero;
                if (transform.localRotation != Quaternion.identity) transform.localRotation = Quaternion.identity;
                return;
            }
            transform.localRotation = Quaternion.Euler(kick.x + p, kick.y + y, r);
        }
    }

    /// <summary>
    /// A zombie flinches where it is hit, on every hit (remaster WC2: "every bullet moves the zombie"): the nearest
    /// bone of the hit zone (head and neck, chest and spine, an arm, a leg and the hips) is knocked along the shot and
    /// springs back in about 0.3 s, on top of whatever the Animator plays. Added by WeaponHandler; the zombie's own
    /// code is untouched (its stagger stays its own). An Animator that skipped a frame (culled) is not added to twice:
    /// the pose it left is restored before the kick goes on again.
    /// </summary>
    [DisallowMultipleComponent]
    public class HitFlinch : MonoBehaviour
    {
        public enum Zone { Head, Torso, ArmL, ArmR, Legs }

        class Kick
        {
            public Transform bone;
            public Vector3 axisWorld;
            public float share;                 // of the zone's angle
            public float angle, vel;
            public Quaternion lastSet, lastBase;
            public bool written;
            public int depth;
        }

        const float Stiff = 160f, Zeta = 0.38f; // about 0.3 s with a small rebound
        readonly List<Kick> kicks = new List<Kick>(6);
        Animator anim;
        Zombie owner;

        /// <summary>Number of flinches started (tests).</summary>
        public int Count { get; private set; }
        public Zone LastZone { get; private set; }
        /// <summary>The biggest bone angle now, degrees (tests).</summary>
        public float Peak { get; private set; }

        /// <summary>Knocks the hit zone along the shot. strength: about 0.2 for a pistol round in the chest.</summary>
        public static HitFlinch Hit(Zombie z, Vector3 point, Vector3 dir, float strength, bool head)
        {
            if (!z || z.IsDead) return null;
            var f = z.GetComponent<HitFlinch>();
            if (!f) f = z.gameObject.AddComponent<HitFlinch>();
            f.Add(point, dir, strength, head);
            return f;
        }

        void Awake()
        {
            owner = GetComponent<Zombie>();
            anim = GetComponentInChildren<Animator>();
        }

        Transform B(HumanBodyBones b) => anim && anim.isHuman ? anim.GetBoneTransform(b) : null;

        void Add(Vector3 point, Vector3 dir, float strength, bool head)
        {
            if (!anim || !anim.isHuman) return;          // the old procedural bodies have no skeleton to flinch
            dir.y *= 0.35f;
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            // the zone: the head collider says so; otherwise the nearest of the arms, legs and trunk
            Zone zone = Zone.Torso;
            if (head) zone = Zone.Head;
            else
            {
                float best = float.MaxValue;
                void Try(Zone zn, params HumanBodyBones[] bs)
                {
                    foreach (var b in bs)
                    {
                        var t = B(b);
                        if (!t) continue;
                        float d = (t.position - point).sqrMagnitude;
                        if (d < best) { best = d; zone = zn; }
                    }
                }
                Try(Zone.Torso, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Hips);
                Try(Zone.ArmL, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
                Try(Zone.ArmR, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
                Try(Zone.Legs, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg);
                Try(Zone.Head, HumanBodyBones.Neck);
            }
            LastZone = zone;
            Count++;
            // degrees of kick per unit of strength, and which bones share it
            switch (zone)
            {
                case Zone.Head: Push(HumanBodyBones.Neck, 0.5f, dir, strength * 90f, null); Push(HumanBodyBones.Head, 1f, dir, strength * 90f, null); break;
                case Zone.Torso: Push(HumanBodyBones.Spine, 0.5f, dir, strength * 60f, null); Push(HumanBodyBones.Chest, 1f, dir, strength * 60f, null); break;
                case Zone.ArmL: Push(HumanBodyBones.LeftUpperArm, 1f, dir, strength * 120f, HumanBodyBones.LeftLowerArm); Push(HumanBodyBones.Chest, 0.25f, dir, strength * 60f, null); break;
                case Zone.ArmR: Push(HumanBodyBones.RightUpperArm, 1f, dir, strength * 120f, HumanBodyBones.RightLowerArm); Push(HumanBodyBones.Chest, 0.25f, dir, strength * 60f, null); break;
                default:
                    // a leg hit knocks the hips and buckles the trunk forward a little
                    Push(HumanBodyBones.Hips, 0.35f, dir, strength * 60f, null); Push(HumanBodyBones.Spine, 0.5f, -dir, strength * 40f, null); break;
            }
            kicks.Sort((a, b) => a.depth.CompareTo(b.depth));   // parents first: a child adds to its parent's lean
        }

        /// <summary>One bone's kick: its axis tips the bone's length (or the up axis for the trunk) along the shot.</summary>
        void Push(HumanBodyBones b, float share, Vector3 dir, float speed, HumanBodyBones? child)
        {
            var t = B(b);
            if (!t) return;
            Vector3 along = Vector3.up;
            var c = child.HasValue ? B(child.Value) : null;
            if (c) along = (c.position - t.position).normalized;
            Vector3 axis = Vector3.Cross(along, dir);
            if (axis.sqrMagnitude < 1e-4f) axis = Vector3.Cross(Vector3.up, dir);
            if (axis.sqrMagnitude < 1e-4f) return;
            axis.Normalize();
            var k = kicks.Find(x => x.bone == t);
            if (k == null)
            {
                int depth = 0;
                for (var p = t; p && p != transform; p = p.parent) depth++;
                k = new Kick { bone = t, depth = depth };
                kicks.Add(k);
            }
            // a new hit turns the axis towards the new shot and adds speed: it starts at once (no blend in)
            k.axisWorld = k.angle > 1f ? (k.axisWorld * k.angle + axis * speed * share * 0.1f).normalized : axis;
            k.share = share;
            k.vel += speed * share * 9f;
        }

        void LateUpdate()
        {
            if (kicks.Count == 0) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Peak = 0f;
            bool dead = !owner || owner.IsDead;
            for (int i = kicks.Count - 1; i >= 0; i--)
            {
                var k = kicks[i];
                if (!k.bone) { kicks.RemoveAt(i); continue; }
                float acc = -Stiff * k.angle - 2f * Zeta * Mathf.Sqrt(Stiff) * k.vel;
                k.vel += acc * dt;
                k.angle = Mathf.Clamp(k.angle + k.vel * dt, -35f, 35f);
                Peak = Mathf.Max(Peak, Mathf.Abs(k.angle));
            }
            for (int i = 0; i < kicks.Count; i++)
            {
                var k = kicks[i];
                // the Animator wrote a fresh pose this frame unless the bone still holds what we set last frame
                bool fresh = !k.written || Quaternion.Dot(k.bone.localRotation, k.lastSet) < 0.9999999f;
                Quaternion baseLocal = fresh ? k.bone.localRotation : k.lastBase;
                bool done = dead || (Mathf.Abs(k.angle) < 0.05f && Mathf.Abs(k.vel) < 0.5f);
                if (done)
                {
                    if (!fresh) k.bone.localRotation = baseLocal;   // leave the animated pose as it was
                    kicks.RemoveAt(i--);
                    continue;
                }
                var parent = k.bone.parent;
                Quaternion pw = parent ? parent.rotation : Quaternion.identity;
                Quaternion set = Quaternion.Inverse(pw) * Quaternion.AngleAxis(k.angle, k.axisWorld) * pw * baseLocal;
                k.bone.localRotation = set;
                k.lastSet = set;
                k.lastBase = baseLocal;
                k.written = true;
            }
        }
    }

    /// <summary>
    /// The kill moment without stopping time (remaster WC4): only the killed zombie holds still for 40-60 ms, the
    /// ragdoll's death push then carries on as it was. Never Time.timeScale (co-op, physics and coroutines need real
    /// time).
    /// </summary>
    public static class KillFreeze
    {
        public static int Count { get; private set; }

        public static void Hold(Zombie z, float seconds)
        {
            if (!z || !Effects.I) return;
            Count++;
            Effects.I.StartCoroutine(Run(z, seconds));
        }

        static IEnumerator Run(Zombie z, float seconds)
        {
            yield return new WaitForFixedUpdate();        // the ragdoll's death push lands in this physics step
            if (!z) yield break;
            var saved = new List<(Rigidbody rb, Vector3 v, Vector3 w)>();
            foreach (var rb in z.GetComponentsInChildren<Rigidbody>())
            {
                if (!rb || rb.isKinematic) continue;
                saved.Add((rb, rb.linearVelocity, rb.angularVelocity));
                rb.isKinematic = true;
            }
            float until = Time.time + seconds;
            while (Time.time < until) yield return null;
            foreach (var s in saved)
            {
                if (!s.rb) continue;
                s.rb.isKinematic = false;
                s.rb.linearVelocity = s.v;
                s.rb.angularVelocity = s.w;
            }
        }
    }

    /// <summary>
    /// Spent cases thrown out of the ejection port with physics, a brass tinkle when they land (a shotgun hull a dull
    /// tick). Pooled (48), each lives four seconds.
    /// </summary>
    public class ShellCasing : MonoBehaviour
    {
        Rigidbody rb;
        float until, nextTick;
        bool hull;
        int bounces;
        static readonly Queue<ShellCasing> pool = new Queue<ShellCasing>();
        static Mesh caseMesh;
        static Material brass, red;
        public static int Ejected { get; private set; }

        /// <summary>A revolver's empties: the ejector rod pushes them out of the upturned cylinder and they fall.</summary>
        public static void Drop(Vector3 at, Quaternion gun, Vector3 carried)
        {
            int before = Ejected;
            Eject(at, gun, carried, CaseKind.Magnum);
            if (Ejected == before) return;
            var s = pool.Count > 0 ? pool.ToArray()[pool.Count - 1] : null;
            if (s && s.rb) s.rb.linearVelocity = carried + Vector3.down * Random.Range(0.3f, 1.0f) + Random.insideUnitSphere * 0.4f;
        }

        /// <summary>The case a gun throws: its size and how it flies (rework 2; research "Muzzle flash, shell ejection
        /// and gun smoke VFX", P1-3: a pistol's land 1-3 m to the right-rear, an AK's 3-6 m to the right-front).</summary>
        public enum CaseKind { Pistol, Magnum, Smg, Rifle, Hull }

        public static void Eject(Vector3 at, Quaternion gun, Vector3 carried, bool shotgun) => Eject(at, gun, carried, shotgun ? CaseKind.Hull : CaseKind.Pistol);

        public static void Eject(Vector3 at, Quaternion gun, Vector3 carried, CaseKind kind)
        {
            if (!Effects.I) return;
            bool shotgun = kind == CaseKind.Hull;
            ShellCasing s = null;
            if (pool.Count >= 96) { s = pool.Dequeue(); if (!s) s = null; }
            if (!s)
            {
                if (!caseMesh)
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    caseMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                    Object.Destroy(tmp);
                    brass = MaterialLibrary.Toon(new Color(0.72f, 0.55f, 0.22f), 0.7f, 0.55f);
                    red = MaterialLibrary.Toon(new Color(0.5f, 0.08f, 0.06f), 0.2f, 0.35f);
                }
                var go = new GameObject("ShellCasing");
                go.layer = Layers.Ragdoll;
                go.transform.SetParent(Effects.I.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = caseMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var col = go.AddComponent<CapsuleCollider>();
                col.direction = 1; col.radius = 0.5f; col.height = 2f;
                s = go.AddComponent<ShellCasing>();
                s.rb = go.AddComponent<Rigidbody>();
                s.rb.mass = 0.01f;
                s.rb.linearDamping = 0.1f;
                s.rb.angularDamping = 0.2f;
                s.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
            s.hull = shotgun;
            s.GetComponent<MeshRenderer>().sharedMaterial = shotgun ? red : brass;
            // a 9 mm case is about 19 x 10 mm, a .357 or .50 case 33 x 10-14, a rifle case 39 x 11, a 12-gauge hull 70 x 20
            // (cylinder: 2 units tall)
            s.transform.localScale = kind == CaseKind.Hull ? new Vector3(0.02f, 0.035f, 0.02f)
                                   : kind == CaseKind.Rifle ? new Vector3(0.011f, 0.0195f, 0.011f)
                                   : kind == CaseKind.Magnum ? new Vector3(0.012f, 0.0165f, 0.012f)
                                   : new Vector3(0.0099f, 0.0095f, 0.0099f);
            s.transform.SetPositionAndRotation(at, gun * Quaternion.Euler(0f, 0f, 90f));
            s.gameObject.SetActive(true);
            s.rb.isKinematic = false;
            Vector3 right = gun * Vector3.right, up = gun * Vector3.up, back = gun * Vector3.back;
            // thrown relative to the gun (right, up, back), plus the carried velocity; an AK throws its cases forward
            Vector3 v;
            switch (kind)
            {
                case CaseKind.Magnum: v = right * Random.Range(2.8f, 3.6f) + up * Random.Range(1.6f, 2.2f) + back * Random.Range(0.2f, 0.5f); break;
                case CaseKind.Smg: v = right * Random.Range(2.2f, 3.0f) + up * Random.Range(0.8f, 1.3f) + back * Random.Range(0.2f, 0.5f); break;
                case CaseKind.Rifle: v = right * Random.Range(3.5f, 4.8f) + up * Random.Range(1.0f, 1.5f) - back * Random.Range(0.4f, 0.9f); break;
                case CaseKind.Hull: v = right * Random.Range(1.6f, 2.4f) + up * Random.Range(1.5f, 2.0f); break;
                default: v = right * Random.Range(2.4f, 3.2f) + up * Random.Range(1.0f, 1.6f) + back * Random.Range(0.3f, 0.7f); break;
            }
            s.rb.linearVelocity = carried + v;
            s.rb.angularVelocity = Random.insideUnitSphere.normalized * Random.Range(15f, 25f);
            s.until = Time.time + 8f;
            s.bounces = 0;
            s.nextTick = 0f;
            pool.Enqueue(s);
            Ejected++;
        }

        void Update()
        {
            if (Time.time > until) gameObject.SetActive(false);
        }

        void OnCollisionEnter(Collision c)
        {
            if (bounces++ > 3 || Time.time < nextTick || c.relativeVelocity.sqrMagnitude < 0.6f) return;
            nextTick = Time.time + 0.06f;
            // a recorded brass case or plastic hull landing on what it hit (rework 2 audio: was a pitched-up metal impact)
            GunSound.Casing(transform.position, c.collider, hull, c.relativeVelocity.magnitude, bounces);
        }
    }
}

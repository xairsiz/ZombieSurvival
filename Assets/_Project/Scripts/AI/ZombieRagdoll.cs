using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Turns a dying zombie into a physics ragdoll: each body part gets a rigidbody, collider and joint, the
    /// killing blow shoves it, and big hits tear off the head or a limb. After it settles the body freezes
    /// (cheap) and becomes searchable where it actually landed.
    /// Works for the procedural zombies (one bone per body part) and for imported skinned models
    /// (bones from <see cref="RagdollProfile.BuildFromSkeleton"/>).
    /// </summary>
    public class ZombieRagdoll : MonoBehaviour
    {
        public static int ActiveCount;
        const int MaxSimulating = 14;          // older corpses freeze early if lots are falling at once
        const float SettleTime = 4f;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly List<GameObject> detached = new List<GameObject>();
        Rigidbody hips;
        float started;
        bool frozen;
        Transform follow;          // search trigger follows the torso
        Transform searchBody;

        /// <summary>Builds the ragdoll. Returns false if this zombie has no skeleton to ragdoll.</summary>
        public bool Activate(Zombie zombie, in DamageInfo hit, Vector3 momentum, Transform searchTrigger)
        {
            var profile = zombie.GetComponentInChildren<RagdollProfile>();
            if ((!profile || profile.parts.Count == 0) && zombie.rig) profile = RagdollProfile.Build(zombie.rig); // procedural fallback
            if (!profile || profile.parts.Count == 0) return false;
            started = Time.time;
            searchBody = searchTrigger;
            HitchLog.Note("ragdoll");
            ActiveCount++;

            // stop the animation so physics owns the bones
            foreach (var a in zombie.GetComponentsInChildren<Animation>()) { a.Stop(); a.enabled = false; }
            foreach (var a in zombie.GetComponentsInChildren<Animator>()) a.enabled = false;
            for (int i = 0; i < profile.reparentBones.Count && i < profile.reparentTo.Count; i++)
                if (profile.reparentBones[i] && profile.reparentTo[i]) profile.reparentBones[i].SetParent(profile.reparentTo[i], true);

            Vector3 dir = hit.direction.sqrMagnitude > 0.001f ? hit.direction.normalized : -zombie.transform.forward;
            // a shove, not a launch: bodies should crumple where they stand
            float push = Mathf.Clamp(hit.amount * (hit.melee ? 0.05f : 0.03f) + hit.knockback * 1.6f, 0.8f, 5f);
            var reactions = zombie.Reactions;
            var skip = new HashSet<Transform>();
            // limbs torn off while it was alive stay off (and get no physics)
            if (reactions && profile.weightedSkin) foreach (var t in reactions.Torn) skip.Add(t);

            // a shotgun or magnum headshot kill blows the head apart (remaster): no flying head, a burst instead
            bool burst = profile.weightedSkin && hit.headshot && hit.weapon && hit.weapon.IsFirearm && (hit.weapon.pellets > 1 || hit.weapon.damage >= 45f)
                         && reactions && reactions.Head && !skip.Contains(reactions.Head) && ZombieGore.Level != GoreLevel.Off;
            RagdollProfile.Part? torn = null;
            if (burst)
            {
                foreach (var t in reactions.Head.GetComponentsInChildren<Transform>(true)) skip.Add(t);
                var hipsT = profile.parts.Count > 0 ? profile.parts[0].bone : null;
                float scale = hipsT ? Mathf.Clamp(Vector3.Distance(reactions.Head.position, hipsT.position) / 0.7f, 0.8f, 1.7f) : 1f;
                ZombieGore.I?.HeadBurst(reactions.Head, reactions.Neck, dir, scale);
                HitchLog.Note("head burst");
            }
            else
            {
                // decide on dismemberment first (the clone must be made before physics is added)
                torn = PickDismember(profile, hit, skip);
                if (torn != null)
                {
                    foreach (var t in torn.Value.bone.GetComponentsInChildren<Transform>(true)) skip.Add(t);
                    if (profile.weightedSkin) TearOffClone(profile, torn.Value, dir, push, momentum);
                    else TearOffBone(torn.Value, dir, push);
                }
            }

            var byBone = new Dictionary<Transform, Rigidbody>();
            foreach (var part in profile.parts)
            {
                if (!part.bone) continue;
                if (skip.Contains(part.bone) && profile.weightedSkin) continue; // the original limb is shrunk away
                // each part carries on with the motion it had in the last animated frames (no pop into the ragdoll);
                // capped so a swinging arm can't throw the body about or upwards
                Vector3 v = momentum;
                if (reactions && reactions.PartVelocity(part.bone, out var pv))
                {
                    pv *= 0.6f;
                    Vector2 flat = Vector2.ClampMagnitude(new Vector2(pv.x, pv.z), 2.2f);
                    v = new Vector3(flat.x, Mathf.Clamp(pv.y, -2f, 0.25f), flat.y);
                }
                var rb = AddBody(part, v);
                byBone[part.bone] = rb;
                if (part.parent == null) hips = rb;
            }
            foreach (var part in profile.parts)
            {
                if (!part.bone || part.parent == null) continue;
                if (!byBone.TryGetValue(part.bone, out var rb) || !byBone.TryGetValue(part.parent, out var parentRb)) continue;
                if (torn != null && part.bone == torn.Value.bone) continue;   // torn-off limb flies free
                AddJoint(part, parentRb);
            }

            // the killing blow
            var target = Nearest(hit.point);
            if (target) target.AddForceAtPosition((dir + Vector3.up * 0.15f) * push, hit.point, ForceMode.Impulse);

            foreach (var smr in zombie.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true; // limbs can fly outside the old bounds
            follow = profile.parts.Count > 1 && profile.parts[1].bone ? profile.parts[1].bone : profile.parts[0].bone;
            owner = zombie.transform;
            // other zombies come and feed on it (idle life)
            ZombieGore.AddCorpse(follow);
            return true;
        }

        Transform owner;
        bool pooled;

        Rigidbody AddBody(RagdollProfile.Part part, Vector3 momentum)
        {
            var rb = BuildBody(part, momentum);
            bodies.Add(rb);
            return rb;
        }

        static Rigidbody BuildBody(RagdollProfile.Part part, Vector3 momentum)
        {
            var go = part.bone.gameObject;
            go.layer = Layers.Ragdoll;
            // Collider sizes are in the bone's own units, and an imported skeleton's bones are scaled about 100x
            // (centimetres). Any size given in metres has to be divided by that scale, or a "4 cm minimum" becomes
            // a 4 m cube that sits inside the ground and every wall nearby, and the corpse is pushed around forever.
            float unit = 1f / Mathf.Max(1e-4f, Mathf.Abs(go.transform.lossyScale.x));
            if (part.sphere)
            {
                var s = go.AddComponent<SphereCollider>();
                s.center = part.center;
                s.radius = Mathf.Max(0.05f * unit, Mathf.Max(part.size.x, part.size.y, part.size.z) * 0.42f);
            }
            else
            {
                var b = go.AddComponent<BoxCollider>();
                b.center = part.center;
                b.size = Vector3.Max(part.size * 0.9f, Vector3.one * (0.04f * unit));
            }
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = part.mass;
            rb.linearDamping = 0.35f;
            rb.angularDamping = 1.2f;
            rb.solverIterations = 12;
            rb.maxDepenetrationVelocity = 1.5f;
            rb.maxLinearVelocity = 5f;    // nothing in a falling body should ever move faster than this
            rb.maxAngularVelocity = 9f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = momentum;
            return rb;
        }

        static void AddJoint(RagdollProfile.Part part, Rigidbody parentRb)
        {
            var j = part.bone.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parentRb;
            j.axis = Vector3.right;
            j.swingAxis = Vector3.forward;
            j.lowTwistLimit = new SoftJointLimit { limit = -part.swing * 0.5f };
            j.highTwistLimit = new SoftJointLimit { limit = part.swing * 0.5f };
            j.swing1Limit = new SoftJointLimit { limit = part.swing };
            j.swing2Limit = new SoftJointLimit { limit = part.swing * 0.6f };
            j.enablePreprocessing = false;
            j.enableProjection = true;
        }

        Rigidbody Nearest(Vector3 p)
        {
            Rigidbody best = null; float bd = float.MaxValue;
            foreach (var rb in bodies)
            {
                if (!rb) continue;
                float d = (rb.worldCenterOfMass - p).sqrMagnitude;
                if (d < bd) { bd = d; best = rb; }
            }
            return best;
        }

        static RagdollProfile.Part? PickDismember(RagdollProfile profile, in DamageInfo hit, HashSet<Transform> gone)
        {
            if (ZombieGore.Level == GoreLevel.Off) return null;
            var w = hit.weapon;
            bool blade = w && w.IsMelee && w.id == "machete";
            bool shotgun = w && w.IsFirearm && w.pellets > 1;
            float chance = 0f;
            if (hit.headshot && hit.amount >= 45f) chance = 0.75f;            // deagle / rifle / shotgun headshots
            else if (blade) chance = 0.55f;
            else if (shotgun) chance = 0.4f;
            else if (hit.amount >= 60f) chance = 0.3f;
            if (Random.value > chance) return null;
            RagdollProfile.Part? pick = null; float bd = float.MaxValue;
            foreach (var part in profile.parts)
            {
                if (!part.bone || !part.detachable || gone.Contains(part.bone)) continue;
                if (hit.headshot && part.sphere) return part;
                float d = (part.bone.TransformPoint(part.center) - hit.point).sqrMagnitude;
                if (d < bd) { bd = d; pick = part; }
            }
            return pick;
        }

        /// <summary>Procedural zombies: every vertex belongs to one bone, so the bone can simply fly off.</summary>
        void TearOffBone(RagdollProfile.Part part, Vector3 dir, float push)
        {
            var limb = part.bone;
            Vector3 socket = limb.position;
            limb.SetParent(null, true);
            detached.Add(limb.gameObject);
            var rb = AddBody(part, Vector3.zero);
            rb.AddForce((dir + Vector3.up * 0.6f).normalized * push * 0.6f, ForceMode.Impulse);
            rb.AddTorque(Random.onUnitSphere * push * 0.4f, ForceMode.Impulse);
            Stump(part, socket);
            Splatter(socket, dir);
        }

        /// <summary>
        /// Skinned models blend vertices between bones, so moving a bone would stretch the mesh. Instead the limb
        /// is shrunk away on the body, and a copy of the model with only that limb left flies off.
        /// </summary>
        void TearOffClone(RagdollProfile profile, RagdollProfile.Part part, Vector3 dir, float push, Vector3 momentum)
        {
            var modelRoot = profile.transform;
            HitchLog.Note("limb torn off");
            var clone = Instantiate(modelRoot.gameObject, modelRoot.position, modelRoot.rotation);
            clone.name = "Torn " + part.bone.name;
            foreach (var c in clone.GetComponentsInChildren<Component>(true))
                if (!(c is Transform) && !(c is SkinnedMeshRenderer) && !(c is MeshFilter) && !(c is MeshRenderer)) Destroy(c);
            var cloneLimb = RagdollProfile.Find(clone.transform, part.bone.name);
            if (!cloneLimb) { Destroy(clone); return; }
            // a torn leg takes its foot with it
            foreach (var foot in new[] { "Foot.L", "Foot.R" })
            {
                var f = RagdollProfile.Find(clone.transform, foot);
                var lower = RagdollProfile.Find(clone.transform, foot.Replace("Foot", "LowerLeg"));
                if (f && lower && f.parent != lower) f.SetParent(lower, true);
            }
            cloneLimb.SetParent(clone.transform, true);
            // Collapse everything else in the copy to a point AT the limb's joint, and make it travel with the limb.
            // Skin near the tear is shared between the limb and its neighbour bone; if the neighbour stayed behind,
            // that skin would stretch into a ribbon between the flying limb and the spot where the zombie died.
            var rest = new List<Transform>();
            foreach (Transform child in clone.transform)
                if (child != cloneLimb && !child.GetComponent<SkinnedMeshRenderer>()) rest.Add(child);
            foreach (var child in rest)
            {
                child.SetParent(cloneLimb, false);
                child.localPosition = Vector3.zero;
                child.localScale = Vector3.one * 0.0001f;
            }
            foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Ragdoll;
            foreach (var smr in clone.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.updateWhenOffscreen = true;
                // the copy lost its LODGroup with the other components: keep only the near body, or all three
                // detail levels of the Mixamo zombies would draw on top of each other
                if (smr.name.EndsWith("_LOD1") || smr.name.EndsWith("_LOD2")) smr.enabled = false;
            }
            var clonePart = part; clonePart.bone = cloneLimb;
            var rb = AddBody(clonePart, momentum);
            rb.AddForce((dir + Vector3.up * 0.6f).normalized * push * 0.6f, ForceMode.Impulse);
            rb.AddTorque(Random.onUnitSphere * push * 0.4f, ForceMode.Impulse);
            detached.Add(clone);

            // The real limb shrinks to nothing; a bloody stump stays behind. It is hung on the body part it was torn
            // from first: a leg's own parent bone is not part of the ragdoll and stays at standing height, and the
            // skin shared with the hips would stretch up to it as a spike while the body falls.
            Vector3 socket = part.bone.position;
            if (part.parent && !part.bone.IsChildOf(part.parent)) part.bone.SetParent(part.parent, true);
            part.bone.localScale = Vector3.one * 0.0001f;
            Stump(part, socket);
            Splatter(socket, dir);
        }

        static void Stump(RagdollProfile.Part part, Vector3 socket)
        {
            if (!part.parent) return;
            var gore = ZombieGore.I;
            if (gore)
            {
                // raw meat with the bone end showing, and a few seconds of spurting
                Vector3 outward = socket - part.parent.position;
                if (outward.sqrMagnitude < 1e-6f) outward = part.parent.up;
                gore.Stump(part.parent, socket, outward.normalized, part.sphere ? 0.14f : 0.1f);
                var at = new GameObject("Spurt");
                at.transform.SetParent(part.parent, false);
                at.transform.position = socket;
                gore.Spurt(at.transform, at.transform.InverseTransformDirection(outward.normalized), part.sphere ? 2.6f : 1.8f);
                return;
            }
            var stump = ModelBuilder.Sphere(part.parent, "Stump", part.parent.InverseTransformPoint(socket),
                Vector3.one * (part.sphere ? 0.13f : 0.1f) / Mathf.Max(0.01f, part.parent.lossyScale.x), new Color(0.45f, 0.05f, 0.05f));
            stump.layer = Layers.Ragdoll;
            var sc = stump.GetComponent<Collider>(); if (sc) Destroy(sc);
        }

        static void Splatter(Vector3 socket, Vector3 dir)
        {
            Effects.I?.Gore(socket, dir);
            AudioFX.Play("gore_dismember", socket, 1f);
            AudioFX.Play("bone_break", socket, 0.8f);
        }

        void Update()
        {
            if (follow && searchBody && !frozen) searchBody.position = follow.position;
            // a pool of blood spreads under the body once it has come to rest
            if (!pooled && follow && Time.time - started > 1.3f)
            {
                pooled = true;
                ZombieGore.I?.Pool(follow.position, Random.Range(0.32f, 0.55f), owner);
            }
            if (frozen) return;
            float t = Time.time - started;
            bool sleeping = t > 1.2f && hips && hips.IsSleeping();
            if (t > SettleTime || sleeping || (ActiveCount > MaxSimulating && t > 1.5f)) Freeze();
        }

        /// <summary>
        /// Tears an arm off a zombie that is still alive (a heavy hit on the arm; remaster): a copy of the body with only
        /// that limb flies off as a physics piece, the real limb shrinks away, a stump spurts, and it keeps coming.
        /// </summary>
        public static bool TearLimbAlive(Zombie zombie, RagdollProfile profile, RagdollProfile.Part part, Vector3 dir)
        {
            if (!zombie || zombie.IsDead || !profile || !profile.weightedSkin || !part.bone || ZombieGore.Level == GoreLevel.Off) return false;
            var reactions = zombie.Reactions;
            if (reactions && reactions.Torn.Contains(part.bone)) return false;
            var modelRoot = profile.transform;
            HitchLog.Note("arm torn off (alive)");
            var clone = Instantiate(modelRoot.gameObject, modelRoot.position, modelRoot.rotation);
            clone.name = "Torn " + part.bone.name;
            foreach (var c in clone.GetComponentsInChildren<Component>(true))
                if (!(c is Transform) && !(c is SkinnedMeshRenderer) && !(c is MeshFilter) && !(c is MeshRenderer)) Destroy(c);
            var cloneLimb = RagdollProfile.Find(clone.transform, part.bone.name);
            if (!cloneLimb) { Destroy(clone); return false; }
            cloneLimb.SetParent(clone.transform, true);
            var rest = new List<Transform>();
            foreach (Transform child in clone.transform)
                if (child != cloneLimb && !child.GetComponent<SkinnedMeshRenderer>()) rest.Add(child);
            foreach (var child in rest)
            {
                child.SetParent(cloneLimb, false);
                child.localPosition = Vector3.zero;
                child.localScale = Vector3.one * 0.0001f;
            }
            foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Ragdoll;
            foreach (var smr in clone.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.updateWhenOffscreen = true;
                if (smr.name.EndsWith("_LOD1") || smr.name.EndsWith("_LOD2")) smr.enabled = false;
            }
            var clonePart = part; clonePart.bone = cloneLimb;
            var rb = BuildBody(clonePart, Vector3.zero);
            rb.AddForce((dir + Vector3.up * 0.7f).normalized * 2.2f, ForceMode.Impulse);
            rb.AddTorque(Random.onUnitSphere * 1.5f, ForceMode.Impulse);
            Destroy(clone, 30f);

            Vector3 socket = part.bone.position;
            if (reactions) reactions.MarkTorn(part.bone);
            part.bone.localScale = Vector3.one * 0.0001f;
            Stump(part, socket);
            Splatter(socket, dir);
            return true;
        }

        /// <summary>Stops simulating (the body keeps its pose, costs nothing).</summary>
        public void Freeze()
        {
            if (frozen) return;
            frozen = true;
            ActiveCount = Mathf.Max(0, ActiveCount - 1);
            foreach (var rb in bodies)
            {
                if (!rb) continue;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
            }
            if (follow && searchBody) searchBody.position = follow.position;
        }

        void OnDestroy()
        {
            if (!frozen) ActiveCount = Mathf.Max(0, ActiveCount - 1);
            foreach (var d in detached) if (d) Destroy(d);
        }
    }
}

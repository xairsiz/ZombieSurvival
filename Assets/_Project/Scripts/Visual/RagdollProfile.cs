using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Size of each body part of a procedural character, measured when the prefab was baked (the part meshes are
    /// merged into one skinned mesh afterwards, so they can't be measured at runtime). Used to build the ragdoll.
    /// </summary>
    public class RagdollProfile : MonoBehaviour
    {
        [Serializable]
        public struct Part
        {
            public Transform bone;
            public Transform parent;      // bone this one hangs from (null for the hips)
            public Vector3 center;        // collider box in the bone's local space
            public Vector3 size;
            public float mass;
            public bool sphere;           // heads use a sphere
            public float swing;           // joint swing limit (degrees)
            public bool detachable;       // can be torn off by a big hit
        }

        public List<Part> parts = new List<Part>();
        [Tooltip("True for imported models whose vertices blend between bones: torn-off limbs are cloned instead of detached")]
        public bool weightedSkin;
        [Tooltip("Bones that hang off the root in the model (IK feet) and must follow a limb once it's a ragdoll")]
        public List<Transform> reparentBones = new List<Transform>();
        public List<Transform> reparentTo = new List<Transform>();

        /// <summary>
        /// Profile for an imported skeleton (Quaternius-style bone names: Hips, Torso, Head, UpperArm.L, LowerArm.L,
        /// UpperLeg.L, LowerLeg.L, Foot.L...). Part sizes come from bone lengths.
        /// </summary>
        public static RagdollProfile BuildFromSkeleton(Transform modelRoot, float scale)
        {
            var p = modelRoot.GetComponent<RagdollProfile>();
            if (!p) p = modelRoot.gameObject.AddComponent<RagdollProfile>();
            p.parts.Clear(); p.reparentBones.Clear(); p.reparentTo.Clear();
            p.weightedSkin = true;
            Transform B(string n) => Find(modelRoot, n);
            var hips = B("Hips"); var torso = B("Torso") ?? B("Abdomen"); var head = B("Head");
            void Seg(Transform bone, Transform child, Transform parent, float radius, float mass, float swing, bool detachable, bool sphere = false)
            {
                if (!bone) return;
                Vector3 tip = child ? bone.InverseTransformPoint(child.position) : Vector3.up * radius * 2f / Mathf.Max(0.01f, bone.lossyScale.y);
                float r = radius / Mathf.Max(0.01f, bone.lossyScale.x);
                var size = new Vector3(Mathf.Abs(tip.x) + r * 2f, Mathf.Abs(tip.y) + r * 2f, Mathf.Abs(tip.z) + r * 2f);
                p.parts.Add(new Part { bone = bone, parent = parent, center = tip * 0.5f, size = size, mass = mass, sphere = sphere, swing = swing, detachable = detachable });
            }
            Seg(hips, torso, null, 0.17f * scale, 14f, 0f, false);
            Seg(torso, B("Neck") ?? head, hips, 0.18f * scale, 14f, 25f, false);
            Seg(head, null, torso, 0.13f * scale, 5f, 35f, true, true);
            foreach (var side in new[] { "L", "R" })
            {
                var ua = B("UpperArm." + side); var la = B("LowerArm." + side);
                Seg(ua, la, torso, 0.065f * scale, 2.5f, 80f, true);
                Seg(la, B("Middle1." + side) ?? B("Hand." + side), ua, 0.055f * scale, 1.8f, 70f, false);
                var ul = B("UpperLeg." + side); var ll = B("LowerLeg." + side); var foot = B("Foot." + side);
                Seg(ul, ll, hips, 0.085f * scale, 6f, 55f, true);
                Seg(ll, foot, ul, 0.07f * scale, 4f, 70f, false);
                if (foot && ll && foot.parent != ll) { p.reparentBones.Add(foot); p.reparentTo.Add(ll); }
            }
            return p;
        }

        /// <summary>
        /// Profile for a humanoid model (the Mixamo zombies, ZOM003). Bones come from the avatar's bone map through
        /// <paramref name="bone"/>, so the rig's own names don't matter. The same eleven parts and masses as the
        /// Quaternius profile; the torso part sits on the spine and reaches to the neck (the chest bones follow it).
        /// </summary>
        public static RagdollProfile BuildFromHumanoid(Transform modelRoot, Func<HumanBodyBones, Transform> bone, float scale)
        {
            var p = modelRoot.GetComponent<RagdollProfile>();
            if (!p) p = modelRoot.gameObject.AddComponent<RagdollProfile>();
            p.parts.Clear(); p.reparentBones.Clear(); p.reparentTo.Clear();
            p.weightedSkin = true;
            var hips = bone(HumanBodyBones.Hips); var spine = bone(HumanBodyBones.Spine); var head = bone(HumanBodyBones.Head);
            var neck = bone(HumanBodyBones.Neck);
            AddSegment(p, hips, spine, null, 0.16f * scale, 14f, 0f, false);
            AddSegment(p, spine, neck ? neck : head, hips, 0.18f * scale, 14f, 25f, false);
            AddSegment(p, head, null, spine, 0.12f * scale, 5f, 35f, true, true);
            foreach (var left in new[] { true, false })
            {
                var ua = bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var la = bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                AddSegment(p, ua, la, spine, 0.06f * scale, 2.5f, 80f, true);
                AddSegment(p, la, hand, ua, 0.05f * scale, 1.8f, 70f, false);
                var ul = bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var ll = bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var foot = bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                AddSegment(p, ul, ll, hips, 0.085f * scale, 6f, 55f, true);
                AddSegment(p, ll, foot, ul, 0.065f * scale, 4f, 70f, false);
            }
            if (p.parts.Count < 11) Debug.LogWarning($"[Ragdoll] {modelRoot.name}: only {p.parts.Count} of 11 humanoid parts found");
            return p;
        }

        /// <summary>One capsule-like box from a bone to its child bone (or a short stub when there is none).</summary>
        static void AddSegment(RagdollProfile p, Transform bone, Transform child, Transform parent, float radius, float mass, float swing, bool detachable, bool sphere = false)
        {
            if (!bone) return;
            Vector3 tip = child ? bone.InverseTransformPoint(child.position) : Vector3.up * radius * 2f / Mathf.Max(0.0001f, bone.lossyScale.y);
            float r = radius / Mathf.Max(0.0001f, bone.lossyScale.x);
            var size = new Vector3(Mathf.Abs(tip.x) + r * 2f, Mathf.Abs(tip.y) + r * 2f, Mathf.Abs(tip.z) + r * 2f);
            p.parts.Add(new Part { bone = bone, parent = parent, center = tip * 0.5f, size = size, mass = mass, sphere = sphere, swing = swing, detachable = detachable });
        }

        public static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = Find(c, name); if (f) return f; }
            return null;
        }

        /// <summary>Measures the part meshes under a rig. Call before merging the meshes.</summary>
        public static RagdollProfile Build(CharacterRig rig)
        {
            var p = rig.GetComponent<RagdollProfile>();
            if (!p) p = rig.gameObject.AddComponent<RagdollProfile>();
            p.parts.Clear();
            var bones = new List<Transform> { rig.body, rig.torso, rig.head, rig.armL, rig.armR, rig.legL, rig.legR };
            void Add(Transform bone, Transform parent, float mass, bool sphere, float swing, bool detachable)
            {
                if (!bone) return;
                var b = Measure(bone, bones);
                p.parts.Add(new Part { bone = bone, parent = parent, center = b.center, size = b.size, mass = mass, sphere = sphere, swing = swing, detachable = detachable });
            }
            Add(rig.body, null, 14f, false, 0f, false);
            Add(rig.torso, rig.body, 14f, false, 25f, false);
            Add(rig.head, rig.torso, 5f, true, 35f, true);
            Add(rig.armL, rig.torso, 3f, false, 80f, true);
            Add(rig.armR, rig.torso, 3f, false, 80f, true);
            Add(rig.legL, rig.body, 7f, false, 55f, true);
            Add(rig.legR, rig.body, 7f, false, 55f, true);
            return p;
        }

        static Bounds Measure(Transform bone, List<Transform> bones)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in bone.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                // skip meshes that belong to a child bone (e.g. the arms under the torso)
                bool other = false;
                for (var t = mf.transform; t && t != bone; t = t.parent) if (bones.Contains(t)) { other = true; break; }
                if (other) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var local = bone.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(local, Vector3.zero); any = true; }
                    else b.Encapsulate(local);
                }
            }
            if (!any) b = new Bounds(Vector3.down * 0.2f, new Vector3(0.15f, 0.4f, 0.15f));
            return b;
        }
    }
}

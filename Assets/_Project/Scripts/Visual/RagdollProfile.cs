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
            // rework 3: how far the body's surface (clothes included) stands from the part's axis, in 8 sectors round
            // it, in the bone's local units (MeasureSkin, at bake time). Empty for bodies that were not measured.
            public float[] skin;
        }

        public const int SkinSectors = 8;

        /// <summary>
        /// The body's surface distance from a part's axis towards a world direction (metres), from the measured sectors;
        /// fallback when the part was not measured.
        /// </summary>
        public static float SkinRadius(in Part part, Vector3 worldDir, float fallback)
        {
            if (part.skin == null || part.skin.Length != SkinSectors || !part.bone) return fallback;
            Vector3 axis = part.center.sqrMagnitude > 1e-8f ? part.center.normalized : Vector3.up;
            Vector3 d = Vector3.ProjectOnPlane(part.bone.InverseTransformDirection(worldDir), axis);
            if (d.sqrMagnitude < 1e-8f) return fallback;
            Basis(axis, out var u, out var v);
            float a = Mathf.Atan2(Vector3.Dot(d, v), Vector3.Dot(d, u)) * Mathf.Rad2Deg;
            if (a < 0f) a += 360f;
            float f = a / (360f / SkinSectors);
            int i0 = Mathf.FloorToInt(f) % SkinSectors, i1 = (i0 + 1) % SkinSectors;
            float r = Mathf.Lerp(part.skin[i0], part.skin[i1], f - Mathf.Floor(f));
            return r > 0f ? r * Mathf.Abs(part.bone.lossyScale.x) : fallback;
        }

        static void Basis(Vector3 axis, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(axis, Mathf.Abs(axis.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
            v = Vector3.Cross(axis, u);
        }

        /// <summary>
        /// Measures, in the bind pose, how far the skinned meshes' vertices (clothes included) stand from each part's
        /// axis in 8 sectors round it (the 90th percentile of the vertices that belong to the part's bone or the bones
        /// under it, between 15% and 85% along it). Editor only (it reads mesh data). A wound is put on this surface:
        /// placed on the fixed 0.18 m torso capsule, a punch's wound sat 4-6 cm under a bare chest and was not seen.
        /// </summary>
        public static void MeasureSkin(RagdollProfile p, IList<SkinnedMeshRenderer> smrs)
        {
            if (!p || smrs == null) return;
            var partOf = new Dictionary<Transform, int>();
            for (int i = 0; i < p.parts.Count; i++) if (p.parts[i].bone) partOf[p.parts[i].bone] = i;
            int PartFor(Transform b)
            {
                for (var t = b; t; t = t.parent) if (partOf.TryGetValue(t, out int i)) return i;
                return -1;
            }
            var samples = new List<float>[p.parts.Count * SkinSectors];
            for (int i = 0; i < samples.Length; i++) samples[i] = new List<float>();
            foreach (var smr in smrs)
            {
                if (!smr || !smr.sharedMesh) continue;
                var mesh = smr.sharedMesh;
                var bones = smr.bones;
                var bind = mesh.bindposes;
                var verts = mesh.vertices;
                var weights = mesh.boneWeights;
                if (weights.Length != verts.Length || bind.Length != bones.Length) continue;
                var boneParts = new int[bones.Length];
                var toWorld = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    boneParts[b] = bones[b] ? PartFor(bones[b]) : -1;
                    toWorld[b] = bones[b] ? bones[b].localToWorldMatrix * bind[b] : Matrix4x4.identity;
                }
                for (int vi = 0; vi < verts.Length; vi++)
                {
                    var w = weights[vi];
                    if (w.weight0 < 0.5f || w.boneIndex0 < 0 || w.boneIndex0 >= bones.Length) continue;
                    int pi = boneParts[w.boneIndex0];
                    if (pi < 0) continue;
                    var part = p.parts[pi];
                    Vector3 world = toWorld[w.boneIndex0].MultiplyPoint3x4(verts[vi]);
                    Vector3 local = part.bone.InverseTransformPoint(world);          // bone units
                    Vector3 tip = part.center * 2f;
                    float len2 = tip.sqrMagnitude;
                    float t = len2 > 1e-8f ? Vector3.Dot(local, tip) / len2 : 0.5f;
                    if (t < 0.15f || t > 0.85f) continue;
                    Vector3 axis = len2 > 1e-8f ? tip / Mathf.Sqrt(len2) : Vector3.up;
                    Vector3 radial = local - tip * t;
                    Basis(axis, out var u, out var v);
                    float a = Mathf.Atan2(Vector3.Dot(radial, v), Vector3.Dot(radial, u)) * Mathf.Rad2Deg;
                    if (a < 0f) a += 360f;
                    int s = Mathf.Clamp(Mathf.FloorToInt(a / (360f / SkinSectors)), 0, SkinSectors - 1);
                    samples[pi * SkinSectors + s].Add(radial.magnitude);
                }
            }
            for (int i = 0; i < p.parts.Count; i++)
            {
                var part = p.parts[i];
                var skin = new float[SkinSectors];
                int filled = 0;
                for (int s = 0; s < SkinSectors; s++)
                {
                    var l = samples[i * SkinSectors + s];
                    if (l.Count < 4) continue;
                    l.Sort();
                    skin[s] = l[Mathf.Min(l.Count - 1, Mathf.FloorToInt(l.Count * 0.9f))];
                    filled++;
                }
                if (filled < SkinSectors / 2) continue;               // too few vertices: keep the capsule
                // a sector with no vertices takes its neighbours' mean
                for (int s = 0; s < SkinSectors; s++)
                    if (skin[s] <= 0f)
                    {
                        float l0 = skin[(s + SkinSectors - 1) % SkinSectors], l1 = skin[(s + 1) % SkinSectors];
                        skin[s] = l0 > 0f && l1 > 0f ? (l0 + l1) * 0.5f : Mathf.Max(l0, l1);
                    }
                part.skin = skin;
                p.parts[i] = part;
            }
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

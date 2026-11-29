using UnityEngine;
using UnityEngine.Rendering;

namespace ZS
{
    /// <summary>Small helpers for assembling placeholder models out of rounded parts.</summary>
    public static class ModelBuilder
    {
        public static GameObject Node(Transform parent, string name, Vector3 localPos, Vector3 euler = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            return go;
        }

        public static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 euler, Vector3 scale, bool castShadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        static float AutoRadius(Vector3 size) => Mathf.Min(0.08f, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.22f);

        /// <summary>Rounded box. radius &lt; 0 picks a pleasant automatic bevel.</summary>
        public static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Color color, Vector3 euler = default, float radius = -1f, float outline = 1f, float spec = 0f)
        {
            var mesh = MeshFactory.RoundedBox(size, radius < 0 ? AutoRadius(size) : radius);
            return Part(parent, name, mesh, MaterialLibrary.Toon(color, outline, spec), center, euler, Vector3.one);
        }

        public static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat, Vector3 euler = default, float radius = -1f)
        {
            var mesh = MeshFactory.RoundedBox(size, radius < 0 ? AutoRadius(size) : radius);
            return Part(parent, name, mesh, mat, center, euler, Vector3.one);
        }

        /// <summary>Cylinder along local Y (use euler to rotate it), centered on center.</summary>
        public static GameObject Cyl(Transform parent, string name, Vector3 center, float radius, float length, Color color, Vector3 euler = default, float outline = 1f, float spec = 0f)
        {
            return Part(parent, name, MeshFactory.Cylinder, MaterialLibrary.Toon(color, outline, spec), center, euler, new Vector3(radius * 2f, length * 0.5f, radius * 2f));
        }

        public static GameObject Sphere(Transform parent, string name, Vector3 center, Vector3 size, Color color, Vector3 euler = default, float outline = 1f)
        {
            return Part(parent, name, MeshFactory.Sphere, MaterialLibrary.Toon(color, outline), center, euler, size);
        }

        public static GameObject Capsule(Transform parent, string name, Vector3 center, float radius, float height, Color color, Vector3 euler = default, float outline = 1f)
        {
            return Part(parent, name, MeshFactory.Capsule, MaterialLibrary.Toon(color, outline), center, euler, new Vector3(radius * 2f, height * 0.5f, radius * 2f));
        }

        public static GameObject Cone(Transform parent, string name, Vector3 baseCenter, float radius, float height, Color color, Vector3 euler = default, float outline = 1f)
        {
            return Part(parent, name, MeshFactory.Cone(radius, height), MaterialLibrary.Toon(color, outline), baseCenter, euler, Vector3.one);
        }

        public static GameObject Prism(Transform parent, string name, Vector3 baseCenter, float width, float height, float depth, Color color, Vector3 euler = default, float outline = 1f)
        {
            return Part(parent, name, MeshFactory.Prism(width, height, depth), MaterialLibrary.Toon(color, outline), baseCenter, euler, Vector3.one);
        }

        public static GameObject Glow(Transform parent, string name, Vector3 center, Vector3 size, Color color, Mesh mesh = null)
        {
            var go = Part(parent, name, mesh ? mesh : MeshFactory.Sphere, MaterialLibrary.Unlit(color), center, Vector3.zero, size, false);
            return go;
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
        }

        public static void SetShadows(GameObject go, bool cast)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        public static Bounds GetBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.2f);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }
    }
}

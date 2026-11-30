using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Makes a river surface flow: scrolls the material's base and detail maps (normal maps on the water, the foam
    /// texture on the weir) along the mesh's V axis, which the riverside builder lays downstream. Speeds are in metres
    /// per second; a property block keeps the material shared.
    /// </summary>
    public class RiverFlow : MonoBehaviour
    {
        public Vector2 speed = new Vector2(0f, 0.6f);
        public Vector2 detailSpeed = new Vector2(0.05f, 0.4f);

        static readonly int BaseST = Shader.PropertyToID("_BaseMap_ST");
        static readonly int DetailST = Shader.PropertyToID("_DetailAlbedoMap_ST");
        Renderer rend;
        MaterialPropertyBlock block;
        Vector2 baseScale, detailScale;

        void OnEnable()
        {
            rend = GetComponent<Renderer>();
            if (!rend || !rend.sharedMaterial) { enabled = false; return; }
            var m = rend.sharedMaterial;
            baseScale = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
            detailScale = m.HasProperty("_DetailAlbedoMap") ? m.GetTextureScale("_DetailAlbedoMap") : Vector2.one;
            block = new MaterialPropertyBlock();
        }

        void Update()
        {
            float t = Time.time;
            rend.GetPropertyBlock(block);
            var o = -Vector2.Scale(speed, baseScale) * t;
            block.SetVector(BaseST, new Vector4(baseScale.x, baseScale.y, o.x % 1f, o.y % 1f));
            var d = -Vector2.Scale(detailSpeed, detailScale) * t;
            block.SetVector(DetailST, new Vector4(detailScale.x, detailScale.y, d.x % 1f, d.y % 1f));
            rend.SetPropertyBlock(block);
        }
    }
}

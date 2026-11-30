using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Moves the ripple normal map of the river and the sea slowly, so the water drifts and catches the sky. Each
    /// surface gets its own material instance in play mode (the shared asset is never changed).
    /// </summary>
    public class WaterSurface : MonoBehaviour
    {
        public Vector2 drift = new Vector2(0.012f, 0.02f);
        static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
        Material mat;
        Vector4 st;

        void Start()
        {
            var r = GetComponent<Renderer>();
            if (!r || !Application.isPlaying) { enabled = false; return; }
            mat = r.material;
            st = mat.HasProperty(BaseMapSt) ? mat.GetVector(BaseMapSt) : new Vector4(1, 1, 0, 0);
        }

        void Update()
        {
            if (!mat) return;
            float t = Time.time;
            // a slow drift plus a gentle sway, so the pattern never reads as sliding wallpaper
            st.z = drift.x * t + Mathf.Sin(t * 0.13f) * 0.04f;
            st.w = drift.y * t + Mathf.Cos(t * 0.11f) * 0.04f;
            mat.SetVector(BaseMapSt, st);
        }

        void OnDestroy()
        {
            if (mat) Destroy(mat);
        }
    }
}

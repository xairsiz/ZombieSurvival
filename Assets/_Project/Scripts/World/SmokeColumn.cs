using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A living column of smoke over a burning wreck: lumpy toon puffs that rise, swell, lean with the wind and
    /// thin out at the top, in a loop. Visible from far away, so it works as a landmark. No particles, no overdraw
    /// tricks: a dozen small meshes moved by one script (it sleeps when the camera is far away).
    /// </summary>
    public class SmokeColumn : MonoBehaviour
    {
        public int seed;
        public int puffs = 14;
        public float height = 17f;
        [Tooltip("Seconds for a puff to rise from the fire to the top")] public float riseTime = 11f;
        public float baseSize = 1.1f, topSize = 4.2f;
        [Tooltip("How far the top is blown sideways")] public float lean = 6f;
        public float viewDistance = 320f;

        Transform[] parts;
        float[] phase, wobble;
        static Mesh[] meshes;
        Transform cam;
        Vector3 windDir;

        void Start()
        {
            if (meshes == null || !meshes[0])
            {
                meshes = new Mesh[4];
                for (int i = 0; i < meshes.Length; i++) meshes[i] = MeshFactory.Blob(500 + i * 3, 0.25f, 1);
            }
            var rng = new System.Random(seed * 7919 + 13);
            float R() => (float)rng.NextDouble();
            parts = new Transform[puffs]; phase = new float[puffs]; wobble = new float[puffs];
            float a = R() * Mathf.PI * 2f;
            windDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (int i = 0; i < puffs; i++)
            {
                // darker at the bottom of the palette, greyer as they go up (three shared materials)
                var go = ModelBuilder.Part(transform, "Puff", meshes[i % meshes.Length], MaterialLibrary.Toon(Shade(i % 3), 0f), Vector3.zero, new Vector3(R() * 360f, R() * 360f, 0f), Vector3.one, false);
                go.layer = Layers.IgnoreRaycast;
                var mr = go.GetComponent<MeshRenderer>();
                mr.receiveShadows = false;
                parts[i] = go.transform;
                phase[i] = (i + R() * 0.6f) / puffs;
                wobble[i] = R() * 10f;
            }
        }

        static Color Shade(int i) => i == 0 ? new Color(0.1f, 0.1f, 0.1f) : i == 1 ? new Color(0.17f, 0.17f, 0.18f) : new Color(0.26f, 0.26f, 0.27f);

        void Update()
        {
            if (parts == null) return;
            if (!cam) { var c = Camera.main; if (!c) return; cam = c.transform; }
            bool near = (cam.position - transform.position).sqrMagnitude < viewDistance * viewDistance;
            if (parts[0].gameObject.activeSelf != near) foreach (var p in parts) p.gameObject.SetActive(near);
            if (!near) return;

            float time = Time.time / Mathf.Max(0.5f, riseTime);
            for (int i = 0; i < parts.Length; i++)
            {
                float t = Mathf.Repeat(time + phase[i], 1f);
                float grow = Mathf.SmoothStep(0f, 1f, t / 0.1f);                 // swells out of the fire
                float thin = 1f - Mathf.SmoothStep(0f, 1f, (t - 0.78f) / 0.22f);  // thins away at the top
                float size = Mathf.Lerp(baseSize, topSize, Mathf.Sqrt(t)) * grow * thin;
                float w = wobble[i] + Time.time * 0.5f;
                Vector3 drift = new Vector3(Mathf.Sin(w) * 0.6f, 0f, Mathf.Cos(w * 0.8f) * 0.6f) * (0.4f + t * 1.6f);
                parts[i].localPosition = Vector3.up * (0.6f + height * Mathf.Pow(t, 0.85f)) + windDir * (lean * t * t) + drift;
                parts[i].localScale = Vector3.one * Mathf.Max(0.001f, size);
                parts[i].Rotate(0f, 12f * Time.deltaTime, 5f * Time.deltaTime, Space.Self);
            }
        }
    }
}

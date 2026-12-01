using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// What a beaten car shows (remaster; research VD1/VD2: "gore and dents that build up on the car"):
    ///   - blood splats that build up on the front (bumper, grille, bonnet) and the windscreen with every zombie hit;
    ///   - windscreen cracks in three stages from hard hits;
    ///   - steam, then grey and black smoke from under the bonnet as the condition falls, and fire when it is nearly
    ///     dead (with a flickering light);
    /// The car importer places the surface anchors (rays against the real body at build time) and the materials.
    /// Presentation only: the condition is Vehicle's, nothing here changes it.
    /// </summary>
    [DisallowMultipleComponent]
    public class VehicleDamage : MonoBehaviour
    {
        [Header("Set by the car importer")]
        [Tooltip("Points on the front of the body (z = the surface normal), from the bumper to the bonnet")]
        public Transform[] front = new Transform[0];
        [Tooltip("Points on the windscreen's outer surface (z = out of the glass)")]
        public Transform[] windscreen = new Transform[0];
        [Tooltip("Under the bonnet: where steam and smoke come out")]
        public Transform engine;
        public Material bloodMat, crackMat, smokeMat, fireMat;

        const int MaxSplats = 18;
        public int Splats => splats.Count;
        public int CrackStage { get; private set; }

        Vehicle vehicle;
        readonly Queue<GameObject> splats = new Queue<GameObject>();
        GameObject crack;
        Transform[] puffs;
        float[] puffAge, puffLife;
        Vector3[] puffVel;
        bool[] isFire;
        int nextPuff;
        float emitTimer;
        Light fireLight;
        MaterialPropertyBlock mpb;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake() => vehicle = GetComponent<Vehicle>();

        /// <summary>A zombie hit at this point (world): blood on the nearest front anchor, sometimes the windscreen too.</summary>
        public void AddBlood(Vector3 at, float speed)
        {
            if (!bloodMat || front.Length == 0) return;
            int n = speed > 7f ? 3 : speed > 3f ? 2 : 1;
            for (int k = 0; k < n; k++)
            {
                var a = Nearest(front, at + Random.insideUnitSphere * 0.35f);
                if (a) Splat(a, Random.Range(0.16f, 0.32f) * Mathf.Lerp(0.8f, 1.4f, Mathf.Clamp01(speed / 12f)), 0.12f);
            }
            // fast hits throw blood up the bonnet onto the glass
            if (speed > 7f && windscreen.Length > 0 && Random.value < 0.6f)
            {
                var glass = windscreen[Random.Range(0, windscreen.Length)];
                if (glass) GlassSmear(Splat(glass, Random.Range(0.18f, 0.38f), 0.28f), glass);
            }
        }

        // rework 3 (zombies stream, ninth playtest item 13): the windscreen blood is on the glass (0.64-1.04 m from the
        // driver's eye, Logs/rw3-car-blood.txt), but an opaque, evenly red disc on glass you cannot see read as a
        // splat hanging in the air. On the glass it is a thin, see-through smear the wind pushes up the screen.
        static readonly int BaseColorId2 = Shader.PropertyToID("_BaseColor");
        public static readonly Color GlassBlood = new Color(0.3f, 0.02f, 0.018f, 0.62f);
        void GlassSmear(GameObject g, Transform anchor)
        {
            if (!g) return;
            var r = g.GetComponent<MeshRenderer>();
            if (!r) return;
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColorId2, GlassBlood);
            r.SetPropertyBlock(mpb);
            // streaked up the glass (the anchor's up runs up the screen), narrower across
            var t = g.transform;
            var s = t.localScale;
            t.localScale = new Vector3(s.x * 0.65f, s.y * 1.7f, 1f);
            t.localRotation = anchor.localRotation * Quaternion.Euler(0f, 0f, Random.Range(-12f, 12f));
        }

        /// <summary>The windscreen splats now (tests): renderers parented next to a windscreen anchor.</summary>
        public IEnumerable<MeshRenderer> GlassSplats()
        {
            foreach (var g in splats)
            {
                if (!g) continue;
                foreach (var a in windscreen)
                    if (a && g.transform.parent == a.parent && (g.transform.position - a.position).sqrMagnitude < 0.6f * 0.6f
                        && Mathf.Abs(Vector3.Dot(g.transform.position - a.position, a.forward)) < 0.02f)
                    { yield return g.GetComponent<MeshRenderer>(); break; }
            }
        }

        /// <summary>A hard hit on the glass: the next crack stage (three, the last one a spider web over the view).</summary>
        public void AddCrack()
        {
            if (!crackMat || windscreen.Length == 0 || CrackStage >= 3) return;
            CrackStage++;
            var a = windscreen[0];
            if (!crack)
            {
                crack = Quad(a.parent, "WindscreenCrack", crackMat);
                crack.transform.localRotation = a.localRotation * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                crack.transform.localPosition = a.localPosition + a.localRotation * new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(-0.08f, 0.08f), 0.004f);
            }
            float s = CrackStage == 1 ? 0.3f : CrackStage == 2 ? 0.6f : 1.05f;
            crack.transform.localScale = new Vector3(s, s, 1f);
            AudioFX.Play("impact_glass", a.position, 0.9f, CrackStage == 3 ? 0.8f : 1f, 0.08f, 30f);
        }

        /// <summary>The driver got out or the car was repaired: smoke and fire stop at once.</summary>
        public void Calm()
        {
            if (puffs != null) foreach (var p in puffs) if (p) p.gameObject.SetActive(false);
            if (fireLight) fireLight.enabled = false;
        }

        GameObject Splat(Transform anchor, float size, float spread)
        {
            GameObject g;
            if (splats.Count >= MaxSplats) g = splats.Dequeue();
            else g = Quad(anchor.parent, "Blood", bloodMat);
            var t = g.transform;
            t.SetParent(anchor.parent, false);
            Vector2 jitter = Random.insideUnitCircle * spread;
            t.localPosition = anchor.localPosition + anchor.localRotation * new Vector3(jitter.x, jitter.y, 0.006f + splats.Count * 0.0004f);
            t.localRotation = anchor.localRotation * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            t.localScale = new Vector3(size, size * Random.Range(0.6f, 1.25f), 1f);
            splats.Enqueue(g);
            // a reused quad may have been a glass smear: the front's splats are solid (rework 3)
            var rr = g.GetComponent<MeshRenderer>();
            if (rr) rr.SetPropertyBlock(null);
            return g;
        }

        static GameObject Quad(Transform parent, string name, Material mat)
        {
            var g = new GameObject(name) { layer = Layers.IgnoreRaycast };
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Quad;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return g;
        }

        static Transform Nearest(Transform[] list, Vector3 p)
        {
            Transform best = null; float bd = float.MaxValue;
            foreach (var t in list)
            {
                if (!t) continue;
                float d = (t.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = t; }
            }
            return best;
        }

        // ------------------------------------------------------------------ smoke and fire
        void Update()
        {
            if (!vehicle || !engine || !smokeMat) return;
            bool driven = Vehicle.Driven == vehicle;
            float c = vehicle.condition;
            // steam below half, grey smoke below 30%, black smoke and fire when it is all but dead
            bool smoking = (driven && c < 0.5f) || c < 0.12f || vehicle.EngineDead && driven;
            if (puffs == null && !smoking) return;
            if (puffs == null) MakePuffs();
            var cam = Camera.main;
            if (!cam || (cam.transform.position - transform.position).sqrMagnitude > 160f * 160f) { Calm(); return; }

            float dt = Time.deltaTime;
            if (smoking)
            {
                float rate = c < 0.12f ? 0.07f : c < 0.3f ? 0.12f : 0.25f;
                emitTimer -= dt;
                if (emitTimer <= 0f) { emitTimer = rate * Random.Range(0.7f, 1.3f); Emit(c); }
            }
            Color tint = c < 0.12f ? new Color(0.06f, 0.055f, 0.05f) : c < 0.3f ? new Color(0.3f, 0.3f, 0.31f) : new Color(0.82f, 0.84f, 0.86f);
            Vector3 camPos = cam.transform.position;
            for (int i = 0; i < puffs.Length; i++)
            {
                var p = puffs[i];
                if (!p.gameObject.activeSelf) continue;
                puffAge[i] += dt;
                float k = puffAge[i] / puffLife[i];
                if (k >= 1f) { p.gameObject.SetActive(false); continue; }
                // the puffs live in world space, so a moving car leaves them hanging behind it; they rise and swell
                p.position += puffVel[i] * dt;
                puffVel[i] = Vector3.Lerp(puffVel[i], Vector3.up * 1.4f, dt * 1.5f);
                float s = isFire[i] ? Mathf.Lerp(0.5f, 0.2f, k) : Mathf.Lerp(0.35f, 1.6f, Mathf.Sqrt(k));
                p.localScale = new Vector3(s, s, s);
                p.rotation = Quaternion.LookRotation(p.position - camPos) * Quaternion.Euler(0f, 0f, i * 37f + puffAge[i] * 20f);
                Color col = isFire[i] ? new Color(1f, 0.55f, 0.2f) : tint;
                col.a = Mathf.Sin(k * Mathf.PI) * (isFire[i] ? 0.9f : c < 0.3f ? 0.75f : 0.45f);
                mpb.SetColor(BaseColorId, col);
                p.GetComponent<Renderer>().SetPropertyBlock(mpb);
            }
            if (fireLight)
            {
                bool burning = c < 0.12f && smoking;
                fireLight.enabled = burning;
                if (burning) fireLight.intensity = 2.2f + Mathf.PerlinNoise(Time.time * 9f, 0.3f) * 2.2f;
            }
        }

        void MakePuffs()
        {
            const int N = 22;
            mpb = new MaterialPropertyBlock();
            puffs = new Transform[N]; puffAge = new float[N]; puffLife = new float[N]; puffVel = new Vector3[N]; isFire = new bool[N];
            var holder = new GameObject("DamageSmoke").transform;     // world space: the puffs are left behind
            for (int i = 0; i < N; i++)
            {
                var g = Quad(holder, "Puff", smokeMat);
                g.SetActive(false);
                puffs[i] = g.transform;
            }
            var fl = new GameObject("FireLight");
            fl.transform.SetParent(engine, false);
            fl.transform.localPosition = Vector3.up * 0.3f;
            fireLight = fl.AddComponent<Light>();
            fireLight.type = LightType.Point; fireLight.range = 7f; fireLight.color = new Color(1f, 0.5f, 0.18f);
            fireLight.shadows = LightShadows.None; fireLight.enabled = false;
        }

        void Emit(float c)
        {
            int i = nextPuff; nextPuff = (nextPuff + 1) % puffs.Length;
            var p = puffs[i];
            p.gameObject.SetActive(true);
            p.position = engine.position + Random.insideUnitSphere * 0.25f;
            puffAge[i] = 0f;
            puffLife[i] = c < 0.12f ? Random.Range(2.2f, 3.2f) : Random.Range(1.2f, 2f);
            puffVel[i] = Vector3.up * Random.Range(0.8f, 1.6f) + Random.insideUnitSphere * 0.3f + vehicle.Velocity * 0.15f;
            // fire: a few bright, short-lived flames under the smoke
            isFire[i] = c < 0.12f && fireMat && Random.value < 0.5f;
            p.GetComponent<Renderer>().sharedMaterial = isFire[i] ? fireMat : smokeMat;
            if (isFire[i]) { puffLife[i] = Random.Range(0.35f, 0.6f); puffVel[i] *= 0.6f; }
        }

        void OnDestroy()
        {
            if (puffs != null && puffs.Length > 0 && puffs[0]) Destroy(puffs[0].parent.gameObject);
        }
    }
}

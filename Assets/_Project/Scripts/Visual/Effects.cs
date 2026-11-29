using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>Cheap pooled effects: debris/blood bursts, bullet tracers, muzzle flashes.</summary>
    public class Effects : MonoBehaviour
    {
        public static Effects I { get; private set; }

        class Particle
        {
            public Transform t;
            public Vector3 vel;
            public float life, maxLife, size;
            public bool active;
        }

        class Tracer
        {
            public LineRenderer lr;
            public float life;
        }

        class Flash
        {
            public GameObject go;
            public Light light;
            public float life;
        }

        readonly List<Particle> particles = new List<Particle>();
        readonly List<Tracer> tracers = new List<Tracer>();
        readonly List<Flash> flashes = new List<Flash>();
        Material tracerMat;

        public static Effects Ensure()
        {
            if (I) return I;
            var go = new GameObject("Effects");
            I = go.AddComponent<Effects>();
            return I;
        }

        void Awake()
        {
            if (I && I != this) { Destroy(gameObject); return; }
            I = this;
            tracerMat = MaterialLibrary.Unlit(new Color(1f, 0.92f, 0.6f));
        }

        // ------------------------------------------------------------------ bursts
        public void Burst(Vector3 pos, Vector3 normal, Color color, int count = 6, float speed = 2.5f, float size = 0.05f, float life = 0.45f)
        {
            var mat = MaterialLibrary.Unlit(color);
            for (int i = 0; i < count; i++)
            {
                var p = GetParticle();
                p.t.position = pos;
                p.t.rotation = Random.rotation;
                p.t.GetComponent<MeshRenderer>().sharedMaterial = mat;
                p.vel = (normal + Random.insideUnitSphere * 0.9f).normalized * speed * Random.Range(0.5f, 1.2f);
                p.size = size * Random.Range(0.6f, 1.3f);
                p.maxLife = p.life = life * Random.Range(0.7f, 1.2f);
                p.t.localScale = Vector3.one * p.size;
                p.active = true;
                p.t.gameObject.SetActive(true);
            }
        }

        public void Blood(Vector3 pos, Vector3 dir, int count = 8)
        {
            Burst(pos, -dir * 0.3f + Vector3.up * 0.4f, new Color(0.55f, 0.06f, 0.06f), count, 2.8f, 0.055f, 0.55f);
        }

        readonly Queue<GameObject> gibs = new Queue<GameObject>();

        /// <summary>A limb coming off: big blood spray, splats and a few physical chunks of meat and bone.</summary>
        public void Gore(Vector3 pos, Vector3 dir)
        {
            Burst(pos, -dir * 0.2f + Vector3.up * 0.7f, new Color(0.5f, 0.04f, 0.04f), 22, 4f, 0.07f, 0.8f);
            Burst(pos, Vector3.up, new Color(0.3f, 0.02f, 0.02f), 10, 2f, 0.1f, 1f);
            for (int i = 0; i < 3; i++) BloodDecal(pos, Random.onUnitSphere);
            int n = Random.Range(3, 6);
            for (int i = 0; i < n; i++)
            {
                GameObject g;
                if (gibs.Count >= 40) { g = gibs.Dequeue(); if (!g) continue; }
                else
                {
                    g = new GameObject("Gib");
                    g.layer = Layers.Ragdoll;
                    g.transform.SetParent(transform, false);
                    g.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Blob(Random.Range(400, 410), 0.5f, 1);
                    var mr = g.AddComponent<MeshRenderer>();
                    bool bone = Random.value < 0.3f;
                    mr.sharedMaterial = MaterialLibrary.Toon(bone ? new Color(0.85f, 0.8f, 0.68f) : new Color(0.42f, 0.06f, 0.07f), 0.6f, 0.5f);
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    g.AddComponent<SphereCollider>().radius = 0.5f;
                    var rb = g.AddComponent<Rigidbody>();
                    rb.mass = 0.3f;
                    rb.linearDamping = 0.3f;
                }
                g.SetActive(true);
                g.transform.position = pos + Random.insideUnitSphere * 0.1f;
                g.transform.rotation = Random.rotation;
                g.transform.localScale = Vector3.one * Random.Range(0.05f, 0.11f);
                var body = g.GetComponent<Rigidbody>();
                body.isKinematic = false;
                body.linearVelocity = (dir * 0.6f + Vector3.up + Random.insideUnitSphere * 0.7f) * Random.Range(2.5f, 5f);
                body.angularVelocity = Random.insideUnitSphere * 12f;
                gibs.Enqueue(g);
            }
        }

        readonly Queue<GameObject> decals = new Queue<GameObject>();

        /// <summary>Leaves a blood splat on the ground below a hit (oldest ones get recycled).</summary>
        /// <summary>
        /// A bullet or blade hitting a zombie: a small puff out of the entry wound back towards the shooter, a bigger
        /// spray out of the far side along the shot, and a splatter on the wall or floor that spray reaches.
        /// </summary>
        public void BloodHit(Vector3 point, Vector3 dir, bool heavy)
        {
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
            var blood = new Color(0.52f, 0.04f, 0.04f);
            Burst(point, -dir * 0.7f + Vector3.up * 0.25f, blood, heavy ? 5 : 3, 1.4f, 0.035f, 0.3f);                         // entry
            Burst(point + dir * 0.18f, dir * 1.6f + Vector3.up * 0.2f, blood, heavy ? 18 : 11, heavy ? 5.5f : 4.2f, 0.05f, 0.55f); // exit spray
            Burst(point + dir * 0.18f, dir * 1.6f, new Color(0.3f, 0.02f, 0.02f), heavy ? 7 : 3, 2.6f, 0.085f, 0.75f);      // clots
            Vector3 along = (dir + Vector3.down * 0.18f).normalized;
            if (Physics.Raycast(point + dir * 0.3f, along, out var hit, heavy ? 4.5f : 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                Splat(hit.point, hit.normal, heavy ? 0.8f : 0.5f);
            else BloodDecal(point, dir);
        }

        public void BloodDecal(Vector3 pos, Vector3 dir)
        {
            Vector3 start = pos + dir.normalized * Random.Range(0.3f, 1.2f) + Vector3.up * 0.5f;
            if (!Physics.Raycast(start, Vector3.down, out var hit, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return;
            Splat(hit.point, hit.normal, Random.Range(0.35f, 0.9f));
        }

        /// <summary>A flat blood splat on any surface (floor or wall); the oldest ones are reused.</summary>
        public void Splat(Vector3 point, Vector3 normal, float size)
        {
            GameObject d;
            if (decals.Count >= 90) d = decals.Dequeue();
            else
            {
                d = new GameObject("BloodSplat");
                d.transform.SetParent(transform, false);
                d.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Blob(Random.Range(300, 306), 0.45f, 1);
                var mr = d.AddComponent<MeshRenderer>();
                mr.sharedMaterial = MaterialLibrary.Toon(new Color(0.32f, 0.04f, 0.04f), 0f, 0.4f);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            d.transform.position = point + normal * 0.012f;
            d.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0, 360f), 0);
            float s = size * Random.Range(0.8f, 1.2f);
            d.transform.localScale = new Vector3(s, 0.015f, s * Random.Range(0.6f, 1.3f));
            decals.Enqueue(d);
        }

        public void Impact(Vector3 pos, Vector3 normal)
        {
            Burst(pos, normal, new Color(0.65f, 0.6f, 0.52f), 5, 2f, 0.035f, 0.35f);
            Burst(pos, normal, new Color(1f, 0.85f, 0.45f), 2, 4f, 0.02f, 0.12f);
        }

        Particle GetParticle()
        {
            foreach (var p in particles) if (!p.active) return p;
            var go = new GameObject("FxParticle");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = MeshFactory.RoundedBox(Vector3.one, 0.3f, 1);
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var np = new Particle { t = go.transform };
            particles.Add(np);
            return np;
        }

        // ------------------------------------------------------------------ tracers
        public void BulletTracer(Vector3 from, Vector3 to)
        {
            Tracer tr = null;
            foreach (var x in tracers) if (x.life <= 0f) { tr = x; break; }
            if (tr == null)
            {
                var go = new GameObject("Tracer");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = tracerMat;
                lr.positionCount = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCapVertices = 2;
                tr = new Tracer { lr = lr };
                tracers.Add(tr);
            }
            // only draw the far part of the tracer so it doesn't cover the screen
            Vector3 start = Vector3.Lerp(from, to, Mathf.Clamp01(1.5f / Mathf.Max(0.01f, Vector3.Distance(from, to))));
            tr.lr.SetPosition(0, start);
            tr.lr.SetPosition(1, to);
            tr.lr.startWidth = 0.025f;
            tr.lr.endWidth = 0.012f;
            tr.life = 0.06f;
            tr.lr.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ muzzle flash
        public void MuzzleFlash(Transform muzzle, float scale = 1f, bool suppressed = false)
        {
            if (!muzzle) return;
            Flash f = null;
            flashes.RemoveAll(x => !x.go);
            foreach (var x in flashes) if (x.life <= 0f) { f = x; break; }
            if (f == null)
            {
                var go = new GameObject("MuzzleFlash");
                var core = ModelBuilder.Glow(go.transform, "Core", Vector3.zero, new Vector3(0.05f, 0.05f, 0.09f), new Color(1f, 0.85f, 0.4f));
                ModelBuilder.Glow(go.transform, "Spike1", new Vector3(0, 0, 0.04f), new Vector3(0.012f, 0.09f, 0.03f), new Color(1f, 0.95f, 0.6f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
                ModelBuilder.Glow(go.transform, "Spike2", new Vector3(0, 0, 0.04f), new Vector3(0.09f, 0.012f, 0.03f), new Color(1f, 0.95f, 0.6f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
                var lgo = new GameObject("Light");
                lgo.transform.SetParent(go.transform, false);
                var light = lgo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.75f, 0.4f);
                light.range = 7f;
                light.intensity = 3f;
                light.shadows = LightShadows.None;
                f = new Flash { go = go, light = light };
                flashes.Add(f);
            }
            f.go.transform.SetParent(muzzle, false);
            f.go.transform.localPosition = new Vector3(0, 0, 0.02f);
            f.go.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 360f));
            f.go.transform.localScale = Vector3.one * scale * (suppressed ? 0.35f : Random.Range(0.85f, 1.2f));
            f.light.intensity = suppressed ? 0.8f : 3f;
            f.life = 0.045f;
            f.go.SetActive(true);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            foreach (var p in particles)
            {
                if (!p.active) continue;
                p.life -= dt;
                if (p.life <= 0f) { p.active = false; p.t.gameObject.SetActive(false); continue; }
                p.vel += Physics.gravity * dt * 0.8f;
                p.t.position += p.vel * dt;
                p.t.localScale = Vector3.one * p.size * Mathf.Clamp01(p.life / p.maxLife * 1.5f);
            }
            foreach (var tr in tracers)
            {
                if (tr.life <= 0f) continue;
                tr.life -= dt;
                if (tr.life <= 0f) tr.lr.gameObject.SetActive(false);
            }
            flashes.RemoveAll(x => !x.go);
            foreach (var f in flashes)
            {
                if (f.life <= 0f) continue;
                f.life -= dt;
                if (f.life <= 0f || !f.go.transform.parent)
                {
                    f.life = 0f;
                    f.go.SetActive(false);
                    f.go.transform.SetParent(transform, false);
                }
            }
        }
    }
}

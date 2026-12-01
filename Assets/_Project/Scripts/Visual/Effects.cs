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
            public float life, maxLife, peak;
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
            SetUpBlood();
        }

        // ------------------------------------------------------------------ blood (remaster)
        // The lead's review: the old blood was "flat, bright-red, low-poly paper cut-outs" (lit cubes and flattened
        // blobs). Now: a dark arterial red (#4a0806 to #7a1210, never pure red), the spray as soft, lit, alpha-blended
        // particles (a mist that hangs a moment and drops that fly and fall), and splatters as URP decals on the
        // walls and floor behind and under the hit, from a four-splatter atlas, turned and sized at random and reused
        // oldest first. Materials from Resources/RemasterWeapons (WeaponFxAssets); without them the old meshes stay.
        static readonly Color BloodThin = new Color(0.478f, 0.071f, 0.063f), BloodDeep = new Color(0.29f, 0.031f, 0.024f);
        ParticleSystem bloodMist, bloodDrops;
        Material bloodDecalMat;
        readonly Queue<UnityEngine.Rendering.Universal.DecalProjector> bloodDecals = new Queue<UnityEngine.Rendering.Universal.DecalProjector>();
        const int MaxBloodDecals = 64;
        /// <summary>Blood particles and splatters made so far (tests).</summary>
        public int BloodSprays { get; private set; }
        public int BloodSplatters { get; private set; }
        public bool HasRealBlood => bloodMist && bloodDecalMat;

        /// <summary>Sets the blood up if Awake hasn't run (the editor's blood photo probe).</summary>
        public void EnsureBlood() { if (!bloodMist) SetUpBlood(); }

        /// <summary>Advances the blood particles by dt (the editor probe; the game simulates them itself).</summary>
        public void SimulateBlood(float dt)
        {
            if (bloodMist) bloodMist.Simulate(dt, true, false, false);
            if (bloodDrops) bloodDrops.Simulate(dt, true, false, false);
        }

        void SetUpBlood()
        {
            var spray = Resources.Load<Material>("RemasterWeapons/BloodSpray");
            var drops = Resources.Load<Material>("RemasterWeapons/BloodDrops");
            bloodDecalMat = Resources.Load<Material>("RemasterWeapons/BloodDecal");
            if (spray) bloodMist = MakeBloodSystem("BloodMist", spray, 0.18f, false, 900);
            if (drops) bloodDrops = MakeBloodSystem("BloodDrops", drops, 1.0f, true, 700);
        }

        ParticleSystem MakeBloodSystem(string name, Material mat, float gravity, bool stretch, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = max;
            main.startSpeed = 0f;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            // fades out over its life; the mist swells as it thins, the drops shrink a little
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.7f, 0.7f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(stretch ? 0.9f : 0.55f, 0.35f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, stretch ? AnimationCurve.Linear(0f, 1f, 1f, 0.7f) : AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));
            if (!stretch)
            {
                var drag = ps.limitVelocityOverLifetime;                     // a mist slows at once in the air
                drag.enabled = true;
                drag.drag = 4f;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            r.velocityScale = stretch ? 0.035f : 0f;
            r.lengthScale = stretch ? 1.2f : 1f;
            // never a screen-filling blot (melee stream, eighth playtest: a pale glow over half the view on a machete
            // hit): a puff at arm's length drew up to half the view's height (Unity's default limit, 0.5)
            r.maxParticleSize = 0.06f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            ps.Play();
            return ps;
        }

        Color BloodTint(float darker) => Color.Lerp(BloodThin, BloodDeep, Mathf.Clamp01(darker + Random.Range(-0.15f, 0.15f)));

        /// <summary>A cone of spray: mist puffs and flying drops from a point, along dir with a spread.</summary>
        void Spray(Vector3 at, Vector3 dir, float speed, float spread, int mist, int drops, float mistSize, float dropSize)
        {
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            // at arm's length (a melee kill's gore) a few puffs read; dozens fogged a tenth of the view (melee stream)
            var eye = Camera.main;
            if (eye && (eye.transform.position - at).sqrMagnitude < 2.5f * 2.5f) { mist = Mathf.Min(mist, 3); drops = Mathf.Min(drops, 10); }
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < mist && bloodMist; i++)
            {
                ep.position = at + Random.insideUnitSphere * 0.04f;
                ep.velocity = (dir + Random.insideUnitSphere * spread).normalized * speed * Random.Range(0.25f, 0.8f);
                ep.startSize = mistSize * Random.Range(0.6f, 1.4f);
                ep.startLifetime = Random.Range(0.22f, 0.45f);
                ep.startColor = BloodTint(0.3f);
                ep.rotation = Random.Range(0f, 360f);
                bloodMist.Emit(ep, 1);
            }
            for (int i = 0; i < drops && bloodDrops; i++)
            {
                ep.position = at + Random.insideUnitSphere * 0.03f;
                ep.velocity = (dir + Random.insideUnitSphere * spread * 0.8f).normalized * speed * Random.Range(0.6f, 1.4f);
                ep.startSize = dropSize * Random.Range(0.5f, 1.3f);
                ep.startLifetime = Random.Range(0.35f, 0.7f);
                ep.startColor = BloodTint(0.6f);
                ep.rotation = 0f;
                bloodDrops.Emit(ep, 1);
            }
            BloodSprays++;
        }

        /// <summary>A splatter decal on a surface; false when the decal material is missing (the mesh splat is used).</summary>
        bool SplatDecal(Vector3 point, Vector3 normal, float size)
        {
            if (!bloodDecalMat) return false;
            UnityEngine.Rendering.Universal.DecalProjector d = null;
            if (bloodDecals.Count >= MaxBloodDecals) { d = bloodDecals.Dequeue(); if (!d) d = null; }
            if (!d)
            {
                var go = new GameObject("BloodDecal");
                go.transform.SetParent(transform, false);
                d = go.AddComponent<UnityEngine.Rendering.Universal.DecalProjector>();
                d.material = bloodDecalMat;
                d.drawDistance = 45f;
                d.fadeScale = 0.85f;
                d.startAngleFade = 60f;
                d.endAngleFade = 85f;
                d.uvScale = new Vector2(0.5f, 0.5f);                        // one splatter of the 2 x 2 atlas
            }
            int cell = Random.Range(0, 4);
            d.uvBias = new Vector2((cell % 2) * 0.5f, (cell / 2) * 0.5f);
            float s = size * Random.Range(0.75f, 1.3f);
            // shallow: a deep box also painted the wall where a floor splatter met it (a red slab at the skirting)
            d.size = new Vector3(s, s * Random.Range(0.8f, 1.25f), 0.08f);
            d.pivot = Vector3.zero;
            // the projector looks into the surface; any roll
            d.transform.SetPositionAndRotation(point + normal * 0.02f, Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            d.fadeFactor = Random.Range(0.85f, 1f);
            d.gameObject.SetActive(true);
            bloodDecals.Enqueue(d);
            BloodSplatters++;
            return true;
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
            if (bloodMist) { Spray(pos, -dir * 0.3f + Vector3.up * 0.5f, 2.6f, 0.7f, count, count, 0.12f, 0.03f); return; }
            Burst(pos, -dir * 0.3f + Vector3.up * 0.4f, new Color(0.55f, 0.06f, 0.06f), count, 2.8f, 0.055f, 0.55f);
        }

        readonly Queue<GameObject> gibs = new Queue<GameObject>();

        /// <summary>A limb coming off: big blood spray, splats and a few physical chunks of meat and bone.</summary>
        public void Gore(Vector3 pos, Vector3 dir)
        {
            if (bloodMist)
            {
                Spray(pos, -dir * 0.2f + Vector3.up * 0.7f, 4f, 0.8f, 18, 26, 0.16f, 0.035f);
                Spray(pos, Vector3.up, 2f, 0.9f, 8, 10, 0.2f, 0.045f);
            }
            else
            {
                Burst(pos, -dir * 0.2f + Vector3.up * 0.7f, new Color(0.5f, 0.04f, 0.04f), 22, 4f, 0.07f, 0.8f);
                Burst(pos, Vector3.up, new Color(0.3f, 0.02f, 0.02f), 10, 2f, 0.1f, 1f);
            }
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
            if (bloodMist)
            {
                // a puff back out of the entry wound towards the shooter (it reads at range), a heavier spray out of the
                // far side along the shot, drops that fly on and fall. Not at arm's length (a melee blow): the puff flew
                // into the camera and covered two thirds of the view (melee stream, eighth playtest's white smear)
                var eye = Camera.main;
                if (!eye || (eye.transform.position - point).sqrMagnitude > 2.5f * 2.5f)
                    Spray(point, -dir * 0.8f + Vector3.up * 0.2f, 1.6f, 0.5f, heavy ? 6 : 4, heavy ? 4 : 2, heavy ? 0.16f : 0.12f, 0.02f);
                Spray(point + dir * 0.15f, dir + Vector3.up * 0.15f, heavy ? 5.5f : 4.2f, 0.35f, heavy ? 10 : 6, heavy ? 22 : 12, heavy ? 0.2f : 0.15f, 0.028f);
            }
            else
            {
                var blood = new Color(0.52f, 0.04f, 0.04f);
                Burst(point, -dir * 0.7f + Vector3.up * 0.25f, blood, heavy ? 5 : 3, 1.4f, 0.035f, 0.3f);                         // entry
                Burst(point + dir * 0.18f, dir * 1.6f + Vector3.up * 0.2f, blood, heavy ? 18 : 11, heavy ? 5.5f : 4.2f, 0.05f, 0.55f); // exit spray
                Burst(point + dir * 0.18f, dir * 1.6f, new Color(0.3f, 0.02f, 0.02f), heavy ? 7 : 3, 2.6f, 0.085f, 0.75f);      // clots
            }
            // the spray lands on what is behind (a wall within reach) and under the body
            Vector3 along = (dir + Vector3.down * 0.18f).normalized;
            if (Physics.Raycast(point + dir * 0.3f, along, out var hit, heavy ? 4.5f : 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                Splat(hit.point, hit.normal, heavy ? 0.8f : 0.5f);
            else BloodDecal(point, dir);
            if (heavy && bloodDecalMat) BloodDecal(point, dir * 0.3f);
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
            if (SplatDecal(point, normal, size * 1.4f)) return;          // a textured decal; the mesh below is the fallback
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

        /// <summary>
        /// A round striking a surface (remaster WC6, the surface table): sparks and a dark fleck off metal, splinters and
        /// sawdust off wood, grit and a dust puff off brick and concrete, clods off earth and turf, glittering shards off
        /// glass; and a hole that stays.
        /// </summary>
        public void Impact(Vector3 pos, Vector3 normal, Surface.Kind kind)
        {
            switch (kind)
            {
                case Surface.Kind.Metal:
                    Burst(pos, normal, new Color(1f, 0.78f, 0.38f), 7, 6.5f, 0.011f, 0.15f);
                    Burst(pos, normal, new Color(1f, 0.95f, 0.75f), 2, 3f, 0.016f, 0.06f);
                    Burst(pos, normal, new Color(0.24f, 0.23f, 0.22f), 2, 1.4f, 0.02f, 0.3f);
                    break;
                case Surface.Kind.Wood:
                    Burst(pos, normal, new Color(0.42f, 0.29f, 0.17f), 6, 3.2f, 0.028f, 0.5f);
                    Burst(pos, normal, new Color(0.64f, 0.54f, 0.4f), 3, 1.1f, 0.05f, 0.45f);
                    break;
                case Surface.Kind.Glass:
                    Burst(pos, normal, new Color(0.78f, 0.86f, 0.9f), 9, 3.6f, 0.018f, 0.5f);
                    break;
                case Surface.Kind.Dirt:
                case Surface.Kind.Grass:
                    Burst(pos, normal + Vector3.up * 0.8f, new Color(0.29f, 0.23f, 0.15f), 8, 3.2f, 0.038f, 0.6f);
                    Burst(pos, normal, new Color(0.46f, 0.39f, 0.29f), 3, 0.8f, 0.07f, 0.55f);
                    break;
                default:
                    Burst(pos, normal, new Color(0.55f, 0.53f, 0.5f), 6, 2.6f, 0.028f, 0.4f);
                    Burst(pos, normal, new Color(0.7f, 0.68f, 0.64f), 3, 0.9f, 0.06f, 0.5f);
                    Burst(pos, normal, new Color(1f, 0.85f, 0.45f), 1, 4f, 0.012f, 0.08f);
                    break;
            }
            BulletHole(pos, normal, kind);
        }

        readonly Queue<GameObject> holes = new Queue<GameObject>();
        readonly Dictionary<Surface.Kind, Material> holeMats = new Dictionary<Surface.Kind, Material>();

        /// <summary>A bullet hole on what was hit: a dark pock (the oldest 80 are reused; not on glass or turf).</summary>
        public void BulletHole(Vector3 point, Vector3 normal, Surface.Kind kind)
        {
            if (kind == Surface.Kind.Glass || kind == Surface.Kind.Grass) return;
            if (!holeMats.TryGetValue(kind, out var mat))
            {
                var c = kind == Surface.Kind.Wood ? new Color(0.14f, 0.09f, 0.06f) : kind == Surface.Kind.Metal ? new Color(0.17f, 0.17f, 0.18f) : kind == Surface.Kind.Dirt ? new Color(0.12f, 0.09f, 0.06f) : new Color(0.13f, 0.12f, 0.11f);
                holeMats[kind] = mat = MaterialLibrary.Toon(c, 0f, 0.3f);
            }
            GameObject d;
            if (holes.Count >= 80) d = holes.Dequeue();
            else
            {
                d = new GameObject("BulletHole");
                d.transform.SetParent(transform, false);
                d.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Blob(Random.Range(500, 506), 0.25f, 1);
                var mr = d.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (!d) return;
            d.GetComponent<MeshRenderer>().sharedMaterial = mat;
            d.transform.position = point + normal * 0.006f;
            d.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0, 360f), 0);
            float s = (kind == Surface.Kind.Dirt ? 0.07f : 0.035f) * Random.Range(0.8f, 1.25f);
            d.transform.localScale = new Vector3(s, 0.004f, s);
            d.SetActive(true);
            holes.Enqueue(d);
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
                light.color = new Color(1f, 0.6f, 0.28f);          // about 2200 K: a muzzle burns orange, not white
                light.range = 8f;
                light.intensity = 3f;
                light.shadows = LightShadows.None;
                f = new Flash { go = go, light = light };
                flashes.Add(f);
            }
            f.go.transform.SetParent(muzzle, false);
            f.go.transform.localPosition = new Vector3(0, 0, 0.02f);
            f.go.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 360f));
            // brightest on its first frame, gone in two or three (research: 30-40 ms; longer reads as a flamethrower);
            // the flash's shape changes every shot, and big calibres light the street around the shooter more
            f.go.transform.localScale = Vector3.Scale(Vector3.one * scale * (suppressed ? 0.35f : Random.Range(0.8f, 1.25f)), new Vector3(Random.Range(0.8f, 1.2f), Random.Range(0.8f, 1.2f), Random.Range(0.7f, 1.4f)));
            f.peak = suppressed ? 0.8f : 3.2f + 1.6f * Mathf.Clamp01(scale - 1f);
            f.light.intensity = f.peak;
            f.life = f.maxLife = suppressed ? 0.03f : 0.038f;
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
                if (f.light && f.maxLife > 0f) f.light.intensity = f.peak * Mathf.Clamp01(f.life / f.maxLife);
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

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
            // rework 2: the textured parts (star, side flames, jets), each with its own gain and fade
            public readonly List<FlashPart> parts = new List<FlashPart>();
            public readonly List<Spark> sparks = new List<Spark>();
            public int used, bornFrame, sparksUsed;
            public float gain, lightLife, lightMax;
            public bool twoFrames;                  // the .50's second frame at 55%
        }

        class FlashPart
        {
            public MeshRenderer r;
            public MeshFilter f;
            public float gain, alpha, roll;
            public bool star;                       // faces down the bore (else a card along it, faded edge-on)
            public bool billboard;                  // turned to face the camera every frame
        }

        /// <summary>A hot particle thrown out of the muzzle: a streak card facing the camera, laid along its flight.</summary>
        class Spark
        {
            public MeshRenderer r;
            public Vector3 dir;                     // in the flash root's space (+Z down the bore)
            public float speed, length, travelled;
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

        // arm's-length spray budget, shared by the sprays of one moment (a blow, a kill)
        const float NearSprayWindow = 0.15f;
        const int NearMistBudget = 4, NearDropBudget = 14;
        float nearSprayFrom = -10f;
        int nearMist, nearDrops;

        /// <summary>A cone of spray: mist puffs and flying drops from a point, along dir with a spread.</summary>
        void Spray(Vector3 at, Vector3 dir, float speed, float spread, int mist, int drops, float mistSize, float dropSize)
        {
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            // at arm's length (a melee kill's gore) a few puffs read; dozens fogged a tenth of the view (melee stream).
            // The cap is shared by every spray in the same moment: a melee kill fires three (the blow's spray and the
            // kill's two), each capped alone, so 9 puffs and 30 drops covered 4.2-5.2% of the view in one frame
            // (integration, 2026-12-01; the master plan's MEL3 budget is 5%).
            var eye = Camera.main;
            if (eye && (eye.transform.position - at).sqrMagnitude < 2.5f * 2.5f)
            {
                if (Time.time - nearSprayFrom > NearSprayWindow) { nearSprayFrom = Time.time; nearMist = 0; nearDrops = 0; }
                mist = Mathf.Min(mist, 3, Mathf.Max(0, NearMistBudget - nearMist));
                drops = Mathf.Min(drops, 10, Mathf.Max(0, NearDropBudget - nearDrops));
                nearMist += mist;
                nearDrops += drops;
            }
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
            // rework 3 (zombies): blood lands on the static world only; a splat on a drivable car stayed in the air
            // where the car had been (ZombieGore.OnBloodSurface)
            if (Physics.Raycast(point + dir * 0.3f, along, out var hit, heavy ? 4.5f : 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                if (ZombieGore.OnBloodSurface(hit)) Splat(hit.point, hit.normal, heavy ? 0.8f : 0.5f);
            }
            else BloodDecal(point, dir);
            if (heavy && bloodDecalMat) BloodDecal(point, dir * 0.3f);
        }

        public void BloodDecal(Vector3 pos, Vector3 dir)
        {
            Vector3 start = pos + dir.normalized * Random.Range(0.3f, 1.2f) + Vector3.up * 0.5f;
            if (!Physics.Raycast(start, Vector3.down, out var hit, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore) || !ZombieGore.OnBloodSurface(hit)) return;
            Splat(hit.point, hit.normal, Random.Range(0.35f, 0.9f));
        }

        /// <summary>A flat blood splat on any surface (floor or wall); the oldest ones are reused.</summary>
        public void Splat(Vector3 point, Vector3 normal, float size)
        {
            // rework 3 (zombies): only where the static world really is (a splat is never left in the air: checked
            // back along the normal, so a caller's stale point or a car's surface puts nothing down)
            normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up;
            if (!Physics.Raycast(point + normal * 0.1f, -normal, out var under, 0.16f, ZombieGore.BloodSurfaceMask, QueryTriggerInteraction.Ignore)
                || !ZombieGore.OnBloodSurface(under)) return;
            point = under.point;
            if (SplatDecal(point, normal, size * 1.4f)) return;          // a textured decal; the mesh below is the fallback
            size = ZombieGore.SupportedSize(point, normal, size);        // a flat mesh can hang over an edge: shrink it
            if (size < 0.12f) return;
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

        // ------------------------------------------------------------------ muzzle flash (rework 2, WPN007)
        // Eighth playtest: "the AK's muzzle flash covers the whole screen, aimed and not: make it realistic (it looks
        // like a flat colour) and the right size". Root cause: the old flash (three flat unlit blobs, 5-9 cm) was
        // parented to the viewmodel's muzzle, which hangs on an FBX bone with a lossy scale of 100, so it drew 5-9 m
        // across. Now: the flash root takes the muzzle's pose but undoes its scale, and each shot is built from
        // textured cards (Resources/Rework2Weapons, drawn by WeaponFxAssets): a front star facing down the bore, side
        // flames along it (faded when seen edge-on), per-gun jets (the revolver's cylinder gap, the AK's brake ports),
        // a short point light half a metre ahead (it lights the street, not the glove) and a thin smoke wisp. The cards
        // show for one 60 Hz frame (a real flash lasts 1-2 ms; two frames for the .50), brightest at once; aimed, the
        // star over the front sight shrinks to 55% and fades to 45%. Values from "Research - Rework2 - Muzzle flash,
        // shell ejection and gun smoke VFX" (P0-1 to P1-2).
        public enum FlashKind { Pistol, Magnum, Revolver, Rifle, Smg, Shotgun }

        struct FlashSpec
        {
            public float star;                              // the front star's radius at the hip, metres
            public int bore;                                // camera-facing cards along the bore (a cone from any side)
            public float boreStep, boreSize;                // their spacing and base size, metres
            public float flameLen, flameWide, flameChance;  // side tongues along the bore
            public int flames;
            public float jetLen;                            // the revolver's gap jets, the AK's brake jet
            public float frames;                            // how long the cards show, in 60 Hz frames
            public float light, range;                      // the light's peak and reach
            public float secondChance, secondAt;            // an outer "secondary" fireball ahead, sometimes
            public float smokeChance, smokeGrow;
            public int smokeMin, smokeMax;
            public Vector2 smokeSize, smokeLife, smokeAlpha;
            public int sparkMin, sparkMax;                  // spark streaks per shot (master plan GUN7, frame 0)
            public float sparkScale, sparkCone;             // their length against the pistol's, and the cone they fly in (degrees)
        }

        static FlashSpec SpecOf(FlashKind k)
        {
            switch (k)
            {
                case FlashKind.Magnum:      // a round .50 fireball, tongues every shot, two frames
                    return new FlashSpec { star = 0.045f, bore = 4, boreStep = 0.04f, boreSize = 0.10f, flameLen = 0.13f, flameWide = 0.03f, flameChance = 1f, flames = 2, frames = 2f, light = 3f, range = 6f,
                                           secondChance = 0.25f, secondAt = 0.12f, smokeChance = 1f, smokeMin = 1, smokeMax = 2, smokeSize = new Vector2(0.05f, 0.08f), smokeLife = new Vector2(0.6f, 1.2f), smokeAlpha = new Vector2(0.15f, 0.25f), smokeGrow = 8f,
                                           sparkMin = 4, sparkMax = 8, sparkScale = 1f, sparkCone = 12f };
                case FlashKind.Revolver:    // a 5-6 petal star, and fire out of the cylinder gap to both sides
                    return new FlashSpec { star = 0.035f, bore = 4, boreStep = 0.04f, boreSize = 0.09f, flameLen = 0.10f, flameWide = 0.024f, flameChance = 0.5f, flames = 2, jetLen = 0.05f, frames = 1f, light = 3f, range = 5f,
                                           smokeChance = 1f, smokeMin = 1, smokeMax = 2, smokeSize = new Vector2(0.05f, 0.08f), smokeLife = new Vector2(0.6f, 1.2f), smokeAlpha = new Vector2(0.15f, 0.25f), smokeGrow = 8f,
                                           sparkMin = 4, sparkMax = 8, sparkScale = 1f, sparkCone = 12f };
                case FlashKind.Rifle:       // a long forward cone, the brake's jet up and to the right
                    return new FlashSpec { star = 0.032f, bore = 5, boreStep = 0.045f, boreSize = 0.09f, flameLen = 0.12f, flameWide = 0.024f, flameChance = 0.5f, flames = 2, jetLen = 0.09f, frames = 1f, light = 3f, range = 5f,
                                           secondChance = 0.3f, secondAt = 0.2f, smokeChance = 1f, smokeMin = 1, smokeMax = 2, smokeSize = new Vector2(0.04f, 0.06f), smokeLife = new Vector2(0.5f, 0.9f), smokeAlpha = new Vector2(0.12f, 0.22f), smokeGrow = 6f,
                                           sparkMin = 4, sparkMax = 6, sparkScale = 1f, sparkCone = 14f };
                case FlashKind.Smg:         // quick: at 900 rpm it flickers, never held. Its size is the master plan's (GUN8: 0.8 x
                                            // the pistol's 12 cm star, about 10 cm across). The star atlas draws its star in the
                                            // middle half of the card, so star = 0.096 shows a 9.6 cm star. At 0.048 it showed
                                            // 4.8 cm, centred 4-5 cm under the top of the front sight and rail, which hide the
                                            // muzzle from the eye at the hip: 0.01% on screen (rework 2 integration)
                    return new FlashSpec { star = 0.096f, bore = 3, boreStep = 0.04f, boreSize = 0.10f, flameLen = 0.075f, flameWide = 0.02f, flameChance = 0.5f, flames = 2, frames = 1f, light = 2.2f, range = 4f,
                                           smokeChance = 0.75f, smokeMin = 1, smokeMax = 1, smokeSize = new Vector2(0.03f, 0.05f), smokeLife = new Vector2(0.3f, 0.6f), smokeAlpha = new Vector2(0.10f, 0.20f), smokeGrow = 4f,
                                           // sparks: the plan's 4-8 per pistol shot (it fires a pistol round; GUN8's 0.8x scales the flash's size, not the count)
                                           sparkMin = 4, sparkMax = 8, sparkScale = 1f, sparkCone = 16f };
                case FlashKind.Shotgun:     // a wide, short ball
                    return new FlashSpec { star = 0.048f, bore = 3, boreStep = 0.05f, boreSize = 0.12f, flameLen = 0.15f, flameWide = 0.04f, flameChance = 1f, flames = 3, frames = 1f, light = 3f, range = 6f,
                                           smokeChance = 1f, smokeMin = 2, smokeMax = 2, smokeSize = new Vector2(0.05f, 0.08f), smokeLife = new Vector2(0.6f, 1.2f), smokeAlpha = new Vector2(0.15f, 0.25f), smokeGrow = 8f,
                                           sparkMin = 12, sparkMax = 20, sparkScale = 1f, sparkCone = 16f };
                default:                    // the 9 mm pistol: a compact 4-petal star
                    return new FlashSpec { star = 0.028f, bore = 4, boreStep = 0.03f, boreSize = 0.08f, flameLen = 0.08f, flameWide = 0.018f, flameChance = 0.5f, flames = 2, frames = 1f, light = 2.5f, range = 4f,
                                           smokeChance = 0.75f, smokeMin = 1, smokeMax = 1, smokeSize = new Vector2(0.03f, 0.05f), smokeLife = new Vector2(0.3f, 0.6f), smokeAlpha = new Vector2(0.10f, 0.20f), smokeGrow = 4f,
                                           sparkMin = 4, sparkMax = 8, sparkScale = 1f, sparkCone = 12f };
            }
        }

        /// <summary>How long a gun's flash cards show, seconds (tests).</summary>
        public static float FlashSeconds(FlashKind k) => SpecOf(k).frames / 60f;
        float lastRifleShot = -10f, lastShotAt = -10f;
        int rifleBurst;

        Material flashMat, smokeMat;
        Mesh[] starMeshes, flameMeshes;
        ParticleSystem smoke;
        MaterialPropertyBlock flashBlock;
        bool flashReady;
        /// <summary>Flashes fired so far, and the last one's parts (tests measure how much of the screen it covers).</summary>
        public int Flashes { get; private set; }
        public int SmokePuffs { get; private set; }
        Flash lastFlash;

        /// <summary>Shows or hides the last flash's cards and light without ending it (tests render with and without).</summary>
        public void ShowLastFlash(bool cards, bool light)
        {
            if (lastFlash == null) return;
            for (int i = 0; i < lastFlash.parts.Count; i++) lastFlash.parts[i].r.enabled = cards && i < lastFlash.used;
            for (int i = 0; i < lastFlash.sparks.Count; i++) lastFlash.sparks[i].r.enabled = cards && i < lastFlash.sparksUsed;
            if (lastFlash.light) lastFlash.light.enabled = light;
        }

        readonly List<bool> testShown = new List<bool>();
        bool testLight, testHeld;

        /// <summary>Tests, a frame of the last flash with and without it: 1 hides it all, 2 shows what this frame shows
        /// (cards and sparks as they are now) with the light off, 0 puts back what the frame had. (ShowLastFlash turns every
        /// card on, which after the cards' frame would show cards the player no longer sees.)</summary>
        public void SetLastFlashTestView(int mode)
        {
            if (lastFlash == null) return;
            var rs = new List<Renderer>();
            foreach (var p in lastFlash.parts) rs.Add(p.r);
            foreach (var s in lastFlash.sparks) rs.Add(s.r);
            if (!testHeld)
            {
                testShown.Clear();
                foreach (var r in rs) testShown.Add(r && r.enabled);
                testLight = lastFlash.light && lastFlash.light.enabled;
                testHeld = true;
            }
            for (int i = 0; i < rs.Count; i++) if (rs[i]) rs[i].enabled = mode != 1 && testShown[i];
            if (lastFlash.light) lastFlash.light.enabled = mode == 0 && testLight;
            if (mode == 0) testHeld = false;
        }

        /// <summary>Tests: lays the last flash out for this frame's camera now, as LateUpdate will.</summary>
        public void LayOutLastFlash()
        {
            if (lastFlash == null || !lastFlash.go || !lastFlash.go.activeSelf) return;
            if (lastFlash.life > 0f) ApplyFlash(lastFlash, lastFlash.maxLife > 0f ? lastFlash.life / lastFlash.maxLife : 0f);
            ApplySparks(lastFlash);
        }

        /// <summary>Whether the last flash is still on screen (seconds left).</summary>
        public float LastFlashLife => lastFlash != null ? lastFlash.life : 0f;
        /// <summary>The last flash's light intensity now and its range (tests).</summary>
        public Light LastFlashLight => lastFlash?.light;

        /// <summary>Where the last flash and its first cards are, as the camera sees them (tests' diagnostics).</summary>
        public string LastFlashReport(Camera cam)
        {
            if (lastFlash == null || !lastFlash.go || !cam) return "no flash";
            var root = lastFlash.go.transform;
            var sb = new System.Text.StringBuilder();
            Vector3 vp = cam.WorldToViewportPoint(root.position);
            sb.Append($"root under {(root.parent ? root.parent.name : "-")} at viewport ({vp.x:0.000}, {vp.y:0.000}, {vp.z:0.000} m), +Z {cam.transform.InverseTransformDirection(root.forward):F2}, lossy scale {root.lossyScale:F3}, active {root.gameObject.activeInHierarchy}, parts used {lastFlash.used} of {lastFlash.parts.Count}");
            for (int i = 0; i < Mathf.Min(lastFlash.used, 4); i++)
            {
                var r = lastFlash.parts[i].r;
                if (!r) continue;
                Vector3 c = cam.WorldToViewportPoint(r.bounds.center);
                sb.Append($"; card {i}: on {r.enabled}, active {r.gameObject.activeInHierarchy}, layer {r.gameObject.layer}, at ({c.x:0.000}, {c.y:0.000}, {c.z:0.000} m), size {r.bounds.size.magnitude:0.000} m, material {(r.sharedMaterial ? r.sharedMaterial.name : "none")}");
            }
            sb.Append($"; sparks {lastFlash.sparksUsed}");
            for (int i = 0; i < Mathf.Min(lastFlash.sparksUsed, 8); i++)
            {
                var sp = lastFlash.sparks[i];
                var t = sp.r.transform;
                Vector3 tail = cam.WorldToViewportPoint(t.TransformPoint(new Vector3(0f, -0.5f, 0f))), head = cam.WorldToViewportPoint(t.TransformPoint(new Vector3(0f, 0.5f, 0f)));
                Vector3 side = t.TransformVector(Vector3.right);
                sb.Append($"; spark {i}: on {sp.r.enabled}, {sp.length * 100f:0} cm, tail ({tail.x:0.000}, {tail.y:0.000}) head ({head.x:0.000}, {head.y:0.000}, {head.z:0.00} m), {side.magnitude * 1000f:0.0} mm wide");
            }
            return sb.ToString();
        }

        void SetUpFlash()
        {
            flashReady = true;
            flashMat = Resources.Load<Material>("Rework2Weapons/MuzzleFlash");
            smokeMat = Resources.Load<Material>("Rework2Weapons/MuzzleSmoke");
            flashBlock = new MaterialPropertyBlock();
            starMeshes = new Mesh[4];
            flameMeshes = new Mesh[4];
            for (int i = 0; i < 4; i++)
            {
                starMeshes[i] = CardMesh(i, true);
                flameMeshes[i] = CardMesh(4 + i, false);
            }
            if (smokeMat) smoke = MakeSmokeSystem(smokeMat);
            if (flashMat) { sparkMat = MakeSparkMaterial(flashMat); sparkMesh = SparkMesh(); }
        }

        // ------------------------------------------------------------------ spark streaks (master plan GUN7, frame 0)
        Material sparkMat;
        Mesh sparkMesh;

        /// <summary>"Reduce muzzle flash" (master plan GUN7, an accessibility option): flash size, light and sparks halved.
        /// Read from PlayerPrefs "dv.reduceMuzzleFlash" (1 on); no menu toggle yet (the UI stream's).</summary>
        public static bool ReduceMuzzleFlash
        {
            get => PlayerPrefs.GetInt("dv.reduceMuzzleFlash", 0) == 1;
            set => PlayerPrefs.SetInt("dv.reduceMuzzleFlash", value ? 1 : 0);
        }

        /// <summary>The flash's own material (same shader, premultiplied blending) on a streak drawn here: a soft line,
        /// brightest at its head, in a 2,000 K orange stored premultiplied. Its green stays under the core threshold even
        /// at the HDR gain, so a streak reads hot orange, never a white core.</summary>
        static Material MakeSparkMaterial(Material flash)
        {
            const int W = 16, H = 64;
            // linear: the premultiplied values are used as stored (read as sRGB, the colour shrank against its alpha and
            // the streaks drew as faint grey lines; wpn-3f1)
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true) { name = "SparkStreak", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W - 0.5f, v = (y + 0.5f) / H;
                    float across = Mathf.Exp(-(u * u) / (2f * 0.16f * 0.16f));
                    float along = Mathf.Pow(v, 0.7f) * (1f - Mathf.SmoothStep(0.88f, 1f, v));   // tail fades in, the head is brightest
                    float a = Mathf.Clamp01(across * along * 1.15f);
                    px[y * W + x] = new Color(1f * a, 0.15f * a, 0.015f * a, a);   // about 1,900-2,000 K, linear
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var m = new Material(flash) { name = "MuzzleSparks" };
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetTextureOffset("_BaseMap", Vector2.zero);
            return m;
        }

        /// <summary>A streak card: x across (unit width), y along its flight from the tail (-0.5) to the head (0.5).</summary>
        static Mesh SparkMesh()
        {
            var m = new Mesh { name = "SparkStreak" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// The shot's spark streaks (master plan GUN7, frame 0): unburnt powder and hot fragments thrown in a small cone
        /// round the bore, each a streak as long as it flies in one 60 Hz frame (speed / 60, 4-25 cm). Spread evenly round
        /// the bore with a random start, so some always fly up past the gun's top: on a gun whose handguard stands over the
        /// muzzle (the machine pistol) the fireball itself is hidden from the eye at the hip, and hip fire showed no flash at
        /// all (rework 2 integration). Aimed, only below the bore (GUN7's ADS damping), fewer and shorter, so nothing
        /// crosses the front post.
        /// </summary>
        void SpawnSparks(Flash f, FlashSpec spec, float aim, bool suppressed, bool reduce)
        {
            f.sparksUsed = 0;
            if (!sparkMat || suppressed || spec.sparkMax <= 0) return;
            int n = Random.Range(spec.sparkMin, spec.sparkMax + 1);
            if (aim > 0.5f) n = Mathf.Max(1, Mathf.RoundToInt(n * 0.5f));
            if (reduce) n = Mathf.Max(1, n / 2);
            float phase = Random.Range(0f, 360f);
            for (int i = 0; i < n; i++)
            {
                if (f.sparksUsed >= f.sparks.Count)
                {
                    var go = new GameObject("Spark");
                    go.transform.SetParent(f.go.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = sparkMesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = sparkMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    f.sparks.Add(new Spark { r = mr });
                }
                var sp = f.sparks[f.sparksUsed++];
                // round the bore: 0 is up, 180 down; aimed, only the lower half
                float round = aim > 0.5f ? 180f + Mathf.Lerp(-60f, 60f, (i + 0.5f) / n) + Random.Range(-10f, 10f)
                                         : phase + i * 360f / n + Random.Range(-15f, 15f);
                float off = spec.sparkCone * Random.Range(0.7f, 1f) * (aim > 0.5f ? 0.6f : 1f);
                sp.dir = Quaternion.AngleAxis(round, Vector3.forward) * (Quaternion.AngleAxis(-off, Vector3.right) * Vector3.forward);
                // burning powder leaves the muzzle far faster than 15 m/s, so most streaks reach the 25 cm clamp (12-30 m/s:
                // 20-25 cm); the shorter ones hid under a handguard over the muzzle at the hip (wpn-spark2, -3)
                sp.speed = Random.Range(12f, 30f) * spec.sparkScale * (aim > 0.5f ? 0.6f : 1f);
                sp.length = Mathf.Clamp(sp.speed / 60f, 0.04f, 0.25f);
                sp.travelled = 0f;
                sp.r.enabled = true;
            }
            for (int i = f.sparksUsed; i < f.sparks.Count; i++) f.sparks[i].r.enabled = false;
            ApplySparks(f);
        }

        /// <summary>Lays each streak along its flight, facing the camera: whole on the shot's frame and the next (in flight),
        /// half as bright on the one after, then gone (GUN7's frames +1 and +2).</summary>
        void ApplySparks(Flash f)
        {
            if (f.sparksUsed == 0 || !f.go) return;
            int age = Time.frameCount - f.bornFrame;
            var cam = Camera.main;
            var root = f.go.transform;
            float bright = age <= 1 ? 1f : age == 2 ? 0.5f : 0f;
            for (int i = 0; i < f.sparksUsed; i++)
            {
                var sp = f.sparks[i];
                if (bright <= 0f) { sp.r.enabled = false; continue; }
                var t = sp.r.transform;
                // the streak is the spark's path this frame, tail to head, seen from the eye: a card through its middle,
                // facing the eye, as long as the path's part across the line of sight. (Laid flat across the view at its
                // full length, a spark flying mostly away from the eye drew 300 px across the screen; wpn-spark7.)
                // flown so far: one 60 Hz frame's path per frame since the shot, as GUN7 counts the flash in frames (a
                // slow frame, as a test's, must not throw them out of sight in one step)
                sp.travelled = Mathf.Max(0, age) * sp.speed / 60f;
                Vector3 w0 = root.TransformPoint(sp.dir * (0.01f + sp.travelled)), w1 = root.TransformPoint(sp.dir * (0.01f + sp.travelled + sp.length));
                Vector3 mid = (w0 + w1) * 0.5f;
                Vector3 view = cam ? (mid - cam.transform.position).normalized : root.forward;
                Vector3 span = Vector3.ProjectOnPlane(w1 - w0, view);
                float len = span.magnitude;
                t.position = mid;
                t.rotation = Quaternion.LookRotation(view, len > 1e-6f ? span / len : (cam ? cam.transform.up : root.up));
                // the root carries the viewmodel lens's stretch across the view (the gun's own): the card's local length
                // undoes it so the streak spans exactly its path; its width keeps it, as the gun does
                float k = Mathf.Max(1e-4f, root.TransformVector(root.InverseTransformDirection(t.up)).magnitude);
                t.localScale = new Vector3(0.009f, Mathf.Max(len, 0.004f) / k, 1f);
                flashBlock.SetColor("_BaseColor", new Color(3.5f * bright, 3.5f * bright, 3.5f * bright, bright));
                sp.r.SetPropertyBlock(flashBlock);
            }
        }

        /// <summary>A card on one cell of the 4 x 2 flash atlas. A star lies across the bore (XY), centred; a flame lies
        /// along it (YZ), from the muzzle at z = 0 to its tip at z = 1, half a unit each side.</summary>
        static Mesh CardMesh(int cell, bool star)
        {
            float u0 = (cell % 4) / 4f, u1 = u0 + 0.25f, v1 = 1f - (cell / 4) * 0.5f, v0 = v1 - 0.5f;
            var m = new Mesh { name = star ? $"FlashStar{cell}" : $"FlashFlame{cell}" };
            if (star)
                m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            else
                m.vertices = new[] { new Vector3(0f, -0.5f, 0f), new Vector3(0f, -0.5f, 1f), new Vector3(0f, 0.5f, 1f), new Vector3(0f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.normals = star ? new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back } : new[] { Vector3.left, Vector3.left, Vector3.left, Vector3.left };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        ParticleSystem MakeSmokeSystem(Material mat)
        {
            var go = new GameObject("MuzzleSmoke");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.025f;                                     // warm gas rises a little
            main.maxParticles = 200;
            main.startSpeed = 0f;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1.6f));
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 3f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            // four puffs in the atlas
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.numTilesX = 2; tsa.numTilesY = 2;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0f);
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.99f);
            tsa.cycleCount = 1;
            ps.Play();
            return ps;
        }

        /// <summary>Older callers: a pistol-sized flash.</summary>
        public void MuzzleFlash(Transform muzzle, float scale = 1f, bool suppressed = false) => MuzzleFlash(muzzle, scale > 1.2f ? FlashKind.Magnum : FlashKind.Pistol, 0f, suppressed, null);

        /// <summary>
        /// One shot's flash at the muzzle (its +Z along the bore). aim: 0 at the hip, 1 aimed (the star over the front
        /// sight shrinks and fades). gap: a revolver's cylinder gap on the bore line, where hot gas jets out sideways.
        /// </summary>
        public void MuzzleFlash(Transform muzzle, FlashKind kind, float aim, bool suppressed, Transform gap)
        {
            if (!muzzle) return;
            if (!flashReady) SetUpFlash();
            Flash f = null;
            flashes.RemoveAll(x => !x.go);
            foreach (var x in flashes) if (x.life <= 0f) { f = x; break; }
            if (f == null)
            {
                var go = new GameObject("MuzzleFlash");
                var lgo = new GameObject("Light");
                lgo.transform.SetParent(go.transform, false);
                var light = lgo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.72f, 0.38f);          // warm, about 2200 K: a muzzle burns orange, not white
                light.shadows = LightShadows.None;
                f = new Flash { go = go, light = light };
                flashes.Add(f);
            }
            var spec = SpecOf(kind);
            aim = Mathf.Clamp01(aim);
            float sup = suppressed ? 0.3f : 1f;
            // the AK's first shot of a burst (a cold barrel) is bigger and shows a frame longer
            bool coldRifle = false;
            if (kind == FlashKind.Rifle)
            {
                rifleBurst = Time.time - lastRifleShot > 0.4f ? 0 : rifleBurst + 1;
                lastRifleShot = Time.time;
                coldRifle = rifleBurst == 0;
            }
            // the root takes the muzzle's pose, not its scale: the viewmodels' muzzles hang on FBX bones scaled 100x,
            // which made the old flash 5-9 m across
            var root = f.go.transform;
            root.SetParent(muzzle, false);
            // (uniformly: the smallest axis is the bone's own scale; the viewmodel lens adds its stretch across the view on
            // top, which the flash keeps, as the gun does)
            Vector3 ls = muzzle.lossyScale;
            float s = Mathf.Max(1e-4f, Mathf.Min(Mathf.Abs(ls.x), Mathf.Min(Mathf.Abs(ls.y), Mathf.Abs(ls.z))));
            root.localScale = Vector3.one / s;
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            f.used = 0;
            bool reduce = ReduceMuzzleFlash;
            float size = Random.Range(0.85f, 1.15f) * sup * (coldRifle ? 1.25f : 1f) * (reduce ? 0.5f : 1f);   // small, medium or large at random
            if (flashMat)
            {
                // the star across the bore, 1.2 cm ahead of the muzzle face (the gun and the front sight, drawn in front of
                // it, cover its middle); aimed it sits on the front sight: 55% of its size and 45% of its strength (master
                // plan GUN7; on the handguns the slide then hides most of it, as Half-Life 2 draws its flash behind the gun)
                float star = spec.star * size * Mathf.Lerp(1f, 0.55f, aim);
                float roll = Random.Range(0f, 360f);
                AddCard(f, true, false, Random.Range(0, 4), new Vector3(0f, 0f, 0.012f), roll, new Vector3(star * 2f, star * 2f, 1f), 3f, Mathf.Lerp(1f, 0.45f, aim));
                if (kind == FlashKind.Magnum)   // a round fireball: a second star turned across the first
                    AddCard(f, true, false, Random.Range(0, 4), new Vector3(0f, 0f, 0.02f), Random.Range(0f, 360f), new Vector3(star * 1.7f, star * 1.7f, 1f), 2.2f, Mathf.Lerp(0.9f, 0.4f, aim));
                else if (kind == FlashKind.Smg) // a rounder burst: a second star 45 degrees round from the first, so whatever the
                                                // roll a petal's worth of flash clears the front sight and rail, which hide the
                                                // muzzle from the eye at the hip (a lone 4-petal star rolled with its petals
                                                // sideways showed 0.01% of the screen, upright 0.06%; rework 2 integration)
                    AddCard(f, true, false, Random.Range(0, 4), new Vector3(0f, 0f, 0.016f), roll + 45f, new Vector3(star * 1.8f, star * 1.8f, 1f), 2.4f, Mathf.Lerp(0.85f, 0.4f, aim));
                // camera-facing cards along the bore, tapering towards the tip: a cone from behind and from the side; aimed,
                // smaller (they stack up behind the star, over the target)
                for (int i = 1; i <= spec.bore; i++)
                {
                    float sz = spec.boreSize * size * (8f - i) / 6f * Mathf.Lerp(1f, 0.6f, aim);
                    AddCard(f, true, true, Random.Range(0, 4), new Vector3(0f, 0f, 0.012f + i * spec.boreStep * size), Random.Range(0f, 360f), new Vector3(sz, sz, 1f), 2f, Mathf.Lerp(1f, 0.6f, aim));
                }
                // the outer "secondary" fireball, ragged and not on every shot (it burns in the air ahead of the gun)
                if (spec.secondChance > 0f && Random.value < spec.secondChance && !suppressed)
                {
                    float sz = spec.star * 1.6f * size;
                    AddCard(f, true, true, Random.Range(0, 4), new Vector3(0f, 0f, spec.secondAt * Random.Range(0.85f, 1.25f)), Random.Range(0f, 360f), new Vector3(sz, sz, 1f), 1.6f, 0.5f * Mathf.Lerp(1f, 0.6f, aim));
                }
                // side tongues along the bore, at right angles to each other, on some shots
                if (Random.value < spec.flameChance)
                {
                    float roll0 = Random.Range(0f, 180f);
                    for (int i = 0; i < spec.flames; i++)
                    {
                        float len = spec.flameLen * size * Random.Range(0.8f, 1.2f);
                        float wide = spec.flameWide * size * Random.Range(0.8f, 1.2f);
                        AddCard(f, false, false, Random.Range(0, 4), new Vector3(0f, 0f, 0.004f), 0f, new Vector3(1f, wide * 2f, len), 1.6f, Mathf.Lerp(1f, 0.7f, aim),
                                Quaternion.Euler(0f, 0f, roll0 + i * 180f / spec.flames + Random.Range(-10f, 10f)));
                    }
                }
                if (kind == FlashKind.Rifle && !suppressed)
                {
                    // the brake's cut throws the gas up and to the right (45 degrees up, 30 right), against the climb; a
                    // little blast out of the side ports. Each jet's card faces back up the gun, so it isn't seen edge-on.
                    Vector3 upRight = Quaternion.Euler(-45f, 30f, 0f) * Vector3.forward;
                    AddCard(f, false, false, Random.Range(0, 4), new Vector3(0f, 0.004f, -0.02f), 0f, new Vector3(1f, spec.flameWide * 1.2f * size, spec.jetLen * size * Random.Range(0.9f, 1.1f)), 1.6f, Mathf.Lerp(1f, 0.7f, aim),
                            Quaternion.LookRotation(upRight, Vector3.right));
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 dir = new Vector3(side, Random.Range(-0.1f, 0.15f), 0.4f).normalized;
                        AddCard(f, false, false, Random.Range(0, 4), new Vector3(0f, 0f, -0.03f), 0f, new Vector3(1f, spec.flameWide * 0.8f * size, spec.jetLen * 0.45f * size), 1.4f, Mathf.Lerp(0.8f, 0.55f, aim),
                                Quaternion.LookRotation(dir, Vector3.up));
                    }
                }
                if (kind == FlashKind.Revolver && gap && !suppressed)
                {
                    // the gap between the cylinder and the barrel leaks a thin fan of fire out to both sides, at right
                    // angles to the bore and tilted 20 degrees up
                    Vector3 at = root.InverseTransformPoint(gap.position);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 dir = Quaternion.AngleAxis(side * 20f, Vector3.forward) * new Vector3(side, 0f, Random.Range(-0.05f, 0.1f)).normalized;
                        AddCard(f, false, false, Random.Range(0, 4), at, 0f, new Vector3(1f, 0.015f, spec.jetLen * Random.Range(0.8f, 1.2f)), 1.4f, Mathf.Lerp(0.8f, 0.6f, aim),
                                Quaternion.LookRotation(dir, Vector3.up));
                    }
                }
            }
            else if (!warnedFlash) { warnedFlash = true; Debug.LogError("[Effects] Resources/Rework2Weapons/MuzzleFlash missing: shots have no flash (ViewmodelImporter/WeaponFxAssets makes it)"); }
            for (int i = f.used; i < f.parts.Count; i++) f.parts[i].r.enabled = false;
            // a short flash of light on the street, half a metre ahead of the muzzle: on the muzzle the glove, 15 cm
            // away, got 400 times the light of a wall 3 m away and blew out (research P0-4); shadowless, and it reveals
            // the horde at night. Lives 50 ms, easing out.
            f.light.transform.localPosition = new Vector3(0f, 0f, 0.5f);
            f.light.range = spec.range;
            f.peak = spec.light * (suppressed ? 0.25f : 1f) * Mathf.Lerp(1f, 0.8f, aim) * (reduce ? 0.5f : 1f);
            f.light.intensity = f.peak;
            f.light.enabled = true;
            f.lightLife = f.lightMax = 0.05f;
            // the cards: one 60 Hz frame (at least one rendered frame), two for the .50 and the AK's cold first shot
            f.twoFrames = spec.frames > 1.5f || coldRifle;
            f.life = f.maxLife = (f.twoFrames ? 2f : 1f) / 60f;
            f.gain = 1f;
            f.bornFrame = Time.frameCount;
            f.go.SetActive(true);
            lastFlash = f;
            Flashes++;
            ApplyFlash(f, 1f);
            SpawnSparks(f, spec, aim, suppressed, reduce);
            // a thin wisp of smoke from the muzzle, left in the world (the player walks out of it); aimed, fainter and kept
            // below the line of sight. The first shot after a pause always smokes (a cold barrel); the rest by chance
            bool coldShot = Time.time - lastShotAt > 0.5f;
            lastShotAt = Time.time;
            if (smoke && (coldShot || Random.value < spec.smokeChance))
            {
                var ep = new ParticleSystem.EmitParams();
                Vector3 fwd = muzzle.forward;
                int puffs = Random.Range(spec.smokeMin, spec.smokeMax + 1);
                for (int i = 0; i < puffs; i++)
                {
                    ep.position = muzzle.position + fwd * Random.Range(0.02f, 0.06f) + Random.insideUnitSphere * 0.008f;
                    Vector3 rise = Vector3.up * Mathf.Lerp(Random.Range(0.1f, 0.3f), -0.05f, aim);
                    ep.velocity = fwd * Random.Range(0.9f, 1.2f) + Random.insideUnitSphere * 0.08f + rise;
                    ep.startSize = Random.Range(spec.smokeSize.x, spec.smokeSize.y) * spec.smokeGrow / 4f;   // the curve grows it about 4.5x
                    ep.startLifetime = Random.Range(spec.smokeLife.x, spec.smokeLife.y);
                    float a = Random.Range(spec.smokeAlpha.x, spec.smokeAlpha.y) * Mathf.Lerp(1f, 0.5f, aim);
                    float grey = Random.Range(0.72f, 0.85f);
                    ep.startColor = new Color(grey, grey, grey, a);
                    ep.rotation = Random.Range(0f, 360f);
                    smoke.Emit(ep, 1);
                    SmokePuffs++;
                }
            }
        }

        bool warnedFlash;

        void AddCard(Flash f, bool star, bool billboard, int cell, Vector3 pos, float roll, Vector3 scale, float gain, float alpha, Quaternion? rot = null)
        {
            if (f.used >= f.parts.Count)
            {
                var go = new GameObject("FlashCard");
                go.transform.SetParent(f.go.transform, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = flashMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                f.parts.Add(new FlashPart { r = mr, f = mf });
            }
            var p = f.parts[f.used++];
            p.star = star;
            p.billboard = billboard;
            p.gain = gain;
            p.alpha = alpha;
            p.roll = roll;
            p.f.sharedMesh = star ? starMeshes[cell] : flameMeshes[cell];
            p.r.transform.localPosition = pos;
            p.r.transform.localRotation = rot ?? Quaternion.Euler(0f, 0f, roll);
            p.r.transform.localScale = scale;
            p.r.enabled = true;
        }

        /// <summary>The flash's look this frame (k: 1 at birth, 0 gone). HDR: the star's core about 3x white, the bore
        /// cards 2x, the tongues 1.6x (research P0-5: +1.5 stops, +1, +0.5-1), with premultiplied blending so it keeps its
        /// shape over a bright sky. Side cards fade as they turn edge-on; bore cards turn to face the camera.</summary>
        void ApplyFlash(Flash f, float k)
        {
            var cam = Camera.main;
            // full for its frame; the .50's second frame at 55%
            float a = f.twoFrames ? (k > 0.5f ? 1f : 0.55f) : 1f;
            for (int i = 0; i < f.used; i++)
            {
                var p = f.parts[i];
                float view = 1f;
                if (cam)
                {
                    if (p.billboard) p.r.transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up) * Quaternion.Euler(0f, 0f, p.roll);
                    Vector3 to = (p.r.transform.position - cam.transform.position).normalized;
                    Vector3 n = p.star ? p.r.transform.forward : p.r.transform.right;
                    float d = Mathf.Abs(Vector3.Dot(to, n));
                    view = p.billboard ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.45f, d));
                }
                float g = Mathf.Min(3f, p.gain);
                flashBlock.SetColor("_BaseColor", new Color(g, g, g, Mathf.Clamp01(a * p.alpha * view)));
                p.r.SetPropertyBlock(flashBlock);
            }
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
                // the sparks fly on through frames +1 and +2 (laid out in LateUpdate, after the camera moves); the flash
                // stays up while they do, even when a slow frame has run its light out
                bool sparksOn = f.sparksUsed > 0 && Time.frameCount - f.bornFrame < 3;
                if (f.life <= 0f && f.lightLife <= 0f && !sparksOn) continue;
                // the frame it was fired on shows it whole, whatever the order of this Update and the shot's
                if (Time.frameCount != f.bornFrame)
                {
                    if (f.life > 0f)
                    {
                        f.life -= dt;
                        if (f.life <= 0f) { f.life = 0f; for (int i = 0; i < f.parts.Count; i++) f.parts[i].r.enabled = false; }
                    }
                    f.lightLife -= dt;
                }
                // the light eases out over its 50 ms
                if (f.light && f.lightMax > 0f) { float u = Mathf.Clamp01(f.lightLife / f.lightMax); f.light.intensity = f.peak * u * u; }
                if ((f.life <= 0f && f.lightLife <= 0f && !sparksOn) || !f.go.transform.parent)
                {
                    f.life = 0f;
                    f.lightLife = 0f;
                    f.go.SetActive(false);
                    f.go.transform.SetParent(transform, false);
                }
            }
        }

        void LateUpdate()
        {
            // the side cards fade as they turn edge-on to the camera, which moved this frame
            foreach (var f in flashes)
            {
                if (f.life > 0f && f.go && f.go.activeSelf) ApplyFlash(f, f.maxLife > 0f ? f.life / f.maxLife : 0f);
                if (f.sparksUsed > 0 && f.go && f.go.activeSelf) ApplySparks(f);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS
{
    /// <summary>How much gore the game shows (research VFX #9: one switch every gore call goes through).</summary>
    public enum GoreLevel { Off, Reduced, Full }

    /// <summary>
    /// Zombie gore for the remaster (ZOM remaster, research "VFX for zombie combat" actions 1, 5, 6, 7):
    ///  - pooled world-space particle systems (one per role, fed with Emit: no GameObject per particle) for arterial
    ///    spurts, blood mist and meat/bone chunks that bounce off the world;
    ///  - wounds: dark, wet blood patches parented to the bone that was hit, so they move with the body
    ///    (projector decals slide over skinned meshes, so they are not used on zombies);
    ///  - head bursts for shotgun and magnum headshot kills, neck spurts, and pools of blood that spread under corpses.
    /// Materials come from the ZombieLibrary (built by the editor, so the shaders are in the build); without them it
    /// makes its own. Effects.cs (the weapons stream) still draws the bullet-hit puffs and wall splats.
    /// </summary>
    public class ZombieGore : MonoBehaviour
    {
        public static GoreLevel Level = GoreLevel.Full;
        static ZombieGore inst;

        public static ZombieGore I
        {
            get
            {
                if (inst) return inst;
                if (Level == GoreLevel.Off) return null;
                var go = new GameObject("ZombieGore");
                inst = go.AddComponent<ZombieGore>();
                return inst;
            }
        }

        // ------------------------------------------------------------------ corpses (idle zombies feed on them)
        /// <summary>Recent bodies on the ground (dead zombies and the dead placed in the world). Wanderers feed on them.</summary>
        public static readonly List<Transform> Corpses = new List<Transform>();

        public static void AddCorpse(Transform body)
        {
            if (!body) return;
            Corpses.RemoveAll(c => !c);
            if (Corpses.Count >= 48) Corpses.RemoveAt(0);
            Corpses.Add(body);
        }

        /// <summary>The nearest corpse within range of a point, or null.</summary>
        public static Transform NearestCorpse(Vector3 p, float range, Transform except = null)
        {
            Transform best = null; float bd = range * range;
            for (int i = Corpses.Count - 1; i >= 0; i--)
            {
                var c = Corpses[i];
                if (!c) { Corpses.RemoveAt(i); continue; }
                if (c == except) continue;
                float d = (c.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        // ------------------------------------------------------------------ setup
        ParticleSystem drops, mist, chunks;
        Material woundMat, poolMat, stumpMat, boneMat;
        Mesh[] blobs;      // MeshFactory.Blob is a lumpy sphere of radius 1: scale = radius
        Mesh quad;

        /// <summary>A flat 1 x 1 m square on the ground plane (y up), for pools.</summary>
        static Mesh FlatQuad()
        {
            var m = new Mesh { name = "GoreQuad" };
            m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }
        // dark arterial red, never cartoon red (the post exposure lifts everything: first photos read as paint)
        static readonly Color Arterial = new Color(0.19f, 0.01f, 0.012f);
        static readonly Color Dark = new Color(0.09f, 0.005f, 0.006f);
        /// <summary>
        /// Rework 3 (ninth playtest item 3, "the blood on the zombies turns black after a punch"): the old wound colour,
        /// sRGB 0.14 red (1.7% reflectance in linear light) on the matte toon shader, drew every wound black in shade.
        /// Wounds are now fresh, wet blood (URP Lit, glossy) that dries darker and duller over minutes.
        /// </summary>
        public static readonly Color WoundColour = new Color(0.14f, 0.012f, 0.014f);
        public static readonly Color WoundFresh = new Color(0.46f, 0.035f, 0.035f);
        public static readonly Color WoundDry = new Color(0.27f, 0.06f, 0.045f);
        public const float WoundFreshGloss = 0.78f, WoundDryGloss = 0.28f;
        /// <summary>Seconds until a wound has dried (it darkens and dulls gradually, most in the first half).</summary>
        public static float WoundDrySeconds = 240f;
        // rework 3: sRGB 0.13 red under a 0.9 gloss read as a grey-black stain in the photos; a pool is very dark red
        public static readonly Color PoolColour = new Color(0.26f, 0.018f, 0.02f);
        public const float PoolGloss = 0.82f;
        public const float PoolSpec = 0.6f;
        /// <summary>
        /// Surfaces blood may be painted on: the static world only. A drivable car (Vehicle layer) drives away from a
        /// splat placed on it, and the splat stayed hanging in the air (ninth playtest item 13).
        /// </summary>
        public const int BloodSurfaceMask = 1 << Layers.Default;

        void Awake()
        {
            inst = this;
            var lib = GameManager.I ? GameManager.I.zombieLibrary : null;
            blobs = new Mesh[6];
            for (int i = 0; i < blobs.Length; i++) blobs[i] = MeshFactory.Blob(911 + i * 7, 0.45f, 1);

            Material dropMat = lib && lib.goreDrops ? lib.goreDrops : MakeParticleMaterial(DropTexture(), false);
            Material mistMat = lib && lib.goreMist ? lib.goreMist : MakeParticleMaterial(SoftTexture(), true);
            Material fleshMat = lib && lib.goreFlesh ? lib.goreFlesh : MakeLit(Color.white, 0.45f, true, null);
            woundMat = lib && lib.goreWound && IsWetWound(lib.goreWound) ? lib.goreWound : MakeWoundMaterial();
            poolMat = lib && lib.gorePool ? lib.gorePool : MakePoolMaterial(SplatTexture(), null);
            // a pool saved by an older build blends premultiplied ("preserve specular"): its gloss and ripples drew a grey
            // square round every pool (ninth playtest). Plain alpha blending fades the reflection with the shape.
            if (poolMat && poolMat.HasProperty("_SrcBlend") && ((int)poolMat.GetFloat("_SrcBlend") != (int)BlendMode.SrcAlpha
                || (poolMat.HasProperty("_BaseColor") && poolMat.GetColor("_BaseColor") != PoolColour)))
            {
                poolMat = new Material(poolMat) { name = poolMat.name + " (alpha)" };
                poolMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                poolMat.SetFloat("_BlendModePreserveSpecular", 0f);
                poolMat.SetColor("_BaseColor", PoolColour);
                if (poolMat.HasProperty("_Smoothness")) poolMat.SetFloat("_Smoothness", PoolGloss);
            }
            stumpMat = lib && lib.goreStump ? lib.goreStump : MakeLit(new Color(0.42f, 0.07f, 0.07f), 0.5f, false, null);
            boneMat = MakeLit(new Color(0.78f, 0.73f, 0.62f), 0.25f, false, null);
            quad = FlatQuad();

            drops = MakeSystem("BloodDrops", dropMat, ParticleSystemRenderMode.Stretch, 900, 1.6f, false);
            mist = MakeSystem("BloodMist", mistMat, ParticleSystemRenderMode.Billboard, 160, 0.06f, false);
            chunks = MakeSystem("GoreChunks", fleshMat, ParticleSystemRenderMode.Mesh, 220, 1.4f, true);
            var cr = chunks.GetComponent<ParticleSystemRenderer>();
            cr.SetMeshes(new[] { blobs[0], blobs[1], blobs[2] });
            cr.shadowCastingMode = ShadowCastingMode.On;
        }

        void OnDestroy() { if (inst == this) inst = null; }

        ParticleSystem MakeSystem(string name, Material mat, ParticleSystemRenderMode mode, int max, float gravity, bool collide)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startLifetime = 1f;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            if (mode == ParticleSystemRenderMode.Billboard)
            {
                // mist: grows and fades (the colour curve multiplies the emitted colour)
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1f)));
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.4f, 0.4f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var vel = ps.limitVelocityOverLifetime; vel.enabled = true; vel.drag = 3.5f; vel.limit = 50f;
            }
            if (collide)
            {
                var c = ps.collision;
                c.enabled = true;
                c.type = ParticleSystemCollisionType.World;
                c.mode = ParticleSystemCollisionMode.Collision3D;
                c.quality = ParticleSystemCollisionQuality.Medium;
                c.collidesWith = Layers.WorldMask;
                c.bounce = 0.12f;
                c.dampen = 0.55f;
                c.lifetimeLoss = 0f;
                c.maxCollisionShapes = 64;
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
                rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
                main.startRotation3D = true;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = mode == ParticleSystemRenderMode.Mesh;
            if (mode == ParticleSystemRenderMode.Stretch) { r.velocityScale = 0.02f; r.lengthScale = 1.2f; }
            // never a screen-filling blot at arm's length (melee stream, eighth playtest's white smear on a melee hit)
            if (mode != ParticleSystemRenderMode.Mesh) r.maxParticleSize = 0.06f;
            r.sortingFudge = 0f;
            ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------ emitters
        bool Reduced => Level == GoreLevel.Reduced;

        /// <summary>A fan of stretched drops along a direction (spread in degrees), dark arterial red.</summary>
        public void Spray(Vector3 pos, Vector3 dir, int count, float speed, float spread, float size = 0.014f)
        {
            if (Reduced) count = Mathf.Max(1, count / 3);
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 d = Quaternion.AngleAxis(Random.Range(0f, 360f), dir) * Quaternion.AngleAxis(Random.Range(0f, spread), Perp(dir)) * dir;
                ep.position = pos + Random.insideUnitSphere * 0.02f;
                ep.velocity = d * speed * Random.Range(0.55f, 1.15f);
                ep.startSize = size * Random.Range(0.6f, 1.5f);
                ep.startLifetime = Random.Range(0.5f, 1.1f);
                ep.startColor = Color.Lerp(Arterial, Dark, Random.value * 0.6f);
                drops.Emit(ep, 1);
            }
        }

        /// <summary>A puff of fine blood mist (reads at range, research VFX #5).</summary>
        public void Mist(Vector3 pos, Vector3 dir, float size, int count = 4)
        {
            if (Reduced) count = 1;
            // the puff flies back towards the hitter: at arm's length (a melee blow) it went into the camera (melee stream)
            var eye = Camera.main;
            if (eye && (eye.transform.position - pos).sqrMagnitude < 2.5f * 2.5f) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position = pos + Random.insideUnitSphere * size * 0.15f;
                ep.velocity = (dir * Random.Range(0.6f, 2.2f) + Random.insideUnitSphere * 0.6f);
                ep.startSize = size * Random.Range(0.7f, 1.3f);
                ep.startLifetime = Random.Range(0.35f, 0.7f);
                ep.startColor = new Color(0.24f, 0.015f, 0.015f, 0.6f);
                ep.rotation = Random.Range(0f, 360f);
                mist.Emit(ep, 1);
            }
        }

        /// <summary>Meat and bone pieces that fly out and bounce on the ground (mesh particles, one draw).</summary>
        public void Chunks(Vector3 pos, Vector3 dir, int count, float speed, float boneShare = 0.25f)
        {
            if (Reduced) count = Mathf.Max(1, count / 3);
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                bool bone = Random.value < boneShare;
                ep.position = pos + Random.insideUnitSphere * 0.05f;
                ep.velocity = (dir + Random.insideUnitSphere * 0.75f + Vector3.up * 0.35f).normalized * speed * Random.Range(0.5f, 1.2f);
                float s = Random.Range(0.011f, 0.03f) * (bone ? 0.7f : 1f);      // blob radius 1: 2-6 cm pieces
                ep.startSize3D = new Vector3(s * Random.Range(0.7f, 1.4f), s * Random.Range(0.5f, 1f), s * Random.Range(0.7f, 1.4f));
                ep.startLifetime = Random.Range(5f, 9f);
                ep.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                ep.startColor = bone ? new Color(0.78f, 0.72f, 0.6f) : Color.Lerp(new Color(0.45f, 0.06f, 0.07f), new Color(0.6f, 0.2f, 0.2f), Random.value * 0.5f);
                chunks.Emit(ep, 1);
            }
        }

        static Vector3 Perp(Vector3 v) => Mathf.Abs(v.y) < 0.9f ? Vector3.Cross(v, Vector3.up).normalized : Vector3.Cross(v, Vector3.right).normalized;

        // ------------------------------------------------------------------ attached gore
        /// <summary>A blood patch on the body, parented to a bone so it moves with it. Diameter and thickness in metres.</summary>
        public GameObject WoundBlob(Transform bone, Vector3 worldPos, Vector3 normal, float size, float thickness)
        {
            size *= 0.5f; thickness *= 0.5f;      // blob radius 1
            var go = new GameObject("Wound");
            go.layer = bone.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = blobs[Random.Range(0, blobs.Length)];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = woundMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.transform.SetPositionAndRotation(worldPos, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.transform.localScale = new Vector3(size * Random.Range(0.8f, 1.2f), thickness, size * Random.Range(0.7f, 1.3f));
            go.transform.SetParent(bone, true);
            Wet(mr, Time.time);
            wounds.Add((mr, Time.time));
            return go;
        }

        // ------------------------------------------------------------------ wounds drying (rework 3)
        readonly List<(MeshRenderer r, float born)> wounds = new List<(MeshRenderer, float)>();
        int woundCursor;
        MaterialPropertyBlock woundBlock;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), SmoothnessId = Shader.PropertyToID("_Smoothness");
        /// <summary>Test hook: seconds added to every wound's age (to see a wound minutes later without waiting).</summary>
        public static float WoundAgeOffset;

        /// <summary>How dry a wound of this age is: 0 fresh, 1 dry. Most of the change in the first half.</summary>
        public static float Dryness(float age) => 1f - Mathf.Pow(1f - Mathf.Clamp01(age / Mathf.Max(1f, WoundDrySeconds)), 2f);

        /// <summary>The colour and gloss a wound of this age shows (fresh: red and wet; dry: dark brown-red, dull).</summary>
        public static void WoundLook(float age, out Color colour, out float gloss)
        {
            float k = Dryness(age);
            colour = Color.Lerp(WoundFresh, WoundDry, k);
            gloss = Mathf.Lerp(WoundFreshGloss, WoundDryGloss, k);
        }

        void Wet(MeshRenderer r, float born)
        {
            if (!r) return;
            woundBlock ??= new MaterialPropertyBlock();
            WoundLook(Time.time - born + WoundAgeOffset, out var c, out var g);
            r.GetPropertyBlock(woundBlock);
            woundBlock.SetColor(BaseColorId, c);
            woundBlock.SetFloat(SmoothnessId, g);
            r.SetPropertyBlock(woundBlock);
        }

        /// <summary>The look of a wound now (tests and probes).</summary>
        public bool WoundNow(Renderer r, out Color colour, out float gloss)
        {
            colour = default; gloss = 0f;
            if (!r) return false;
            woundBlock ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(woundBlock);
            colour = woundBlock.GetColor(BaseColorId);
            gloss = woundBlock.GetFloat(SmoothnessId);
            return true;
        }

        void Update()
        {
            // a few wounds a frame: drying is slow, nobody sees a frame's difference
            int n = Mathf.Min(wounds.Count, 24);
            for (int i = 0; i < n && wounds.Count > 0; i++)
            {
                if (woundCursor >= wounds.Count) woundCursor = 0;
                var w = wounds[woundCursor];
                if (!w.r) { wounds.RemoveAt(woundCursor); continue; }
                Wet(w.r, w.born);
                woundCursor++;
            }
        }

        static bool IsWetWound(Material m) => m && m.shader && m.shader.name == "Universal Render Pipeline/Lit";

        /// <summary>Fresh blood on skin: URP Lit, opaque, glossy; the colour and gloss are set per wound as it dries.</summary>
        public static Material MakeWoundMaterial()
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) return MakeLit(WoundFresh, 0.8f, false, null);
            var m = new Material(sh) { name = "Gore_WoundWet" };
            m.SetColor("_BaseColor", WoundFresh);
            m.SetFloat("_Smoothness", WoundFreshGloss);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetFloat("_EnvironmentReflections", 1f);
            return m;
        }

        /// <summary>A raw stump (meat with a ring of bone) where a head or limb was.</summary>
        public GameObject Stump(Transform bone, Vector3 worldPos, Vector3 up, float size)
        {
            size *= 0.5f;                          // diameter in, blob radius 1
            var go = new GameObject("Stump");
            go.layer = Layers.Ragdoll;
            go.AddComponent<MeshFilter>().sharedMesh = blobs[3];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = stumpMat;
            go.transform.SetPositionAndRotation(worldPos, Quaternion.FromToRotation(Vector3.up, up));
            go.transform.localScale = new Vector3(size, size * 0.55f, size);
            go.transform.SetParent(bone, true);
            // the spine sticking out of it
            var bonePiece = new GameObject("Bone");
            bonePiece.layer = Layers.Ragdoll;
            bonePiece.AddComponent<MeshFilter>().sharedMesh = blobs[4];
            var br = bonePiece.AddComponent<MeshRenderer>();
            br.sharedMaterial = boneMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            bonePiece.transform.SetPositionAndRotation(worldPos + up * size * 0.35f, Quaternion.FromToRotation(Vector3.up, up));
            bonePiece.transform.localScale = new Vector3(size * 0.3f, size * 0.6f, size * 0.3f);
            bonePiece.transform.SetParent(go.transform, true);
            return go;
        }

        /// <summary>Pulsing arterial spurts from a stump that follows the body (a few seconds, weakening).</summary>
        public void Spurt(Transform at, Vector3 localDir, float seconds)
        {
            if (!at || Level == GoreLevel.Off) return;
            var s = at.gameObject.AddComponent<GoreSpurt>();
            s.Begin(this, localDir, seconds * (Reduced ? 0.4f : 1f));
        }

        /// <summary>Blows a zombie's head apart: the head shrinks away, chunks, mist and a spray fly along the shot, a stump stays, the neck spurts.</summary>
        public void HeadBurst(Transform head, Transform neck, Vector3 dir, float scale)
        {
            if (!head) return;
            Vector3 c = head.position + (neck ? (head.position - neck.position).normalized : Vector3.up) * 0.1f * scale;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            Chunks(c, dir + Vector3.up * 0.4f, 14, 3.4f, 0.3f);
            Spray(c, dir + Vector3.up * 0.25f, 34, 4.2f, 32f, 0.016f);
            Spray(c, Vector3.up, 12, 2.2f, 60f, 0.018f);
            Mist(c, dir, 0.5f * scale, 5);
            Mist(c - dir * 0.1f, -dir, 0.3f * scale, 2);       // back-spatter towards the shooter
            // blood on what is behind it (and on the ground round it)
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = i < 3 ? (dir + Random.insideUnitSphere * 0.35f + Vector3.down * 0.15f).normalized : Vector3.down;
                if (Physics.Raycast(c, d, out var hit, 5f, Layers.WorldMask, QueryTriggerInteraction.Ignore) && OnBloodSurface(hit))
                    Splat(hit.point, hit.normal, Random.Range(0.35f, 0.7f));
            }
            AudioFX.Play("gore_dismember", c, 1f, 0.85f, 0.08f, 40f);
            AudioFX.Play("bone_break", c, 0.9f, 0.8f, 0.1f, 30f);
            head.localScale = Vector3.one * 0.0001f;
            var stumpAt = neck ? neck : head.parent;
            if (stumpAt)
            {
                Vector3 up = (head.position - stumpAt.position).sqrMagnitude > 1e-6f ? (head.position - stumpAt.position).normalized : stumpAt.up;
                Stump(stumpAt, head.position, up, 0.14f * scale);
                var spurtAt = new GameObject("NeckSpurt");
                spurtAt.transform.SetParent(stumpAt, false);
                spurtAt.transform.position = head.position;
                Spurt(spurtAt.transform, spurtAt.transform.InverseTransformDirection(up), 2.8f);
            }
        }

        // ------------------------------------------------------------------ splats and pools
        readonly Queue<GameObject> splats = new Queue<GameObject>();

        /// <summary>
        /// A dark spatter on a wall or the ground (the pool's organic shape, smaller and flat on the surface). Effects.cs
        /// has its own splats for bullet hits; these are for the head bursts.
        /// </summary>
        public void Splat(Vector3 point, Vector3 normal, float size)
        {
            if (Level == GoreLevel.Off) return;
            size *= Reduced ? 0.6f : 1f;
            // rework 3: a projected decal wraps the surface it lands on and never sticks out past an edge; the flat
            // quad below is the fallback, sized down until the surface carries all of it
            var fx = Effects.I;
            if (fx && fx.HasRealBlood) { fx.Splat(point, normal, size * 0.8f); return; }
            size = SupportedSize(point, normal, size);
            if (size < 0.12f) return;
            GameObject go = splats.Count >= 40 ? splats.Dequeue() : null;
            if (!go)
            {
                go = new GameObject("BloodSplat");
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = poolMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            go.transform.SetPositionAndRotation(point + normal * 0.008f, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.transform.localScale = new Vector3(size, 1f, size * Random.Range(0.6f, 1.0f));
            splats.Enqueue(go);
        }

        /// <summary>A hit blood may be painted on: the static world (not a car that drives off with it, not a trigger).</summary>
        public static bool OnBloodSurface(in RaycastHit hit)
        {
            var c = hit.collider;
            if (!c || c.isTrigger || (BloodSurfaceMask & (1 << c.gameObject.layer)) == 0) return false;
            var rb = c.attachedRigidbody;
            return !rb || rb.isKinematic && !c.GetComponentInParent<Vehicle>();
        }

        /// <summary>
        /// Whether the surface carries a flat patch of this width here: the ground (or wall) found within 3 cm of the
        /// plane under its centre and round its rim. Shrinks the patch until it does (0 when even a small one hangs off).
        /// A flat quad laid at a step's edge stuck out over the drop (ninth playtest: the pool over the stage edge).
        /// </summary>
        public static float SupportedSize(Vector3 point, Vector3 normal, float size, int rays = 12)
        {
            normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up;
            Vector3 t = Perp(normal), b = Vector3.Cross(normal, t);
            float s = size;
            while (s >= 0.12f)
            {
                bool ok = true;
                float r = s * 0.5f;              // the blob reaches about half the quad's width from its centre
                for (int i = 0; i < rays && ok; i++)
                {
                    float a = i * Mathf.PI * 2f / rays;
                    Vector3 p = point + (t * Mathf.Cos(a) + b * Mathf.Sin(a)) * r;
                    ok = Physics.Raycast(p + normal * 0.1f, -normal, out var h, 0.13f, BloodSurfaceMask, QueryTriggerInteraction.Ignore)
                         && OnBloodSurface(h) && Vector3.Dot(h.normal, normal) > 0.8f;
                }
                if (ok) return s;
                s *= 0.8f;
            }
            return 0f;
        }

        readonly Queue<GameObject> pools = new Queue<GameObject>();
        float poolLift = 0.005f;

        /// <summary>A pool of blood that spreads on the ground under a body over a few seconds.</summary>
        public void Pool(Vector3 at, float radius, Transform owner)
        {
            if (Level == GoreLevel.Off) return;
            if (!Physics.Raycast(at + Vector3.up * 0.6f, Vector3.down, out var hit, 2.5f, BloodSurfaceMask, QueryTriggerInteraction.Ignore) || !OnBloodSurface(hit)) return;
            if (Vector3.Angle(hit.normal, Vector3.up) > 35f) return;
            // rework 3: no bigger than the floor under it carries (a pool by a step's edge hung out over the drop)
            radius *= Reduced ? 0.6f : 1f;
            radius = SupportedSize(hit.point, hit.normal, radius * 2f, 16) * 0.5f;
            if (radius < 0.1f) return;
            GameObject go;
            if (pools.Count >= 28) { go = pools.Dequeue(); if (go) { var oldGrow = go.GetComponent<GorePool>(); if (oldGrow) Destroy(oldGrow); } }
            else go = null;
            if (!go)
            {
                go = new GameObject("BloodPool");
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = poolMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            go.transform.SetParent(null, false);
            // each pool a hair higher than the last, so overlapping pools never flicker
            poolLift = poolLift >= 0.012f ? 0.005f : poolLift + 0.0008f;
            go.transform.SetPositionAndRotation(hit.point + hit.normal * poolLift, Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.SetActive(true);
            var grow = go.AddComponent<GorePool>();
            grow.target = radius;
            grow.owner = owner;
            pools.Enqueue(go);
        }

        // ------------------------------------------------------------------ materials (fallbacks; the editor makes the real ones)
        public static Material MakeParticleMaterial(Texture2D tex, bool soft)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!sh) return MaterialLibrary.Toon(new Color(0.35f, 0.03f, 0.03f), 0f);
            var m = new Material(sh) { name = soft ? "Gore_Mist" : "Gore_Drops" };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        public static Material MakeLit(Color c, float spec, bool vertexColour, Texture2D splat)
        {
            var m = new Material(MaterialLibrary.Toon(c, 0f, spec)) { name = "Gore_Lit" };
            m.SetColor(MaterialLibrary.BaseColorId, c);
            m.SetFloat(MaterialLibrary.SpecId, spec);
            m.SetFloat(MaterialLibrary.RimId, 0f);
            if (vertexColour) m.SetFloat(MaterialLibrary.VertexColorId, 1f);
            if (splat)
            {
                m.SetTexture("_BaseMap", splat);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            return m;
        }

        /// <summary>
        /// A pool's shape (alpha) and shading: one organic blob whose edge wanders (noise along the angle, so the
        /// outline is smooth at any size, not a union of circles: the first pools looked like paper cut-outs), a few
        /// runs leaking out of it, and a darker, clotted middle. Tinted by the material colour.
        /// </summary>
        public static Texture2D SplatTexture(int size = 512, int seed = 5)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "GoreSplat", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float so = seed * 3.7f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(u * u + v * v) * 2f, ang = Mathf.Atan2(v, u);
                    float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    // edge radius: low-frequency wobble plus a few leaks (runs) where the ground falls away
                    float edge = 0.62f + 0.16f * (Mathf.PerlinNoise(ca * 1.6f + so, sa * 1.6f + so) - 0.5f) * 2f
                                 + 0.07f * (Mathf.PerlinNoise(ca * 4.5f + so, sa * 4.5f) - 0.5f) * 2f;
                    float leak = Mathf.Pow(Mathf.Clamp01(Mathf.PerlinNoise(ca * 3f + 11f + so, sa * 3f + 7f) * 1.6f - 0.75f), 1.5f);
                    edge += leak * 0.35f;
                    float a = Mathf.Clamp01((edge - r) * 14f);          // a soft edge (alpha-blended pools; second pass)
                    float shade = Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(r / Mathf.Max(0.1f, edge)))          // darker, thicker middle
                                  * Mathf.Lerp(0.85f, 1f, Mathf.PerlinNoise(u * 18f + so, v * 18f));      // clots
                    byte s = (byte)(Mathf.Clamp01(shade) * 255f);
                    px[y * size + x] = new Color32(s, s, s, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        /// <summary>
        /// The pool's surface relief as a normal map (linear RGB, tangent space): a thicker middle that falls off to
        /// the edge, clots and a few ripples, so the wet reflection breaks up like real blood instead of a flat sheet.
        /// </summary>
        public static Texture2D PoolNormalTexture(int size = 256, int seed = 5)
        {
            var hgt = new float[size * size];
            float so = seed * 3.7f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(u * u + v * v) * 2f;
                    float body = Mathf.Clamp01(1f - r * r);                                           // thicker in the middle
                    float clots = Mathf.PerlinNoise(u * 22f + so, v * 22f) * 0.5f + Mathf.PerlinNoise(u * 55f, v * 55f + so) * 0.25f;
                    // rework 3: no ripple rings. A sine of the radius drew concentric rings in the reflection, which
                    // read as a grey target over every corpse (ninth playtest); blood is thick and does not ripple
                    hgt[y * size + x] = body * 0.6f + clots * 0.35f;
                }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "GorePoolNormal", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float k = 3.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hl = hgt[y * size + Mathf.Max(0, x - 1)], hr = hgt[y * size + Mathf.Min(size - 1, x + 1)];
                    float hd = hgt[Mathf.Max(0, y - 1) * size + x], hu = hgt[Mathf.Min(size - 1, y + 1) * size + x];
                    var n = new Vector3((hl - hr) * k, (hd - hu) * k, 1f).normalized;
                    px[y * size + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255f), (byte)((n.y * 0.5f + 0.5f) * 255f), (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        /// <summary>
        /// Wet blood (second pass: "dark, glossy and textured, soft edges, not a flat red disc"): URP's Lit shader,
        /// alpha-blended so the edge fades into the ground, very smooth so it mirrors the sky and lamps, with the relief
        /// normal map. Falls back to the cut-out toon material if URP Lit is missing.
        /// </summary>
        public static Material MakePoolMaterial(Texture2D baseMap, Texture2D normalMap)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) return MakeLit(PoolColour, PoolSpec, false, baseMap);
            var m = new Material(sh) { name = "Gore_PoolWet" };
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", PoolColour);
            m.SetFloat("_Smoothness", PoolGloss);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            // rework 3: plain alpha, NOT "preserve specular". URP's material check turns Alpha + preserve specular
            // (its default) into premultiplied blending (One, OneMinusSrcAlpha, _ALPHAPREMULTIPLY_ON), which keeps the
            // reflection where alpha is 0: the whole 1 m quad showed as a glossy grey square (ninth playtest, item 13).
            // The same lesson as the cars' glass ("premultiplied transparency keeps reflections at zero alpha").
            m.SetFloat("_BlendModePreserveSpecular", 0f);
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_ReceiveShadows", 1f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            if (normalMap)
            {
                m.SetTexture("_BumpMap", normalMap);
                m.SetFloat("_BumpScale", 0.7f);
                m.EnableKeyword("_NORMALMAP");
            }
            m.renderQueue = (int)RenderQueue.Transparent - 10;      // under other see-through things (particles, glass)
            return m;
        }

        public static Texture2D DropTexture(int size = 32)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "GoreDrop", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2((x + 0.5f) / size, (y + 0.5f) / size), new Vector2(0.5f, 0.5f)) * 2f;
                    float a = Mathf.Clamp01((1f - d) * 3f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        public static Texture2D SoftTexture(int size = 64)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "GoreSoft", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                    float n = Mathf.PerlinNoise(u * 6f, v * 6f);
                    float a = Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * (0.55f + 0.45f * n);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        internal void EmitDrops(Vector3 pos, Vector3 dir, int count, float speed, float spread) => Spray(pos, dir, count, speed, spread);
    }

    /// <summary>Pulsing arterial spurts from a stump that follows it (a heart that is about to stop).</summary>
    public class GoreSpurt : MonoBehaviour
    {
        ZombieGore gore;
        Vector3 localDir;
        float until, started, nextPulse;

        public void Begin(ZombieGore g, Vector3 dir, float seconds)
        {
            gore = g; localDir = dir; started = Time.time; until = Time.time + seconds; nextPulse = Time.time;
        }

        void Update()
        {
            if (!gore || Time.time > until) { Destroy(this); return; }
            if (Time.time < nextPulse) return;
            float left = Mathf.Clamp01((until - Time.time) / Mathf.Max(0.1f, until - started));
            nextPulse = Time.time + Mathf.Lerp(0.42f, 0.3f, left);        // the beat slows as it bleeds out
            Vector3 d = transform.TransformDirection(localDir).normalized;
            gore.Spray(transform.position, d, Mathf.RoundToInt(Mathf.Lerp(3f, 14f, left)), Mathf.Lerp(0.8f, 3.4f, left), 14f, 0.02f);
        }
    }

    /// <summary>A blood pool spreading to its size, then staying until its body is gone.</summary>
    public class GorePool : MonoBehaviour
    {
        public float target = 0.8f;
        public Transform owner;
        float t;
        bool ownerSet;

        void Start() { ownerSet = owner; transform.localScale = new Vector3(0.05f, 1f, 0.05f); }

        void Update()
        {
            if (ownerSet && !owner) { gameObject.SetActive(false); Destroy(this); return; }
            if (t > 1f) return;
            t += Time.deltaTime / 9f;
            float k = 1f - (1f - Mathf.Clamp01(t)) * (1f - Mathf.Clamp01(t));
            float s = Mathf.Max(0.05f, target * 2f * k);
            transform.localScale = new Vector3(s, 1f, s * 0.85f);
        }
    }
}

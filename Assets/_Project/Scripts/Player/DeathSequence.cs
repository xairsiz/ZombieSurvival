using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS
{
    /// <summary>
    /// The player's death (rework 3, PLR005; ninth playtest item 8: "after I die there is no death animation; the normal
    /// fists come into my hands").
    ///
    /// Root cause of the fists: GameManager.OnPlayerDied called <c>Weapons.Equip(-1)</c> to take the held weapon out of
    /// the hands before it went into the death bag. In this game "nothing equipped" IS the fists (WeaponHandler.Current
    /// falls back to them), so Equip(-1) built the fists' viewmodel and played their draw; WeaponHandler kept animating
    /// it while you were dead. And nothing moved the camera: it stayed at eye height with a dark overlay on top.
    ///
    /// Now, the moment you die:
    ///  - the hands go: the viewmodel is hidden at once and WeaponHandler equips nothing while you are dead;
    ///  - the body falls: over about a second the knees give, then the body drops, accelerating, and the head lands
    ///    beside where you stood with a small bounce; the view tips onto its side and turns a little. The head never goes
    ///    through the ground (a ray finds the floor under it every frame) or into a wall (a sphere cast shortens the fall);
    ///  - the picture drains: a global grade desaturates and darkens it, with a vignette;
    ///  - then the death screen fades in (HUD, <see cref="ScreenDelay"/> after death).
    /// Getting up (<see cref="End"/>, from GameManager.Respawn) puts everything back.
    /// </summary>
    [DefaultExecutionOrder(900)]   // after PlayerController (order 0) wrote the camera pivot for the frame
    public class DeathSequence : MonoBehaviour
    {
        public static DeathSequence Local { get; private set; }

        [Tooltip("How long the body takes to reach the ground, seconds")] public float fallSeconds = 1.05f;
        [Tooltip("Eye above the ground once down, m")] public float groundEye = 0.2f;
        [Tooltip("The head on its side once down, degrees of roll")] public float lyingRoll = 78f;
        [Tooltip("How far the head lands from where you stood, m (less when something is in the way)")] public float headTravel = 0.75f;

        /// <summary>Seconds from death to the death screen's fade-in (the fall, then the grade).</summary>
        public const float ScreenDelay = 1.5f;

        public bool Active { get; private set; }
        /// <summary>Seconds of the sequence played so far (0 when alive). Its own clock: a frame counts at most
        /// <see cref="MaxStep"/>, so a hitch on the frame of death (the bag is built then) can't skip half the fall. The
        /// first batch test run lost the first 0.6 s of the fall to two long frames.</summary>
        public float Elapsed => Active ? clock : 0f;
        public const float MaxStep = 0.05f;
        /// <summary>0 standing, 1 on the ground.</summary>
        public float Fallen => Mathf.Clamp01(Elapsed / Mathf.Max(0.05f, fallSeconds));
        /// <summary>The grade's weight: 0 none, 1 grey and dark.</summary>
        public float GradeWeight => grade && grade.enabled ? grade.weight : 0f;
        /// <summary>The ground height under where the head comes to rest.</summary>
        public float RestGroundY { get; private set; }
        public Volume Grade => grade;

        PlayerController pc;
        WeaponHandler weapons;
        PlayerStats stats;
        Vector3 startPos, endPos;
        Quaternion startRot, endRot;
        float clock;
        bool thud;
        Volume grade;
        readonly System.Collections.Generic.List<Light> dimmed = new System.Collections.Generic.List<Light>();

        void Awake()
        {
            Local = this;
            pc = GetComponent<PlayerController>();
            weapons = GetComponent<WeaponHandler>();
            stats = GetComponent<PlayerStats>();
        }

        void OnDestroy()
        {
            if (Local == this) Local = null;
            if (grade) Destroy(grade.gameObject);
        }

        /// <summary>Starts the death: hands away, the fall, the grade. GameManager calls it once the body is out of any car.</summary>
        public void Begin()
        {
            if (Active || !pc || !pc.cameraPivot) return;
            Active = true;
            clock = 0f;
            thud = false;

            // the hands: whatever was held is out of view at once, and nothing is drawn in until you get up
            if (weapons) weapons.SetViewVisible(false);
            pc.targetFov = 0f;              // an aimed gun's zoom lets go
            pc.moveMultiplier = 1f;
            pc.lookMultiplier = 1f;
            if (Flashlight.I) Flashlight.I.SwitchOff();   // the torch went into the bag with everything else

            // where the head lands: away from what hit you (a fresh hit), else back and to one side
            var pivot = pc.cameraPivot;
            startPos = pivot.position;
            startRot = pivot.rotation;
            Vector3 feet = transform.position;
            Vector3 look = Vector3.ProjectOnPlane(pivot.forward, Vector3.up);
            if (look.sqrMagnitude < 1e-4f) look = transform.forward;
            look.Normalize();
            Vector3 dir = Vector3.zero;
            if (stats && stats.HurtFlash > 0.05f && stats.LastDamageFrom != Vector3.zero)
                dir = Vector3.ProjectOnPlane(feet - stats.LastDamageFrom, Vector3.up);
            if (dir.sqrMagnitude < 1e-4f) dir = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * -look;
            dir.Normalize();

            // a wall or a car in the way shortens the fall (checked at chest and knee height)
            float travel = headTravel;
            foreach (float y in new[] { 0.9f, 0.4f })
                if (Physics.SphereCast(feet + Vector3.up * y, 0.2f, dir, out var hit, headTravel + 0.25f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    travel = Mathf.Min(travel, Mathf.Max(0f, hit.distance - 0.25f));
            Vector3 land = feet + dir * travel;
            RestGroundY = GroundY(land, feet.y);
            endPos = new Vector3(land.x, RestGroundY + groundEye, land.z);

            // the head on its side: the top of the head points away from the feet (along the fall), the face looks across
            // the body, to whichever side is nearer where you were looking, a little down along the ground. (The first
            // version kept the old view direction: after a fall backwards that looked straight back at your own bag.)
            Vector3 across = Vector3.Cross(Vector3.up, dir);
            if (Vector3.Dot(across, look) < 0f) across = -across;
            across = Quaternion.AngleAxis(Random.Range(-10f, 10f), Vector3.up) * across;
            float down = 6f * Mathf.Deg2Rad, roll = lyingRoll * Mathf.Deg2Rad;
            Vector3 view = across * Mathf.Cos(down) - Vector3.up * Mathf.Sin(down);
            Vector3 headUp = dir * Mathf.Sin(roll) + Vector3.up * Mathf.Cos(roll);
            endRot = Quaternion.LookRotation(view, headUp);

            // the hands' fill light (it lives with the viewmodel) would light the road under the face: off while down
            dimmed.Clear();
            if (weapons && weapons.Lens)
                foreach (var l in weapons.Lens.GetComponentsInChildren<Light>())
                    if (l.enabled) { l.enabled = false; dimmed.Add(l); }

            EnsureGrade();
            grade.enabled = true;
            grade.weight = 0f;
        }

        /// <summary>Getting up (GameManager.Respawn, after the body is alive again): the camera back on the body, the
        /// grade off, the hands back (empty: the fists come up with their draw).</summary>
        public void End()
        {
            bool was = Active;
            Active = false;
            if (grade) { grade.weight = 0f; grade.enabled = false; }
            foreach (var l in dimmed) if (l) l.enabled = true;
            dimmed.Clear();
            if (was && pc && pc.cameraPivot)
            {
                pc.cameraPivot.localPosition = new Vector3(0f, pc.standHeight - 0.14f, 0f);
                pc.cameraPivot.localRotation = Quaternion.identity;
            }
            if (weapons && !(stats && stats.IsDead))
            {
                weapons.SetViewVisible(true);
                if (weapons.EquippedStack == null) weapons.Equip(-1);
            }
        }

        // Update, not LateUpdate: the execution order (900) puts it after PlayerController's own write of the pivot, and
        // anything that reads the camera later in the frame (coroutines, tests, the audio listener) sees the fallen pose
        void Update()
        {
            if (!Active) return;
            if (stats && !stats.IsDead) { End(); return; }
            clock += Mathf.Min(Time.deltaTime, MaxStep);
            float p = Fallen;
            // the knees give (a quarter of the height in the first 30%), then the body drops, accelerating
            float h = p < 0.3f ? 0.25f * Mathf.SmoothStep(0f, 1f, p / 0.3f)
                               : 0.25f + 0.75f * Sq(Mathf.Clamp01((p - 0.3f) / 0.55f));
            // the head hits the ground and bounces a few centimetres
            float bounce = p > 0.85f ? 0.035f * Mathf.Sin(Mathf.Clamp01((p - 0.85f) / 0.15f) * Mathf.PI) : 0f;
            Vector3 pos = Vector3.Lerp(startPos, endPos, h);
            pos.y += bounce;
            // never through the floor: whatever lies under the head now (a kerb, a step) holds it up
            float floor = GroundY(pos, RestGroundY);
            pos.y = Mathf.Max(pos.y, floor + groundEye * 0.75f);
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.12f) / 0.73f));
            pc.cameraPivot.SetPositionAndRotation(pos, Quaternion.Slerp(startRot, endRot, turn));

            if (!thud && p >= 0.85f)
            {
                thud = true;
                AudioFX.Play2D("body_fall", 0.9f, 0.95f);
                AudioFX.Play2D("step1", 0.6f, 0.7f);
            }

            // grey and dark, from just after the fall starts until the death screen comes up
            if (grade) grade.weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Elapsed - 0.15f) / (ScreenDelay - 0.3f)));
        }

        static float Sq(float x) => x * x;

        /// <summary>The floor under a point (a ray down from 1.2 m above it), or the fallback when nothing is there.</summary>
        static float GroundY(Vector3 at, float fallback)
        {
            if (Physics.Raycast(new Vector3(at.x, Mathf.Max(at.y, fallback) + 1.2f, at.z), Vector3.down, out var g, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                return g.point.y;
            return fallback;
        }

        /// <summary>A global grade above the world's (priority 500): colour drained to 15%, half the light, a vignette.</summary>
        void EnsureGrade()
        {
            if (grade) return;
            var go = new GameObject("Death Grade");
            go.layer = Layers.Default;     // the camera's volume mask takes Default
            grade = go.AddComponent<Volume>();
            grade.isGlobal = true;
            grade.priority = 500f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "DeathGrade";
            var ca = profile.Add<ColorAdjustments>(false);
            ca.saturation.Override(-85f);
            ca.colorFilter.Override(new Color(0.5f, 0.47f, 0.46f));
            ca.contrast.Override(12f);
            var vig = profile.Add<Vignette>(false);
            vig.intensity.Override(0.5f);
            vig.smoothness.Override(0.6f);
            vig.color.Override(Color.black);
            grade.sharedProfile = profile;
        }
    }
}

using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The melee weapons' and the fists' first-person arms (rework 2, WPN008 and WPN009): what RiggedViewModel does not
    /// do for them. The inspect (R with the fists or a melee weapon in hand), the hit-stop (when a blow connects the
    /// arms freeze for the same few hundredths of a second as the swing's timer, so the clip and the hit stay in step),
    /// and the importer's measurements of every clip for the tests. The swings themselves are the rig's PunchL and
    /// PunchR clips, played by RiggedViewModel.Punch: both arms are animated (the left one guards or pulls back), where
    /// the old swing turned the whole rig and had to fold the left arm away.
    /// </summary>
    [DisallowMultipleComponent]
    public class MeleeViewModel : MonoBehaviour
    {
        public Animator animator;
        [Tooltip("The inspect clip's length at speed 1, seconds (0: none)")]
        public float inspectLength;
        [Tooltip("Both hands' wrist and middle knuckle bones (tests: the left hand must be on screen in the idle)")]
        public Transform handR, handL, knuckleR, knuckleL;
        [Header("Importer measurements (Tools/Blender/melee_rig.py makes the clips; Unity measures them again)")]
        public string[] clipNames = new string[0];
        [Tooltip("The worst wrist bend of each clip, degrees: the bind pose's forearm carried by the hand against the real forearm")]
        public float[] wristR = new float[0], wristL = new float[0];

        [Tooltip("The heavy punch (the fists' right hook): its clip length and when its blow lands, seconds at speed 1 (0: none)")]
        public float hookLength, hookHit;

        static readonly int InspectHash = Animator.StringToHash("Inspect");
        static readonly int HookHash = Animator.StringToHash("Hook");
        float frozenUntil, inspectUntil;
        bool frozen;

        public bool HasHook => animator && hookLength > 0f;
        public int Hooks { get; private set; }

        /// <summary>Plays the heavy punch so its blow lands at duration x hitFraction (the game's hit time), as
        /// RiggedViewModel.Punch times the light ones.</summary>
        public void Hook(float duration, float hitFraction)
        {
            if (!HasHook) return;
            float gameHit = Mathf.Max(0.05f, duration * hitFraction);
            float speed = hookHit > 0.02f ? hookHit / gameHit : hookLength / Mathf.Max(0.05f, duration);
            animator.SetFloat(RiggedViewModel.PunchSpeedId, speed);
            animator.Play(HookHash, 0, 0f);
            inspectUntil = 0f;
            Hooks++;
        }

        public int Inspects { get; private set; }
        public int HitStops { get; private set; }
        public bool Inspecting => Time.time < inspectUntil;

        /// <summary>Plays the inspect; false when the rig has none or one is already playing.</summary>
        public bool Inspect()
        {
            if (!animator || inspectLength <= 0f || Inspecting) return false;
            animator.CrossFadeInFixedTime(InspectHash, 0.15f, 0, 0f);
            inspectUntil = Time.time + inspectLength;
            Inspects++;
            return true;
        }

        /// <summary>Cuts an inspect short (a swing, a weapon change): the swing's own Play replaces the state.</summary>
        public void StopInspect() => inspectUntil = 0f;

        /// <summary>Freezes the arms for seconds (a blow that connects; research: 40-80 ms of hit-stop sells the weight).</summary>
        public void HitStop(float seconds)
        {
            if (!animator || seconds <= 0f) return;
            animator.speed = 0f;
            frozen = true;
            frozenUntil = Mathf.Max(frozenUntil, Time.time + seconds);
            HitStops++;
        }

        void Update()
        {
            if (frozen && Time.time >= frozenUntil)
            {
                frozen = false;
                if (animator) animator.speed = 1f;
            }
        }

        void OnDisable()
        {
            if (animator) animator.speed = 1f;
            frozen = false;
        }
    }
}

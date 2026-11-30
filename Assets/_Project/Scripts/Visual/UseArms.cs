using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The gloved arms eating, drinking, taking pills and bandaging the left forearm (ART001), built by
    /// ViewmodelImporter.BuildUse from keyed poses (Tools/Blender/fp_melee/use.json). The item rides in the right fist
    /// on the grip markers, the way a melee weapon does; the clip plays over the game's use time.
    /// </summary>
    [DisallowMultipleComponent]
    public class UseArms : MonoBehaviour
    {
        public Animator animator;
        [Tooltip("The right fist's grip and two markers: along the held thing's up, and the way the fist points")]
        public Transform grip, gripUp, gripFwd;
        [Tooltip("Clip lengths at speed 1, seconds: eat, drink, pills, bandage")]
        public float eatLength, drinkLength, pillsLength, bandageLength;
        [Tooltip("When the item reaches the mouth (or the bandage first goes round the arm), seconds at speed 1")]
        public float eatHit, drinkHit, pillsHit, bandageHit;

        public static readonly int UseSpeedId = Animator.StringToHash("UseSpeed");

        /// <summary>What is playing, for tests.</summary>
        public string State { get; private set; } = "Idle";

        /// <summary>Plays the use over this many seconds; returns when (seconds from now) the item reaches the mouth.</summary>
        public float Play(UseSound kind, float seconds)
        {
            string state = kind == UseSound.Drink ? "Drink" : kind == UseSound.Pills ? "Pills" : kind == UseSound.Bandage ? "Bandage" : "Eat";
            float len = kind == UseSound.Drink ? drinkLength : kind == UseSound.Pills ? pillsLength : kind == UseSound.Bandage ? bandageLength : eatLength;
            float hit = kind == UseSound.Drink ? drinkHit : kind == UseSound.Pills ? pillsHit : kind == UseSound.Bandage ? bandageHit : eatHit;
            if (!animator || len <= 0f) return seconds * 0.4f;
            float speed = len / Mathf.Max(0.1f, seconds);
            animator.SetFloat(UseSpeedId, speed);
            animator.Play(state, 0, 0f);
            animator.Update(0f);
            State = state;
            return hit / speed;
        }

        /// <summary>Puts a model in the right fist: its origin on the grip, its +Y along the hand's up marker.</summary>
        public void Hold(GameObject item)
        {
            if (!item || !grip || !gripUp || !gripFwd) return;
            Vector3 u = (gripUp.position - grip.position).normalized;
            Vector3 f = Vector3.ProjectOnPlane(gripFwd.position - grip.position, u).normalized;
            item.transform.SetParent(grip, true);
            item.transform.SetPositionAndRotation(grip.position, Quaternion.LookRotation(f, u));
            Vector3 ls = grip.lossyScale;
            item.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
            item.name = "Held";
            // items stand on their origin: slide one down so the fist closes round its middle, not its base
            var rends = item.GetComponentsInChildren<Renderer>();
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                foreach (var r in rends) b.Encapsulate(r.bounds);
                float tall = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(u.x), Mathf.Abs(u.y), Mathf.Abs(u.z))));
                item.transform.position -= u * tall * 0.45f;
            }
        }
    }
}

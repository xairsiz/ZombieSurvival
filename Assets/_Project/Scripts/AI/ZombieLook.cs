using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Picks one of the character's looks when a zombie appears (remaster: fresh, gored, rotten; baked by
    /// ZombieSkins in the editor) and varies its height a little, so a crowd of the same seven bodies doesn't read as
    /// clones. Looks are shared materials (no per-instance copies or property blocks: the SRP Batcher keeps working).
    /// </summary>
    [DisallowMultipleComponent]
    public class ZombieLook : MonoBehaviour
    {
        public int looks = 1, slots = 1, current;
        [Tooltip("looks x slots: table[look * slots + slot]")] public Material[] table;
        [Tooltip("Height varies by up to this fraction either way")] [Range(0f, 0.1f)] public float heightJitter = 0.035f;
        [Tooltip("Eye glints, shown after dusk")] public Renderer[] eyes;

        static readonly HashSet<ZombieLook> Live = new HashSet<ZombieLook>();
        static bool eyesOn;

        void Awake()
        {
            if (table != null && looks > 1 && table.Length >= looks * slots) Apply(Random.Range(0, looks));
            if (heightJitter > 0f) Jitter(Random.Range(1f - heightJitter, 1f + heightJitter));
            if (table != null) foreach (var m in table) if (m) Shared.Add(m);
        }

        void OnEnable() { Live.Add(this); ShowEyes(eyesOn); }
        void OnDisable() => Live.Remove(this);

        void ShowEyes(bool on)
        {
            if (eyes == null) return;
            // a dead zombie's eyes don't shine
            var z = GetComponent<Zombie>();
            if (z && z.IsDead) on = false;
            foreach (var e in eyes) if (e) e.enabled = on;
        }

        // ------------------------------------------------------------------ moonlit rim
        /// <summary>Every zombie look material in use (shared, a few dozen).</summary>
        static readonly HashSet<Material> Shared = new HashSet<Material>();
        static float rimNight = -1f;
        public const float DayRim = 0.5f, NightRim = 1f;
        static readonly Color DayRimColour = new Color(0.6f, 0.68f, 0.85f), NightRimColour = new Color(0.55f, 0.68f, 1f);

        /// <summary>
        /// At night the cool rim on zombies grows (the art bible: zombies must separate from the dark wall behind
        /// them; the first night photos showed them as unlit shapes). Called a couple of times a second (HordeCrowd).
        /// </summary>
        public static void UpdateRim(float night)
        {
            // eye glints after dusk; the dead lose theirs (checked here, twice a second)
            bool on = night > 0.45f;
            foreach (var l in Live) if (l && (on != eyesOn || (on && l.eyes != null && l.eyes.Length > 0 && l.eyes[0] && l.eyes[0].enabled && l.GetComponent<Zombie>() is Zombie zz && zz.IsDead))) l.ShowEyes(on);
            eyesOn = on;
            if (Mathf.Abs(night - rimNight) < 0.04f) return;
            rimNight = night;
            float s = Mathf.Lerp(DayRim, NightRim, night);
            var c = Color.Lerp(DayRimColour, NightRimColour, night);
            Shared.RemoveWhere(m => !m);
            foreach (var m in Shared) { m.SetFloat(MaterialLibrary.RimId, s); m.SetColor(RimColourId, c); }
        }

        static readonly int RimColourId = Shader.PropertyToID("_RimColor");

        void OnApplicationQuit()
        {
            // the materials are assets in the editor: leave them as they were built
            rimNight = -1f;
            foreach (var m in Shared) if (m) { m.SetFloat(MaterialLibrary.RimId, DayRim); m.SetColor(RimColourId, DayRimColour); }
        }

        /// <summary>Puts on look <paramref name="look"/> (every detail level).</summary>
        public void Apply(int look)
        {
            if (table == null || look == current || look < 0 || look >= looks) return;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    for (int s = 0; s < slots; s++)
                        if (mats[i] == table[current * slots + s] && table[look * slots + s]) { mats[i] = table[look * slots + s]; changed = true; break; }
                if (changed) r.sharedMaterials = mats;
            }
            current = look;
        }

        void Jitter(float f)
        {
            var mec = GetComponent<ZombieMecanim>();
            var model = mec && mec.animator ? mec.animator.transform : null;
            if (!model || model == transform) return;
            model.localScale *= f;
            model.localPosition *= f;
            mec.strideScale *= f;       // a taller body covers more ground per step
        }
    }
}

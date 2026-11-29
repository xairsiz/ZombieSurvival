using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The soundscape, kept deliberately quiet: a soft wind bed all day, crickets at night, the odd distant
    /// sound, and a heartbeat when you're badly hurt. There is no constant drone or background music: the
    /// tension comes from what you hear the zombies doing. Volumes are in the inspector on the GameManager object.
    /// </summary>
    public class Ambience : MonoBehaviour
    {
        [Range(0, 1)] public float ambienceVolume = 0.7f;
        [Tooltip("Seconds between distant one-off sounds")] public Vector2 distantInterval = new Vector2(45f, 120f);

        AudioSource wind, night, heart;
        float windVol = 1f, nightVol = 1f;
        float windLevel, nightLevel;   // faded loop levels before the duck
        float nextDistant;

        AudioSource Loop(string name)
        {
            var go = new GameObject("Ambience " + name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; s.priority = 40;
            return s;
        }

        static AudioClip Clip(string group, out float vol)
        {
            vol = 1f;
            return AudioFX.Ensure() ? AudioFX.I.Resolve(group, out vol) : null;
        }

        void Start()
        {
            wind = Loop("Wind"); night = Loop("Night"); heart = Loop("Heartbeat");
            Assign(wind, "amb_wind", ref windVol);
            Assign(night, "amb_night", ref nightVol);
            nextDistant = Time.time + Random.Range(distantInterval.x, distantInterval.y);
        }

        void Assign(AudioSource s, string group, ref float vol)
        {
            var c = Clip(group, out vol);
            if (!c) return;
            s.clip = c;
            s.time = Random.Range(0f, Mathf.Max(0f, c.length - 1f));
            s.Play();
        }

        void Update()
        {
            var gm = GameManager.I;
            float n = DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f;
            float master = (AudioFX.I ? AudioFX.I.masterVolume : 1f) * ambienceVolume * GameSettings.AmbienceVolume;
            float k = Time.unscaledDeltaTime * 0.5f;
            // quieter indoors
            bool indoors = gm && gm.Player && Surface.Indoors(gm.Player.transform.position);
            float shelter = indoors ? 0.45f : 1f;
            // the beds fade slowly; the duck from the player's shots sits on top of the faded level
            windLevel = Mathf.MoveTowards(windLevel, windVol * Mathf.Lerp(0.3f, 0.2f, n) * master * shelter, k);
            nightLevel = Mathf.MoveTowards(nightLevel, nightVol * n * 0.6f * master * shelter, k);
            Fade(wind, windLevel * AudioFX.DuckGain, 1f);
            Fade(night, nightLevel * AudioFX.DuckGain, 1f);

            // heartbeat below 35% health, faster below 15%
            if (gm && gm.Stats && !gm.Stats.IsDead)
            {
                float hp = gm.Stats.health / Mathf.Max(1f, gm.Stats.maxHealth);
                string want = hp < 0.15f ? "heartbeat_fast" : hp < 0.35f ? "heartbeat_slow" : null;
                if (want != null && (heart.clip == null || !heart.clip.name.Contains(want == "heartbeat_fast" ? "fast" : "slow")))
                {
                    var c = Clip(want, out _);
                    if (c) { heart.clip = c; heart.Play(); }
                }
                Fade(heart, want != null ? 0.6f * (AudioFX.I ? AudioFX.I.masterVolume : 1f) : 0f, Time.unscaledDeltaTime * 2f);
            }
            else Fade(heart, 0f, Time.unscaledDeltaTime * 2f);

            // the odd distant sound somewhere around you (rare: silence is part of the mood)
            if (Time.time > nextDistant && gm && gm.Player && !gm.Paused && !gm.InMenu)
            {
                nextDistant = Time.time + Random.Range(distantInterval.x, distantInterval.y) * Mathf.Lerp(1f, 0.7f, n);
                Vector2 d = Random.insideUnitCircle.normalized * Random.Range(40f, 70f);
                var pos = gm.Player.transform.position + new Vector3(d.x, 3f, d.y);
                string what = Random.value < 0.4f + n * 0.3f ? "zombie_idle" : "amb_distant";
                AudioFX.Play(what, pos, 0.6f, Random.Range(0.85f, 1f), 0.05f, 95f);
            }
        }

        static void Fade(AudioSource s, float target, float step)
        {
            if (!s) return;
            s.volume = Mathf.MoveTowards(s.volume, target, step);
            if (s.clip && !s.isPlaying && target > 0.001f) s.Play();
        }
    }
}

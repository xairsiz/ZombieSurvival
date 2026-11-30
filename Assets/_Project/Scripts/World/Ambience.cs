using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The soundscape from real recordings, per section (rework 2, AUD13 after Source's soundscapes): every section has
    /// its beds, crossfaded over about 3 s as you cross into it, and its own one-off sounds at random around you.
    /// - Morriston: wind in the eaves and gutters, rain on the roofs when it rains, gulls, crows, a distant dog.
    /// - Funfair: surf and wind off the sea, laughing herring gulls, ride chains, a banner flapping.
    /// - Bog: wind in the reeds and water, reed warblers by day, a heron's croak.
    /// - City: wind between the blocks and the tower fire, distant UK sirens, falling glass, groaning metal.
    /// - Riverside: the river and the weir, crows, sheep.
    /// At night the night bed comes up and owls call. Indoors the outside drops 8 dB behind a 1.2 kHz low-pass and the
    /// room tone takes over. A heartbeat plays when badly hurt and the player breathes hard when out of breath.
    /// Crescendos start with a music stinger. The player's shots duck everything here for a moment.
    /// The old version played a synthesized wind bed and crickets (not a Welsh November).
    /// </summary>
    public class Ambience : MonoBehaviour
    {
        [Range(0, 1)] public float ambienceVolume = 0.7f;
        [Tooltip("Seconds between distant zombie or debris sounds")] public Vector2 distantInterval = new Vector2(45f, 120f);

        class Bed { public string key; public AudioSource src; public AudioLowPassFilter lp; public float level, target, gain = 1f; }
        class Spot { public string key; public Vector2 interval; public Vector2 distance; public float volume = 0.8f; public bool day, night = true; public float next; }

        readonly Dictionary<string, Bed> beds = new Dictionary<string, Bed>();
        readonly Dictionary<string, List<Spot>> spots = new Dictionary<string, List<Spot>>();
        AudioSource heart;
        string heartKey;
        AudioReverbZone room;   // indoors: the room's reverb on footsteps, impacts and voices round the player
        float nextDistant, nextBreath;
        /// <summary>Section weights this frame (morriston, funfair, bog, city, riverside), for tests and the overlay.</summary>
        public readonly Dictionary<string, float> Weights = new Dictionary<string, float>();
        public static Ambience I { get; private set; }
        /// <summary>Tests: the bed keys and their current levels.</summary>
        public float BedLevel(string key) => beds.TryGetValue(key, out var b) ? b.level : -1f;

        static readonly string[] Sections = { "morriston", "funfair", "bog", "city", "riverside" };

        void Awake() => I = this;
        void OnEnable() => CrescendoEvent.Started += OnCrescendo;
        void OnDisable() => CrescendoEvent.Started -= OnCrescendo;
        void OnCrescendo(CrescendoEvent e) => AudioFX.Play2D("stinger_crescendo", 0.9f);

        void Start()
        {
            AudioFX.Ensure();
            foreach (var k in new[] { "bed_morriston_wind", "bed_morriston_rain", "bed_funfair_sea", "bed_bog_marsh", "bed_city_wind", "bed_city_fire", "bed_village_river", "bed_night", "bed_indoor" })
                AddBed(k);
            heart = Loop("Heartbeat");
            // a reverb zone that follows the player indoors (AUD12/P1-9 "Rev_Room": a terrace room, about 0.5 s)
            var rz = new GameObject("Ambience RoomReverb");
            rz.transform.SetParent(transform, false);
            room = rz.AddComponent<AudioReverbZone>();
            room.reverbPreset = AudioReverbPreset.Room;
            room.minDistance = 6f;
            room.maxDistance = 12f;
            room.enabled = false;
            Spots("morriston", S("spot_gull", 25, 70, 40, 120), S("spot_crow", 30, 90, 30, 100), S("spot_dog_far", 90, 240, 150, 300, 0.6f), S("spot_owl", 60, 150, 40, 120, 0.6f, day: false));
            Spots("funfair", S("spot_gull", 8, 25, 15, 80), S("spot_chains", 15, 45, 10, 50, 0.6f), S("spot_flag", 20, 50, 8, 40, 0.5f));
            Spots("bog", S("spot_reedbird", 10, 30, 20, 80, 0.7f, night: false), S("spot_heron", 60, 180, 40, 150), S("spot_crow", 40, 120, 40, 140, 0.6f), S("spot_owl", 50, 140, 40, 120, 0.6f, day: false));
            Spots("city", S("spot_siren_far", 60, 180, 120, 160, 0.8f), S("spot_glass_fall", 30, 90, 30, 90, 0.6f), S("spot_metal_creak", 25, 70, 20, 80, 0.6f));
            Spots("riverside", S("spot_crow", 30, 90, 30, 120), S("spot_sheep", 90, 240, 80, 160, 0.6f, night: false), S("spot_dog_far", 120, 300, 150, 300, 0.5f), S("spot_owl", 60, 150, 40, 120, 0.6f, day: false));
            nextDistant = Time.time + Random.Range(distantInterval.x, distantInterval.y);
            foreach (var list in spots.Values) foreach (var s in list) s.next = Time.time + Random.Range(s.interval.x * 0.3f, s.interval.y);
        }

        static Spot S(string key, float i0, float i1, float d0, float d1, float vol = 0.8f, bool day = true, bool night = true) =>
            new Spot { key = key, interval = new Vector2(i0, i1), distance = new Vector2(d0, d1), volume = vol, day = day, night = night };

        void Spots(string section, params Spot[] list) => spots[section] = new List<Spot>(list);

        AudioSource Loop(string name)
        {
            var go = new GameObject("Ambience " + name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; s.priority = 40;
            return s;
        }

        void AddBed(string key)
        {
            var go = new GameObject("Ambience " + key);
            go.transform.SetParent(transform, false);
            var src = AudioFX.MakeLoop(go, key, 0f, out var e);
            if (!src) return;
            src.priority = 40;
            // the filter only after the object has a source (Unity refuses an audio filter on an object with none)
            var lp = go.AddComponent<AudioLowPassFilter>();
            if (lp) lp.cutoffFrequency = 22000f;
            beds[key] = new Bed { key = key, src = src, lp = lp, gain = e != null ? e.volume : 1f };
        }

        /// <summary>How much of each section the listener is in (0..1; Morriston is what the others leave).</summary>
        void UpdateWeights(Vector3 p)
        {
            foreach (var s in Sections) Weights[s] = 0f;
            float sum = 0f;
            foreach (var a in DVSectionAtmosphere.All)
            {
                if (!a) continue;
                string id = a.name.StartsWith("Atmosphere_") ? a.name.Substring(11).ToLowerInvariant() : "";
                if (id == "morriston" || !Weights.ContainsKey(id)) continue;
                Weights[id] = Mathf.Max(Weights[id], Mathf.Clamp01(a.Weight(p)));
            }
            foreach (var s in Sections) if (s != "morriston") sum += Weights[s];
            if (sum > 1f) foreach (var s in Sections) if (s != "morriston") Weights[s] /= sum;
            Weights["morriston"] = Mathf.Clamp01(1f - Mathf.Min(1f, sum));
        }

        float W(string s) => Weights.TryGetValue(s, out var w) ? w : 0f;

        void Update()
        {
            var gm = GameManager.I;
            float n = DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f;
            float rain = DayNightCycle.I ? DayNightCycle.I.rain : 0f;
            float master = (AudioFX.I ? AudioFX.I.masterVolume : 1f) * ambienceVolume * GameSettings.AmbienceVolume;
            Vector3 p = gm && gm.Player ? gm.Player.transform.position : (Camera.main ? Camera.main.transform.position : Vector3.zero);
            UpdateWeights(p);
            bool indoors = gm && gm.Player && Surface.Indoors(p);
            bool inCar = Vehicle.Driven;
            if (room)
            {
                room.enabled = indoors && !inCar;
                if (room.enabled) room.transform.position = p;
            }
            // the Indoor and Vehicle mixes (AUD4 snapshots): outside beds -8 / -10 dB behind 1.2 / 0.9 kHz
            float outside = inCar ? 0.32f : indoors ? 0.4f : 1f;
            float cutoff = inCar ? 900f : indoors ? 1200f : 22000f;
            float day = 1f - n * 0.6f;
            Target("bed_morriston_wind", W("morriston") * 0.55f * day * outside);
            Target("bed_morriston_rain", (W("morriston") + W("riverside") * 0.6f + W("city") * 0.5f) * Mathf.Lerp(0.12f, 0.8f, rain) * outside);
            Target("bed_funfair_sea", W("funfair") * 0.8f * outside);
            Target("bed_bog_marsh", W("bog") * 0.8f * outside);
            Target("bed_city_wind", W("city") * 0.6f * outside);
            Target("bed_city_fire", W("city") * 0.5f * outside);
            Target("bed_village_river", W("riverside") * 0.7f * outside);
            Target("bed_night", n * 0.7f * outside);
            Target("bed_indoor", indoors && !inCar ? 0.6f : 0f);
            float k = Time.unscaledDeltaTime / 3f;       // about 3 s crossfades between sections
            foreach (var b in beds.Values)
            {
                if (!b.src) continue;
                b.level = Mathf.MoveTowards(b.level, b.target, k);
                float v = b.level * b.gain * master * (b.key == "bed_indoor" ? 1f : AudioFX.DuckGain);
                b.src.volume = v;
                if (b.lp) b.lp.cutoffFrequency = b.key == "bed_indoor" ? 22000f : Mathf.MoveTowards(b.lp.cutoffFrequency, cutoff, Time.unscaledDeltaTime * 20000f);
                if (v > 0.001f && !b.src.isPlaying) { b.src.time = Random.Range(0f, Mathf.Max(0f, b.src.clip.length - 1f)); b.src.Play(); }
                else if (b.level <= 0f && b.src.isPlaying) b.src.Stop();
            }

            if (gm && gm.Player && !gm.Paused && !gm.InMenu)
            {
                // each section's one-off sounds, somewhere around you
                bool isNight = n > 0.5f;
                foreach (var kv in spots)
                {
                    float w = W(kv.Key);
                    foreach (var s in kv.Value)
                    {
                        if (Time.time < s.next) continue;
                        s.next = Time.time + Random.Range(s.interval.x, s.interval.y);
                        if (w < 0.25f || (isNight && !s.night) || (!isNight && !s.day)) continue;
                        Vector2 d = Random.insideUnitCircle.normalized * Random.Range(s.distance.x, s.distance.y);
                        AudioFX.Play(s.key, p + new Vector3(d.x, Random.Range(3f, 15f), d.y), s.volume * w * (indoors ? 0.5f : 1f), 1f, -1f, s.distance.y * 1.6f);
                    }
                }
                // the odd distant zombie or falling debris (rare: silence is part of the mood)
                if (Time.time > nextDistant)
                {
                    nextDistant = Time.time + Random.Range(distantInterval.x, distantInterval.y) * Mathf.Lerp(1f, 0.7f, n);
                    Vector2 d = Random.insideUnitCircle.normalized * Random.Range(40f, 70f);
                    string what = Random.value < 0.4f + n * 0.3f ? "zombie_idle" : "amb_distant";
                    AudioFX.Play(what, p + new Vector3(d.x, 3f, d.y), 0.6f, 1f, -1f, 95f);
                }
            }

            // heartbeat below 25% health, faster below 12% (the plan's "death's door"), and hard breathing when spent
            if (gm && gm.Stats && !gm.Stats.IsDead)
            {
                float hp = gm.Stats.health / Mathf.Max(1f, gm.Stats.maxHealth);
                string want = hp < 0.12f ? "heartbeat_fast" : hp < 0.25f ? "heartbeat_slow" : null;
                if (want != null && heart && heartKey != want)
                {
                    var c = AudioFX.I ? AudioFX.I.Resolve(want, out _) : null;
                    if (c) { heart.clip = c; heartKey = want; heart.Play(); }
                }
                Fade(heart, want != null ? 0.6f * (AudioFX.I ? AudioFX.I.masterVolume : 1f) : 0f, Time.unscaledDeltaTime * 2f);
                if (gm.Stats.stamina < gm.Stats.maxStamina * 0.15f && Time.time > nextBreath && !gm.Paused)
                {
                    nextBreath = Time.time + Random.Range(2.2f, 3.2f);
                    AudioFX.Play2D("player_breath", 0.55f);
                }
            }
            else Fade(heart, 0f, Time.unscaledDeltaTime * 2f);
        }

        void Target(string key, float level) { if (beds.TryGetValue(key, out var b)) b.target = Mathf.Clamp01(level); }

        static void Fade(AudioSource s, float target, float step)
        {
            if (!s) return;
            s.volume = Mathf.MoveTowards(s.volume, target, step);
            if (s.clip && !s.isPlaying && target > 0.001f) s.Play();
        }
    }
}

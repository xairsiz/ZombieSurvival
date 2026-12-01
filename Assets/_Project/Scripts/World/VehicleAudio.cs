using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A car's sound, from real recordings only (rework 2, AUD8/AUD10; eighth playtest: "the cars use your made-up
    /// in-game sound: ADD THE CARS' REAL SOUNDS"). It reads the car's public state (Rpm, GasPedal, Gear, Stalled,
    /// Velocity, SlipAngle, Wheelspin, InCockpit, diesel) and never drives it.
    ///
    /// Engine: one engine class per car (petrol straight six for "e39", common-rail diesel four for "w212"), each a
    /// ladder of recorded loops at measured revs, on load (throttle open) and off load (coasting). Every loop plays
    /// at once, silent; the two nearest the current revs are crossfaded with equal power on a log-rpm scale and each
    /// is pitched by revs over its own recorded revs (clamped 0.79-1.26 inside the ladder). Throttle crossfades the
    /// on- and off-load ladders (gains 1.0 / 0.4); a rung the recordings do not have is covered by the on-load
    /// ladder, duller (low-pass) and quieter, and the coverage report says so. Tyres (roll and skid per surface),
    /// cabin wind, suspension bumps and crashes by strength are recorded loops and one-shots too.
    /// </summary>
    [DefaultExecutionOrder(200)]   // after Vehicle has moved and set its revs for the frame
    public class VehicleAudio : MonoBehaviour
    {
        // wOn / wOff: the rung's weight in each ladder. The idle loop belongs to both ladders, so one shared weight
        // field let the off-load ladder overwrite the idle's on-load weight (the test caught a 1.5x power swell).
        class Rung { public float rpm; public AudioSource src; public string key; public float wOn, wOff; }

        Vehicle car;
        string cls;
        readonly List<Rung> onLadder = new List<Rung>(), offLadder = new List<Rung>();
        Rung idle;
        AudioLowPassFilter filter;
        GameObject engineGo;
        AudioSource rollSrc, skidSrc, windSrc;
        string rollKey, skidKey;
        float rpm, load, fade, prevVy, nextBump, lastSpeed;
        bool running;

        /// <summary>The engine class's loops are playing.</summary>
        public bool EngineRunning => running;
        /// <summary>Tests: the gain each rung got last frame (key, weight), and the summed power of the ladder.</summary>
        public float LadderPower { get; private set; }
        public float LastPitchMin { get; private set; } = 1f;
        public float LastPitchMax { get; private set; } = 1f;
        public string EngineClass => cls;

        public static VehicleAudio For(Vehicle v)
        {
            if (!v) return null;
            var a = v.GetComponent<VehicleAudio>();
            return a ? a : v.gameObject.AddComponent<VehicleAudio>();
        }

        void Awake()
        {
            car = GetComponent<Vehicle>();
            cls = car && car.diesel ? "w212" : "e39";
        }

        // ------------------------------------------------------------------ engine ladder
        void Build()
        {
            if (engineGo) return;
            engineGo = new GameObject("EngineAudio");
            engineGo.transform.SetParent(transform, false);
            engineGo.transform.localPosition = new Vector3(0f, 0.6f, car ? car.halfExtents.z * 0.6f : 1.5f);
            var fx = AudioFX.Ensure();
            if (!fx || !fx.Manifest) return;
            foreach (var e in fx.Manifest.entries)
            {
                if (e == null || e.clips.Count == 0 || !e.key.StartsWith(cls + "_")) continue;
                string rest = e.key.Substring(cls.Length + 1);
                bool on = rest.StartsWith("on_"), off = rest.StartsWith("off_"), isIdle = rest == "idle";
                if (!on && !off && !isIdle) continue;
                var r = new Rung { key = e.key, rpm = RecordedRpm(e) };
                r.src = engineGo.AddComponent<AudioSource>();
                r.src.clip = e.clips[0];
                r.src.loop = true; r.src.playOnAwake = false; r.src.dopplerLevel = 0f;
                r.src.rolloffMode = AudioRolloffMode.Linear; r.src.minDistance = 4f; r.src.maxDistance = 90f;
                r.src.priority = 24; r.src.volume = 0f;
                r.src.outputAudioMixerGroup = fx.GroupFor(SoundManifest.Bus.Vehicles);
                if (isIdle) idle = r;
                else (on ? onLadder : offLadder).Add(r);
            }
            if (idle != null) { onLadder.Add(idle); offLadder.Add(idle); }
            onLadder.Sort((a, b) => a.rpm.CompareTo(b.rpm));
            offLadder.Sort((a, b) => a.rpm.CompareTo(b.rpm));
            filter = engineGo.AddComponent<AudioLowPassFilter>();
            if (filter) filter.cutoffFrequency = 4000f;
            if (onLadder.Count == 0) Debug.LogError($"[Audio] {name}: no engine loops for class {cls}");
        }

        /// <summary>The revs a loop was recorded at (measured from its firing frequency), from its clip info, else the
        /// number in its key.</summary>
        static float RecordedRpm(SoundManifest.Entry e)
        {
            if (e.info.Count > 0 && e.info[0].rpm > 100f) return e.info[0].rpm;
            var digits = System.Text.RegularExpressions.Regex.Match(e.key, @"\d{3,5}");
            return digits.Success ? float.Parse(digits.Value, System.Globalization.CultureInfo.InvariantCulture) : 800f;
        }

        /// <summary>The engine has caught: every loop starts together, silent, and the ladder fades in.</summary>
        public void EngineOn()
        {
            Build();
            if (running) return;
            running = true;
            fade = 0f;
            rpm = car ? car.Rpm : 800f;
            double at = AudioSettings.dspTime + 0.15;
            var started = new HashSet<AudioSource>();
            foreach (var r in onLadder) if (started.Add(r.src)) { r.src.volume = 0f; r.src.PlayScheduled(at); }
            foreach (var r in offLadder) if (started.Add(r.src)) { r.src.volume = 0f; r.src.PlayScheduled(at); }
        }

        /// <summary>Key off, a stall or a wreck: the loops stop and the class's recorded shut-off plays.</summary>
        public void EngineOff()
        {
            if (!running) return;
            running = false;
            foreach (var r in onLadder) if (r.src) r.src.Stop();
            foreach (var r in offLadder) if (r.src) r.src.Stop();
            AudioFX.Play(cls + "_stop", transform.position, 0.9f, 1f, 0.02f, 70f);
        }

        /// <summary>Equal-power weights over a ladder for these revs (log-rpm crossfade between the two neighbours).</summary>
        static void Weigh(List<Rung> ladder, float r, bool on)
        {
            void Set(Rung x, float w) { if (on) x.wOn = w; else x.wOff = w; }
            foreach (var x in ladder) Set(x, 0f);
            if (ladder.Count == 0) return;
            if (r <= ladder[0].rpm) { Set(ladder[0], 1f); return; }
            if (r >= ladder[ladder.Count - 1].rpm) { Set(ladder[ladder.Count - 1], 1f); return; }
            for (int i = 0; i < ladder.Count - 1; i++)
            {
                var a = ladder[i]; var b = ladder[i + 1];
                if (r < a.rpm || r > b.rpm) continue;
                float t = Mathf.InverseLerp(Mathf.Log(a.rpm), Mathf.Log(b.rpm), Mathf.Log(r));
                Set(a, Mathf.Cos(t * Mathf.PI * 0.5f));
                Set(b, Mathf.Sin(t * Mathf.PI * 0.5f));
                return;
            }
        }

        /// <summary>Does the off-load ladder hold a recorded rung within 4 semitones of these revs?</summary>
        bool OffCovers(float r)
        {
            foreach (var x in offLadder)
                if (x != idle && Mathf.Abs(12f * Mathf.Log(r / x.rpm, 2f)) <= 4f) return true;
            return idle != null && r <= idle.rpm * 1.26f;
        }

        /// <summary>One frame of the engine (public for tests: revs 0-1 load, seconds).</summary>
        public void Tick(float targetRpm, float targetLoad, bool cabin, float dt)
        {
            if (!running) return;
            // revs and load smoothed as a real engine's sound follows them (AUD8: 40/90 ms, 30/120 ms)
            rpm = Mathf.Lerp(rpm, targetRpm, 1f - Mathf.Exp(-dt / (targetRpm > rpm ? 0.04f : 0.09f)));
            load = Mathf.Lerp(load, targetLoad, 1f - Mathf.Exp(-dt / (targetLoad > load ? 0.03f : 0.12f)));
            fade = Mathf.MoveTowards(fade, 1f, dt * 2f);
            float master = (AudioFX.I ? AudioFX.I.masterVolume : 1f) * fade;
            float r = Mathf.Max(rpm, 300f);
            float onW = Mathf.Sin(load * Mathf.PI * 0.5f), offW = Mathf.Cos(load * Mathf.PI * 0.5f) * 0.4f;
            bool offRecorded = OffCovers(r);
            Weigh(onLadder, r, true);
            Weigh(offLadder, r, false);
            var gains = new Dictionary<Rung, float>();
            void Add(Rung x, float g) { gains.TryGetValue(x, out var v); gains[x] = v + g; }
            foreach (var x in onLadder) Add(x, x.wOn * (onW + (offRecorded ? 0f : offW)));
            if (offRecorded) foreach (var x in offLadder) Add(x, x.wOff * offW);
            float pmin = 9f, pmax = 0f, power = 0f;
            foreach (var kv in gains)
            {
                var x = kv.Key;
                x.src.volume = Mathf.Clamp01(kv.Value * 0.9f * master);
                x.src.pitch = Mathf.Clamp(r / x.rpm, 0.5f, 2f);
                if (kv.Value > 0.05f) { pmin = Mathf.Min(pmin, x.src.pitch); pmax = Mathf.Max(pmax, x.src.pitch); }
                power += kv.Value * kv.Value;
            }
            LadderPower = power; LastPitchMin = pmin; LastPitchMax = pmax;
            // the cabin hears the engine through the bulkhead; off load the note is duller, and a rung the off-load
            // recordings lack is the on-load loop made duller still
            float open = Mathf.Clamp01(load * 0.85f + r / 6500f * 0.3f);
            float lo = cabin ? 1600f : 2600f;
            if (!offRecorded) lo *= 0.75f;
            if (filter) filter.cutoffFrequency = Mathf.Lerp(lo, cabin ? 9000f : 16000f, open);
            float blend = cabin ? 0.3f : 0.85f;
            foreach (var kv in gains) kv.Key.src.spatialBlend = blend;
        }

        // ------------------------------------------------------------------ tyres, wind, bumps
        void Update()
        {
            if (!car) return;
            bool driven = Vehicle.Driven == car;
            float dt = Time.deltaTime;
            if (running)
            {
                bool shifting = car.Gear != 0 && car.GasPedal > 0f && car.Rpm < car.idleRpm * 0.95f;
                float l = car.Stalled ? 0f : car.GasPedal;
                if (car.Gear == 0) l *= 0.5f;          // free-revving in neutral is a lighter load
                Tick(car.Stalled ? 0f : car.Rpm, shifting ? 0f : l, car.InCockpit, dt);
            }
            if (!driven) { Stop(rollSrc); Stop(skidSrc); Stop(windSrc); return; }
            var vel = car.Velocity;
            float speed = vel.magnitude;
            float master = AudioFX.I ? AudioFX.I.masterVolume : 1f;
            bool cabin = car.InCockpit;
            // the surface under the car: tarmac squeals, gravel and dirt crunch and never squeal
            bool loose = false;
            if (Physics.Raycast(transform.position + Vector3.up, Vector3.down, out var hit, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                var k = Surface.Of(hit.collider, hit.point);
                loose = k == Surface.Kind.Dirt || k == Surface.Kind.Grass;
            }
            // tyre roar: silent below 8 km/h, +3 dB per 16 km/h up to 130 km/h, pitch 0.85-1.15
            float kmh = speed * 3.6f;
            float roll = kmh < 8f ? 0f : Mathf.Pow(10f, (-18f + 3f * Mathf.Min(kmh - 8f, 122f) / 16f) / 20f);
            rollSrc = Loop(rollSrc, loose ? "tyre_roll_gravel" : "tyre_roll_asphalt", ref rollKey, 0.6f);
            Drive(rollSrc, Mathf.Clamp01(roll) * 0.8f * master * (cabin ? 0.7f : 1f), Mathf.Lerp(0.85f, 1.15f, kmh / 130f));
            // skid: from 6 degrees of slip or wheelspin, full at 14 degrees
            float slide = Mathf.Clamp01((Mathf.Abs(car.SlipAngle) - 6f) / 8f) * Mathf.Clamp01(speed / 6f) + car.Wheelspin * 0.7f * Mathf.Clamp01(speed / 3f + 0.4f);
            skidSrc = Loop(skidSrc, loose ? "tyre_skid_gravel" : "tyre_skid_asphalt", ref skidKey, 0.6f);
            Drive(skidSrc, Mathf.Clamp01(slide) * 0.75f * master, 0.9f + 0.2f * Mathf.Clamp01(speed / 25f));
            // cabin wind with speed
            string wk = "wind_car";
            windSrc = Loop(windSrc, wk, ref wk, 0.2f);
            Drive(windSrc, Mathf.Clamp01((kmh - 30f) / 100f) * 0.5f * master, 0.9f + 0.2f * Mathf.Clamp01(kmh / 130f));
            // suspension: a sharp change in vertical speed is a bump or a kerb
            float vy = vel.y;
            float jolt = Mathf.Abs(vy - prevVy) / Mathf.Max(dt, 0.001f);
            prevVy = vy;
            if (jolt > 14f && speed > 2f && Time.time > nextBump)
            {
                nextBump = Time.time + 0.18f;
                AudioFX.Play("suspension_bump", transform.position, Mathf.Clamp01(jolt / 40f), 1f, -1f, 30f);
            }
            lastSpeed = speed;
        }

        AudioSource Loop(AudioSource s, string key, ref string current, float blend)
        {
            if (s && current == key) return s;
            if (s) { s.Stop(); Destroy(s); }
            current = key;
            var n = AudioFX.MakeLoop(gameObject, key, blend, out _);
            return n;
        }

        static void Drive(AudioSource s, float volume, float pitch)
        {
            if (!s) return;
            s.volume = volume;
            s.pitch = pitch;
            if (volume > 0.005f && !s.isPlaying) { s.time = Random.Range(0f, Mathf.Max(0f, s.clip.length - 0.5f)); s.Play(); }
            else if (volume <= 0.005f && s.isPlaying) s.Stop();
        }

        static void Stop(AudioSource s) { if (s && s.isPlaying) s.Stop(); }

        // ------------------------------------------------------------------ one-shots
        /// <summary>A crash by strength (m/s of speed lost): a tap, a dent with debris, or a crash with glass.</summary>
        public static void Crash(Vector3 pos, float impact)
        {
            string key = impact < 5.5f ? "car_impact_light" : impact < 8.5f ? "car_impact_medium" : "car_impact_heavy";
            AudioFX.Play(key, pos, Mathf.Clamp01(0.5f + impact / 14f), 1f, -1f, 90f);
            if (impact >= 8.5f) AudioFX.Play("car_glass_break", pos, 0.7f, 1f, -1f, 60f);
        }
    }
}

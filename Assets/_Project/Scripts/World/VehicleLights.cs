using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A car's lamps (remaster): headlights with a cookie (the driven car's main beam casts shadows), brake, tail,
    /// reverse and indicator lenses lit per renderer with a property block (the lens materials stay shared, their
    /// emission is switched on by the car importer), hazards blinking on some abandoned cars, and a car alarm that a
    /// crash sets off: hazards, a two-tone siren and noise that draws the dead.
    /// The car importer (CarImporter) builds the beams and lists the lens slots from the Blender step's lamp data.
    /// Parked cars sleep: Update returns at once unless the car is driven, its hazards blink or its alarm sounds, and
    /// even then only within <see cref="WakeDistance"/> of the camera.
    /// </summary>
    [DisallowMultipleComponent]
    // after Vehicle (order 0): the lamps read this frame's pedals, not last frame's. Before this the brake lamps lagged
    // a frame, and after a long frame (a crash with gore) a 0.25 s wait could pass with the lamps still dark.
    [DefaultExecutionOrder(50)]
    public class VehicleLights : MonoBehaviour
    {
        public enum Kind : byte { Head, Tail, Indicator, Reverse }

        [System.Serializable]
        public struct Lens
        {
            public Renderer renderer;
            public int index;
            public Kind kind;
            [Tooltip("-1 left, 1 right, 0 middle (from the lens position)")] public sbyte side;
        }

        [Header("Set by the car importer")]
        public Light[] beams = new Light[0];
        public Lens[] lenses = new Lens[0];
        [Tooltip("Blinks its hazards from the start (an abandoned car whose battery still lives)")] public bool hazards;
        [Tooltip("Has a working alarm (a crash or a hard knock sets it off)")] public bool alarm = true;
        public float beamIntensity = 6f, beamRange = 48f;

        public const float WakeDistance = 140f;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        // 3400 K halogen, brake and tail red, amber, reverse white (HDR, for bloom)
        static readonly Color HeadCol = new Color(1f, 0.83f, 0.64f), TailCol = new Color(1f, 0.04f, 0.015f), AmberCol = new Color(1f, 0.42f, 0.04f), ReverseCol = new Color(0.95f, 0.95f, 1f);

        public bool HeadlightsOn { get; private set; }
        public bool Braking { get; private set; }
        public bool Reversing { get; private set; }
        public bool AlarmSounding => alarmUntil > Time.time;
        /// <summary>Lamps knocked out by crashes: 0..2 (both headlights gone at 2).</summary>
        public int BrokenHeads { get; private set; }

        Vehicle vehicle;
        MaterialPropertyBlock mpb;
        AudioSource siren;
        float alarmUntil, nextNoise, nextWake;
        bool awake, manualHeads, manualHeadsSet, farAway;
        float[] lastLevel;
        static AudioClip sirenClip;
        static Texture2D cookie;

        void Awake()
        {
            vehicle = GetComponent<Vehicle>();
            mpb = new MaterialPropertyBlock();
            // a safety net for Unity's material check, which turns _EMISSION off on materials it reads as having no
            // emission (the lamp materials are near-black on purpose: the property block lights them per car); without
            // the keyword the lenses could never light.
            foreach (var l in lenses)
            {
                var mats = l.renderer ? l.renderer.sharedMaterials : null;
                var m = mats != null && l.index < mats.Length ? mats[l.index] : null;
                if (m && !m.IsKeywordEnabled("_EMISSION")) m.EnableKeyword("_EMISSION");
            }
            lastLevel = new float[lenses.Length];
            for (int i = 0; i < lastLevel.Length; i++) lastLevel[i] = -1f;
            foreach (var b in beams) if (b) { b.enabled = false; if (!b.cookie) b.cookie = Cookie(); }
            if (hazards) SetAll(0f);
        }

        /// <summary>Editor probes and photos (no Update in edit mode): show the lamps in a given state now.</summary>
        public void Preview(bool heads, bool brake, bool amber)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            for (int i = 0; i < beams.Length; i++) if (beams[i]) { beams[i].enabled = heads; beams[i].intensity = beamIntensity; beams[i].range = beamRange; }
            foreach (var l in lenses)
            {
                Color c = l.kind == Kind.Head ? (heads ? HeadCol * 3.5f : Color.black)
                        : l.kind == Kind.Tail ? (brake ? TailCol * 5f : heads ? TailCol * 1.6f : Color.black)
                        : l.kind == Kind.Indicator ? (amber ? AmberCol * 6f : Color.black) : Color.black;
                SetLens(l, c);
            }
        }

        /// <summary>L while driving: headlights on or off (otherwise they follow the daylight).</summary>
        public void ToggleHeadlights() { manualHeadsSet = true; manualHeads = !HeadlightsOn; }

        /// <summary>A crash, a ram or a hard knock: the alarm (if it has one) wails for 20 s and draws the dead.</summary>
        public void TriggerAlarm()
        {
            if (!alarm || (vehicle && Vehicle.Driven == vehicle)) return;
            if (AlarmSounding) { alarmUntil = Time.time + 20f; return; }
            alarmUntil = Time.time + 20f;
            nextNoise = 0f;
            if (!siren)
            {
                siren = gameObject.AddComponent<AudioSource>();
                siren.clip = SirenClip();
                siren.loop = true; siren.playOnAwake = false; siren.spatialBlend = 1f; siren.dopplerLevel = 0f;
                siren.minDistance = 4f; siren.maxDistance = 110f; siren.rolloffMode = AudioRolloffMode.Linear;
            }
            siren.volume = 0.55f * (AudioFX.I ? AudioFX.I.masterVolume : 1f);
            siren.Play();
            HitchLog.Note("car alarm");
        }

        /// <summary>A heavy frontal hit can smash a headlight (the beam on that side goes dark).</summary>
        public void BreakHeadlight()
        {
            if (BrokenHeads >= 2) return;
            BrokenHeads++;
            AudioFX.Play("impact_glass", transform.position + transform.forward * 2f, 0.8f, 1f, 0.1f, 30f);
        }

        void Update()
        {
            bool driven = vehicle && Vehicle.Driven == vehicle;
            bool alarmOn = AlarmSounding;
            if (!driven && !hazards && !alarmOn)
            {
                if (awake) Sleep();
                return;
            }
            // far from the camera: nothing to see (re-checked four times a second; the answer holds in between)
            if (!driven && Time.time >= nextWake)
            {
                nextWake = Time.time + 0.25f;
                var cam = Camera.main;
                farAway = !cam || (cam.transform.position - transform.position).sqrMagnitude > WakeDistance * WakeDistance;
            }
            if (!driven && farAway && !alarmOn) { if (awake) Sleep(); return; }
            awake = true;

            float night = DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f;
            bool running = driven && !vehicle.Stalled && !vehicle.EngineDead && vehicle.fuel > 0f;
            HeadlightsOn = driven && (manualHeadsSet ? manualHeads : night > 0.3f) && !(vehicle.EngineDead && vehicle.condition <= 0f);
            Braking = driven && vehicle.BrakePedal > 0.05f;
            Reversing = driven && running && vehicle.Gear < 0;
            bool blink = (hazards || alarmOn) && Mathf.Repeat(Time.time, 0.8f) < 0.42f;

            // beams: the driver's-side lamp carries the shadows (one shadowed light per car); a smashed lamp is dark
            for (int i = 0; i < beams.Length; i++)
            {
                var b = beams[i];
                if (!b) continue;
                bool on = HeadlightsOn && i >= BrokenHeads;
                if (b.enabled != on) b.enabled = on;
                if (on)
                {
                    b.intensity = beamIntensity * (running ? 1f : 0.55f);
                    b.range = beamRange;
                    // the first unbroken beam carries the shadows (a smashed driver's-side lamp hands them over)
                    b.shadows = i == BrokenHeads ? LightShadows.Soft : LightShadows.None;
                }
            }
            for (int i = 0; i < lenses.Length; i++)
            {
                var l = lenses[i];
                float level; Color col;
                switch (l.kind)
                {
                    case Kind.Head: level = HeadlightsOn ? (BrokenHeads >= 2 || (BrokenHeads == 1 && l.side < 0) ? 0f : 3.5f) : 0f; col = HeadCol; break;
                    case Kind.Tail: level = Braking ? 5f : HeadlightsOn ? 1.6f : 0f; col = TailCol; break;
                    case Kind.Reverse: level = Reversing ? 3f : 0f; col = ReverseCol; break;
                    default: level = blink ? 6f : 0f; col = AmberCol; break;
                }
                if (Mathf.Abs(level - lastLevel[i]) < 0.01f) continue;
                lastLevel[i] = level;
                SetLens(l, col * level);
            }

            if (alarmOn && Time.time >= nextNoise)
            {
                nextNoise = Time.time + 1f;
                NoiseSystem.Emit(transform.position, 85f);
            }
            if (!alarmOn && siren && siren.isPlaying) siren.Stop();
        }

        void Sleep()
        {
            awake = false;
            HeadlightsOn = Braking = Reversing = false;
            foreach (var b in beams) if (b && b.enabled) b.enabled = false;
            SetAll(0f);
            if (siren && siren.isPlaying) siren.Stop();
        }

        void SetAll(float level)
        {
            for (int i = 0; i < lenses.Length; i++)
            {
                if (lastLevel != null && i < lastLevel.Length) lastLevel[i] = level;
                SetLens(lenses[i], Color.black);
            }
        }

        void SetLens(in Lens l, Color emission)
        {
            if (!l.renderer) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            l.renderer.GetPropertyBlock(mpb, l.index);
            mpb.SetColor(EmissionId, emission);
            l.renderer.SetPropertyBlock(mpb, l.index);
        }

        /// <summary>The headlamp's light pattern: a wide, flat beam with a sharp top cut-off and a brighter hot spot
        /// low and ahead, as a dipped halogen beam throws on the road. Made once.</summary>
        public static Texture2D Cookie()
        {
            if (cookie) return cookie;
            const int N = 128;
            cookie = new Texture2D(N, N, TextureFormat.RGBA32, false, true) { name = "HeadlightCookie", wrapMode = TextureWrapMode.Clamp };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(u * u * 0.55f + v * v * 1.6f);
                    float body = Mathf.Clamp01(1f - r);
                    float cut = Mathf.Clamp01((0.18f - v) * 9f);                         // the dipped beam's flat top
                    float hot = Mathf.Exp(-((u * u) / 0.08f + (v + 0.12f) * (v + 0.12f) / 0.02f));
                    float a = Mathf.Clamp01((body * body * 0.75f + hot * 0.6f) * cut);
                    px[y * N + x] = new Color(a, a, a, a);
                }
            cookie.SetPixels(px);
            cookie.Apply(false, false);                 // kept readable: the car importer saves it as an asset
            return cookie;
        }

        /// <summary>A two-tone alarm siren, synthesized once: a warble between two pitches with a hard square edge.</summary>
        static AudioClip SirenClip()
        {
            if (sirenClip) return sirenClip;
            const int rate = 22050;
            int n = rate * 2;
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float f = (t % 0.5f) < 0.25f ? 980f : 760f;
                phase += f / rate;
                float sq = (phase % 1.0) < 0.5 ? 1f : -1f;
                float tri = (float)(4.0 * System.Math.Abs((phase % 1.0) - 0.5) - 1.0);
                data[i] = (sq * 0.35f + tri * 0.4f) * 0.6f;
            }
            sirenClip = AudioClip.Create("car_alarm", n, 1, rate, false);
            sirenClip.SetData(data, 0);
            return sirenClip;
        }
    }
}

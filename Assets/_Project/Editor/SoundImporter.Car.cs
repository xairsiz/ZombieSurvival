using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Car sounds the packs don't have, synthesized at import: a tyre squeal loop for slides and wheelspin
    /// (Vehicle.UpdateSkid) and a gearbox grind for a gear change without the clutch.
    /// </summary>
    public static partial class SoundImporter
    {
        /// <summary>
        /// Real car recordings (sixth playtest: "the car sounds are still the same: put the cars' real sounds in";
        /// AUD002), cut where measured (Tools/Blender/audio_scan.py: loudness and firing rate every half second):
        ///   petrol: idle loop (NHumphrey, 18.5-26.5 s, steady 36 Hz firing) and an on-throttle loop (the same car's
        ///   fast idle after starting, 3.6-8.4 s, 44 Hz, 15 dB louder); the start from inside a car with the key
        ///   (microman502, 6.8-9.4 s); the key click (4.3-4.9 s);
        ///   diesel (the W123): idle (Loffy, inside, 8.0-10.5 s) and driving (1.0-7.0 s); cranking to the catch;
        ///   doors (NachtmahrTV, zoombackcamera from inside); the engine stopping is the idle loop slowing to a stop.
        /// Loops are cut with their last 0.25 s crossfaded into what precedes their start, so they repeat seamlessly,
        /// and are levelled to the same loudness so Vehicle can blend idle into drive by revs and throttle.
        /// </summary>
        static void MakeRealCarSounds(string dir, System.Action<string, float[]> save)
        {
            float[] Load(string file)
            {
                var p = System.IO.Path.Combine(dir, file);
                if (!System.IO.File.Exists(p) || !ReadWav(p, out var x, out int rate)) { Debug.LogWarning("[Sound] missing car recording " + file); return null; }
                return rate == SR ? x : Resample(x, rate, SR);
            }
            float[] Cut(float[] x, float a, float b, bool fade)
            {
                int s = Mathf.Clamp(Mathf.RoundToInt(a * SR), 0, x.Length), e = Mathf.Clamp(Mathf.RoundToInt(b * SR), s, x.Length);
                var o = new float[e - s];
                System.Array.Copy(x, s, o, 0, o.Length);
                int f = Mathf.Min(o.Length / 3, SR / 50);                               // 20 ms edges
                for (int i = 0; i < f; i++) { o[i] *= i / (float)f; if (fade) o[o.Length - 1 - i] *= i / (float)f; }
                if (fade) { int t = o.Length / 5; for (int i = 0; i < t; i++) o[o.Length - 1 - i] *= i / (float)t; }
                return o;
            }
            float[] Loop(float[] x, float a, float b)
            {
                int s = Mathf.RoundToInt(a * SR), n = Mathf.RoundToInt((b - a) * SR), xf = SR / 4;
                if (x == null || s < xf || s + n > x.Length) return null;
                var o = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float v = x[s + i];
                    if (i >= n - xf) { float w = (i - (n - xf)) / (float)xf; v = v * (1f - w) + x[s + i - n] * w; }   // ends where it began
                    o[i] = v;
                }
                return o;
            }
            float[] Level(float[] o, float rms)
            {
                if (o == null) return null;
                double sum = 0; for (int i = 0; i < o.Length; i++) sum += o[i] * o[i];
                float now = Mathf.Sqrt((float)(sum / Mathf.Max(1, o.Length)));
                if (now > 1e-6f) Scale(o, rms / now);
                float pk = Peak(o);
                if (pk > 0.95f) Scale(o, 0.95f / pk);
                return o;
            }
            void Save(string group, float[] o) { if (o != null && o.Length > 0) save(group, o); }

            var petrol = Load("200973__nhumphrey__car-engine-start-idle-and-revving.wav");
            var inside = Load("865229__microman502__elantra-engine-ignition-and-idle-with-keys.wav");
            var dieselIdle = Load("89948__loffy__car_inside_start_idle_diesel_engine.wav");
            var dieselDrive = Load("89949__loffy__car_inside_driving_slow_diesel_engine.wav");
            var doors = Load("556691__nachtmahrtv__car-door-open-and-close-2.wav");
            var doorIn = Load("689226__zoombackcamera__car-door-closing-from-inside-2.wav");
            if (petrol != null)
            {
                var idle = Level(Loop(petrol, 18.5f, 26.5f), 0.16f);
                Save("car_engine", idle);
                Save("car_engine_drive", Level(Loop(petrol, 3.6f, 8.4f), 0.16f));
                // the engine stopping: the idle slowing to a halt over 0.9 s
                if (idle != null)
                {
                    int n = Mathf.RoundToInt(0.9f * SR);
                    var off = new float[n];
                    double p = 0;
                    for (int i = 0; i < n; i++)
                    {
                        float t = i / (float)n;
                        p += Mathf.Lerp(1f, 0.25f, t);
                        int a = (int)p % idle.Length;
                        off[i] = idle[a] * (1f - t) * (1f - t);
                    }
                    Save("car_off", off);
                }
            }
            if (inside != null)
            {
                Save("car_start", Level(Cut(inside, 6.8f, 9.4f, true), 0.2f));
                Save("car_key", Level(Cut(inside, 4.3f, 4.9f, true), 0.12f));
            }
            if (dieselIdle != null)
            {
                Save("car_engine_diesel", Level(Loop(dieselIdle, 8.0f, 10.5f), 0.16f));
                Save("car_start_diesel", Level(Cut(dieselIdle, 0.3f, 6.2f, true), 0.2f));
            }
            if (dieselDrive != null) Save("car_engine_diesel_drive", Level(Loop(dieselDrive, 1.0f, 7.0f), 0.16f));
            if (doors != null)
            {
                Save("car_door_open", Level(Cut(doors, 0.4f, 1.1f, true), 0.2f));
                Save("car_door", Level(Cut(doors, 3.75f, 4.55f, true), 0.25f));
            }
            if (doorIn != null) Save("car_door", Level(Cut(doorIn, 1.35f, 2.15f, true), 0.25f));
        }

        static void MakeCarSounds(System.Action<string, float[]> save)
        {
            save("car_skid", TyreSqueal(2f, 7));
            save("car_grind", GearGrind(0.55f, 11));
            save("car_grind", GearGrind(0.45f, 23));
        }

        /// <summary>Rubber squealing: a wavering tone near 1.1 kHz over band-passed hiss; loops seamlessly.</summary>
        static float[] TyreSqueal(float seconds, int seed)
        {
            var rng = new System.Random(seed);
            int n = Mathf.RoundToInt(seconds * SR);
            var o = new float[n];
            var noise = Bandpass(WhiteNoise(n, rng), 1350f, 3.5f);
            float ph = 0f, drift = 0f;
            for (int i = 0; i < n; i++)
            {
                drift += ((float)rng.NextDouble() - 0.5f) * 6f;
                drift *= 0.9995f;
                float f = 1120f + drift + 35f * Mathf.Sin(2f * Mathf.PI * 5.3f * i / SR);
                ph += 2f * Mathf.PI * f / SR;
                float tone = Mathf.Sin(ph) + 0.35f * Mathf.Sin(2f * ph) + 0.15f * Mathf.Sin(3f * ph);
                o[i] = 0.5f * tone + 2.2f * noise[i];
            }
            o = LoopCrossfade(o, SR / 8);
            Scale(o, 0.75f / Peak(o));
            return o;
        }

        /// <summary>Gear teeth chattering against each other: a rough buzz with a metallic ring, quick in, quick out.</summary>
        static float[] GearGrind(float seconds, int seed)
        {
            var rng = new System.Random(seed);
            int n = Mathf.RoundToInt(seconds * SR);
            var hiss = Bandpass(WhiteNoise(n, rng), 2600f, 1.6f);
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float chatter = Mathf.Repeat(t * (38f + 6f * Mathf.Sin(t * 9f)), 1f);   // sawtooth of teeth knocking
                float env = Mathf.Clamp01(t / 0.006f) * Mathf.Clamp01((seconds - t) / 0.12f);
                float ring = 0.25f * Mathf.Sin(2f * Mathf.PI * 1900f * t) * Mathf.Exp(-t * 6f) + 0.18f * Mathf.Sin(2f * Mathf.PI * 3150f * t) * Mathf.Exp(-t * 9f);
                o[i] = env * (hiss[i] * 3f * (0.35f + chatter) + ring);
            }
            for (int i = 0; i < n; i++) o[i] = (float)System.Math.Tanh(o[i] * 2.5f);
            Scale(o, 0.8f / Peak(o));
            return o;
        }

        static float[] WhiteNoise(int n, System.Random rng)
        {
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = (float)rng.NextDouble() * 2f - 1f;
            return a;
        }

        /// <summary>Two-pole band-pass (RBJ biquad, constant peak gain).</summary>
        static float[] Bandpass(float[] x, float hz, float q)
        {
            float w = 2f * Mathf.PI * hz / SR, alpha = Mathf.Sin(w) / (2f * q), cw = Mathf.Cos(w);
            float a0 = 1f + alpha, b0 = alpha / a0, b2 = -alpha / a0, a1 = -2f * cw / a0, a2 = (1f - alpha) / a0;
            var y = new float[x.Length];
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float v = b0 * x[i] + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x[i]; y2 = y1; y1 = v;
                y[i] = v;
            }
            return y;
        }

        /// <summary>Blends the last len samples into the start and drops them, so the loop runs on with no click.</summary>
        static float[] LoopCrossfade(float[] a, int len)
        {
            int n = a.Length;
            for (int i = 0; i < len; i++)
            {
                float k = i / (float)len;
                a[i] = a[i] * k + a[n - len + i] * (1f - k);
            }
            var r = new float[n - len];
            System.Array.Copy(a, r, n - len);
            return r;
        }
    }
}

using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Car sounds the packs don't have, synthesized at import: a tyre squeal loop for slides and wheelspin
    /// (Vehicle.UpdateSkid) and a gearbox grind for a gear change without the clutch.
    /// </summary>
    public static partial class SoundImporter
    {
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

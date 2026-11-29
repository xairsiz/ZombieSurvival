using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Synthesizes placeholder sound effects at startup (no audio files needed).
    /// Swap for real recordings later by replacing the clips in AudioFX.
    /// </summary>
    public static class ProceduralAudio
    {
        const int Rate = 22050;
        static Dictionary<string, AudioClip> clips;

        public static AudioClip Get(string name)
        {
            Ensure();
            return clips.TryGetValue(name, out var c) ? c : null;
        }

        public static void Ensure()
        {
            if (clips != null) return;
            clips = new Dictionary<string, AudioClip>();
            Gun("shot_pistol", 0.4f, 17f, 2600f, 130f, 0.55f, 1);
            Gun("shot_revolver", 0.4f, 16f, 2400f, 120f, 0.55f, 2);
            Gun("shot_deagle", 0.7f, 9f, 2000f, 75f, 0.9f, 3);
            Gun("shot_rifle", 0.6f, 11f, 3600f, 95f, 0.7f, 4);
            Gun("shot_smg", 0.28f, 24f, 3000f, 140f, 0.45f, 5);
            Gun("shot_shotgun", 0.9f, 6.5f, 1500f, 60f, 1f, 6);
            Gun("shot_suppressed", 0.22f, 30f, 700f, 160f, 0.35f, 7);
            Click("dry", 0.04f, 3200f, 8);
            Click("jam", 0.12f, 900f, 9);
            DoubleClick("mag_out", 0.18f, 1800f, 10);
            DoubleClick("mag_in", 0.22f, 2400f, 11);
            DoubleClick("rack", 0.3f, 1500f, 12);
            Whoosh("swing", 0.32f, 13);
            Thud("hit_flesh", 0.2f, 85f, 18f, 900f, 14);
            Thud("hit_hard", 0.16f, 380f, 28f, 3000f, 15);
            Thud("punch", 0.14f, 110f, 25f, 1200f, 16);
            for (int i = 0; i < 4; i++) Groan("groan" + i, 1.1f + i * 0.25f, 68f + i * 9f, 20 + i);
            Groan("zombie_die", 1.3f, 75f, 30, -0.45f);
            Snarl("zombie_attack", 0.5f, 31);
            for (int i = 0; i < 3; i++) Thud("step" + i, 0.09f, 70f + i * 12f, 40f, 500f + i * 100f, 40 + i, 0.5f);
            Blip("pickup", 0.13f, 760f, 1180f, 50);
            Blip("ui", 0.05f, 1400f, 1400f, 51);
            Arp("levelup", new[] { 523f, 659f, 784f, 1046f }, 0.1f, 52);
            Arp("xp", new[] { 988f, 1318f }, 0.05f, 53);
            Crunch("eat", 0.5f, 54);
            Glug("drink", 0.55f, 55);
            Rustle("bandage", 0.6f, 56);
            Rustle("search", 0.55f, 57);
            Thud("hurt", 0.28f, 95f, 12f, 700f, 58);
            Wind("amb_wind", 16f, 59);
            HitTick("hitmarker", 60, false);
            HitTick("hitmarker_kill", 61, true);
            Ding("hitmarker_head", 0.32f, 1750f, 62);
        }

        // ------------------------------------------------------------------ building blocks
        static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

        static void Save(string name, float[] data, float gain = 0.9f, bool loop = false)
        {
            float peak = 0.0001f;
            foreach (var v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
            float k = gain / peak;
            for (int i = 0; i < data.Length; i++) data[i] *= k;
            // tiny fade in/out to avoid clicks
            int f = loop ? 0 : Mathf.Min(64, data.Length / 4);
            for (int i = 0; i < f; i++) { float w = i / (float)f; data[i] *= w; data[data.Length - 1 - i] *= w; }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            clips[name] = clip;
        }

        /// <summary>Soft wind bed: noise through a slowly breathing low-pass. Loops seamlessly (the gusts repeat over the clip length).</summary>
        static void Wind(string name, float len, int seed)
        {
            var rng = new System.Random(seed);
            int n = Mathf.CeilToInt(len * Rate);
            int fade = Rate; // one second crossfaded over the loop point
            var raw = new float[n + fade];
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float gust = 0.55f + 0.3f * Mathf.Sin(2f * Mathf.PI * t / len * 2f) + 0.15f * Mathf.Sin(2f * Mathf.PI * t / len * 5f + 1.3f);
                float c = Coef(Mathf.Lerp(160f, 560f, gust));
                lp += (white - lp) * c;
                lp2 += (lp - lp2) * c;
                raw[i] = lp2 * (0.45f + 0.55f * gust);
            }
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = raw[i];
            for (int i = 0; i < fade; i++) { float w = i / (float)fade; data[i] = raw[i] * w + raw[n + i] * (1f - w); }
            Save(name, data, 0.5f, true);
        }

        static float Coef(float cutoff) => 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);

        static void Gun(string name, float len, float decay, float cutoff, float boomHz, float boomAmt, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float lp = 0f, lp2 = 0f;
            float a = Coef(cutoff), a2 = Coef(cutoff * 0.25f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                lp += a * (n - lp);
                lp2 += a2 * (n - lp2);
                float crack = t < 0.006f ? n : 0f;
                float env = Mathf.Exp(-t * decay);
                float tail = Mathf.Exp(-t * decay * 0.35f) * 0.25f;
                float boom = Mathf.Sin(2f * Mathf.PI * boomHz * t * (1f - t * 0.6f)) * Mathf.Exp(-t * decay * 0.8f) * boomAmt;
                d[i] = crack * 0.6f + lp * env * 1.4f + lp2 * tail + boom;
            }
            Save(name, d);
        }

        /// <summary>Hit-marker tick: a dry, bright snap. The kill version has a low thump under it.</summary>
        static void HitTick(string name, int seed, bool kill)
        {
            var r = new System.Random(seed);
            var d = Buf(kill ? 0.16f : 0.06f);
            float prev = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                float hp = n - prev; prev = n;                               // high-passed noise: the "snap"
                float v = hp * 0.8f * Mathf.Exp(-t * 260f) + Mathf.Sin(2 * Mathf.PI * 3100f * t) * 0.45f * Mathf.Exp(-t * 140f);
                if (kill) v += Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(190f, 85f, t / 0.16f) * t) * 0.9f * Mathf.Exp(-t * 28f);
                d[i] = v;
            }
            Save(name, d, kill ? 0.85f : 0.7f);
        }

        /// <summary>Short metallic ring (inharmonic partials), for headshots.</summary>
        static void Ding(string name, float len, float freq, int seed)
        {
            var d = Buf(len);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = Mathf.Sin(2 * Mathf.PI * freq * t) * Mathf.Exp(-t * 16f)
                     + 0.5f * Mathf.Sin(2 * Mathf.PI * freq * 2.76f * t) * Mathf.Exp(-t * 26f)
                     + 0.25f * Mathf.Sin(2 * Mathf.PI * freq * 5.4f * t) * Mathf.Exp(-t * 40f);
            }
            Save(name, d, 0.6f);
        }

        static void Click(string name, float len, float freq, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                d[i] = (Mathf.Sin(2 * Mathf.PI * freq * t) * 0.7f + n * 0.5f) * Mathf.Exp(-t * 90f);
            }
            Save(name, d, 0.6f);
        }

        static void DoubleClick(string name, float len, float freq, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float second = len * 0.55f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                float e1 = Mathf.Exp(-t * 70f);
                float t2 = t - second;
                float e2 = t2 > 0 ? Mathf.Exp(-t2 * 55f) * 1.2f : 0f;
                d[i] = (Mathf.Sin(2 * Mathf.PI * freq * t) * 0.6f + n * 0.6f) * e1 + (Mathf.Sin(2 * Mathf.PI * freq * 0.7f * t) * 0.6f + n * 0.7f) * e2;
            }
            Save(name, d, 0.6f);
        }

        static void Whoosh(string name, float len, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)len / Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                float cutoff = Mathf.Lerp(300f, 2200f, Mathf.Sin(t * Mathf.PI));
                float a = Coef(cutoff);
                lp += a * (n - lp);
                lp2 += Coef(cutoff * 0.3f) * (n - lp2);
                d[i] = (lp - lp2) * Mathf.Sin(t * Mathf.PI);
            }
            Save(name, d, 0.5f);
        }

        static void Thud(string name, float len, float freq, float decay, float cutoff, int seed, float gain = 0.8f)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float lp = 0f;
            float a = Coef(cutoff);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                lp += a * (n - lp);
                float env = Mathf.Exp(-t * decay);
                d[i] = (Mathf.Sin(2 * Mathf.PI * freq * t * (1f - t)) * 0.8f + lp * 1.2f) * env;
            }
            Save(name, d, gain);
        }

        static void Groan(string name, float len, float f0, int seed, float slide = 0.15f)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float phase = 0f;
            float bp1 = 0f, bp1v = 0f, bp2 = 0f, bp2v = 0f;
            float vibRate = 4f + (float)r.NextDouble() * 3f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float u = t / len;
                float f = f0 * (1f + slide * Mathf.Sin(u * Mathf.PI) + 0.04f * Mathf.Sin(t * vibRate * 6.283f)) * (slide < 0 ? (1f + slide * u) : 1f);
                phase += f / Rate;
                float saw = (phase % 1f) * 2f - 1f;
                float n = (float)(r.NextDouble() * 2 - 1);
                float src = saw * 0.8f + n * 0.25f;
                // two crude formants (state variable filters)
                float fc1 = 2f * Mathf.Sin(Mathf.PI * Mathf.Lerp(380f, 620f, u) / Rate);
                float fc2 = 2f * Mathf.Sin(Mathf.PI * 1100f / Rate);
                bp1v += fc1 * (src - bp1 - 0.35f * bp1v); bp1 += fc1 * bp1v;
                bp2v += fc2 * (src - bp2 - 0.5f * bp2v); bp2 += fc2 * bp2v;
                float env = Mathf.Sin(u * Mathf.PI) * (0.75f + 0.25f * Mathf.Sin(t * 9f + seed));
                d[i] = (bp1v * 0.9f + bp2v * 0.4f + saw * 0.15f) * env;
            }
            Save(name, d, 0.7f);
        }

        static void Snarl(string name, float len, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float u = t / len;
                phase += Mathf.Lerp(110f, 180f, u) / Rate;
                float saw = (phase % 1f) * 2f - 1f;
                float n = (float)(r.NextDouble() * 2 - 1);
                lp += Coef(1400f) * ((saw * 0.6f + n * 0.6f) - lp);
                d[i] = lp * Mathf.Sin(u * Mathf.PI) * (0.6f + 0.4f * Mathf.Sin(t * 60f));
            }
            Save(name, d, 0.75f);
        }

        static void Blip(string name, float len, float f0, float f1, int seed)
        {
            var d = Buf(len);
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float u = i / (float)d.Length;
                phase += Mathf.Lerp(f0, f1, u) / Rate;
                d[i] = Mathf.Sin(phase * 6.283f) * Mathf.Exp(-u * 4f);
            }
            Save(name, d, 0.4f);
        }

        static void Arp(string name, float[] notes, float step, int seed)
        {
            var d = Buf(step * notes.Length + 0.35f);
            for (int n = 0; n < notes.Length; n++)
            {
                int start = Mathf.RoundToInt(n * step * Rate);
                for (int i = start; i < d.Length; i++)
                {
                    float t = (i - start) / (float)Rate;
                    float env = Mathf.Exp(-t * 7f);
                    d[i] += (Mathf.Sin(6.283f * notes[n] * t) + 0.3f * Mathf.Sin(6.283f * notes[n] * 2f * t)) * env;
                }
            }
            Save(name, d, 0.45f);
        }

        static void Crunch(string name, float len, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                lp += Coef(2500f) * (n - lp);
                float beat = (t * 7f) % 1f;
                d[i] = lp * Mathf.Exp(-beat * 14f);
            }
            Save(name, d, 0.5f);
        }

        static void Glug(string name, float len, int seed)
        {
            var d = Buf(len);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float beat = (t * 6f) % 1f;
                float f = 180f + beat * 260f;
                d[i] = Mathf.Sin(6.283f * f * beat / 6f) * Mathf.Exp(-beat * 9f);
            }
            Save(name, d, 0.5f);
        }

        static void Rustle(string name, float len, int seed)
        {
            var r = new System.Random(seed);
            var d = Buf(len);
            float lp = 0f, hp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(r.NextDouble() * 2 - 1);
                lp += Coef(4000f) * (n - lp);
                hp += Coef(700f) * (lp - hp);
                float am = 0.5f + 0.5f * Mathf.PerlinNoise(t * 25f, seed);
                d[i] = (lp - hp) * am * Mathf.Sin(t / len * Mathf.PI);
            }
            Save(name, d, 0.4f);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The extra layers GunSound plays with each shot, synthesized from the range recordings: a low thump sized to
    /// the calibre, and two tails made from the gun's own shot: outdoors a few dull slap-backs off buildings and a
    /// long rumble rolling away, indoors dense early reflections and a short low boom.
    /// </summary>
    public static partial class SoundImporter
    {
        const int SR = 44100;

        /// <summary>Calibre → thump pitch (Hz) and decay (s), and how long each tail rings.</summary>
        static readonly Dictionary<string, (float f0, float decay, float outdoor, float room)> GunLayers =
            new Dictionary<string, (float, float, float, float)>
            {
                ["shotgun"] = (46f, 0.16f, 2.3f, 0.7f),
                ["deagle"] = (52f, 0.13f, 2.2f, 0.7f),
                ["revolver"] = (58f, 0.11f, 1.9f, 0.65f),
                ["rifle"] = (62f, 0.10f, 2.0f, 0.65f),
                ["pistol"] = (85f, 0.06f, 1.5f, 0.5f),
                ["smg"] = (95f, 0.05f, 1.4f, 0.45f),
            };

        static void MakeGunLayers(Dictionary<string, float[]> firstShot, System.Action<string, float[]> save)
        {
            foreach (var kv in GunLayers)
            {
                string key = kv.Key;
                var l = kv.Value;
                save("thump_" + key, Thump(l.f0, l.decay));
                if (!firstShot.TryGetValue("shot_" + key, out var dry)) continue;
                save("body_" + key, BodyLayer(dry));
                save("tail_out_" + key, OutdoorTail(dry, l.outdoor));
                save("tail_in_" + key, IndoorTail(dry, l.room));
            }
        }

        /// <summary>
        /// The crack, made to punch (fourth playtest: "no kick"; research: transient shaping, saturation and a
        /// limiter are where first-person gunfire gets its weight). The first ~12 ms after the attack are lifted
        /// about +4.5 dB, a gentle high shelf adds bite, a soft clip adds density, and the result is limited to
        /// -1 dBFS. Applied to every sliced shot at import; runtime gains still set each gun's loudness.
        /// </summary>
        /// <summary>
        /// A real shot as recorded (sixth playtest): DC taken out, peak set to -1 dBFS, a 1 ms fade in and a fade out
        /// over the last quarter so the slice ends in silence. No saturation, shelf or transient lift: those made
        /// every gun sound the same.
        /// </summary>
        static float[] CleanShot(float[] src)
        {
            var o = (float[])src.Clone();
            float mean = 0f;
            for (int i = 0; i < o.Length; i++) mean += o[i];
            mean /= Mathf.Max(1, o.Length);
            for (int i = 0; i < o.Length; i++) o[i] -= mean;
            int fin = Mathf.Min(o.Length, SR / 1000), fout = o.Length / 4;
            for (int i = 0; i < fin; i++) o[i] *= i / (float)fin;
            for (int i = 0; i < fout; i++) o[o.Length - 1 - i] *= i / (float)fout;
            float pk = Peak(o);
            if (pk > 1e-6f) Scale(o, 0.89f / pk);
            return o;
        }

        /// <summary>Resampled to another rate: a box low-pass the width of the step (no aliasing when going down from
        /// 96 kHz), then linear interpolation.</summary>
        public static float[] Resample(float[] src, int from, int to)
        {
            if (from == to || src.Length == 0) return src;
            float step = from / (float)to;
            float[] x = src;
            int w = Mathf.FloorToInt(step);
            if (w > 1)
            {
                x = new float[src.Length];
                double acc = 0;
                for (int i = 0; i < src.Length; i++)
                {
                    acc += src[i];
                    if (i >= w) acc -= src[i - w];
                    x[i] = (float)(acc / Mathf.Min(i + 1, w));
                }
            }
            int n = Mathf.FloorToInt((x.Length - 1) / step);
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float p = i * step;
                int a = (int)p;
                float f = p - a;
                o[i] = x[a] * (1f - f) + x[Mathf.Min(a + 1, x.Length - 1)] * f;
            }
            return o;
        }

        static float[] KickProcess(float[] src)
        {
            var o = (float[])src.Clone();
            float pk = Peak(o);
            int on = 0;
            while (on < o.Length && Mathf.Abs(o[on]) < pk * 0.3f) on++;
            for (int i = on; i < o.Length; i++)
            {
                float t = (i - on) / (float)SR;
                o[i] *= 1f + 0.68f * Mathf.Exp(-t / 0.012f);
            }
            HighShelf(o, 7000f, 2f);
            Scale(o, 1f / Peak(o));
            const float drive = 1.8f;
            float norm = (float)System.Math.Tanh(drive);
            for (int i = 0; i < o.Length; i++) o[i] = (float)System.Math.Tanh(drive * o[i]) / norm;
            Scale(o, 0.89f / Peak(o));
            return o;
        }

        /// <summary>
        /// The "thump to the chest": the shot itself low-passed around 250 Hz and squashed, about 140 ms long.
        /// Sits under the crack alongside the synthesized sub thump (research: low end should come from the gun's
        /// own recording, not only from a sine).
        /// </summary>
        static float[] BodyLayer(float[] dry)
        {
            int n = Mathf.Min(dry.Length, SR * 14 / 100);
            var o = new float[n];
            System.Array.Copy(dry, o, n);
            LowPass(o, 250f);
            LowPass(o, 250f);
            Scale(o, 1f / Peak(o));
            float norm = (float)System.Math.Tanh(3f);
            for (int i = 0; i < n; i++) o[i] = (float)System.Math.Tanh(3f * o[i]) / norm;
            int fade = Mathf.Min(n, SR * 4 / 100);
            for (int i = 0; i < fade; i++) o[n - 1 - i] *= i / (float)fade;
            Scale(o, 0.9f / Peak(o));
            return o;
        }

        /// <summary>RBJ high shelf (shelf slope 1).</summary>
        static void HighShelf(float[] x, float hz, float dbGain)
        {
            float A = Mathf.Pow(10f, dbGain / 40f), w = 2f * Mathf.PI * hz / SR, cw = Mathf.Cos(w);
            float alpha = Mathf.Sin(w) / 2f * Mathf.Sqrt(2f), sa = 2f * Mathf.Sqrt(A) * alpha;
            float b0 = A * ((A + 1) + (A - 1) * cw + sa), b1 = -2f * A * ((A - 1) + (A + 1) * cw), b2 = A * ((A + 1) + (A - 1) * cw - sa);
            float a0 = (A + 1) - (A - 1) * cw + sa, a1 = 2f * ((A - 1) - (A + 1) * cw), a2 = (A + 1) - (A - 1) * cw - sa;
            b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float y = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x[i]; y2 = y1; y1 = y;
                x[i] = y;
            }
        }

        /// <summary>A low sine thump with a quick downward sweep, soft-clipped so laptop speakers still hear some of it.</summary>
        static float[] Thump(float f0, float decay)
        {
            int n = Mathf.RoundToInt(decay * 6f * SR);
            var o = new float[n];
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float f = f0 * (1f + 1.2f * Mathf.Exp(-t / 0.02f));
                ph += 2f * Mathf.PI * f / SR;
                float env = (1f - Mathf.Exp(-t / 0.0015f)) * Mathf.Exp(-t / decay);
                o[i] = (float)System.Math.Tanh(2.2f * Mathf.Sin(ph) * env);
            }
            return Finish(o, 0.9f, 0.05f);
        }

        /// <summary>Outdoors there is no room, but the street throws the shot back: a few dull slap-backs off
        /// buildings and a long low rumble rolling away.</summary>
        static float[] OutdoorTail(float[] dry, float seconds)
        {
            var src = (float[])dry.Clone();
            LowPass(src, 2200f);
            var wet = Reverb(src, seconds, new[] { 31.7f, 37.3f, 41.9f, 45.1f, 53.3f, 59.9f }, seconds * 0.8f, 1400f, 60f);
            Scale(wet, 0.35f / Peak(wet));
            foreach (var (ms, g) in new[] { (95f, 0.33f), (190f, 0.2f), (330f, 0.13f), (520f, 0.07f) })
            {
                int off = Mathf.RoundToInt(ms * SR / 1000f);
                for (int i = 0; i < src.Length && i + off < wet.Length; i++) wet[i + off] += src[i] * g;
            }
            LowPass(wet, 1800f);
            return Finish(wet, 0.7f, 0.25f);
        }

        /// <summary>Indoors the walls are close: early reflections pile up within a few milliseconds and the room
        /// booms for about half a second.</summary>
        static float[] IndoorTail(float[] dry, float rt60)
        {
            var wet = Reverb(dry, rt60 * 1.6f, new[] { 11.3f, 12.7f, 14.9f, 16.1f, 17.9f, 19.3f }, rt60, 3800f, 3f);
            var low = (float[])wet.Clone();
            LowPass(low, 260f);
            for (int i = 0; i < wet.Length; i++) wet[i] += low[i] * 1.8f;
            return Finish(wet, 0.75f, 0.2f);
        }

        /// <summary>Wet-only reverb: parallel damped feedback combs into two allpasses (Schroeder / Freeverb style).</summary>
        static float[] Reverb(float[] dry, float extraSeconds, float[] combMs, float rt60, float dampHz, float preDelayMs)
        {
            int pre = Mathf.RoundToInt(preDelayMs * SR / 1000f);
            int n = dry.Length + pre + Mathf.RoundToInt(extraSeconds * SR);
            var wet = new float[n];
            float damp = Mathf.Exp(-2f * Mathf.PI * dampHz / SR);
            foreach (float ms in combMs)
            {
                int d = Mathf.Max(1, Mathf.RoundToInt(ms * SR / 1000f));
                float g = Mathf.Pow(10f, -3f * (ms / 1000f) / rt60);   // feedback that decays 60 dB in rt60
                var buf = new float[d];
                int idx = 0;
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    int j = i - pre;
                    float x = j >= 0 && j < dry.Length ? dry[j] : 0f;
                    float y = buf[idx];
                    lp = y * (1f - damp) + lp * damp;
                    buf[idx] = x + lp * g;
                    if (++idx == d) idx = 0;
                    wet[i] += y;
                }
            }
            foreach (var (ms, g) in new[] { (5.1f, 0.5f), (1.7f, 0.5f) })
            {
                int d = Mathf.Max(1, Mathf.RoundToInt(ms * SR / 1000f));
                var buf = new float[d];
                int idx = 0;
                for (int i = 0; i < n; i++)
                {
                    float b = buf[idx];
                    float x = wet[i];
                    buf[idx] = x + b * g;
                    if (++idx == d) idx = 0;
                    wet[i] = b - x;
                }
            }
            return wet;
        }

        static void LowPass(float[] a, float hz)
        {
            float k = 1f - Mathf.Exp(-2f * Mathf.PI * hz / SR), s = 0f;
            for (int i = 0; i < a.Length; i++) { s += (a[i] - s) * k; a[i] = s; }
        }

        static float Peak(float[] a)
        {
            float m = 0.0001f;
            foreach (var v in a) m = Mathf.Max(m, Mathf.Abs(v));
            return m;
        }

        static void Scale(float[] a, float k)
        {
            for (int i = 0; i < a.Length; i++) a[i] *= k;
        }

        /// <summary>Normalise to a peak, cut the silent end (below -50 dB) and fade the last part out so nothing
        /// clicks. Shorter clips hold a voice for less time.</summary>
        static float[] Finish(float[] a, float peak, float fadeSeconds)
        {
            Scale(a, peak / Peak(a));
            int last = a.Length - 1;
            while (last > 0 && Mathf.Abs(a[last]) < peak * 0.003f) last--;
            System.Array.Resize(ref a, Mathf.Min(a.Length, last + SR / 20));
            int fade = Mathf.Min(a.Length, Mathf.RoundToInt(fadeSeconds * SR));
            for (int i = 0; i < fade; i++) a[a.Length - 1 - i] *= i / (float)fade;
            return a;
        }
    }
}

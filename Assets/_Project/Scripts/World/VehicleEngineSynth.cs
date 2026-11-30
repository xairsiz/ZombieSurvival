using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A synthesized layer under the recorded engine loops (remaster; research E15-E17): the firing pulse of a
    /// four-cylinder four-stroke (fundamental = rpm / 60 x 2) with its first harmonics, a load-dependent rasp of
    /// filtered noise and, for a diesel, a knock at the firing rate. It tracks the revs sample-exactly, so gear changes,
    /// the limiter and lifting off read clearly even where the two recordings are pitched far from where they were made.
    /// Runs on the audio thread (OnAudioFilterRead); the main thread only hands it rpm, load and a gain.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class VehicleEngineSynth : MonoBehaviour
    {
        volatile float rpm, loadNow, gain;
        volatile bool diesel, on;
        double phase;
        float sr = 48000f, noiseLp, rumbleLp, gainNow, rpmNow;
        uint seed = 22222;
        AudioSource src;

        void Awake()
        {
            src = GetComponent<AudioSource>();
            sr = AudioSettings.outputSampleRate;
        }

        public void Begin() { on = true; if (src && !src.isPlaying) src.Play(); }
        public void End() { on = false; if (src) src.Stop(); }

        public void Set(float revs, float engineLoad, bool isDiesel, float volume)
        {
            rpm = revs; loadNow = engineLoad; diesel = isDiesel; gain = on ? volume : 0f;
        }

        float Noise()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 0xffff) / 32768f - 1f;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            float targetRpm = rpm, ld = loadNow, g = gain;
            bool d = diesel;
            int frames = data.Length / channels;
            for (int i = 0; i < frames; i++)
            {
                // smoothed per sample so the pitch glides between main-thread updates instead of stepping
                rpmNow += (targetRpm - rpmNow) * 0.0015f;
                gainNow += (g - gainNow) * 0.002f;
                float f = Mathf.Max(8f, rpmNow / 30f);                  // four cylinders, four strokes
                phase += f / sr;
                if (phase > 1.0) phase -= 1.0;
                float p = (float)phase * Mathf.PI * 2f;
                // the pulse: fundamental plus 2nd and 3rd harmonics, more of the upper ones on load (a harder edge)
                float s = Mathf.Sin(p) * 0.55f + Mathf.Sin(2f * p) * (0.25f + 0.2f * ld) + Mathf.Sin(3f * p) * (0.08f + 0.18f * ld);
                // a half-order rumble (uneven firing) under it
                rumbleLp += (Mathf.Sin(p * 0.5f) - rumbleLp) * 0.05f;
                s += rumbleLp * 0.25f;
                // the rasp: noise shaped by the firing pulse, louder on load; a diesel knocks at each firing
                noiseLp += (Noise() - noiseLp) * (d ? 0.35f : 0.18f);
                float env = Mathf.Max(0f, Mathf.Sin(p));
                s += noiseLp * env * env * (0.15f + 0.45f * ld) * (d ? 1.6f : 1f);
                s *= gainNow * 0.5f;
                for (int c = 0; c < channels; c++) data[i * channels + c] += s;
            }
        }
    }
}

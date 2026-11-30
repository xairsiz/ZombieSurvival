using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The riverside crescendo (remaster 2026-11-30): hold E on the bell rope in Capel Seion's tower and the bell swings
    /// and tolls for a while. Every stroke is a loud noise for the whole valley, and the director sends a rush at once.
    /// The toll is synthesised (a church-bell partial series), so it needs no audio asset. After it stops, the rope
    /// can't be pulled again for a cooldown. The integration pass can hand this to a shared crescendo system.
    /// </summary>
    public class ChapelBell : MonoBehaviour, IInteractable
    {
        public Transform bell;
        public float noiseRadius = 180f;
        public float duration = 45f;
        public float strikeInterval = 2.6f;
        public float cooldown = 300f;
        public float rushScale = 1.5f;

        float ringingUntil = -1f, nextStrike, readyAt, swing;
        AudioSource source;
        static AudioClip toll;

        bool Ringing => Time.time < ringingUntil;

        public string GetPrompt()
        {
            if (Ringing) return "The bell is tolling";
            if (Time.time < readyAt) return "The rope is still";
            return "[Hold E] Ring the chapel bell (every zombie in the valley will hear it)";
        }

        public float HoldTime => 1.2f;
        public bool CanInteract => !Ringing && Time.time >= readyAt;

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract) return;
            ringingUntil = Time.time + duration;
            nextStrike = Time.time + 0.6f;
            readyAt = ringingUntil + cooldown;
            var gm = GameManager.I;
            if (ZombieDirector.I && gm && gm.Player) ZombieDirector.I.StartRush(gm.Player.transform.position, rushScale);
        }

        void Update()
        {
            if (!bell) return;
            float target = Ringing ? 1f : 0f;
            swing = Mathf.MoveTowards(swing, target, Time.deltaTime * 0.4f);
            float phase = Time.time / strikeInterval * Mathf.PI;
            bell.localRotation = Quaternion.Euler(Mathf.Sin(phase) * 38f * swing, 0f, 0f);
            if (!Ringing || Time.time < nextStrike) return;
            nextStrike += strikeInterval;
            Strike();
        }

        void Strike()
        {
            NoiseSystem.Emit(bell.position, noiseRadius);
            if (!source)
            {
                source = bell.gameObject.AddComponent<AudioSource>();
                source.spatialBlend = 1f; source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 8f; source.maxDistance = 600f; source.playOnAwake = false;
            }
            if (!toll) toll = MakeToll();
            source.pitch = Random.Range(0.98f, 1.02f);
            source.PlayOneShot(toll, 0.9f);
        }

        /// <summary>A bell stroke: hum, prime, tierce, quint and nominal partials with their own decays, plus a strike click.</summary>
        static AudioClip MakeToll()
        {
            const int rate = 44100; const float seconds = 5.5f, f0 = 196f;
            int n = Mathf.RoundToInt(rate * seconds);
            var data = new float[n];
            float[] ratio = { 0.5f, 1f, 1.183f, 1.506f, 2f, 2.514f, 3.011f };
            float[] amp = { 0.32f, 0.42f, 0.3f, 0.12f, 0.36f, 0.14f, 0.1f };
            float[] decay = { 0.55f, 0.9f, 1.3f, 1.9f, 1.6f, 2.6f, 3.4f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, s = 0f;
                for (int k = 0; k < ratio.Length; k++)
                    s += amp[k] * Mathf.Exp(-t * decay[k]) * Mathf.Sin(2f * Mathf.PI * f0 * ratio[k] * t + k * 0.7f);
                s += (Mathf.PerlinNoise(t * 4000f, 0.3f) - 0.5f) * Mathf.Exp(-t * 60f) * 0.8f;
                data[i] = Mathf.Clamp(s * 0.55f, -1f, 1f);
            }
            var c = AudioClip.Create("ChapelBellToll", n, 1, rate, false);
            c.SetData(data, 0);
            return c;
        }
    }
}

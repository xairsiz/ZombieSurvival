using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The riverside crescendo (remaster 2026-11-30): hold E on the bell rope in Capel Seion's tower and the bell swings
    /// and tolls for a while. Every stroke is a loud noise for the whole valley, and the director sends a rush at once.
    /// The toll is a recording of one real tolled church bell (rework 2 audio: it was synthesised). After it stops, the
    /// rope can't be pulled again for a cooldown. The integration pass can hand this to a shared crescendo system.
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
            AudioFX.Play("chapel_bell_toll", bell.position, 1f, 1f, 0.01f, 600f);
        }
    }
}

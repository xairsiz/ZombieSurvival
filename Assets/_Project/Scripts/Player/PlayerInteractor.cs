using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>Looks for pickups / searchable containers under the crosshair. E to use, hold E to search.</summary>
    public class PlayerInteractor : MonoBehaviour
    {
        public Camera cam;
        public float range = 2.7f;

        public IInteractable Target { get; private set; }
        public string Prompt { get; private set; }
        public float HoldProgress { get; private set; }

        public Inventory Inventory { get; private set; }
        public PlayerStats Stats { get; private set; }

        float holdTimer;
        IInteractable holdTarget;

        void Awake()
        {
            Inventory = GetComponent<Inventory>();
            Stats = GetComponent<PlayerStats>();
        }

        void Update()
        {
            bool input = (GameManager.I == null || GameManager.I.GameplayInputEnabled) && Keyboard.current != null && !Stats.IsDead && !PlacementController.Active;
            Target = input ? FindTarget() : null;
            Prompt = Target != null ? Target.GetPrompt() : null;

            var eKey = Keyboard.current?.eKey;
            if (Target == null || eKey == null || !Target.CanInteract)
            {
                ResetHold();
                return;
            }
            if (Target.HoldTime <= 0f)
            {
                if (eKey.wasPressedThisFrame) Target.Interact(this);
                ResetHold();
                return;
            }
            if (eKey.isPressed)
            {
                if (holdTarget != Target) { holdTarget = Target; holdTimer = 0f; AudioFX.Play2D("search", 0.5f); }
                holdTimer += Time.deltaTime;
                HoldProgress = Mathf.Clamp01(holdTimer / Target.HoldTime);
                if (holdTimer >= Target.HoldTime)
                {
                    Target.Interact(this);
                    ResetHold();
                }
            }
            else ResetHold();
        }

        void ResetHold()
        {
            holdTimer = 0f;
            holdTarget = null;
            HoldProgress = 0f;
        }

        IInteractable FindTarget()
        {
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (Physics.Raycast(ray, out var hit, range, Layers.InteractMask, QueryTriggerInteraction.Collide))
            {
                var it = hit.collider.GetComponentInParent<IInteractable>();
                if (it != null) return it;
            }
            // forgiving second pass so small items are easy to grab
            if (Physics.SphereCast(ray, 0.18f, out hit, range, 1 << Layers.Interactable, QueryTriggerInteraction.Collide))
            {
                // make sure there's no wall in between
                if (!Physics.Linecast(ray.origin, hit.point, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    return hit.collider.GetComponentInParent<IInteractable>();
            }
            return null;
        }
    }
}

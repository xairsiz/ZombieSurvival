using UnityEngine;

namespace ZS
{
    /// <summary>An item lying in the world. Look at it and press E to pick it up.</summary>
    public class WorldItem : MonoBehaviour, IInteractable
    {
        public ItemStack stack;
        [HideInInspector] public LootSpawnPoint origin;

        Rigidbody body;
        float settleTimer;

        public float HoldTime => 0f;
        public bool CanInteract => stack != null && stack.def != null;

        public string GetPrompt()
        {
            if (stack == null || stack.def == null) return null;
            string extra = "";
            if (stack.IsWeapon) extra = $"  ({stack.durability * 100f:0}%{(stack.IsFirearm ? $", {stack.ammo} rnds" : "")})";
            string amount = stack.amount > 1 ? $" x{stack.amount}" : "";
            return $"[E] Pick up {stack.DisplayName}{amount}{extra}";
        }

        public void Interact(PlayerInteractor interactor)
        {
            // rework 2 (master plan SUR6): at 50 kg carried, nothing more is picked up
            if (interactor.Stats && !interactor.Stats.CanPickUp(stack))
            {
                GameManager.NotifyThrottled("Too heavy: drop something first", UIStyles.Red);
                return;
            }
            int left = interactor.Inventory.TryAdd(stack);
            int taken = stack.amount - left;
            if (taken <= 0)
            {
                GameManager.NotifyThrottled("Inventory full", UIStyles.Red);
                return;
            }
            AudioFX.Play2D("pickup", 0.6f);
            GameManager.Notify($"+ {stack.DisplayName}{(taken > 1 ? " x" + taken : "")}", UIStyles.Text);
            if (left <= 0)
            {
                if (origin) origin.OnTaken();
                Destroy(gameObject);
            }
            else stack.amount = left;
        }

        /// <summary>Screen-height fraction below which a lying item is not drawn (same as small props).</summary>
        public const float CullScreenHeight = 0.012f;

        /// <summary>Creates a world item. physics = true makes it drop and roll a little.</summary>
        public static WorldItem Spawn(ItemStack stack, Vector3 position, Quaternion rotation, bool physics = false, bool snapToGround = true)
        {
            if (stack == null || stack.def == null) return null;
            var go = new GameObject("Item_" + stack.def.id);
            go.layer = Layers.Interactable;
            var visual = ItemModelFactory.Build(stack.def, stack);
            visual.transform.SetParent(go.transform, false);
            ModelBuilder.SetLayerRecursive(visual, Layers.Interactable);

            // while the root is at the origin with no rotation, center the visual and sit it on y = 0
            var b = ModelBuilder.GetBounds(visual);
            visual.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            go.transform.SetPositionAndRotation(position, rotation);

            // Stop drawing it once it is a few pixels tall (a can at about 37 m), like the props baked in the editor.
            // Items are made at runtime, so they never got that; a thousand cans and bottles on shelves all over
            // town were being drawn to the horizon. Picking up uses the collider, so this changes nothing in play.
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                var lod = go.AddComponent<LODGroup>();
                lod.fadeMode = LODFadeMode.None;
                lod.SetLODs(new[] { new LOD(CullScreenHeight, renderers) });
                lod.RecalculateBounds();
            }

            var wi = go.AddComponent<WorldItem>();
            wi.stack = stack;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(Mathf.Max(0.2f, b.size.x), Mathf.Max(0.12f, b.size.y), Mathf.Max(0.2f, b.size.z));
            col.center = new Vector3(0, col.size.y * 0.5f, 0);

            if (physics)
            {
                wi.body = go.AddComponent<Rigidbody>();
                wi.body.mass = 1f;
                wi.body.linearDamping = 0.5f;
                wi.body.angularDamping = 2f;
                wi.body.interpolation = RigidbodyInterpolation.Interpolate;
                wi.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                wi.body.AddForce(rotation * new Vector3(Random.Range(-0.6f, 0.6f), 1.2f, 1.2f), ForceMode.VelocityChange);
            }
            else
            {
                col.isTrigger = true;
                if (snapToGround) wi.SnapToGround();
            }
            return wi;
        }

        public void SnapToGround()
        {
            var p = transform.position + Vector3.up * 0.5f;
            if (Physics.Raycast(p, Vector3.down, out var hit, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                transform.position = hit.point + Vector3.up * 0.005f;
        }

        void Update()
        {
            if (!body) return;
            // once it stopped rolling, freeze it and turn the collider into a trigger
            if (body.IsSleeping() || body.linearVelocity.sqrMagnitude < 0.0004f) settleTimer += Time.deltaTime;
            else settleTimer = 0f;
            if (settleTimer > 0.6f || transform.position.y < -50f)
            {
                if (transform.position.y < -50f) { Destroy(gameObject); return; }
                Destroy(body);
                body = null;
                GetComponent<BoxCollider>().isTrigger = true;
            }
        }
    }
}

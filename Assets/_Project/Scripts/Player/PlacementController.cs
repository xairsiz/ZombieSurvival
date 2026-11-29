using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// Putting a placeable item (workbench kit...) down: a preview follows where you look.
    /// Left click places it, right click or Esc cancels, mouse wheel rotates.
    /// </summary>
    public class PlacementController : MonoBehaviour
    {
        public static PlacementController I { get; private set; }
        public static bool Active => I && I.def;

        public float maxDistance = 4.5f;
        public bool Valid { get; private set; }
        public string ItemName => def ? def.displayName : "";

        PlaceableDefinition def;
        int slot;
        GameObject preview;
        float yaw;

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; }

        public void Begin(int inventorySlot, PlaceableDefinition placeable)
        {
            Cancel();
            if (!placeable || !placeable.placePrefab) return;
            def = placeable;
            slot = inventorySlot;
            var gm = GameManager.I;
            gm.InventoryOpen = false;
            gm.Weapons.Equip(-1);
            preview = Instantiate(def.placePrefab);
            preview.name = "Placement Preview";
            foreach (var c in preview.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var b in preview.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
            yaw = gm.player.transform.eulerAngles.y + 180f;
            GameManager.Notify($"Placing {def.displayName}: left click to place, right click to cancel, wheel to rotate", UIStyles.Yellow);
        }

        public void Cancel()
        {
            if (preview) Destroy(preview);
            preview = null;
            def = null;
        }

        void Update()
        {
            if (!def) return;
            var gm = GameManager.I;
            var cam = Camera.main;
            var mouse = Mouse.current; var kb = Keyboard.current;
            if (!gm || !cam || mouse == null || gm.Paused || gm.InventoryOpen || (gm.Stats && gm.Stats.IsDead)) { Cancel(); return; }
            if (mouse.rightButton.wasPressedThisFrame || (kb != null && kb.escapeKey.wasPressedThisFrame)) { Cancel(); return; }
            yaw += mouse.scroll.ReadValue().y * 0.12f;

            var ray = new Ray(cam.transform.position, cam.transform.forward);
            Valid = false;
            Vector3 pos;
            if (Physics.Raycast(ray, out var hit, maxDistance, Layers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                pos = hit.point;
                Valid = hit.normal.y > 0.8f;
            }
            else
            {
                // nothing in reach: hover at arm's length, snapped down to the ground
                pos = ray.GetPoint(maxDistance);
                if (Physics.Raycast(pos + Vector3.up, Vector3.down, out var down, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) { pos = down.point; Valid = down.normal.y > 0.8f; }
            }
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var half = def.footprint * 0.5f;
            if (Valid)
            {
                // room to stand it up (ignore the floor itself) and not on top of the player
                var center = pos + Vector3.up * (half.y + 0.08f);
                Valid = !Physics.CheckBox(center, half - Vector3.one * 0.03f, rot, Layers.WorldMask | (1 << Layers.Player) | (1 << Layers.Zombie), QueryTriggerInteraction.Ignore);
            }
            preview.transform.SetPositionAndRotation(pos, rot);
            preview.SetActive(true);

            if (Valid && mouse.leftButton.wasPressedThisFrame)
            {
                var s = gm.Inventory.Get(slot);
                if (s == null || s.def != def)
                {
                    slot = -1;
                    for (int i = 0; i < gm.Inventory.Capacity; i++) if (gm.Inventory.Get(i)?.def == def) { slot = i; break; }
                }
                if (slot < 0) { Cancel(); return; }
                gm.Inventory.TakeAt(slot, 1);
                var placed = Instantiate(def.placePrefab, pos, rot);
                placed.name = def.displayName;
                AudioFX.Play("place_heavy", pos, 0.9f);
                GameManager.Notify($"Placed {def.displayName}", UIStyles.Green);
                Cancel();
            }
        }
    }
}

using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Eating, drinking, taking pills and bandaging take time and show it (ART001; sixth playtest: "eating needs an
    /// eating animation, drinking a drinking one, bandages and healing items a healing one"). The weapon goes down, the
    /// gloved arms bring the item to the mouth (or wind the bandage round the left forearm), the sound plays when it
    /// gets there, and the item is used up and works when the motion ends. Dying or getting into a car stops it and
    /// keeps the item.
    /// </summary>
    [DisallowMultipleComponent]
    public class ItemUser : MonoBehaviour
    {
        public static ItemUser Local { get; private set; }

        ConsumableDefinition current;
        GameObject arms;
        float t, duration, hitAt;
        bool soundDone;

        public bool Busy => current != null;
        public float Progress => Busy ? Mathf.Clamp01(t / Mathf.Max(0.01f, duration)) : 0f;
        public ConsumableDefinition Current => current;
        /// <summary>The arms in front of the camera while using, for tests.</summary>
        public UseArms Arms => arms ? arms.GetComponent<UseArms>() : null;
        /// <summary>Uses finished (tests).</summary>
        public int Completed { get; private set; }

        void Awake() => Local = this;
        void OnDestroy() { if (Local == this) Local = null; }

        /// <summary>Starts using one of this item; false if it can't be shown (busy, no arms), and the caller uses it at once.</summary>
        public bool Begin(ConsumableDefinition c)
        {
            var gm = GameManager.I;
            if (Busy || !c || !c.useViewModel || !gm || !gm.Weapons || !gm.Player || !gm.Player.cam) return false;
            current = c;
            t = 0f;
            soundDone = false;
            duration = c.UseTime;
            gm.Weapons.SetViewVisible(false);
            // the rig's camera bone is its origin: on the eye, facing the view
            arms = Instantiate(c.useViewModel, gm.Player.cam.transform);
            arms.transform.localPosition = Vector3.zero;
            arms.transform.localRotation = Quaternion.identity;
            ModelBuilder.SetShadows(arms, false);
            var ua = arms.GetComponent<UseArms>();
            var item = ItemModelFactory.Build(c);
            foreach (var col in item.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var wi in item.GetComponentsInChildren<WorldItem>(true)) Destroy(wi);
            ModelBuilder.SetShadows(item, false);
            ModelBuilder.SetLayerRecursive(item, arms.layer);
            if (ua) ua.Hold(item);
            hitAt = ua ? ua.Play(c.useSound, duration) : duration * 0.4f;
            return true;
        }

        void Update()
        {
            if (!Busy) return;
            var gm = GameManager.I;
            // stop without using it up: dead, or in a car
            if (!gm || !gm.Stats || gm.Stats.IsDead || (gm.Player && gm.Player.Driving)) { End(false); return; }
            t += Time.deltaTime;
            if (!soundDone && t >= hitAt)
            {
                soundDone = true;
                var s = current.useSound;
                AudioFX.Play2D(s == UseSound.Drink ? "drink" : s == UseSound.Bandage ? "bandage" : s == UseSound.Pills ? "pickup" : "eat", 0.7f);
            }
            if (t >= duration) End(true);
        }

        void End(bool used)
        {
            var c = current;
            current = null;
            if (arms) Destroy(arms);
            arms = null;
            var gm = GameManager.I;
            if (gm && gm.Weapons && !(gm.Player && gm.Player.Driving)) gm.Weapons.SetViewVisible(true);
            if (!used || !gm || !c) return;
            if (gm.Inventory.Remove(c, 1) <= 0) return;           // dropped or traded away meanwhile
            gm.Stats.Consume(c);
            Completed++;
            GameManager.Notify($"Used {c.displayName}", UIStyles.Green);
        }
    }
}

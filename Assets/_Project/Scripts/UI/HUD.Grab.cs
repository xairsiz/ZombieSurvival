using UnityEngine;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// Rework 2 integration: the prompt while a zombie holds the player (Zombie.Grab.cs). Without it a first-time player
    /// does not know that Space shoves the holder off before the bite. A red-ticked plate under the crosshair with the
    /// key cap and a bar for the escape window that is left.
    /// </summary>
    public partial class HUD
    {
        void DrawGrabPrompt()
        {
            if (!PlayerGrab.Grabbed) return;
            float left = Mathf.Clamp01(PlayerGrab.EscapeLeft);
            bool ready = Time.time - PlayerGrab.LastShove >= PlayerGrab.ShoveCooldown;
            const string label = "SHOVE IT OFF";
            float tw = UIStyles.TrackedWidth(label, UIStyles.M, Wt.Bold, 1.6f);
            float keyW = 74f, w = keyW + 12 + tw, x = (W - w) * 0.5f, y = H * 0.5f + 112f;
            var plate = new Rect(x - 14, y - 8, w + 28, 48);
            UIStyles.Rect(new Rect(plate.x + 2, plate.y + 3, plate.width, plate.height), new Color(0, 0, 0, 0.3f));
            UIStyles.Rect(plate, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.8f));
            UIStyles.Outline(plate, new Color(1, 1, 1, 0.1f));
            // the tick pulses while the bite is close
            float pulse = left < 0.35f ? 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 9f)) : 1f;
            UIStyles.Rect(new Rect(plate.x, plate.y, 3, plate.height), new Color(UIStyles.Red.r, UIStyles.Red.g, UIStyles.Red.b, pulse));
            UIStyles.KeyCap(new Rect(x, y, keyW, 28), "SPACE");
            UIStyles.Tracked(new Rect(x + keyW + 12, y, tw + 10, 28), label, UIStyles.M, Wt.Bold, ready ? UIStyles.Text : UIStyles.Faint, 1.6f);
            // the escape window that is left before the bite
            UIStyles.Rect(new Rect(plate.x, plate.yMax - 4, plate.width, 4), new Color(1, 1, 1, 0.08f));
            UIStyles.Rect(new Rect(plate.x, plate.yMax - 4, plate.width * left, 4), UIStyles.Red);
        }
    }
}

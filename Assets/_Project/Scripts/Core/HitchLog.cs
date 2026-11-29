using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Writes every frame longer than <see cref="Threshold"/> to hitches.txt in the game's data folder
    /// (%USERPROFILE%\\AppData\\LocalLow\\Basla\\Dead Valley), with where the player was and what happened in that frame:
    /// zombies spawned, kills, dismemberment, garbage collection, cars. Systems add notes with <see cref="Note"/>.
    /// Added after the third playtest's "my game froze a few times and came back".
    /// </summary>
    public class HitchLog : MonoBehaviour
    {
        public const float Threshold = 0.15f;
        static readonly List<string> notes = new List<string>(16);
        static HitchLog instance;
        string path;
        int lastGc, lastZombies, written;
        float startedAt;

        /// <summary>Something that happened this frame, in case the frame turns out to be long.</summary>
        public static void Note(string what)
        {
            if (instance && notes.Count < 24) notes.Add(what);
        }

        void Awake()
        {
            instance = this;
            startedAt = Time.realtimeSinceStartup;
            path = Path.Combine(Application.persistentDataPath, "hitches.txt");
            try
            {
                File.AppendAllText(path, $"\n=== {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}  {Application.version}  {SystemInfo.graphicsDeviceName}  {Screen.width}x{Screen.height}  view {GameSettings.ViewNames[Mathf.Clamp(GameSettings.ViewDistance, 0, 2)]}, fov {GameSettings.Fov:0}\n");
            }
            catch { path = null; }
            lastGc = System.GC.CollectionCount(0);
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            int gc = System.GC.CollectionCount(0), zombies = Zombie.All.Count;
            var gm = GameManager.I;
            bool counting = path != null && written < 500 && Application.isFocused && Time.realtimeSinceStartup - startedAt > 8f && gm && !gm.InMenu;
            if (counting && dt > Threshold)
            {
                var sb = new StringBuilder();
                Vector3 p = gm.Player ? gm.Player.transform.position : Vector3.zero;
                var dn = DayNightCycle.I;
                sb.Append($"{System.DateTime.Now:HH:mm:ss}  {dt * 1000f:0} ms  at {gm.CurrentRegion ?? "?"} ({p.x:0},{p.y:0},{p.z:0})");
                if (dn) sb.Append($"  day {dn.Day} {Mathf.FloorToInt(dn.Hour):00}:{Mathf.FloorToInt(dn.Hour % 1f * 60f):00}");
                sb.Append($"  zombies {zombies} ({(zombies - lastZombies >= 0 ? "+" : "")}{zombies - lastZombies})  ragdolls {ZombieRagdoll.ActiveCount}");
                sb.Append($"  gc {(gc > lastGc ? "YES" : "no")}  mem {System.GC.GetTotalMemory(false) / (1024 * 1024)} MB");
                if (Vehicle.Driven) sb.Append("  driving");
                if (notes.Count > 0) sb.Append("  | ").Append(string.Join(", ", notes));
                sb.Append('\n');
                try { File.AppendAllText(path, sb.ToString()); written++; } catch { }
            }
            notes.Clear();
            lastGc = gc;
            lastZombies = zombies;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Something zombies bang on until it gives way (rework 2; research "Project Zomboid zombie AI, senses and hordes"
    /// §4 and "Zombie roster and behaviours" ZR5-ZR6): a door, a window, planks, metal bars, a shutter or a fence. Put it
    /// on the blocking object (with its collider); it carves the navmesh while it stands, so a zombie whose way to you
    /// runs through it walks up and thumps it. Each thump is a 25 m noise that brings more of them. When its health is
    /// gone it breaks: the obstacle stops carving, the collider goes, a door swings in on its hinge, glass and planks
    /// vanish, and a child named "Broken" (if any) is shown.
    ///
    /// Health (ZR5): an interior door 120, a wooden back door 300, a uPVC front door 450, a shop shutter 1,200, a sash
    /// window 30; each plank nailed over it 150 and the thing behind takes nothing until the planks are gone (PZ).
    /// A thump does 4 for a walker, 3 for a runner, 30 for a brute, 120 for a giant, every 1.4-2.0 s: one walker opens a
    /// front door in about 3 minutes, six in about half a minute, a brute in about 26 s. Panel and chain-link fences
    /// only give to a crowd of 8 pressing on them (or a brute); at most six zombies beat on one door at a time.
    ///
    /// For the world and buildings streams: <see cref="Make"/> sets one up on a door leaf or window pane in one call;
    /// planks are children named "Plank..." that disappear one by one.
    /// </summary>
    [DisallowMultipleComponent]
    public class Thumpable : MonoBehaviour
    {
        public enum Kind { InteriorDoor, WoodDoor, FrontDoor, Shutter, Window, Barricade, MetalBars, MetalSheet, Fence }

        public static readonly List<Thumpable> All = new List<Thumpable>();
        public const float ThumpNoise = 25f;
        public const float PlankHealth = 150f;
        [Tooltip("The Carpentry level of whoever nailed the planks: each plank takes 150 + 20 per level (RC21)")] public int carpentry;
        /// <summary>One plank's health: 150 + 20 × the builder's Carpentry (RC21).</summary>
        public float PlankHp => PlankHealth + 20f * Mathf.Max(0, carpentry);

        public Kind kind = Kind.FrontDoor;
        public float maxHealth = 450f;
        public float health = 450f;
        [Tooltip("Planks nailed over it (0-4); each takes 150 before the next, and the thing behind takes nothing until all are gone")]
        [Range(0, 4)] public int planks;
        [Tooltip("Zombies see through it (windows, bars, fences; anything with two planks or fewer over glass)")] public bool seeThrough;
        [Tooltip("Thumps only count with this many at it (panel and chain-link fences: 8); brutes and giants count alone")] public int thumpersNeeded = 1;

        public bool Broken { get; private set; }
        public int Thumpers => thumpers.Count;
        public int MaxThumpers => kind == Kind.Fence ? 12 : 6;
        public int ThumpsTaken { get; private set; }
        public int PlanksLeft => planksLeft;
        public float BrokenAt { get; private set; } = -1f;
        public event System.Action<Thumpable> OnBroken;

        readonly HashSet<Zombie> thumpers = new HashSet<Zombie>();
        Collider[] cols;
        NavMeshObstacle obstacle;
        Bounds bounds;
        int planksLeft = -1;
        float plankHealth = PlankHealth;

        /// <summary>Sets up a thumpable on a blocking object (a collider is required). Health from the kind.</summary>
        public static Thumpable Make(GameObject go, Kind kind, int planks = 0)
        {
            var t = go.GetComponent<Thumpable>();
            if (!t) t = go.AddComponent<Thumpable>();
            t.kind = kind;
            t.planks = Mathf.Clamp(kind == Kind.Barricade ? Mathf.Max(1, planks) : planks, 0, 4);
            t.maxHealth = t.health = DefaultHealth(kind);
            t.seeThrough = kind == Kind.Window || kind == Kind.MetalBars || kind == Kind.Fence || kind == Kind.Barricade;
            t.thumpersNeeded = kind == Kind.Fence ? 8 : 1;
            t.planksLeft = t.planks;
            t.plankHealth = t.PlankHp;
            t.UpdateSight();
            t.Setup();
            return t;
        }

        public static float DefaultHealth(Kind kind)
        {
            switch (kind)
            {
                case Kind.InteriorDoor: return 120f;
                case Kind.WoodDoor: return 300f;
                case Kind.FrontDoor: return 450f;
                case Kind.Shutter: return 1200f;
                case Kind.Window: return 30f;
                case Kind.Barricade: return 0f;            // only its planks
                case Kind.MetalBars: return 450f;          // 3 planks' worth (Project Zomboid's 1,000 / 3,000 / 5,000)
                case Kind.MetalSheet: return 800f;         // the master plan's value (ZOM5)
                default: return 90f;                       // a panel or chain-link fence (a brute: 3 thumps)
            }
        }

        void Awake() => Setup();
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        bool set;
        void Setup()
        {
            if (set) return;
            set = true;
            if (planksLeft < 0) { planksLeft = planks; plankHealth = PlankHp; UpdateSight(); }
            cols = GetComponentsInChildren<Collider>();
            obstacle = GetComponent<NavMeshObstacle>();
            if (!obstacle && !Broken)
            {
                // carve the walkable mesh so a path through it is cut (the zombie walks up to it and thumps)
                var c = GetComponent<Collider>();
                if (c)
                {
                    obstacle = gameObject.AddComponent<NavMeshObstacle>();
                    obstacle.shape = NavMeshObstacleShape.Box;
                    var b = c.bounds;
                    obstacle.center = transform.InverseTransformPoint(b.center);
                    Vector3 s = transform.InverseTransformVector(b.size);
                    obstacle.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) + Vector3.one * 0.05f;
                    obstacle.carving = true;
                    obstacle.carveOnlyStationary = false;
                }
            }
            RefreshBounds();
        }

        void RefreshBounds()
        {
            bounds = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            if (cols != null)
                foreach (var c in cols)
                    if (c && c.enabled && !c.isTrigger) { if (!any) { bounds = c.bounds; any = true; } else bounds.Encapsulate(c.bounds); }
            if (!any)
            {
                var r = GetComponentInChildren<Renderer>();
                if (r) bounds = r.bounds;
            }
        }

        public Bounds WorldBounds { get { if (!Broken) RefreshBounds(); return bounds; } }

        /// <summary>Is this between a zombie and where it wants to go (the segment crosses it, a little widened)?</summary>
        public bool Blocks(Vector3 from, Vector3 to, float pad = 0.35f)
        {
            if (Broken) return false;
            var b = WorldBounds;
            b.Expand(new Vector3(pad * 2f, 0.6f, pad * 2f));
            Vector3 a = from + Vector3.up * 0.9f, z = to + Vector3.up * 0.9f;
            Vector3 d = z - a;
            float len = d.magnitude;
            if (len < 0.01f) return b.Contains(a);
            return b.IntersectRay(new Ray(a, d / len), out float dist) && dist <= len;
        }

        /// <summary>Where a zombie stands to thump it, on the side facing <paramref name="from"/> (up to six along the face).</summary>
        public Vector3 StandPoint(Vector3 from, int index = 0)
        {
            var b = WorldBounds;
            Vector3 c = b.center;
            // the thin axis is the one it is thumped through
            Vector3 n = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, n);
            float half = (b.size.x < b.size.z ? b.size.x : b.size.z) * 0.5f;
            float width = b.size.x < b.size.z ? b.size.z : b.size.x;
            if (Vector3.Dot(from - c, n) < 0f) n = -n;
            // middle first, then alternating sides, a second rank behind
            int rank = index / 3, slot = index % 3;
            float along = slot == 0 ? 0f : (slot == 1 ? 1f : -1f) * Mathf.Min(0.55f, width * 0.35f);
            Vector3 p = c + n * (half + 0.55f + rank * 0.6f) + side * along;
            p.y = from.y;
            if (NavMesh.SamplePosition(p, out var h, 1.2f, NavMesh.AllAreas)) p = h.position;
            return p;
        }

        public Vector3 FacePoint(Vector3 from)
        {
            var b = WorldBounds;
            Vector3 p = b.ClosestPoint(from);
            p.y = from.y + 1.2f;
            return p;
        }

        public bool Join(Zombie z) { if (Broken || (thumpers.Count >= MaxThumpers && !thumpers.Contains(z))) return false; thumpers.Add(z); return true; }
        public void Leave(Zombie z) => thumpers.Remove(z);
        public int IndexOf(Zombie z) { int i = 0; foreach (var t in thumpers) { if (t == z) return i; i++; } return thumpers.Count; }

        /// <summary>A thump of <paramref name="damage"/>. Returns true if it broke this time.</summary>
        public bool Thump(Zombie by, float damage, Vector3 at)
        {
            if (Broken) return false;
            ThumpsTaken++;
            thumpers.RemoveWhere(z => !z || z.IsDead);
            bool strong = by && (by.variant == ZombieVariant.Brute || by.variant == ZombieVariant.Giant);
            bool counts = strong || thumpers.Count >= thumpersNeeded;
            ZombieSounds.Play(ThumpSound, FallbackThump, at, 0.85f, Random.Range(0.85f, 1.05f), ThumpNoise);
            // every thump is a noise that brings more zombies (what the player hears is what the zombies hear: 25 m)
            NoiseSystem.Emit(at, ThumpNoise, NoiseKind.Thump, ThumpNoise, true);
            if (!counts) return false;
            if (planksLeft > 0)
            {
                // the planks go first, one at a time; the door or window behind takes nothing yet
                plankHealth -= damage;
                if (plankHealth <= 0f)
                {
                    planksLeft--;
                    plankHealth = PlankHp;
                    DropPlank();
                    UpdateSight();
                }
                if (planksLeft > 0 || health > 0f) return false;
            }
            else health -= damage;
            if (health <= 0f) { Break(at - transform.position); return true; }
            return false;
        }

        string ThumpSound => kind switch
        {
            Kind.Window => "zombie_thump_window",
            Kind.Barricade => "zombie_thump_barricade",
            Kind.Shutter or Kind.MetalBars or Kind.MetalSheet => "zombie_thump_metal",
            Kind.Fence => "zombie_thump_fence",
            _ => planksLeft > 0 ? "zombie_thump_barricade" : "zombie_thump_door",
        };
        string FallbackThump => kind == Kind.Window ? "impact_glass" : kind == Kind.Shutter || kind == Kind.MetalBars || kind == Kind.MetalSheet ? "melee_metal" : "door";

        void UpdateSight()
        {
            // up to two planks over a window still let them see through; three or four block it (Project Zomboid)
            if (kind == Kind.Window || kind == Kind.Barricade) seeThrough = planksLeft <= 2;
        }

        void DropPlank()
        {
            int n = 0;
            foreach (Transform child in transform)
            {
                if (!child.name.StartsWith("Plank")) continue;
                n++;
                if (child.gameObject.activeSelf && n > planksLeft)
                {
                    child.gameObject.SetActive(false);
                    break;
                }
            }
            ZombieSounds.Play("zombie_break_plank", "melee_wood", WorldBounds.center, 1f, 0.8f, 50f);
        }

        /// <summary>Gives way: no collider, no carving, the broken look if there is one.</summary>
        public void Break(Vector3 push)
        {
            if (Broken) return;
            Vector3 at = WorldBounds.center;
            Broken = true;
            health = 0f;
            planksLeft = 0;
            BrokenAt = Time.time;
            if (obstacle) obstacle.enabled = false;
            if (cols != null) foreach (var c in cols) if (c) c.enabled = false;
            var broken = transform.Find("Broken");
            if (broken) broken.gameObject.SetActive(true);
            switch (kind)
            {
                case Kind.Window:
                    foreach (var r in GetComponentsInChildren<Renderer>()) if (!broken || !r.transform.IsChildOf(broken)) r.enabled = false;
                    ZombieSounds.Play("zombie_break_window", "glass_break", at, 1f, 1f, 60f);
                    break;
                case Kind.InteriorDoor:
                case Kind.WoodDoor:
                case Kind.FrontDoor:
                    // the leaf is smashed in on its hinge (the leaf's end), away from the zombies
                    foreach (Transform child in transform) if (child.name.StartsWith("Plank")) child.gameObject.SetActive(false);
                    SwingOpen(push);
                    ZombieSounds.Play("zombie_break_door", "door", at, 1f, 0.7f, 70f);
                    break;
                default:
                    foreach (var r in GetComponentsInChildren<Renderer>()) if (!broken || !r.transform.IsChildOf(broken)) r.enabled = false;
                    ZombieSounds.Play("zombie_break_barricade", kind == Kind.Shutter || kind == Kind.MetalBars || kind == Kind.MetalSheet ? "melee_metal" : "melee_wood", at, 1f, 0.75f, 60f);
                    break;
            }
            NoiseSystem.Emit(at, 30f, NoiseKind.Impact, 30f, true);
            thumpers.Clear();
            OnBroken?.Invoke(this);
        }

        void SwingOpen(Vector3 push)
        {
            var b = bounds;
            Vector3 n = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
            Vector3 along = Vector3.Cross(Vector3.up, n);
            float width = Mathf.Max(b.size.x, b.size.z);
            Vector3 hinge = b.center - along * width * 0.5f;
            // the free edge moves the way the zombies pushed (inwards)
            Vector3 inward = -push; inward.y = 0f;
            float sign = Vector3.Dot(Vector3.Cross(along, inward), Vector3.up) >= 0f ? -1f : 1f;
            transform.RotateAround(new Vector3(hinge.x, b.min.y, hinge.z), Vector3.up, 95f * sign);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Broken ? Color.gray : new Color(1f, 0.5f, 0.1f);
            var b = WorldBounds;
            Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}

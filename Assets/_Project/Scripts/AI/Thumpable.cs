using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Something zombies bang on until it gives way (rework 2; research "zombie AI, senses and hordes"
    /// §4 and "Zombie roster and behaviours" ZR5-ZR6): a door, a window, planks, metal bars, a shutter or a fence. Put it
    /// on the blocking object (with its collider); it carves the navmesh while it stands, so a zombie whose way to you
    /// runs through it walks up and thumps it. Each thump is a 25 m noise that brings more of them. When its health is
    /// gone it breaks: the obstacle stops carving, the collider goes, a door swings in on its hinge, glass and planks
    /// vanish, and a child named "Broken" (if any) is shown.
    ///
    /// Health (ZR5): an interior door 120, a wooden back door 300, a uPVC front door 450, a shop shutter 1,200, a sash
    /// window 30; each plank nailed over it 150 and the thing behind takes nothing until the planks are gone.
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
                case Kind.MetalBars: return 450f;          // 3 planks' worth (research tiers 1,000 / 3,000 / 5,000)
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
            MeasureLocal();
            obstacle = GetComponent<NavMeshObstacle>();
            if (!obstacle && !Broken && haveLocal)
            {
                // carve the walkable mesh so a path through it is cut (the zombie walks up to it and thumps). The box is
                // the object's own (a world-aligned box taken into a turned door's space shrank the carve to a sliver
                // at 45 degrees and left the doorway open); 5 cm wider all round and 30 cm deeper, so a step or a kerb
                // at the threshold is cut too
                obstacle = gameObject.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                Vector3 ls = transform.lossyScale;
                float mx = 0.05f / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), my = 0.05f / Mathf.Max(1e-4f, Mathf.Abs(ls.y)), mz = 0.05f / Mathf.Max(1e-4f, Mathf.Abs(ls.z));
                float down = 0.3f / Mathf.Max(1e-4f, Mathf.Abs(ls.y));
                obstacle.center = localBox.center - new Vector3(0f, down * 0.5f, 0f);
                obstacle.size = localBox.size + new Vector3(mx, my + down, mz);
                obstacle.carving = true;
                obstacle.carveOnlyStationary = false;
            }
            RefreshBounds();
        }

        // ------------------------------------------------------------------ its own box
        Bounds localBox;
        bool haveLocal;
        static readonly Vector3[] corner = new Vector3[8];

        /// <summary>The blocking colliders (or, without any, the renderer) as one box in this object's own space.</summary>
        void MeasureLocal()
        {
            haveLocal = false;
            if (cols != null)
                foreach (var c in cols)
                    if (c && !c.isTrigger) Add(c.transform, OwnBox(c));
            if (!haveLocal)
            {
                var r = GetComponentInChildren<Renderer>();
                if (r) Add(r.transform, r.localBounds);
            }
        }

        void Add(Transform from, Bounds b)
        {
            Corners(b);
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = transform.InverseTransformPoint(from.TransformPoint(corner[i]));
                if (!haveLocal) { localBox = new Bounds(p, Vector3.zero); haveLocal = true; }
                else localBox.Encapsulate(p);
            }
        }

        static void Corners(Bounds b)
        {
            Vector3 c = b.center, e = b.extents;
            for (int i = 0; i < 8; i++)
                corner[i] = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
        }

        /// <summary>A collider's shape as a box in its own transform's space.</summary>
        static Bounds OwnBox(Collider c)
        {
            switch (c)
            {
                case BoxCollider b: return new Bounds(b.center, b.size);
                case SphereCollider s: return new Bounds(s.center, Vector3.one * (s.radius * 2f));
                case CapsuleCollider k:
                {
                    var size = Vector3.one * (k.radius * 2f);
                    size[k.direction] = Mathf.Max(k.height, k.radius * 2f);
                    return new Bounds(k.center, size);
                }
                case MeshCollider m when m.sharedMesh: return m.sharedMesh.bounds;
            }
            // anything else: its world box, taken into its own space corner by corner
            var w = c.bounds;
            var t = c.transform;
            Corners(w);
            var r = new Bounds(t.InverseTransformPoint(corner[0]), Vector3.zero);
            for (int i = 1; i < 8; i++) r.Encapsulate(t.InverseTransformPoint(corner[i]));
            return r;
        }

        /// <summary>
        /// Its face on the ground, in its own frame: the centre, the normal it is thumped through (its thin axis), the
        /// axis along the face, half its thickness and its width, in metres.
        /// </summary>
        void Face(out Vector3 centre, out Vector3 normal, out Vector3 along, out float half, out float width)
        {
            if (!haveLocal) MeasureLocal();
            if (!haveLocal)
            {
                // nothing to measure: the world box (an object with neither collider nor renderer)
                var b = WorldBounds;
                centre = b.center;
                normal = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
                half = Mathf.Min(b.size.x, b.size.z) * 0.5f;
                width = Mathf.Max(b.size.x, b.size.z);
                along = Vector3.Cross(Vector3.up, normal);
                return;
            }
            Vector3 ls = transform.lossyScale;
            float sx = Mathf.Abs(localBox.size.x * ls.x), sz = Mathf.Abs(localBox.size.z * ls.z);
            centre = transform.TransformPoint(localBox.center);
            Vector3 ax = transform.right, az = transform.forward;
            ax.y = 0f; az.y = 0f;
            if (ax.sqrMagnitude < 1e-4f) ax = Vector3.right;
            if (az.sqrMagnitude < 1e-4f) az = Vector3.forward;
            bool thinX = sx < sz;
            normal = (thinX ? ax : az).normalized;
            along = Vector3.Cross(Vector3.up, normal);
            half = (thinX ? sx : sz) * 0.5f;
            width = thinX ? sz : sx;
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
            Vector3 a = from + Vector3.up * 0.9f, z = to + Vector3.up * 0.9f;
            if (!haveLocal) MeasureLocal();
            if (!haveLocal)
            {
                var wb = WorldBounds;
                wb.Expand(new Vector3(pad * 2f, 0.6f, pad * 2f));
                Vector3 wd = z - a;
                float wl = wd.magnitude;
                if (wl < 0.01f) return wb.Contains(a);
                return wb.IntersectRay(new Ray(a, wd / wl), out float wdist) && wdist <= wl;
            }
            // in its own space, so a turned door is tested as the door and not as the square box round it
            Vector3 ls = transform.lossyScale;
            var b = localBox;
            b.Expand(new Vector3(pad * 2f / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), 0.6f / Mathf.Max(1e-4f, Mathf.Abs(ls.y)), pad * 2f / Mathf.Max(1e-4f, Mathf.Abs(ls.z))));
            Vector3 la = transform.InverseTransformPoint(a), lz = transform.InverseTransformPoint(z);
            Vector3 d = lz - la;
            float len = d.magnitude;
            if (len < 1e-4f) return b.Contains(la);
            return b.IntersectRay(new Ray(la, d / len), out float dist) && dist <= len;
        }

        /// <summary>Where a zombie stands to thump it, on the side facing <paramref name="from"/> (up to six along the face).</summary>
        public Vector3 StandPoint(Vector3 from, int index = 0)
        {
            // the thin axis is the one it is thumped through (its own, not the world's: doors stand at any angle)
            Face(out Vector3 c, out Vector3 n, out Vector3 side, out float half, out float width);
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
            // up to two planks over a window still let them see through; three or four block it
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
            Face(out Vector3 centre, out _, out Vector3 along, out _, out float width);
            Vector3 hinge = centre - along * width * 0.5f;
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

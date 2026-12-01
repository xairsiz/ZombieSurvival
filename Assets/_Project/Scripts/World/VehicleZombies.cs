using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// Zombies round a car with someone in it (VEH007; eighth playtest: "zombies collide into the car when they hit it
    /// and when they're close. I want them to behave believably while I'm in a vehicle").
    ///
    /// Why they were inside the car: the driver sits at the car's centre and every chaser's destination was the driver.
    /// The car's NavMeshObstacle was switched off on getting in and the car is not part of the navmesh, so the ground
    /// under it was walkable; the crowd ring (HordeCrowd) put its eight places 1.2 m round the driver, all inside the
    /// body; agents never collide with physics colliders, so nothing stopped them; and the attack clip's arms reach
    /// 0.6 m past the body, through the doors. This component replaces all of that while the car is occupied:
    ///   - a hull measured from the drawn body and wheels (a grid of half-widths per slice and height, car-local),
    ///   - attack places at the doors' glass, the bonnet and the boot, one zombie each, chosen nearest first with a pull
    ///     toward the driver's side and toward panels that are already cracked (they beat on the part of the car
    ///     where they see you); the rest wait on a ring 1.3 m out,
    ///   - one-way hard separation every frame after the agents and the Animator have moved: the agent is moved out of
    ///     the hull, and if any bone of the posed body is inside, the whole body is moved out along the panel's normal
    ///     (the hands stop on the glass). The car is never moved by zombies,
    ///   - panels with damage states: side glass Intact, Cracked (60 HP), Shattered (0); bonnet and boot wear the car,
    ///   - the exposure rule: only an open (shattered) window by the driver lets a zombie reach in; then it can grab,
    ///     and a failed struggle with two of them on that side (or a brute) with the car stopped drags the driver out,
    ///   - every blow rocks the body on its springs, kicks the camera a little and makes noise that draws more.
    /// The zombie side keeps its brain. Before the zombies stream's merge it asks <see cref="ChasePoint"/> where to go,
    /// <see cref="InReach"/> whether it may swing and <see cref="Strike"/> what its blow did (three small hooks in
    /// Zombie.cs); after it, its ThumpVehicle state goes through <see cref="VehicleCarSiege"/> (ICarSiege: ClaimFor,
    /// ReleaseFor, Blow) and those hooks are gone. The push-out needs no hook either way.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]       // after the zombies' own late work (flinches, get-up turns): the pose that is drawn
    public class VehicleZombies : MonoBehaviour
    {
        public enum Panel { WindowFL, WindowFR, WindowRL, WindowRR, Bonnet, Boot }
        public enum Glass { Intact, Cracked, Shattered }

        /// <summary>The car someone sits in, if any.</summary>
        public static VehicleZombies Active => Vehicle.Driven ? Vehicle.Driven.Zombies : null;

        [Header("Hull: car-local grid measured from the drawn body and wheels (CarImporter bakes it)")]
        public float hullZ0;
        public float hullDz = 0.1f, hullDy = 0.05f;
        public int hullNz, hullNy;
        [Tooltip("Per (z, y) cell, z-major: |x| of the outer surface on the left and right; 0 = no body there")]
        public float[] hullL = new float[0], hullR = new float[0];
        [Tooltip("Per cell: bit 0 the right side's outer surface is window glass, bit 1 the left's")]
        public byte[] hullGlass = new byte[0];

        [Header("Tuning")]
        [Tooltip("Zombie root to the side glass while it beats on a window (the attack clips reach about this far)")]
        public float glassStandoff = 0.6f;
        [Tooltip("Root to the bonnet's or boot's end while beating on it")]
        public float endStandoff = 0.42f;
        [Tooltip("How much closer a zombie stands at a shattered window: its arms come in through the frame")]
        public float reachIn = 0.32f;
        [Tooltip("Zombies within this range of the car (m) are given places round it")]
        public float claimRange = 24f;
        /// <summary>A lost struggle at a stopped car can drag the driver out. Off (master plan X43 and the lead's
        /// decision 5: off until the owner has played it); the code and its test are in place.</summary>
        public static bool PullOutsEnabled = false;

        public struct Slot
        {
            public Vector3 local;       // the zombie's root, on the ground, car space
            public Vector3 normal;      // outward, horizontal, car space
            public Vector3 glass;       // the point it beats on, car space
            public Panel panel;
            public int side;            // +1 right, -1 left, 0 front or back
            public bool open;           // on the navmesh at the last check
        }

        public Slot[] Slots => slots;
        /// <summary>Blows that landed on the car, reach-ins that hurt the driver, bites in a failed struggle, grabs,
        /// pull-outs and shoves (for tests and the HUD).</summary>
        public int Strikes { get; private set; }
        public int ReachHits { get; private set; }
        public int Bites { get; private set; }
        public int Grabs { get; private set; }
        public int PullOuts { get; private set; }
        public int Shoves { get; private set; }
        public float ReachDamage { get; private set; }
        /// <summary>Zombies standing at an attack place now, and waiting on the ring.</summary>
        public int AtSlots { get; private set; }
        public int Queued { get; private set; }
        /// <summary>Largest correction (m) the separation made this frame: agents and bodies.</summary>
        public float LastRootPush { get; private set; }
        public float LastBodyPush { get; private set; }
        /// <summary>Share of drive lost to zombies pressing on the front (0..1), read by the drivetrain.</summary>
        public float CrowdDrag { get; private set; }
        public bool Grabbed => grabber;
        public Zombie Grabber => grabber;
        /// <summary>Raised on every blow: where, how hard (0..1), which panel, the glass state after it. For VehicleAudio.</summary>
        public static event System.Action<VehicleZombies, Vector3, float, Panel, Glass> PanelHit;

        /// <summary>Tests: free the next grab (as mashing F does); force a grab on the next reach-in.</summary>
        [System.NonSerialized] public bool devShove;
        [System.NonSerialized] public bool devForceGrab;

        Vehicle vehicle;
        Slot[] slots = new Slot[0];
        Vector3[] queue = new Vector3[0];
        readonly float[] hp = { 100f, 100f, 100f, 100f, 100f, 100f };
        readonly Glass[] glass = new Glass[4];
        readonly GameObject[] decal = new GameObject[4];
        readonly Dictionary<Zombie, int> assign = new Dictionary<Zombie, int>();
        readonly Dictionary<Zombie, Body> bodies = new Dictionary<Zombie, Body>();
        readonly List<Zombie> scratch = new List<Zombie>(64);
        Zombie[] owner = new Zombie[0];
        float nextAssign, grabUntil, nextGrabAt, nextReachHurt;
        int shovePresses;
        Zombie grabber;
        bool hullReady;
        float zMin, zMax;               // the hull's ends, car space
        ParticleSystem shards;
        const int QueueMark = -2, None = -1;

        /// <summary>A zombie's body as the separation sees it.</summary>
        class Body
        {
            public Transform model;     // the Animator's object (moved, the agent's root is not)
            public Transform[] bones;
            // the hit boxes' end spheres (capsule and sphere colliders under the model): transform, local centre, radius
            public Transform[] sphT = new Transform[0];
            public Vector3[] sphC = new Vector3[0];
            public float[] sphR = new float[0];
            public Vector3 offsetLocal;  // what was added to the model's local position last frame
            public Vector3 shownL;       // the body's shift out of the car, car space
            public float stopping = -1f;
            public float radius = 0.3f;
        }

        void Awake() => vehicle = GetComponent<Vehicle>();

        // ------------------------------------------------------------------ hull
        static readonly Dictionary<Mesh, float[][]> measured = new Dictionary<Mesh, float[][]>();
        static readonly Dictionary<Mesh, byte[]> measuredGlass = new Dictionary<Mesh, byte[]>();

        /// <summary>Is this ray hit on the body's window glass? (A transparent material, not a lamp lens: lamps sit
        /// at the ends, below the window line.)</summary>
        static bool GlassHit(MeshCollider mc, MeshRenderer mr, in RaycastHit h)
        {
            if (!mr || h.triangleIndex < 0) return false;
            var mesh = mc.sharedMesh;
            int index = h.triangleIndex * 3;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var d = mesh.GetSubMesh(s);
                if (index < d.indexStart || index >= d.indexStart + d.indexCount) continue;
                var mats = mr.sharedMaterials;
                var m = s < mats.Length ? mats[s] : null;
                if (!m) return false;
                bool transparent = m.GetTag("RenderType", false) == "Transparent" || m.renderQueue >= 2900;
                return transparent && !System.Text.RegularExpressions.Regex.IsMatch(m.name, "light|lamp|head|tail|indicat|signal|turn", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            return false;
        }

        /// <summary>
        /// Measures the hull from the drawn near body and the near wheels: rays from both sides at every 0.1 m along the
        /// car and every 0.05 m up, against temporary mesh colliders (in the editor and at build time; the meshes are
        /// not readable in a player, where the baked grid or the fallback box is used). Glass is part of the body mesh,
        /// so the windows count as hull. Cached per body mesh.
        /// </summary>
        public bool MeasureHull()
        {
            if (!vehicle) vehicle = GetComponent<Vehicle>();
            MeshFilter bodyMf = null;
            var parts = new List<MeshFilter>();
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                if (mf.name == "Body_LOD0") { bodyMf = mf; parts.Add(mf); }
                else if (mf.name.StartsWith("Wheel_") && mf.name.EndsWith("_LOD0") && mf.gameObject.activeInHierarchy) parts.Add(mf);
            }
            if (!bodyMf) return false;
            // the extent along the car and up: the body's bounds in car space
            Bounds lb = new Bounds(Vector3.zero, Vector3.zero);
            bool first = true;
            foreach (var mf in parts)
            {
                var b = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 p = transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (first) { lb = new Bounds(p, Vector3.zero); first = false; } else lb.Encapsulate(p);
                }
            }
            hullDz = 0.1f; hullDy = 0.05f;
            hullZ0 = Mathf.Floor((lb.min.z - 0.1f) / hullDz) * hullDz;
            hullNz = Mathf.CeilToInt((lb.max.z + 0.1f - hullZ0) / hullDz);
            hullNy = Mathf.CeilToInt((lb.max.y + 0.08f) / hullDy);
            float reach = Mathf.Max(Mathf.Abs(lb.min.x), Mathf.Abs(lb.max.x)) + 1f;

            if (measured.TryGetValue(bodyMf.sharedMesh, out var cached) && cached[0].Length == hullNz * hullNy && measuredGlass.TryGetValue(bodyMf.sharedMesh, out var cg))
            {
                hullL = (float[])cached[0].Clone(); hullR = (float[])cached[1].Clone(); hullGlass = (byte[])cg.Clone();
                FinishHull();
                return true;
            }
            var cols = new List<MeshCollider>();
            var rends = new List<MeshRenderer>();
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                foreach (var mf in parts)
                {
                    // on an object of its own at the mesh's pose: a non-convex collider under the car's live Rigidbody
                    // is not allowed, and would sit at the physics pose rather than the drawn one
                    var go = new GameObject("HullProbe") { layer = Layers.IgnoreRaycast, hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                    go.transform.localScale = mf.transform.lossyScale;
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    if (!mc.sharedMesh) { DestroyImmediate(go); continue; }
                    cols.Add(mc);
                    rends.Add(mf == bodyMf ? mf.GetComponent<MeshRenderer>() : null);   // only the body has windows
                }
                Physics.queriesHitBackfaces = true;
                Physics.SyncTransforms();
                hullL = new float[hullNz * hullNy];
                hullR = new float[hullNz * hullNy];
                hullGlass = new byte[hullNz * hullNy];
                for (int i = 0; i < hullNz; i++)
                    for (int j = 0; j < hullNy; j++)
                    {
                        float z = hullZ0 + (i + 0.5f) * hullDz, y = (j + 0.5f) * hullDy;
                        float r = 0f, l = 0f;
                        bool rg = false, lg = false;
                        for (int c = 0; c < cols.Count; c++)
                        {
                            var mc = cols[c];
                            var rr = new Ray(transform.TransformPoint(new Vector3(reach, y, z)), -transform.right);
                            if (mc.Raycast(rr, out var h, reach * 2f))
                            {
                                float x = transform.InverseTransformPoint(h.point).x;
                                if (x > r) { r = x; rg = GlassHit(mc, rends[c], h); }
                            }
                            var rl = new Ray(transform.TransformPoint(new Vector3(-reach, y, z)), transform.right);
                            if (mc.Raycast(rl, out h, reach * 2f))
                            {
                                float x = -transform.InverseTransformPoint(h.point).x;
                                if (x > l) { l = x; lg = GlassHit(mc, rends[c], h); }
                            }
                        }
                        int k = i * hullNy + j;
                        hullR[k] = Mathf.Max(0f, r);
                        hullL[k] = Mathf.Max(0f, l);
                        hullGlass[k] = (byte)((rg ? 1 : 0) | (lg ? 2 : 0));
                    }
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
                foreach (var mc in cols) if (mc) DestroyImmediate(mc.gameObject);      // at once: the car must never meet them
            }
            int filled = 0;
            for (int k = 0; k < hullR.Length; k++) if (hullR[k] > 0f || hullL[k] > 0f) filled++;
            if (filled < 20) { hullNz = 0; return false; }
            measured[bodyMf.sharedMesh] = new[] { (float[])hullL.Clone(), (float[])hullR.Clone() };
            measuredGlass[bodyMf.sharedMesh] = (byte[])hullGlass.Clone();
            FinishHull();
            return true;
        }

        /// <summary>No mesh to measure (a player build with an old prefab): a box with the cabin narrowed, from the
        /// importer's half extents and the driver's eye.</summary>
        void FallbackHull()
        {
            var h = vehicle.halfExtents;
            float eyeY = EyeLocal().y;
            float belt = Mathf.Clamp(eyeY - 0.3f, 0.6f, h.y * 2f - 0.3f);
            hullDz = 0.1f; hullDy = 0.05f;
            hullZ0 = -h.z - 0.1f;
            hullNz = Mathf.CeilToInt((h.z * 2f + 0.2f) / hullDz);
            hullNy = Mathf.CeilToInt((h.y * 2f + 0.08f) / hullDy);
            hullL = new float[hullNz * hullNy]; hullR = new float[hullNz * hullNy]; hullGlass = new byte[hullNz * hullNy];
            float cabin0 = -h.z * 0.55f, cabin1 = h.z * 0.3f;
            for (int i = 0; i < hullNz; i++)
                for (int j = 0; j < hullNy; j++)
                {
                    float z = hullZ0 + (i + 0.5f) * hullDz, y = (j + 0.5f) * hullDy;
                    float w = 0f;
                    if (Mathf.Abs(z) <= h.z && y >= 0.12f && y <= belt) w = h.x;
                    else if (z > cabin0 && z < cabin1 && y > belt && y <= h.y * 2f) { w = h.x * 0.86f; if (y < h.y * 2f - 0.08f) hullGlass[i * hullNy + j] = 3; }
                    hullL[i * hullNy + j] = hullR[i * hullNy + j] = w;
                }
            FinishHull();
        }

        void FinishHull()
        {
            zMin = float.MaxValue; zMax = float.MinValue;
            for (int i = 0; i < hullNz; i++)
                for (int j = 0; j < hullNy; j++)
                    if (hullR[i * hullNy + j] > 0f || hullL[i * hullNy + j] > 0f)
                    {
                        float z = hullZ0 + (i + 0.5f) * hullDz;
                        zMin = Mathf.Min(zMin, z - hullDz * 0.5f); zMax = Mathf.Max(zMax, z + hullDz * 0.5f);
                    }
            hullReady = hullNz > 0;
            BuildSlots();
        }

        void EnsureHull()
        {
            if (hullReady) return;
            if (!vehicle) vehicle = GetComponent<Vehicle>();
            if (hullNz > 0 && hullR != null && hullR.Length == hullNz * hullNy)
            {
                if (hullGlass == null || hullGlass.Length != hullR.Length) hullGlass = new byte[hullR.Length];
                FinishHull();
                return;
            }
            if (Application.isEditor && MeasureHull()) return;
            FallbackHull();
        }

        /// <summary>Half-width of the body on one side at a car-space slice and height (0 when nothing is there).</summary>
        float Width(int i, int j, bool right)
        {
            if (i < 0 || j < 0 || i >= hullNz || j >= hullNy) return 0f;
            int k = i * hullNy + j;
            float r = hullR[k], l = hullL[k];
            if (right) return r > 0f ? r : l;
            return l > 0f ? l : r;
        }

        /// <summary>Is this car-space point inside the hull grown by margin (metres)?</summary>
        public bool InsideLocal(Vector3 p, float margin)
        {
            if (!hullReady) return false;
            // each cell was sampled at its centre: half a cell more in z and y, so a sloped tailgate or bonnet edge
            // between two samples still counts (fingers 1-3 cm into a hatchback's tailgate read as outside before)
            float mz = margin + hullDz * 0.5f, my = margin + hullDy * 0.5f;
            int i0 = Mathf.FloorToInt((p.z - mz - hullZ0) / hullDz), i1 = Mathf.FloorToInt((p.z + mz - hullZ0) / hullDz);
            int j0 = Mathf.FloorToInt((p.y - my) / hullDy), j1 = Mathf.FloorToInt((p.y + my) / hullDy);
            if (i1 < 0 || i0 >= hullNz || j1 < 0 || j0 >= hullNy) return false;
            i0 = Mathf.Max(0, i0); i1 = Mathf.Min(hullNz - 1, i1);
            j0 = Mathf.Max(0, j0); j1 = Mathf.Min(hullNy - 1, j1);
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                {
                    int k = i * hullNy + j;
                    float r = hullR[k], l = hullL[k];
                    if (r <= 0f && l <= 0f) continue;
                    if (r <= 0f) r = l;
                    if (l <= 0f) l = r;
                    if (p.x < r + margin && p.x > -l - margin) return true;
                }
            return false;
        }

        public bool InsideHull(Vector3 world, float margin) { EnsureHull(); return InsideLocal(transform.InverseTransformPoint(world), margin); }

        /// <summary>How far a car-space point must move along a car-space direction to leave the hull (0 if outside).</summary>
        float DepthAlong(Vector3 p, Vector3 d, float margin)
        {
            if (!InsideLocal(p, margin)) return 0f;
            for (float s = 0.02f; s < 2.5f; s += 0.02f)
                if (!InsideLocal(p + d * s, margin)) return s;
            return 2.5f;
        }

        static readonly Vector3[] Ring8 =
        {
            new Vector3(1f, 0f, 0f), new Vector3(0.7071f, 0f, 0.7071f), new Vector3(0f, 0f, 1f), new Vector3(-0.7071f, 0f, 0.7071f),
            new Vector3(-1f, 0f, 0f), new Vector3(-0.7071f, 0f, -0.7071f), new Vector3(0f, 0f, -1f), new Vector3(0.7071f, 0f, -0.7071f),
        };

        /// <summary>The way out of the car for a car-space point: away from the car's spine (a line along its length).</summary>
        Vector3 OutDir(Vector3 p)
        {
            float hx = Mathf.Max(0.4f, vehicle.halfExtents.x);
            float zc = Mathf.Clamp(p.z, zMin + hx, zMax - hx);
            Vector3 d = new Vector3(p.x, 0f, p.z - zc);
            if (d.sqrMagnitude < 1e-4f) d = new Vector3(p.x >= 0f ? 1f : -1f, 0f, 0f);
            return d.normalized;
        }

        Vector3 EyeLocal()
        {
            var ck = GetComponent<Cockpit>();
            if (ck && ck.eye) return transform.InverseTransformPoint(ck.eye.position);
            var h = vehicle ? vehicle.halfExtents : new Vector3(0.9f, 0.7f, 2.2f);
            return new Vector3(h.x * 0.38f, h.y * 2f - 0.3f, h.z * 0.05f);
        }

        /// <summary>The outermost half-width at a slice between two heights (both sides' max when side is 0).</summary>
        float MaxWidth(float z, float y0, float y1, int side)
        {
            int i0 = Mathf.FloorToInt((z - 0.15f - hullZ0) / hullDz), i1 = Mathf.FloorToInt((z + 0.15f - hullZ0) / hullDz);
            float w = 0f;
            for (int i = i0; i <= i1; i++)
                for (int j = Mathf.FloorToInt(y0 / hullDy); j <= Mathf.FloorToInt(y1 / hullDy); j++)
                {
                    if (side >= 0) w = Mathf.Max(w, Width(i, j, true));
                    if (side <= 0) w = Mathf.Max(w, Width(i, j, false));
                }
            return w;
        }

        /// <summary>The body's front (+1) or back (-1) end at a height band, across the middle of the car.</summary>
        float EndZ(int dir, float y0, float y1)
        {
            int j0 = Mathf.FloorToInt(y0 / hullDy), j1 = Mathf.FloorToInt(y1 / hullDy);
            if (dir > 0)
            {
                for (int i = hullNz - 1; i >= 0; i--)
                    for (int j = j0; j <= j1; j++) if (Width(i, j, true) > 0.2f) return hullZ0 + (i + 1) * hullDz;
            }
            else
            {
                for (int i = 0; i < hullNz; i++)
                    for (int j = j0; j <= j1; j++) if (Width(i, j, true) > 0.2f) return hullZ0 + i * hullDz;
            }
            return dir > 0 ? zMax : zMin;
        }

        /// <summary>
        /// The attack places, from the measured hull: one at each side window (front and, where the cabin reaches,
        /// rear), two at the bonnet and two at the boot; and the waiting ring 1.3 m out.
        /// </summary>
        void BuildSlots()
        {
            var list = new List<Slot>();
            Vector3 eye = EyeLocal();
            float glassY = eye.y - 0.12f;
            float roofAt(float z) { int i = Mathf.FloorToInt((z - hullZ0) / hullDz); for (int j = hullNy - 1; j >= 0; j--) if (Width(i, j, true) > 0f) return (j + 1) * hullDy; return 0f; }
            void Side(float z, Panel left, Panel right)
            {
                if (roofAt(z) < eye.y) return;                         // no cabin there (a pick-up bed, the boot)
                foreach (int s in new[] { -1, 1 })
                {
                    int i = Mathf.FloorToInt((z - hullZ0) / hullDz), j = Mathf.FloorToInt(glassY / hullDy);
                    float gx = Width(i, j, s > 0);
                    if (gx <= 0f) continue;
                    float body = MaxWidth(z, 0.25f, glassY, s);
                    float x = Mathf.Max(gx + glassStandoff, body + 0.36f);
                    list.Add(new Slot { local = new Vector3(s * x, 0f, z), normal = new Vector3(s, 0f, 0f), glass = new Vector3(s * gx, glassY, z), panel = s > 0 ? right : left, side = s });
                }
            }
            Side(eye.z + 0.05f, Panel.WindowFL, Panel.WindowFR);
            Side(eye.z - 0.92f, Panel.WindowRL, Panel.WindowRR);
            float front = EndZ(1, 0.35f, 0.85f), back = EndZ(-1, 0.35f, 0.85f);
            float hw = MaxWidth(eye.z, 0.3f, 0.9f, 0);
            foreach (int s in new[] { -1, 1 })
            {
                list.Add(new Slot { local = new Vector3(s * hw * 0.45f, 0f, front + endStandoff), normal = Vector3.forward, glass = new Vector3(s * hw * 0.45f, 0.8f, front - 0.25f), panel = Panel.Bonnet, side = 0 });
                list.Add(new Slot { local = new Vector3(s * hw * 0.45f, 0f, back - endStandoff), normal = Vector3.back, glass = new Vector3(s * hw * 0.45f, 0.8f, back + 0.25f), panel = Panel.Boot, side = 0 });
            }
            slots = list.ToArray();
            owner = new Zombie[slots.Length];
            // the waiting ring: a rounded rectangle 1.3 m outside the body, a place every 0.9 m
            var q = new List<Vector3>();
            float ax = hw + 1.3f, az0 = back - 1.3f, az1 = front + 1.3f;
            float per = 2f * (ax * 2f + (az1 - az0));
            int n = Mathf.Clamp(Mathf.RoundToInt(per / 0.9f), 8, 24);
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)n * per, x, zq;
                float w2 = ax * 2f, len = az1 - az0;
                if (t < w2) { x = -ax + t; zq = az1; }
                else if ((t -= w2) < len) { x = ax; zq = az1 - t; }
                else if ((t -= len) < w2) { x = ax - t; zq = az0; }
                else { t -= w2; x = -ax; zq = az0 + t; }
                q.Add(new Vector3(x, 0f, zq));
            }
            queue = q.ToArray();
        }

        // ------------------------------------------------------------------ the zombie side's questions
        /// <summary>Where a chaser heads while someone sits in a car: its attack place or a place on the waiting ring.
        /// Anything else (no one in a car, too far away) keeps its own target.</summary>
        public static Vector3 ChasePoint(Zombie z, Vector3 target)
        {
            var vz = Active;
            if (!vz || !z) return target;
            vz.EnsureHull();
            Vector3 d = z.transform.position - vz.transform.position; d.y = 0f;
            if (d.sqrMagnitude > vz.claimRange * vz.claimRange) return target;
            if (!vz.assign.TryGetValue(z, out int s)) s = vz.Claim(z);
            return vz.PointFor(s, z);
        }

        /// <summary>May this zombie swing at the car now? Only at its place, close enough to touch the panel.</summary>
        public static bool InReach(Zombie z)
        {
            var vz = Active;
            if (!vz || !z || !vz.assign.TryGetValue(z, out int s) || s < 0) return false;
            Vector3 p = vz.SlotWorld(s);
            Vector3 d = z.transform.position - p; d.y = 0f;
            return d.sqrMagnitude < 0.4f * 0.4f;
        }

        /// <summary>The moment a zombie's blow lands (Zombie.UpdateAttack while someone is in a car).</summary>
        public static void Strike(Zombie z, float damage)
        {
            var vz = Active;
            if (vz) vz.Hit(z, damage);
        }

        // ------------------------------------------------------------------ the zombies stream's siege (ICarSiege)
        // rw2-zombies' ThumpVehicle state asks Zombie.CarSiege for a place and lands its blows through it; VehicleCarSiege
        // (below) answers with this car: the zombie decides when and how hard, the car decides where and what breaks.
        readonly HashSet<Zombie> claimed = new HashSet<Zombie>();
        /// <summary>A brute's blows add up toward forcing a door (ZOM4: after 200). Doors stay shut (pull-outs are off,
        /// lead decision 5): it is only counted.</summary>
        public float DoorForce { get; private set; }
        /// <summary>Giant shoves of the car (ZOM4: every third punch).</summary>
        public int CarShoves { get; private set; }

        /// <summary>The place a zombie holds: a slot index, or below 0 (none, or a place on the waiting ring).</summary>
        public int SlotOf(Zombie z) => z && assign.TryGetValue(z, out int s) ? s : None;

        /// <summary>ICarSiege.Claim: keep its place or take the best free one (the same score as the 4 Hz assignment;
        /// a zombie that wants the bonnet gets it if it is free).</summary>
        public bool ClaimFor(Zombie z, CarSlotWish wish, out int slot, out Vector3 stand, out Vector3 face)
        {
            EnsureHull();
            slot = None; stand = face = transform.position;
            if (!z || z.IsDead || slots.Length == 0) return false;
            if (!assign.TryGetValue(z, out int had)) had = None;
            int best = -1; float bestScore = float.MaxValue;
            for (int k = 0; k < slots.Length; k++)
            {
                if (k != had && !slots[k].open && nextAssign > 0f) continue;      // shut (off the navmesh) once checked
                bool taken = false;
                foreach (var kv in assign) if (kv.Value == k && kv.Key != z && kv.Key && !kv.Key.IsDead) { taken = true; break; }
                if (taken) continue;
                float score = Vector3.Distance(z.transform.position, SlotWorld(k));
                if (slots[k].side == DriverSide) score -= 1f;
                if (IsWindow(slots[k].panel) && glass[(int)slots[k].panel] != Glass.Intact) score -= 1.5f;
                if (wish == CarSlotWish.Bonnet && slots[k].panel != Panel.Bonnet) score += 8f;
                if (k == had) score -= 2f;
                if (score < bestScore) { bestScore = score; best = k; }
            }
            if (best < 0) return false;
            assign[z] = best;
            claimed.Add(z);
            var b = BodyOf(z);
            if (z.Agent) { if (b.stopping < 0f) b.stopping = z.Agent.stoppingDistance; z.Agent.stoppingDistance = 0.05f; }
            slot = best;
            stand = SlotWorld(best);
            if (NavMesh.SamplePosition(stand, out var h, 0.6f, NavMesh.AllAreas)) stand = h.position;
            face = transform.TransformPoint(slots[best].glass);
            return true;
        }

        /// <summary>ICarSiege.Release: the place is free again.</summary>
        public void ReleaseFor(Zombie z)
        {
            if (!z) return;
            claimed.Remove(z);
            if (assign.Remove(z)) Release(z);
        }

        /// <summary>ICarSiege.Strike: one blow with the siege's numbers for its type.</summary>
        public void Blow(Zombie z, in CarBlow blow)
        {
            if (!z || !assign.TryGetValue(z, out int s) || s < 0 || s >= slots.Length) return;
            var sl = slots[s];
            Hit(z, blow.damage, Mathf.Max(0f, blow.glass), true);
            if (blow.condition > 0f) vehicle.TakeHit(blow.condition / 0.0012f);     // TakeHit's 0.0012 condition per point
            if (blow.doorForce > 0f) DoorForce += blow.doorForce;
            if (blow.rockDegrees > 0f)
            {
                // Rock(d) swings the body about twice d on its springs: half the siege's degrees on top of the blow's own
                Vector2 dir = sl.side != 0 ? new Vector2(0f, sl.side) : new Vector2(sl.panel == Panel.Bonnet ? 1f : -1f, 0f);
                vehicle.Rock(dir * blow.rockDegrees * 0.5f);
            }
            if (blow.shove)
            {
                // the giant's third punch: 1.5 m and up to 20 degrees of yaw, away from it
                Vector3 push = -transform.TransformDirection(sl.normal);
                Vector3 at = transform.TransformPoint(sl.glass);
                float yawSign = Mathf.Sign(Vector3.Cross(at - transform.position, push).y);
                vehicle.Shove(push, 1.5f, 20f * yawSign);
                CarShoves++;
            }
        }

        // ------------------------------------------------------------------ assignment
        int Claim(Zombie z)
        {
            // a zombie that turned up between assignments waits on the nearest ring place until the next one
            int best = 0; float bd = float.MaxValue;
            Vector3 lp = transform.InverseTransformPoint(z.transform.position);
            for (int k = 0; k < queue.Length; k++) { float d = (queue[k] - lp).sqrMagnitude; if (d < bd) { bd = d; best = k; } }
            int code = QueueMark - best;
            assign[z] = code;
            return code;
        }

        Vector3 SlotWorld(int s)
        {
            var sl = slots[s];
            float inset = sl.side != 0 && IsWindow(sl.panel) && glass[(int)sl.panel] == Glass.Shattered ? reachIn : 0f;
            return transform.TransformPoint(sl.local - sl.normal * inset);
        }

        Vector3 PointFor(int s, Zombie z)
        {
            if (s >= 0 && s < slots.Length) return SlotWorld(s);
            if (s <= QueueMark)
            {
                int q = QueueMark - s;
                if (q < queue.Length) return transform.TransformPoint(queue[q]);
            }
            return z.transform.position;
        }

        static bool IsWindow(Panel p) => p <= Panel.WindowRR;

        /// <summary>
        /// Four times a second: every chaser in range keeps its place or claims the best free one (nearest first; the
        /// driver's side and cracked panels pull: they beat on the part of the car where they see you); the rest
        /// take ring places. Places off the navmesh (a wall beside the car) are shut.
        /// </summary>
        void Assign()
        {
            for (int k = 0; k < slots.Length; k++)
            {
                Vector3 w = transform.TransformPoint(slots[k].local);
                slots[k].open = NavMesh.SamplePosition(w, out var h, 0.5f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - w.y) < 0.6f;
                owner[k] = null;
            }
            scratch.Clear();
            Vector3 c = transform.position;
            float r2 = claimRange * claimRange;
            foreach (var z in Zombie.All)
            {
                if (!z || z.IsDead || !z.isActiveAndEnabled || !z.IsChasing || claimed.Contains(z)) continue;
                Vector3 d = z.transform.position - c; d.y = 0f;
                if (d.sqrMagnitude > r2) continue;
                scratch.Add(z);
            }
            // the ones already beating on the car keep their place; then nearest first
            scratch.Sort((a, b) =>
            {
                int sa = assign.TryGetValue(a, out int x) && x >= 0 && a.CurrentState == Zombie.State.Attack ? 0 : 1;
                int sb = assign.TryGetValue(b, out int y) && y >= 0 && b.CurrentState == Zombie.State.Attack ? 0 : 1;
                if (sa != sb) return sa.CompareTo(sb);
                return (a.transform.position - c).sqrMagnitude.CompareTo((b.transform.position - c).sqrMagnitude);
            });
            int driverSide = vehicle.Cockpit && !vehicle.Cockpit.rightHandDrive ? -1 : 1;
            var keep = new Dictionary<Zombie, int>();
            var queueTaken = new bool[queue.Length];
            int held = 0, waiting = 0;
            // places claimed through the siege (Zombie.CarSiege: rw2-zombies' ThumpVehicle) are held until the zombie
            // releases them: the zombie decides when it leaves, this side only drops the dead
            claimed.RemoveWhere(z => !z || z.IsDead);
            foreach (var z in claimed)
                if (assign.TryGetValue(z, out int cs) && cs >= 0 && cs < slots.Length) { owner[cs] = z; keep[z] = cs; held++; }
            foreach (var z in scratch)
            {
                if (!assign.TryGetValue(z, out int had)) had = None;
                int best = -1; float bestScore = float.MaxValue;
                for (int k = 0; k < slots.Length; k++)
                {
                    if (!slots[k].open || owner[k]) continue;
                    float score = Vector3.Distance(z.transform.position, SlotWorld(k));
                    if (slots[k].side == driverSide) score -= 1.0f;
                    if (IsWindow(slots[k].panel) && glass[(int)slots[k].panel] != Glass.Intact) score -= 1.5f;
                    if (k == had) score -= 2f;                          // keep its place unless another is much better
                    if (score < bestScore) { bestScore = score; best = k; }
                }
                if (best >= 0)
                {
                    owner[best] = z; keep[z] = best; held++;
                    continue;
                }
                // the nearest free ring place
                Vector3 lp = transform.InverseTransformPoint(z.transform.position);
                int bq = -1; float bd = float.MaxValue;
                for (int q = 0; q < queue.Length; q++)
                {
                    if (queueTaken[q]) continue;
                    float d = (queue[q] - lp).sqrMagnitude;
                    if (d < bd) { bd = d; bq = q; }
                }
                if (bq >= 0) { queueTaken[bq] = true; keep[z] = QueueMark - bq; waiting++; }
                else keep[z] = None;                                    // too many: it mills about where it is
            }
            // zombies that leave the car get their agent back as it was
            foreach (var kv in assign) if (!keep.ContainsKey(kv.Key)) Release(kv.Key);
            assign.Clear();
            foreach (var kv in keep) assign[kv.Key] = kv.Value;
            AtSlots = 0;
            foreach (var kv in assign) if (kv.Value >= 0 && InReach(kv.Key)) AtSlots++;
            Queued = waiting;
            // agents walk right up to their place (their usual stopping distance of 1.1 m would leave them short)
            foreach (var kv in assign)
            {
                var b = BodyOf(kv.Key);
                if (b == null || !kv.Key.Agent) continue;
                if (b.stopping < 0f) b.stopping = kv.Key.Agent.stoppingDistance;
                kv.Key.Agent.stoppingDistance = kv.Value >= 0 ? 0.05f : 0.4f;
            }
        }

        void Release(Zombie z)
        {
            if (!z) return;
            if (bodies.TryGetValue(z, out var b))
            {
                if (b.stopping >= 0f && z.Agent) z.Agent.stoppingDistance = b.stopping;
                b.stopping = -1f;
            }
        }

        void ReleaseAll()
        {
            foreach (var kv in assign) Release(kv.Key);
            assign.Clear();
            claimed.Clear();
            foreach (var kv in bodies)
                if (kv.Key && kv.Value.model) kv.Value.model.localPosition -= kv.Value.offsetLocal;
            bodies.Clear();
            AtSlots = Queued = 0;
            CrowdDrag = 0f;
            grabber = null;
        }

        Body BodyOf(Zombie z)
        {
            if (bodies.TryGetValue(z, out var b)) return b;
            b = new Body();
            var an = z.GetComponentInChildren<Animator>();
            b.model = an && an.transform != z.transform ? an.transform : (z.Rig ? z.Rig.transform : null);
            var list = new List<Transform>();
            if (b.model)
                foreach (var t in b.model.GetComponentsInChildren<Transform>())
                    if (t != b.model && !t.GetComponent<Renderer>()) list.Add(t);
            b.bones = list.ToArray();
            var sT = new List<Transform>(); var sC = new List<Vector3>(); var sR = new List<float>();
            if (b.model)
            {
                foreach (var cc in b.model.GetComponentsInChildren<CapsuleCollider>(true))
                {
                    Vector3 ls = cc.transform.lossyScale;
                    float r = cc.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                    Vector3 axis = cc.direction == 0 ? Vector3.right : cc.direction == 1 ? Vector3.up : Vector3.forward;
                    float half = Mathf.Max(0f, cc.height * 0.5f - cc.radius);
                    sT.Add(cc.transform); sC.Add(cc.center + axis * half); sR.Add(r);
                    sT.Add(cc.transform); sC.Add(cc.center - axis * half); sR.Add(r);
                    if (half > cc.radius) { sT.Add(cc.transform); sC.Add(cc.center); sR.Add(r); }
                }
                foreach (var sc in b.model.GetComponentsInChildren<SphereCollider>(true))
                {
                    Vector3 ls = sc.transform.lossyScale;
                    sT.Add(sc.transform); sC.Add(sc.center); sR.Add(sc.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)));
                }
            }
            b.sphT = sT.ToArray(); b.sphC = sC.ToArray(); b.sphR = sR.ToArray();
            var cap = z.GetComponent<CapsuleCollider>();
            b.radius = cap ? cap.radius * Mathf.Abs(z.transform.lossyScale.x) : (z.Agent ? z.Agent.radius : 0.3f);
            bodies[z] = b;
            return b;
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (Active != this)
            {
                if (assign.Count > 0 || bodies.Count > 0) ReleaseAll();
                return;
            }
            EnsureHull();
            if (Time.time >= nextAssign) { nextAssign = Time.time + 0.25f; Assign(); }
            SettleClaimed(Time.deltaTime);
            UpdateGrab();
        }

        /// <summary>
        /// The siege (rw2-zombies' ThumpVehicle) stops a zombie as soon as it is within 0.45 m of its stand point, or
        /// wherever it got stuck within 1.2 m, and its stand point is fixed when it claims the place. From there it steps
        /// the rest of the way onto the place (1.2 m/s), and in to the frame when its window is broken, so its blows
        /// reach the panel and it counts as at the car (the grab struggle and pull-out need two at the driver's side).
        /// Before this, every besieger stood 0.45-1.2 m short of the glass, beating the air, and none was ever in reach.
        /// </summary>
        void SettleClaimed(float dt)
        {
            foreach (var z in claimed)
            {
                if (!z || z.IsDead || !z.isActiveAndEnabled || z.CurrentState != Zombie.State.ThumpVehicle) continue;
                var ag = z.Agent;
                if (!ag || !ag.enabled || !ag.isOnNavMesh || !ag.isStopped) continue;      // still walking there
                if (!assign.TryGetValue(z, out int s) || s < 0 || s >= slots.Length) continue;
                Vector3 to = SlotWorld(s) - z.transform.position; to.y = 0f;
                float d = to.magnitude;
                if (d < 0.03f || d > 1.3f) continue;
                ag.Move(to / d * Mathf.Min(d, 1.2f * dt));
            }
        }

        /// <summary>
        /// One-way separation after the agents (AI update) and the Animator have moved this frame: an agent inside the
        /// hull is moved out (and loses the part of its velocity that pointed in), and a posed body with any bone
        /// inside is moved out along its panel's normal (the hands stop on the glass). Bodies come back slowly.
        /// </summary>
        void LateUpdate()
        {
            if (Active != this || !hullReady) return;
            float dt = Time.deltaTime;
            float rootMax = 0f, bodyMax = 0f;
            int pressing = 0;
            float reachZ = Mathf.Max(vehicle.halfExtents.z, vehicle.halfExtents.x) + 2.2f;
            Vector3 c = transform.position;
            Vector3 fwd = transform.forward;
            for (int n = 0; n < Zombie.All.Count; n++)
            {
                var z = Zombie.All[n];
                if (!z || z.IsDead || !z.isActiveAndEnabled) continue;
                Vector3 to = z.transform.position - c; to.y = 0f;
                if (to.sqrMagnitude > reachZ * reachZ) { DropBody(z); continue; }
                var b = BodyOf(z);

                // ---- the agent's capsule (from ankle height: a zombie knocked down lies low)
                Vector3 lp = transform.InverseTransformPoint(z.transform.position);
                Vector3 dl = OutDir(lp);
                float depth = 0f;
                Vector3 upL = transform.InverseTransformDirection(Vector3.up);
                // eight points round the capsule at each height, all pushed along the one way out: at a corner of the
                // car the body cuts the capsule from the side, not where the way out points (the first physical-car
                // run: a walker beside the front wing had its capsule 7 cm into the body)
                for (float hgt = 0.1f; hgt < 1.75f; hgt += 0.25f)
                    for (int k = 0; k < 8; k++)
                        depth = Mathf.Max(depth, DepthAlong(lp + upL * hgt + Ring8[k] * b.radius, dl, 0.02f));
                if (depth > 0f)
                {
                    PushRoot(z, transform.TransformDirection(dl) * (depth + 0.01f));
                    rootMax = Mathf.Max(rootMax, depth);
                    if (lp.z > 0f && Vector3.Dot(vehicle.Velocity, fwd) > 0.2f) pressing++;
                }

                // ---- the posed body: every bone outside the hull (arms through a shattered window excepted). Each bone
                // still inside takes the cheapest way out: its panel's normal, away from the car's spine, or up (a hand
                // on the bonnet goes up 2 cm, not back half a metre). The offset grows at once and eases back slowly.
                if (!b.model) continue;
                b.model.localPosition -= b.offsetLocal;
                b.offsetLocal = Vector3.zero;
                int s = assign.TryGetValue(z, out int sv) ? sv : None;
                // at its place it turns to face the panel first: turning after the bones were checked swung the hands
                // back into the glass of a moving car (the first physical-car run)
                if (s >= 0 && InReach(z))
                {
                    Vector3 face = -transform.TransformDirection(slots[s].normal); face.y = 0f;
                    if (face.sqrMagnitude > 0.01f)
                        z.transform.rotation = Quaternion.Slerp(z.transform.rotation, Quaternion.LookRotation(face), 1f - Mathf.Exp(-10f * dt));
                }
                Vector3 nrm = s >= 0 ? slots[s].normal : OutDir(transform.InverseTransformPoint(z.transform.position));
                bool open = s >= 0 && IsWindow(slots[s].panel) && glass[(int)slots[s].panel] == Glass.Shattered;
                b.shownL = Vector3.MoveTowards(b.shownL, Vector3.zero, dt * 0.8f);
                float need = 0f;
                void Out(Vector3 bp, float m)
                {
                    if (open && InWindow(s, bp)) return;
                    if (!InsideLocal(bp, m)) return;
                    Vector3 od = OutDir(bp);
                    float dn = DepthAlong(bp, nrm, m), dr = DepthAlong(bp, od, m), du = DepthAlong(bp, Vector3.up, m);
                    Vector3 add = dn <= dr && dn <= du ? nrm * dn : dr <= du ? od * dr : Vector3.up * du;
                    b.shownL += add;
                    need = Mathf.Max(need, add.magnitude);
                }
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (var bone in b.bones)
                        if (bone) Out(transform.InverseTransformPoint(bone.position) + b.shownL, 0.05f);
                    // the hit boxes are volumes round the bones (a torso capsule is 15 cm thick): their spheres too
                    for (int q = 0; q < b.sphT.Length; q++)
                        if (b.sphT[q]) Out(transform.InverseTransformPoint(b.sphT[q].TransformPoint(b.sphC[q])) + b.shownL, 0.02f + b.sphR[q]);
                }
                // a body more than 30 cm out sideways is the agent's job: move the zombie, keep the pose near its root.
                // Only the level part moves to the root: the agent can't go up, so a lift (a hand reaching over the roof)
                // stays on the body (the whole excess was taken off before, and with it the lift: the hand sank back in)
                Vector3 levelL = new Vector3(b.shownL.x, 0f, b.shownL.z);
                if (levelL.magnitude > 0.3f)
                {
                    Vector3 excess = levelL - levelL.normalized * 0.3f;
                    Vector3 flat = transform.TransformVector(excess); flat.y = 0f;
                    if (flat.sqrMagnitude > 1e-6f) PushRoot(z, flat);
                    b.shownL -= excess;
                }
                if (b.shownL.sqrMagnitude > 1e-8f)
                {
                    Vector3 w = transform.TransformVector(b.shownL);
                    b.offsetLocal = b.model.parent ? b.model.parent.InverseTransformVector(w) : w;
                    b.model.localPosition += b.offsetLocal;
                }
                bodyMax = Mathf.Max(bodyMax, need);
            }
            LastRootPush = rootMax;
            LastBodyPush = bodyMax;
            // the crowd at the front holds the car back (a car that ploughs into a horde slows and stops)
            float drag = pressing >= 6 ? 1f : pressing * 0.12f;
            CrowdDrag = Mathf.MoveTowards(CrowdDrag, drag, dt * 4f);
        }

        void DropBody(Zombie z)
        {
            if (!bodies.TryGetValue(z, out var b)) return;
            if (b.model) b.model.localPosition -= b.offsetLocal;
            b.offsetLocal = Vector3.zero; b.shownL = Vector3.zero;
        }

        /// <summary>Moves a zombie (its agent) by a world offset, out of the car; if the navmesh won't let the agent go
        /// that far (a carved hole's edge), the zombie is put there directly. The part of its velocity that pointed in
        /// is taken away.</summary>
        static void PushRoot(Zombie z, Vector3 offset)
        {
            offset.y = 0f;
            float len = offset.magnitude;
            if (len < 1e-5f) return;
            Vector3 dir = offset / len;
            var ag = z.Agent;
            Vector3 before = z.transform.position;
            if (ag && ag.enabled && ag.isOnNavMesh) ag.Move(offset);
            if (Vector3.Dot(z.transform.position - before, dir) < len * 0.9f)
            {
                if (ag && ag.enabled && ag.isOnNavMesh) ag.Warp(before + offset);
                else z.transform.position = before + offset;
            }
            if (ag && ag.enabled)
            {
                float into = Vector3.Dot(ag.velocity, dir);
                if (into < 0f) ag.velocity -= dir * into;
            }
        }

        /// <summary>Is a car-space point in the frame of slot s's window (where a reaching arm may come in)?</summary>
        bool InWindow(int s, Vector3 p)
        {
            var sl = slots[s];
            Vector3 eye = EyeLocal();
            return Mathf.Abs(p.z - sl.local.z) < 0.42f && p.y > eye.y - 0.4f && p.y < eye.y + 0.22f && Mathf.Abs(p.x) > 0.2f;
        }

        // ------------------------------------------------------------------ blows
        /// <param name="glassDamage">The glass the blow takes off (the siege's per-type number); below 0: this
        /// side's own (4-8, x2.5 brute, x4 giant).</param>
        /// <param name="quiet">The siege plays its own thump and makes its own noise.</param>
        void Hit(Zombie z, float damage, float glassDamage = -1f, bool quiet = false)
        {
            if (!assign.TryGetValue(z, out int s) || s < 0) return;
            var sl = slots[s];
            Strikes++;
            Vector3 at = transform.TransformPoint(sl.glass);
            float mult = z.variant == ZombieVariant.Giant ? 4f : z.variant == ZombieVariant.Brute ? 2.5f : z.variant == ZombieVariant.Hound ? 0.5f : 1f;
            float strength = Mathf.Clamp01(0.35f + damage / 60f) * Mathf.Min(1.5f, mult);
            Glass state = Glass.Intact;
            if (IsWindow(sl.panel))
            {
                int p = (int)sl.panel;
                if (glass[p] != Glass.Shattered)
                {
                    hp[p] -= glassDamage >= 0f ? glassDamage : Random.Range(4f, 8f) * mult;
                    var was = glass[p];
                    glass[p] = hp[p] <= 0f ? Glass.Shattered : hp[p] <= 60f ? Glass.Cracked : Glass.Intact;
                    if (glass[p] != was) ShowGlass(p, s);
                    // a palm on the glass: dull, the cabin hears it close
                    if (!quiet)
                    {
                        AudioFX.Play("impact_glass", at, 0.35f + 0.25f * strength, Random.Range(0.55f, 0.7f), 0.06f, 30f);
                        NoiseSystem.Emit(at, 22f);
                    }
                }
                else if (sl.panel == DriverWindow && Time.time >= nextReachHurt)
                {
                    // the window by the driver is gone: it reaches in (a landed reach-in every 2-3 s at most, VEH2)
                    nextReachHurt = Time.time + Random.Range(2f, 3f);
                    ReachHits++;
                    float hurt = damage * 0.8f;
                    ReachDamage += hurt;
                    var gm = GameManager.I;
                    if (gm && gm.Stats) gm.Stats.TakeDamage(hurt, z.transform.position, z.bleedChance);
                    ZombieDirector.I?.OnPlayerHurt(hurt);
                    if (!grabber && vehicle.Velocity.magnitude < 1.4f && Time.time >= nextGrabAt && (devForceGrab || Random.value < 0.45f)) StartGrab(z);
                }
                else
                {
                    // a shattered window on the other side: it flails at the door
                    if (!quiet)
                    {
                        AudioFX.Play("impact_metal", at, 0.3f + 0.2f * strength, Random.Range(0.6f, 0.75f), 0.06f, 30f);
                        NoiseSystem.Emit(at, 22f);
                    }
                }
                state = glass[p];
            }
            else
            {
                // bonnet and boot: metal, and the car wears (the old rule: zombies beat on it until the engine dies); a
                // blow on the bonnet sometimes takes a headlight (VEH2: 10%)
                vehicle.TakeHit(damage);
                if (sl.panel == Panel.Bonnet && vehicle.Lights && Random.value < 0.1f) vehicle.Lights.BreakHeadlight();
                if (!quiet) NoiseSystem.Emit(at, 25f);
            }
            // the body rocks on its springs away from the blow, the camera feels it
            Vector2 kick = sl.side != 0 ? new Vector2(0f, sl.side * 1.1f) : new Vector2(sl.panel == Panel.Bonnet ? 0.9f : -0.9f, 0f);
            vehicle.Rock(kick * Mathf.Clamp(strength, 0.4f, 1.6f));
            vehicle.AddTrauma(0.05f * strength);
            vehicle.NoteImpact(at, strength * 0.5f, Vehicle.ImpactKind.Zombie);
            PanelHit?.Invoke(this, at, strength, sl.panel, state);
        }

        int DriverSide => vehicle.Cockpit && !vehicle.Cockpit.rightHandDrive ? -1 : 1;
        public Panel DriverWindow => DriverSide > 0 ? Panel.WindowFR : Panel.WindowFL;

        public Glass WindowState(Panel p) => IsWindow(p) ? glass[(int)p] : Glass.Intact;
        public float PanelHp(Panel p) => hp[(int)p];

        /// <summary>Tests and repairs: set a panel's health (the glass state follows).</summary>
        public void SetPanelHp(Panel p, float value)
        {
            EnsureHull();
            hp[(int)p] = Mathf.Clamp(value, 0f, 100f);
            if (!IsWindow(p)) return;
            var was = glass[(int)p];
            glass[(int)p] = hp[(int)p] <= 0f ? Glass.Shattered : hp[(int)p] <= 60f ? Glass.Cracked : Glass.Intact;
            if (glass[(int)p] != was)
                for (int s = 0; s < slots.Length; s++) if (slots[s].panel == p) { ShowGlass((int)p, s); break; }
        }

        /// <summary>A seat is open to the zombies when its window is gone (the exposure rule; doors stay shut).</summary>
        public bool DriverExposed => glass[(int)DriverWindow] == Glass.Shattered;

        // ------------------------------------------------------------------ grabs and pull-outs
        void StartGrab(Zombie z)
        {
            grabber = z;
            grabUntil = Time.time + 1.2f;
            nextGrabAt = Time.time + 6f;
            shovePresses = 0;
            Grabs++;
            devForceGrab = false;
            vehicle.AddTrauma(0.35f);
            GameManager.Notify("It has you through the window! Mash F to shove it off", UIStyles.Red);
        }

        void UpdateGrab()
        {
            if (!grabber) return;
            var kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame) shovePresses++;
            if (devShove) { shovePresses = 4; devShove = false; }
            if (grabber.IsDead || vehicle.Velocity.magnitude > 2.2f) { grabber = null; return; }      // pulled away
            if (shovePresses >= 4)
            {
                Shoves++;
                grabber.TakeDamage(new DamageInfo { amount = 0f, point = grabber.transform.position + Vector3.up * 1.4f, direction = (grabber.transform.position - transform.position).normalized, melee = true, knockback = 2f });
                grabber = null;
                return;
            }
            if (Time.time < grabUntil) return;
            // the struggle is lost: a bite, and with two of them on that side (or a brute) and the car stopped, out
            var z = grabber;
            grabber = null;
            Bites++;
            var gm = GameManager.I;
            if (gm && gm.Stats) gm.Stats.TakeDamage(z.damage * 1.2f, z.transform.position, 0.6f);
            int sameSide = 0;
            foreach (var kv in assign)
                if (kv.Value >= 0 && kv.Key && !kv.Key.IsDead && slots[kv.Value].side == DriverSide && InReach(kv.Key)) sameSide++;
            bool heavy = z.variant == ZombieVariant.Brute || z.variant == ZombieVariant.Giant;
            if (PullOutsEnabled && vehicle.Velocity.magnitude < 0.85f && (sameSide >= 2 || heavy)) PullOut(z);
        }

        void PullOut(Zombie z)
        {
            PullOuts++;
            var gm = GameManager.I;
            vehicle.Exit(DriverSide);
            if (gm && gm.Player)
            {
                gm.Player.Punch(Random.value < 0.5f ? -14f : 14f);
                gm.Player.Slow(2.5f, 0.25f);
                gm.Player.LookAt(z.transform.position + Vector3.up * 1.5f);
            }
            if (gm && gm.Stats) gm.Stats.TakeDamage(10f, z.transform.position, 0.4f);
            AudioFX.Play("body_fall", transform.position + transform.right * DriverSide * 1.2f, 0.9f, 0.9f, 0.05f, 30f);
            GameManager.Notify("Dragged out of the car!", UIStyles.Red);
        }

        /// <summary>Is the door on this side (+1 right, -1 left) held by a zombie at its window, or shut by a wall?</summary>
        public bool SideBlocked(int side)
        {
            if (!hullReady) return false;
            for (int s = 0; s < slots.Length; s++)
            {
                if (slots[s].side != side || slots[s].panel == Panel.WindowRL || slots[s].panel == Panel.WindowRR) continue;
                if (!slots[s].open) return true;
                if (owner.Length > s && owner[s] && !owner[s].IsDead && InReach(owner[s])) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the glass you see
        static Material crumbMat, holeMat;
        static Texture2D crumbTex;
        readonly GameObject[] broken = new GameObject[4];
        /// <summary>Cells of each broken window's glass (tests and the photo check).</summary>
        public int BrokenCells(Panel p) => IsWindow(p) && broken[(int)p] ? brokenCells[(int)p] : 0;
        readonly int[] brokenCells = new int[4];

        /// <summary>Car space to the body pivot's space at rest (the body leans on its springs; the damage is fixed
        /// to the body, measured at rest).</summary>
        Vector3 BodyLocal(Vector3 carLocal) => vehicle.bodyPivot ? vehicle.BodyRestLocal(carLocal) : carLocal;
        Transform BodyParent => vehicle.bodyPivot ? vehicle.bodyPivot : transform;

        void ShowGlass(int p, int s)
        {
            var dmg = vehicle.Damage;
            var sl = slots[s];
            if (glass[p] == Glass.Intact)
            {
                if (decal[p]) decal[p].SetActive(false);
                if (broken[p]) Destroy(broken[p]);
                return;
            }
            // on the glass, tilted with it: the tumblehome measured two hand-widths apart
            int i = Mathf.FloorToInt((sl.glass.z - hullZ0) / hullDz);
            float yLo = sl.glass.y - 0.1f, yHi = sl.glass.y + 0.1f;
            float xLo = Width(i, Mathf.FloorToInt(yLo / hullDy), sl.side > 0), xHi = Width(i, Mathf.FloorToInt(yHi / hullDy), sl.side > 0);
            Vector3 n = new Vector3(sl.side, (xLo - xHi) / 0.2f, 0f).normalized;
            Vector3 at = sl.glass + n * 0.006f;
            Vector3 world = transform.TransformPoint(at);
            Vector3 nw = transform.TransformDirection(n);
            if (glass[p] == Glass.Cracked)
            {
                if (!dmg || !dmg.crackMat) return;
                if (!decal[p])
                {
                    decal[p] = new GameObject("WindowCrack_" + (Panel)p) { layer = Layers.IgnoreRaycast };
                    decal[p].transform.SetParent(BodyParent, false);
                    decal[p].AddComponent<MeshFilter>().sharedMesh = MeshFactory.Quad;
                    var r = decal[p].AddComponent<MeshRenderer>();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.sharedMaterial = dmg.crackMat;
                }
                var t = decal[p].transform;
                t.localPosition = BodyLocal(at + new Vector3(0f, Random.Range(-0.05f, 0.05f), Random.Range(-0.12f, 0.12f)));
                t.localRotation = (vehicle.bodyPivot ? vehicle.BodyRestRot(Quaternion.LookRotation(n, Vector3.up)) : Quaternion.LookRotation(n, Vector3.up)) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                t.localScale = new Vector3(0.42f, 0.42f, 1f);
                decal[p].SetActive(true);
                AudioFX.Play("impact_glass", world, 0.8f, 0.8f, 0.06f, 30f);
                return;
            }
            // shattered: the pane is gone (a depth-only mask over the measured glass cells hides the body's glass there),
            // a jagged rim of crazed cubes stays in the frame, the rest bursts out and falls
            if (decal[p]) decal[p].SetActive(false);
            if (!broken[p]) broken[p] = BuildBrokenWindow(p, s, dmg ? dmg.crackMat : null);
            AudioFX.Play("car_glass_break", world, 1f, Random.Range(0.95f, 1.08f), 0.04f, 50f);
            NoiseSystem.Emit(world, 45f);
            Burst(world, nw);
            vehicle.AddTrauma(0.2f);
        }

        /// <summary>The glass cells of slot s's window: grown from the cell at its glass point over cells whose outer
        /// surface is window glass on that side, kept to that door (the pillars and the screens are not side glass).</summary>
        List<Vector2Int> WindowCells(int s)
        {
            var sl = slots[s];
            byte bit = (byte)(sl.side > 0 ? 1 : 2);
            float eyeY = EyeLocal().y;
            bool Ok(int i, int j)
            {
                if (i < 0 || j < 0 || i >= hullNz || j >= hullNy) return false;
                int k = i * hullNy + j;
                if (hullGlass == null || k >= hullGlass.Length || (hullGlass[k] & bit) == 0) return false;
                float z = hullZ0 + (i + 0.5f) * hullDz, y = (j + 0.5f) * hullDy;
                return Mathf.Abs(z - sl.glass.z) < 0.7f && y > eyeY - 0.55f;
            }
            int si = Mathf.FloorToInt((sl.glass.z - hullZ0) / hullDz), sj = Mathf.FloorToInt(sl.glass.y / hullDy);
            Vector2Int start = new Vector2Int(-1, -1);
            for (int r = 0; r <= 6 && start.x < 0; r++)
                for (int di = -r; di <= r && start.x < 0; di++)
                    for (int dj = -r; dj <= r; dj++)
                        if (Ok(si + di, sj + dj)) { start = new Vector2Int(si + di, sj + dj); break; }
            var cells = new List<Vector2Int>();
            if (start.x < 0) return cells;
            var seen = new HashSet<Vector2Int> { start };
            var open = new Queue<Vector2Int>();
            open.Enqueue(start);
            while (open.Count > 0 && cells.Count < 400)
            {
                var c = open.Dequeue();
                cells.Add(c);
                foreach (var d in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
                {
                    var nb = c + d;
                    if (seen.Contains(nb) || !Ok(nb.x, nb.y)) continue;
                    seen.Add(nb);
                    open.Enqueue(nb);
                }
            }
            return cells;
        }

        GameObject BuildBrokenWindow(int p, int s, Material crack)
        {
            var sl = slots[s];
            var cells = WindowCells(s);
            if (cells.Count < 4)
            {
                // no glass measured there (an old baked grid): a pane the size of a door window round the glass point
                cells.Clear();
                int ci = Mathf.FloorToInt((sl.glass.z - hullZ0) / hullDz), cj = Mathf.FloorToInt(sl.glass.y / hullDy);
                for (int di = -3; di <= 3; di++) for (int dj = -3; dj <= 3; dj++) cells.Add(new Vector2Int(ci + di, cj + dj));
            }
            brokenCells[p] = cells.Count;
            var set = new HashSet<Vector2Int>(cells);
            bool right = sl.side > 0;
            float sx = sl.side;
            // the glass surface at each cell corner: the mean of the cells that share it
            float CornerX(int ci, int cj)
            {
                float sum = 0f; int n = 0;
                for (int a = -1; a <= 0; a++) for (int b = -1; b <= 0; b++)
                    if (set.Contains(new Vector2Int(ci + a, cj + b))) { float w = Width(ci + a, cj + b, right); if (w > 0f) { sum += w; n++; } }
                return n > 0 ? sum / n : Width(ci, cj, right);
            }
            Vector3 Corner(int ci, int cj, float outBy) => BodyLocal(new Vector3(sx * (CornerX(ci, cj) + outBy), cj * hullDy, hullZ0 + ci * hullDz));

            var root = new GameObject("WindowBroken_" + (Panel)p) { layer = Layers.IgnoreRaycast };
            root.transform.SetParent(BodyParent, false);
            // ---- the hole: two depth-only sheets, just outside and just inside the glass, so it is gone from both sides
            if (!holeMat)
            {
                var sh = Resources.Load<Shader>("VehicleGlassHole");
                if (sh) holeMat = new Material(sh) { name = "VehicleGlassHole", renderQueue = 2980 };
            }
            if (holeMat)
            {
                var v = new List<Vector3>(); var tri = new List<int>();
                foreach (float off in new[] { 0.015f, -0.035f })
                    foreach (var c in cells)
                    {
                        int b0 = v.Count;
                        v.Add(Corner(c.x, c.y, off)); v.Add(Corner(c.x + 1, c.y, off)); v.Add(Corner(c.x + 1, c.y + 1, off)); v.Add(Corner(c.x, c.y + 1, off));
                        tri.Add(b0); tri.Add(b0 + 1); tri.Add(b0 + 2); tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 3);
                    }
                var m = new Mesh { name = "GlassHole" };
                m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateBounds();
                var g = new GameObject("Hole") { layer = Layers.IgnoreRaycast };
                g.transform.SetParent(root.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = holeMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
            // ---- the rim: crazed cubes still held by the frame, along the edge of the pane, ragged inwards
            var mat = CrumbMaterial(crack);
            if (mat)
            {
                var rnd = new System.Random(p * 7919 + cells.Count);
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
                foreach (var c in cells)
                {
                    // tempered side glass falls out almost whole: what stays is a ragged sliver of crazed cubes along the
                    // door slot (the bottom edge) and up the lower corners, never a frame of blobs across the pane
                    bool bottom = !set.Contains(c + Vector2Int.down);
                    bool lowCorner = !bottom && !set.Contains(c + Vector2Int.down * 2) && (!set.Contains(c + Vector2Int.left) || !set.Contains(c + Vector2Int.right));
                    if (!bottom && !(lowCorner && rnd.NextDouble() < 0.5)) continue;
                    if (rnd.NextDouble() < 0.15) continue;                              // gaps along the sill
                    float cz = hullZ0 + (c.x + 0.5f) * hullDz, cy = (c.y + 0.2f) * hullDy;
                    float cx = sx * (Width(c.x, c.y, right) + 0.004f + (float)rnd.NextDouble() * 0.002f);
                    float len = 0.11f * (0.8f + 0.5f * (float)rnd.NextDouble()), tall = 0.022f + 0.03f * (float)rnd.NextDouble();
                    float ang = ((float)rnd.NextDouble() - 0.5f) * 0.35f;                // nearly level, a little ragged
                    Vector3 du = new Vector3(0f, Mathf.Sin(ang), Mathf.Cos(ang)) * len * 0.5f, dv = new Vector3(0f, Mathf.Cos(ang), -Mathf.Sin(ang)) * tall * 0.5f;
                    Vector3 ctr = new Vector3(cx, cy, cz);
                    int b0 = v.Count;
                    v.Add(BodyLocal(ctr - du - dv)); v.Add(BodyLocal(ctr + du - dv)); v.Add(BodyLocal(ctr + du + dv)); v.Add(BodyLocal(ctr - du + dv));
                    uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                    tri.Add(b0); tri.Add(b0 + 1); tri.Add(b0 + 2); tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 3);
                }
                if (v.Count > 0)
                {
                    var m = new Mesh { name = "GlassRim" };
                    m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
                    var g = new GameObject("Rim") { layer = Layers.IgnoreRaycast };
                    g.transform.SetParent(root.transform, false);
                    g.AddComponent<MeshFilter>().sharedMesh = m;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                }
            }
            return root;
        }

        /// <summary>A ragged patch of tempered-glass crumbs, about 1 cm cubes in a crazed sheet with the gaps dark, clear
        /// round its edge (drawn once in code). Drawn before the hole mask, so the mask never hides it.</summary>
        static Material CrumbMaterial(Material crack)
        {
            if (crumbMat) return crumbMat;
            if (!crack) return null;
            const int S = 128, G = 18;       // 18 x 18 crumbs across a patch of about 9 cm
            crumbTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "GlassCrumbs" };
            var rnd = new System.Random(11);
            var seed = new Vector2[G * G];
            var shade = new float[G * G];
            for (int k = 0; k < seed.Length; k++) { seed[k] = new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble()); shade[k] = (float)rnd.NextDouble(); }
            float[] jag = new float[48];
            for (int k = 0; k < jag.Length; k++) jag[k] = 0.36f + (float)rnd.NextDouble() * 0.12f;      // a rounded, ragged patch (stretched into a sliver)
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    // a ragged blob: radius varies round the centre
                    float ang = Mathf.Atan2(v - 0.5f, u - 0.5f) / (2f * Mathf.PI) + 0.5f;
                    float a0 = ang * jag.Length; int ai = (int)a0 % jag.Length;
                    float rad = Mathf.Lerp(jag[ai], jag[(ai + 1) % jag.Length], a0 - Mathf.Floor(a0));
                    float dist = new Vector2(u - 0.5f, v - 0.5f).magnitude;
                    if (dist > rad) { px[y * S + x] = new Color32(0, 0, 0, 0); continue; }
                    // jittered-grid cells: the nearest two seeds give the cube edges
                    float gx = u * G, gy = v * G;
                    int ix = (int)gx, iy = (int)gy;
                    float d1 = 9f, d2 = 9f; int near = 0;
                    for (int oy = -1; oy <= 1; oy++)
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int cx = ix + ox, cy = iy + oy;
                            if (cx < 0 || cy < 0 || cx >= G || cy >= G) continue;
                            int k = cy * G + cx;
                            float dx = cx + seed[k].x - gx, dy = cy + seed[k].y - gy;
                            float dd = dx * dx + dy * dy;
                            if (dd < d1) { d2 = d1; d1 = dd; near = k; } else if (dd < d2) d2 = dd;
                        }
                    float edge = Mathf.Sqrt(d2) - Mathf.Sqrt(d1);           // 0 on a crack between cubes
                    float crackLine = Mathf.Clamp01(1f - edge / 0.12f);
                    float fade = Mathf.Clamp01((rad - dist) / 0.06f);
                    // a cube face catches the light by its tilt; the cracks between are dark
                    float face = 0.34f + 0.3f * shade[near];
                    float lum = Mathf.Lerp(face, 0.1f, crackLine);
                    byte c8 = (byte)(255 * lum);
                    px[y * S + x] = new Color32(c8, (byte)Mathf.Min(255, c8 + 8), (byte)Mathf.Min(255, c8 + 5), (byte)(255 * fade * Mathf.Lerp(0.42f, 0.78f, crackLine)));
                }
            crumbTex.SetPixels32(px);
            crumbTex.Apply(true, false);
            crumbMat = new Material(crack) { name = "GlassCrumbs", renderQueue = 2970 };
            crumbMat.SetTexture("_BaseMap", crumbTex);
            crumbMat.SetColor("_BaseColor", new Color(0.64f, 0.74f, 0.7f, 1f));        // tempered glass is green at the edge
            crumbMat.SetFloat("_Smoothness", 0.85f);
            return crumbMat;
        }

        /// <summary>Glass cubes bursting out of the frame and falling, some into the cabin.</summary>
        void Burst(Vector3 at, Vector3 outward)
        {
            if (!shards)
            {
                var g = new GameObject("GlassShards");
                g.transform.SetParent(transform, false);
                shards = g.AddComponent<ParticleSystem>();
                shards.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = shards.main;
                main.playOnAwake = false; main.loop = false; main.duration = 0.2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 2.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.013f);      // tempered glass breaks into ~1 cm cubes
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = 1f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.7f, 0.68f, 0.75f), new Color(0.88f, 0.93f, 0.92f, 0.9f));
                main.maxParticles = 160;
                var fade = shards.colorOverLifetime; fade.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
                fade.color = grad;
                var em = shards.emission; em.enabled = true; em.rateOverTime = 0f;
                var sh = shards.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(0.7f, 0.35f, 0.02f);
                var col = shards.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.dampen = 0.6f; col.bounce = 0.15f; col.lifetimeLoss = 0f;
                col.collidesWith = Layers.WorldMask;
                var r = shards.GetComponent<ParticleSystemRenderer>();
                var dmg = vehicle.Damage;
                if (dmg && dmg.crackMat) { var m = new Material(dmg.crackMat) { name = "GlassBits" }; m.SetTexture("_BaseMap", null); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.95f); r.sharedMaterial = m; }
                r.renderMode = ParticleSystemRenderMode.Billboard;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            shards.transform.SetPositionAndRotation(at, Quaternion.LookRotation(outward, transform.up));
            shards.Emit(new ParticleSystem.EmitParams { applyShapeToPosition = true }, 90);
        }

        void OnDisable() => ReleaseAll();
    }

    /// <summary>
    /// The zombies stream's car siege (ICarSiege, rw2-zombies ZOM4) answered by the driven car's VehicleZombies: its
    /// measured places, glass states, exposure and push-out. Registered as Zombie.CarSiege when the game starts, so
    /// the zombies stream's SimpleCarSiege is only the fallback for a car without VehicleZombies.
    /// </summary>
    public sealed class VehicleCarSiege : ICarSiege
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => Zombie.CarSiege = new VehicleCarSiege();

        public Vehicle CarFor(Zombie z) => Vehicle.Driven && Vehicle.Driven.Zombies ? Vehicle.Driven : null;

        public bool Claim(Zombie z, Vehicle car, CarSlotWish wish, out int slot, out Vector3 stand, out Vector3 face)
        {
            slot = -1; stand = face = car ? car.transform.position : Vector3.zero;
            return car && car.Zombies && car.Zombies.ClaimFor(z, wish, out slot, out stand, out face);
        }

        public void Release(Zombie z, Vehicle car) { if (car && car.Zombies) car.Zombies.ReleaseFor(z); }

        public void Strike(Zombie z, Vehicle car, in CarBlow blow) { if (car && car.Zombies) car.Zombies.Blow(z, blow); }
    }
}

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The building audit (MAP010, ninth playtest items 13 and 16). The owner found flat green and white panels, a
    /// display board across a doorway, a partition wall standing in a door, planks floating off a wall and pieces
    /// sticking out of walls. Every check here measures what is drawn or what collides, over every building:
    /// <list type="bullet">
    /// <item>flat faces: triangles of at least 0.25 m² (two make a 0.5 m² face) drawn with a material that has no
    /// texture at all (not glass, lamps, water or anything emissive or transparent);</item>
    /// <item>doors: a grid of rays through every walk-through opening must meet neither a collider nor a drawn mesh;</item>
    /// <item>boards: every thin box piece (planks, boards, panels, at most 7 cm thick and 0.5 m long) must touch another
    /// drawn surface within 1.5 cm at both of its ends;</item>
    /// <item>colliders: no collider may stand more than 5 cm outside the outer wall planes of its building (the drawn
    /// shell for the building kit, the registered footprint for the sections' own buildings).</item>
    /// </list>
    /// Builders mark what the audit cannot infer: <c>AuditDoor &lt;building&gt;</c> nodes (position = bottom centre of the
    /// opening on the wall's centre plane, forward = out of the building, scale = width, height, wall thickness) and
    /// <c>AuditBuilding &lt;name&gt;</c> nodes (position = centre of the floor, scale = outer width, wall height, outer depth).
    /// Morriston's houses carry their "DoorMarker" (the front door line) instead.
    /// </summary>
    public static class BuildingAudit
    {
        public const int ProbeLayer = 31;
        public const float FlatTriangle = 0.25f;
        public const float Gap = 0.015f;
        public const float Protrude = 0.05f;

        public sealed class Report
        {
            public int buildings, footprints, flatFaces, flatFacesElsewhere, doors, doorsBlockedSolid, doorsBlockedDrawn, boards, boardsFloating,
                colliders, collidersProtruding, doorsBelowGround, unreadable;
            public readonly Dictionary<string, int> flatBy = new Dictionary<string, int>();
            public readonly Dictionary<string, int> floatingBy = new Dictionary<string, int>();
            public readonly Dictionary<string, int> blockedBy = new Dictionary<string, int>();
            public readonly Dictionary<string, int> invisibleBy = new Dictionary<string, int>();
            public int collidersFaceChecked, collidersInvisible;
            /// <summary>Rework 3b: thin sheets hung on the interiors' walls, and those not on a wall at every corner.</summary>
            public int panels, panelsOffWall;
            public readonly Dictionary<string, int> panelsOffBy = new Dictionary<string, int>();
            /// <summary>The first flagged sheets, for photos: the sheet's middle, the way to its room and the free room there.</summary>
            public readonly List<(Vector3 at, Vector3 room, float free)> panelSpots = new List<(Vector3, Vector3, float)>();
            /// <summary>Meshes the flat-face check could not read, by mesh name (an imported model without Read/Write).</summary>
            public readonly Dictionary<string, int> unreadableBy = new Dictionary<string, int>();
            public readonly List<string> notes = new List<string>();
            public int noteLimit = 60;
            readonly Dictionary<string, int> perKind = new Dictionary<string, int>();

            /// <summary>At most a third of the limit per kind of finding (doors, boards, colliders), so one kind
            /// can't hide the others.</summary>
            public void Note(string s)
            {
                string kind = s.Split(' ')[0];
                perKind.TryGetValue(kind, out int n);
                if (n >= Mathf.Max(5, noteLimit / 3) || notes.Count >= noteLimit) return;
                perKind[kind] = n + 1;
                notes.Add(s);
            }

            public string FloatingList()
            {
                var keys = new List<string>(floatingBy.Keys);
                keys.Sort((a, b) => floatingBy[b].CompareTo(floatingBy[a]));
                var sb = new StringBuilder();
                for (int i = 0; i < keys.Count && i < 40; i++) sb.Append($"\n  {floatingBy[keys[i]]} x {keys[i]}");
                return sb.ToString();
            }

            public string Summary()
            {
                var sb = new StringBuilder();
                sb.Append($"buildings {buildings} (+{footprints} section footprints); flat faces >= 0.5 m2: {flatFaces} on buildings ({flatFacesElsewhere} elsewhere in the sections); ");
                sb.Append($"doors {doors}, blocked by a collider {doorsBlockedSolid}, by a drawn mesh {doorsBlockedDrawn}, below the ground outside {doorsBelowGround}; ");
                sb.Append($"boards {boards}, floating {boardsFloating}; colliders {colliders}, sticking out > 5 cm {collidersProtruding}");
                if (unreadable > 0) sb.Append($"; unreadable meshes skipped {unreadable}");
                sb.Append($"; colliders face-checked {collidersFaceChecked}, with nothing drawn on any face {collidersInvisible}");
                if (invisibleBy.Count > 0)
                {
                    sb.Append(" (by building type:");
                    foreach (var kv in invisibleBy) sb.Append($" {kv.Key} {kv.Value}");
                    sb.Append(")");
                }
                if (blockedBy.Count > 0)
                {
                    sb.Append("; blocked doors by building type:");
                    foreach (var kv in blockedBy) sb.Append($" {kv.Key} {kv.Value}");
                }
                sb.Append($"; panels hung on interior walls {panels}, off the wall or over an opening {panelsOffWall}");
                if (panelsOffBy.Count > 0)
                {
                    sb.Append(" (by part:");
                    foreach (var kv in panelsOffBy) sb.Append($" {kv.Key} {kv.Value}");
                    sb.Append(")");
                }
                return sb.ToString();
            }

            /// <summary>Flat faces on buildings summed by the part they belong to (the holder's name: Locker, Fridge...).</summary>
            public string FlatKinds()
            {
                var kinds = new Dictionary<string, int>();
                foreach (var kv in flatBy)
                {
                    if (kv.Key.StartsWith("(not a building)")) continue;
                    var path = kv.Key.Substring(0, kv.Key.LastIndexOf(" [") > 0 ? kv.Key.LastIndexOf(" [") : kv.Key.Length).Split('/');
                    string k = path.Length >= 2 && path[path.Length - 1] == "_Combined" ? path[path.Length - 2] : path[path.Length - 1];
                    kinds.TryGetValue(k, out int n);
                    kinds[k] = n + kv.Value;
                }
                var keys = new List<string>(kinds.Keys);
                keys.Sort((a, b) => kinds[b].CompareTo(kinds[a]));
                var sb = new StringBuilder();
                for (int i = 0; i < keys.Count && i < 30; i++) sb.Append($" {keys[i]} {kinds[keys[i]]};");
                return sb.ToString();
            }

            /// <summary>The meshes the flat-face check skipped as unreadable, most common first.</summary>
            public string UnreadableList()
            {
                var keys = new List<string>(unreadableBy.Keys);
                keys.Sort((a, b) => unreadableBy[b].CompareTo(unreadableBy[a]));
                var sb = new StringBuilder();
                for (int i = 0; i < keys.Count && i < 25; i++) sb.Append($" {keys[i]} {unreadableBy[keys[i]]};");
                return sb.ToString();
            }

            public string FlatList()
            {
                var keys = new List<string>(flatBy.Keys);
                keys.Sort((a, b) => flatBy[b].CompareTo(flatBy[a]));
                var sb = new StringBuilder();
                for (int i = 0; i < keys.Count && i < 40; i++) sb.Append($"\n  {flatBy[keys[i]]} x {keys[i]}");
                return sb.ToString();
            }
        }

        /// <summary>True for a material that draws one flat colour: no texture of any kind, not glass, light, water or
        /// anything transparent.</summary>
        public static bool IsFlat(Material m)
        {
            if (!m) return false;
            string n = m.name.ToUpperInvariant();
            foreach (var k in new[] { "GLASS", "WINDOW", "WATER", "LAMP", "FLAME", "SODIUM", "BEACON", "NEON", "LIGHT", "GLOW", "BULB", "LENS", "AVIATION", "SCREEN", "MIRROR", "SKY" })
                if (n.Contains(k)) return false;
            if (m.IsKeywordEnabled("_EMISSION")) return false;
            if (m.renderQueue >= 2450) return false;
            if (m.HasProperty("_Emission") && m.GetFloat("_Emission") > 0.01f) return false;
            foreach (var id in m.GetTexturePropertyNameIDs())
                if (m.GetTexture(id)) return false;
            return true;
        }

        /// <summary>For builders: marks a walk-through opening for the audit (bottom centre on the wall's centre plane,
        /// facing out; scale = width, height, wall thickness). An empty node, kept by the sections (they are not merged).</summary>
        public static GameObject MarkDoor(Transform parent, Vector3 localBottomCentre, Quaternion localFacing, float width, float height, float wall, string label)
        {
            var go = new GameObject("AuditDoor " + label);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localBottomCentre;
            go.transform.localRotation = localFacing;
            go.transform.localScale = new Vector3(width, height, wall);
            go.AddComponent<AuditMarker>();
            return go;
        }

        /// <summary>A merged world material that picks its photo surface per vertex (ZS/Toon: vertex colour + layer array,
        /// alpha = layer); glossy twins (glass, mirrors: smoothness 0.5 and up) are left out.</summary>
        static bool IsLayeredByVertex(Material m)
        {
            if (!m || !m.HasProperty("_UseVertexColor") || !m.HasProperty("_HasDetail")) return false;
            if (m.GetFloat("_UseVertexColor") < 0.5f || m.GetFloat("_HasDetail") < 0.5f) return false;
            if (m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") >= 0.5f) return false;
            if (m.HasProperty("_SpecStrength") && m.GetFloat("_SpecStrength") >= 0.5f) return false;
            return m.renderQueue < 2450;
        }

        /// <summary>A vertex with no surface layer (alpha 1) and a colour that isn't near black.</summary>
        static bool FlatVertex(Color c) => c.a > 0.99f && (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) >= 0.05f;

        static bool ProbeWorthy(Renderer r)
        {
            if (!r || !r.enabled || r is not MeshRenderer) return false;
            foreach (var m in r.sharedMaterials)
            {
                if (!m) continue;
                string n = m.name.ToUpperInvariant();
                if (n.Contains("GRIME") || n.Contains("DECAL") || n.Contains("GRAFFITI")) return false;
                if (m.renderQueue >= 2450) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ probes (drawn meshes as colliders)
        sealed class Probes
        {
            readonly Dictionary<Renderer, MeshCollider> made = new Dictionary<Renderer, MeshCollider>();
            readonly List<GameObject> objs = new List<GameObject>();
            public int Count => made.Count;
            public MeshCollider Get(Renderer r) => r && made.TryGetValue(r, out var mc) ? mc : null;

            public void Add(Renderer r)
            {
                if (made.ContainsKey(r) || !ProbeWorthy(r)) return;
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) { made[r] = null; return; }
                var go = new GameObject("AuditProbe") { layer = ProbeLayer, hideFlags = HideFlags.DontSave };
                go.transform.SetParent(r.transform, false);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                made[r] = mc;
                objs.Add(go);
            }

            public void Clear()
            {
                foreach (var go in objs) if (go) Object.DestroyImmediate(go);
                objs.Clear(); made.Clear();
            }
        }

        // ------------------------------------------------------------------ entry
        /// <summary>Audits every building under the given roots. <paramref name="boardSample"/> limits the board check
        /// for kit buildings (their pieces come from one tested kit; thousands of houses would take minutes).</summary>
        public static Report Run(IList<Transform> roots, int boardSample = 80, int noteLimit = 60)
        {
            var rep = new Report { noteLimit = noteLimit };
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            var probes = new Probes();
            try
            {
                Physics.SyncTransforms();
                var kitBuildings = new List<Transform>();
                var footprints = new List<Transform>();
                var auditDoors = new List<Transform>();
                var doorMarkers = new List<Transform>();
                var renderers = new List<Renderer>();
                foreach (var root in roots)
                {
                    if (!root) continue;
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith("AuditBuilding")) footprints.Add(t);
                        else if (t.name.StartsWith("AuditDoor")) auditDoors.Add(t);
                        else if (t.name == "DoorMarker" && t.parent) doorMarkers.Add(t);
                        else if (t.GetComponent<LODGroup>() && (t.Find("LOD0") || t.Find("DoorMarker"))) kitBuildings.Add(t);
                    }
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) renderers.Add(r);
                }
                kitBuildings.Sort((a, b) => string.CompareOrdinal(Path(a), Path(b)));
                rep.buildings = kitBuildings.Count;
                rep.footprints = footprints.Count;

                // a section building's own meshes: the renderers of its holder ("AuditBuilding <holder> <label>") near it
                bool OfFootprint(Renderer r, Transform f)
                {
                    var parts = f.name.Split(' ');
                    if (parts.Length < 2 || !r.transform.parent || r.transform.parent.name != parts[1]) return false;
                    var s = f.lossyScale;
                    return r.bounds.Intersects(new Bounds(f.position + Vector3.up * s.y * 0.5f, new Vector3(s.x + s.z, s.y + 2f, s.x + s.z) + Vector3.one * 2f));
                }
                var kitSet = new HashSet<Transform>(kitBuildings);
                bool InBuilding(Renderer r)
                {
                    for (var t = r.transform; t; t = t.parent) if (kitSet.Contains(t)) return true;
                    foreach (var f in footprints) if (OfFootprint(r, f)) return true;
                    return false;
                }
                FlatFaces(renderers, rep, InBuilding);
                Doors(auditDoors, doorMarkers, probes, rep);
                // boards: every section building (its own holder's meshes) and a sample of the kit's
                var boardRenderers = new List<Renderer>();
                foreach (var f in footprints)
                    foreach (var r in renderers)
                        if (r && OfFootprint(r, f)) boardRenderers.Add(r);
                for (int i = 0; i < kitBuildings.Count && i < boardSample; i++)
                    foreach (var r in kitBuildings[i].GetComponentsInChildren<MeshRenderer>())
                        if (IsLod0(r, kitBuildings[i])) boardRenderers.Add(r);
                var seen = new HashSet<Renderer>(boardRenderers);
                boardRenderers = new List<Renderer>(seen);
                foreach (var f in footprints) foreach (var r in renderers) if (r && Inside(f, r.bounds.center, 6f)) probes.Add(r);
                foreach (var r in boardRenderers) probes.Add(r);
                Physics.SyncTransforms();
                Boards(boardRenderers, probes, rep);
                // what is drawn near each building, for its colliders' faces (a petrol pump's mesh can sit under a
                // sibling of the building that holds its collider)
                var grid = new Dictionary<Vector2Int, List<Renderer>>();
                foreach (var r in renderers)
                {
                    if (!r || !ProbeWorthy(r) || !NearLevel(r)) continue;
                    var bb = r.bounds;
                    if (bb.size.magnitude > 200f) continue;
                    for (int x = Mathf.FloorToInt(bb.min.x / GridCell); x <= Mathf.FloorToInt(bb.max.x / GridCell); x++)
                    for (int z = Mathf.FloorToInt(bb.min.z / GridCell); z <= Mathf.FloorToInt(bb.max.z / GridCell); z++)
                    {
                        var k = new Vector2Int(x, z);
                        if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Renderer>();
                        l.Add(r);
                    }
                }
                Colliders(kitBuildings, footprints, roots, grid, rep);
                // the door and board probes would hold a sheet up by its own mesh: the panels make their own
                probes.Clear();
                Physics.SyncTransforms();
                WallPanels(kitBuildings, rep);
            }
            finally
            {
                probes.Clear();
                Physics.queriesHitBackfaces = backfaces;
                Physics.SyncTransforms();
            }
            return rep;
        }

        static string Path(Transform t)
        {
            string s = t.name;
            for (int i = 0; i < 3 && t.parent; i++) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }

        static bool IsLod0(Renderer r, Transform building)
        {
            var lg = building.GetComponent<LODGroup>();
            if (!lg) return true;
            var lods = lg.GetLODs();
            if (lods.Length == 0) return true;
            foreach (var x in lods[0].renderers) if (x == r) return true;
            // renderers outside the LOD group (interiors, signs) count as near detail
            foreach (var l in lods) foreach (var x in l.renderers) if (x == r) return false;
            return true;
        }

        /// <summary>Is a world point inside a footprint marker's box (expanded by <paramref name="pad"/>)?</summary>
        static bool Inside(Transform f, Vector3 p, float pad)
        {
            var l = f.InverseTransformPoint(p);
            var s = f.lossyScale;
            // the marker's scale is its size: InverseTransformPoint divides by it, so work in metres
            l = Vector3.Scale(l, s);
            return Mathf.Abs(l.x) <= s.x * 0.5f + pad && Mathf.Abs(l.z) <= s.z * 0.5f + pad && l.y >= -pad && l.y <= s.y + pad + 3f;
        }

        // ------------------------------------------------------------------ flat faces
        static void FlatFaces(List<Renderer> renderers, Report rep, System.Func<Renderer, bool> inBuilding)
        {
            foreach (var r in renderers)
            {
                if (!r || !r.enabled) continue;
                var mats = r.sharedMaterials;
                bool any = false;
                foreach (var m in mats) if (IsFlat(m) || IsLayeredByVertex(m)) { any = true; break; }
                if (!any) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                if (!mesh.isReadable)
                {
                    rep.unreadable++;
                    rep.unreadableBy.TryGetValue(mesh.name, out int u);
                    rep.unreadableBy[mesh.name] = u + 1;
                    continue;
                }
                var v = mesh.vertices;
                Color[] col = null;
                var l2w = r.transform.localToWorldMatrix;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    bool flatMat = IsFlat(mats[s]), byVertex = !flatMat && IsLayeredByVertex(mats[s]) && NearLevel(r);
                    if (!flatMat && !byVertex) continue;
                    if (byVertex && col == null) { col = mesh.colors; if (col == null || col.Length != v.Length) { col = null; continue; } }
                    var tri = mesh.GetTriangles(s);
                    int big = 0;
                    for (int i = 0; i + 2 < tri.Length; i += 3)
                    {
                        // tenth playtest (the yellow notice in a shop's staff room): the kit and the interiors are merged into
                        // one layered material, and a part with no surface layer (DetailRules None: vertex alpha 1) draws
                        // its vertex colour flat. Count those faces unless they are dark (backings, glass, screens read as
                        // shadow): linear luma under 0.05, about sRGB 0.25
                        if (byVertex && !(FlatVertex(col[tri[i]]) && FlatVertex(col[tri[i + 1]]) && FlatVertex(col[tri[i + 2]]))) continue;
                        Vector3 a = l2w.MultiplyPoint3x4(v[tri[i]]), b = l2w.MultiplyPoint3x4(v[tri[i + 1]]), c = l2w.MultiplyPoint3x4(v[tri[i + 2]]);
                        if (Vector3.Cross(b - a, c - a).magnitude * 0.5f >= FlatTriangle) big++;
                    }
                    if (big == 0) continue;
                    // two triangles make one face
                    int faces = (big + 1) / 2;
                    bool inB = inBuilding(r);
                    if (inB) rep.flatFaces += faces; else rep.flatFacesElsewhere += faces;
                    string key = $"{(inB ? "" : "(not a building) ")}{Path(r.transform.parent ? r.transform.parent : r.transform)} [{mats[s].name}]";
                    rep.flatBy.TryGetValue(key, out int n);
                    rep.flatBy[key] = n + faces;
                }
            }
        }

        // ------------------------------------------------------------------ doors
        static void Doors(List<Transform> auditDoors, List<Transform> markers, Probes probes, Report rep)
        {
            var list = new List<(Transform t, Transform building, float w, float h, float depth, string name)>();
            foreach (var d in auditDoors)
            {
                var s = d.localScale;
                list.Add((d, null, s.x, s.y, Mathf.Max(0.1f, s.z), d.name));
            }
            foreach (var m in markers)
            {
                var house = m.parent;
                string n = house.name;
                bool open = n.StartsWith("Terrace_Open") || n.StartsWith("Safehouse") || n.StartsWith("Shop_") || n.StartsWith("Bungalow");
                if (!open && !house.Find("Furniture")) continue;
                // the kit's enterable doorway: 1.35 m wide (1.1 checked, so narrower old-kit doors read right), 2.0 m
                // clear under its transom (the fanlight sits above it), in a 0.35 m front wall; the marker is on the
                // front line, the wall's middle 0.175 m behind it
                list.Add((m, house, 1.1f, 2.0f, 0.35f, n));
            }
            foreach (var (t, building, w, h, depth, name) in list)
            {
                rep.doors++;
                Vector3 fwd = t.forward, right = t.right, up = Vector3.up;
                Vector3 c = building ? t.position - fwd * 0.175f : t.position;
                // drawn meshes near the doorway become probes
                foreach (var col in Physics.OverlapBox(c + up * h * 0.5f, new Vector3(w * 0.5f + 0.3f, h * 0.5f + 0.3f, depth * 0.5f + 1f), t.rotation, ~0, QueryTriggerInteraction.Ignore))
                {
                    var r = col.GetComponentInParent<Renderer>();
                    if (r && NearLevel(r)) probes.Add(r);
                }
                foreach (var r in NearbyRenderers(c, 4f, building)) probes.Add(r);
                Physics.SyncTransforms();
                float half = Mathf.Max(0.05f, w * 0.5f - 0.15f);
                string solid = null, drawn = null;
                // the opening itself and 25 cm either side of the wall: a door leaf standing open in the hall further in
                // is not in the doorway (the first version looked 0.6 m in and flagged 535 open leaves)
                float reach = depth * 0.5f + 0.25f;
                foreach (float x in new[] { -half, 0f, half })
                foreach (float y in new[] { 0.45f, 1.05f, Mathf.Max(1.2f, h - 0.2f) })
                foreach (int sgn in new[] { 1, -1 })
                {
                    Vector3 o = c + right * x + up * y + fwd * (reach * sgn);
                    Vector3 dir = -fwd * sgn;
                    if (solid == null && Physics.Raycast(o, dir, out var hs, reach * 2f, Layers.WorldMask, QueryTriggerInteraction.Ignore) && hs.normal.y < 0.7f && !(hs.collider is TerrainCollider))
                        solid = $"{hs.collider.name} at {hs.point}";
                    if (drawn == null && Physics.Raycast(o, dir, out var hd, reach * 2f, 1 << ProbeLayer, QueryTriggerInteraction.Ignore) && hd.normal.y < 0.7f)
                        drawn = $"{Path(hd.collider.transform.parent)} at {hd.point}";
                }
                if (solid != null) { rep.doorsBlockedSolid++; rep.Note($"door {name} at {c}: a collider stands in it ({solid})"); }
                if (drawn != null) { rep.doorsBlockedDrawn++; rep.Note($"door {name} at {c}: a drawn mesh crosses it ({drawn})"); }
                if (solid != null || drawn != null)
                {
                    string kind = name.Replace("AuditDoor ", "").Split('_', ' ', '(')[0];
                    rep.blockedBy.TryGetValue(kind, out int nb);
                    rep.blockedBy[kind] = nb + 1;
                }
                // the ground just outside must not stand above the door's threshold (a door "under the pavement")
                if (building)
                {
                    Vector3 outside = t.position + fwd * 0.9f + up * 3f;
                    float ground = float.MinValue;
                    foreach (var hit in Physics.RaycastAll(outside, Vector3.down, 6f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                        if (!hit.collider.transform.IsChildOf(building)) ground = Mathf.Max(ground, hit.point.y);
                    if (ground > building.position.y + 0.25f)
                    {
                        rep.doorsBelowGround++;
                        rep.Note($"door {name} at {c}: the ground outside is {ground - building.position.y:0.00} m above the floor");
                    }
                }
            }
        }

        static IEnumerable<Renderer> NearbyRenderers(Vector3 c, float radius, Transform building)
        {
            if (building)
            {
                foreach (var r in building.GetComponentsInChildren<MeshRenderer>())
                    if (IsLod0(r, building)) yield return r;
                yield break;
            }
            // the sections' merged meshes: any renderer whose bounds come within reach
            var probe = new Bounds(c, Vector3.one * radius * 2f);
            // (only what is drawn up close: a kit building's far levels are boxes with no door in them, and the first
            // after-audit flagged 71 riverside doorways on their LOD2 meshes)
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r && r.gameObject.layer != ProbeLayer && r.bounds.Intersects(probe) && r.bounds.size.magnitude < 400f && NearLevel(r)) yield return r;
        }

        /// <summary>False for a renderer that only a LOD group's farther levels draw.</summary>
        static bool NearLevel(Renderer r)
        {
            var lg = r.GetComponentInParent<LODGroup>();
            return !lg || IsLod0(r, lg.transform);
        }

        // ------------------------------------------------------------------ boards
        static void Boards(List<Renderer> renderers, Probes probes, Report rep)
        {
            foreach (var r in renderers)
            {
                if (!ProbeWorthy(r)) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                if (!mesh.isReadable) { rep.unreadable++; continue; }
                // a board's own merged mesh can't support it: its probe is off while its boards are checked
                var own = probes.Get(r);
                if (own) { own.enabled = false; Physics.SyncTransforms(); }
                try { BoardsOf(r, mesh, rep); }
                finally { if (own) { own.enabled = true; Physics.SyncTransforms(); } }
            }
        }

        static void BoardsOf(Renderer r, Mesh mesh, Report rep)
        {
            {
                var v = mesh.vertices; var nrm = mesh.normals; var tri = mesh.triangles;
                if (nrm == null || nrm.Length != v.Length) return;
                // pieces: vertices welded by position (1 mm), joined by triangles
                var weld = new Dictionary<Vector3Int, int>();
                var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 1000f), Mathf.RoundToInt(v[i].y * 1000f), Mathf.RoundToInt(v[i].z * 1000f));
                    if (!weld.TryGetValue(k, out int w)) { w = weld.Count; weld[k] = w; }
                    id[i] = w;
                }
                var parent = new int[weld.Count];
                for (int i = 0; i < parent.Length; i++) parent[i] = i;
                int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    int a = Find(id[tri[i]]), b = Find(id[tri[i + 1]]), c = Find(id[tri[i + 2]]);
                    parent[b] = a; parent[Find(c)] = a;
                }
                // also join faces of one box: Geo boxes have unshared corners, so join by triangles' vertex runs of 4
                var groups = new Dictionary<int, List<int>>();
                for (int i = 0; i < v.Length; i++)
                {
                    int g = Find(id[i]);
                    if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<int>();
                    l.Add(i);
                }
                var l2w = r.transform.localToWorldMatrix;
                foreach (var g in groups.Values)
                {
                    if (g.Count < 8 || g.Count > 64) continue;
                    // the box's axes from its face normals
                    var axes = new List<Vector3>();
                    foreach (int i in g)
                    {
                        var n = l2w.MultiplyVector(nrm[i]).normalized;
                        bool found = false;
                        foreach (var a in axes) if (Mathf.Abs(Vector3.Dot(a, n)) > 0.995f) { found = true; break; }
                        if (!found) axes.Add(n);
                    }
                    if (axes.Count != 3) continue;
                    if (Mathf.Abs(Vector3.Dot(axes[0], axes[1])) > 0.02f || Mathf.Abs(Vector3.Dot(axes[0], axes[2])) > 0.02f || Mathf.Abs(Vector3.Dot(axes[1], axes[2])) > 0.02f) continue;
                    var mn = new float[3]; var mx = new float[3];
                    for (int k = 0; k < 3; k++) { mn[k] = float.MaxValue; mx[k] = float.MinValue; }
                    foreach (int i in g)
                    {
                        var p = l2w.MultiplyPoint3x4(v[i]);
                        for (int k = 0; k < 3; k++) { float d = Vector3.Dot(p, axes[k]); mn[k] = Mathf.Min(mn[k], d); mx[k] = Mathf.Max(mx[k], d); }
                    }
                    var idx = new[] { 0, 1, 2 };
                    System.Array.Sort(idx, (p, q) => (mx[p] - mn[p]).CompareTo(mx[q] - mn[q]));
                    int it = idx[0], im = idx[1], il = idx[2];
                    float ht = (mx[it] - mn[it]) * 0.5f, hm = (mx[im] - mn[im]) * 0.5f, hl = (mx[il] - mn[il]) * 0.5f;
                    if (ht * 2f > 0.07f || hl * 2f < 0.5f || hm * 2f < 0.06f) continue;
                    Vector3 T = axes[it], M = axes[im], Lx = axes[il];
                    Vector3 centre = T * ((mn[it] + mx[it]) * 0.5f) + M * ((mn[im] + mx[im]) * 0.5f) + Lx * ((mn[il] + mx[il]) * 0.5f);
                    rep.boards++;
                    // rays start inside the board (its own probe is switched off) and leave through a face: a surface
                    // flush with that face, or up to Gap beyond it, is a support; so is one the board is sunk into a little
                    const int mask = 1 << ProbeLayer | Layers.WorldMask;
                    // an end is held if anything touches the board within its last quarter (at most 0.6 m): a bench seat
                    // on legs set in from its ends, a deck past its last post, a plank across a window nailed to the jamb
                    float region = Mathf.Min(0.6f, hl * 0.5f);
                    bool EndSupported(float s)
                    {
                        for (float back = 0.02f; back <= region + 0.001f; back += 0.025f)
                        {
                            float along = Mathf.Max(0f, hl - back);
                            Vector3 e = centre + Lx * (s * along);
                            foreach (float mo in new[] { -0.8f, 0f, 0.8f })
                            {
                                Vector3 p = e + M * (mo * hm);
                                foreach (int sg in new[] { 1, -1 })
                                    if (Physics.Raycast(p, T * sg, ht + Gap, mask, QueryTriggerInteraction.Ignore)) return true;
                            }
                            // resting on, or let into, something along an edge
                            float im = Mathf.Min(hm, 0.05f);
                            foreach (int sg in new[] { 1, -1 })
                                if (Physics.Raycast(e + M * (sg * (hm - im)), M * sg, im + Gap, mask, QueryTriggerInteraction.Ignore)) return true;
                            // passing through something (a rail through a post): a short ray along the board meets its faces
                            foreach (int sg in new[] { 1, -1 })
                                if (Physics.Raycast(e, Lx * sg, 0.05f, mask, QueryTriggerInteraction.Ignore)) return true;
                        }
                        // butting into something at its end
                        float il = Mathf.Min(hl, 0.05f);
                        foreach (float mo in new[] { -0.8f, 0f, 0.8f })
                            if (Physics.Raycast(centre + M * (mo * hm) + Lx * (s * (hl - il)), Lx * s, il + Gap, mask, QueryTriggerInteraction.Ignore)) return true;
                        return false;
                    }
                    bool a0 = EndSupported(1f), a1 = EndSupported(-1f);
                    if (!a0 || !a1)
                    {
                        // Its own merged mesh is switched off, so a support drawn in the same material (a door leaf on its
                        // jamb trim, both "PlanksWet") was missed: look again against the mesh without this board's own
                        // triangles (only for the few boards that failed, so the town's check stays quick).
                        int root = Find(id[g[0]]);
                        var rest = new List<int>(tri.Length);
                        for (int i = 0; i + 2 < tri.Length; i += 3)
                            if (Find(id[tri[i]]) != root) { rest.Add(tri[i]); rest.Add(tri[i + 1]); rest.Add(tri[i + 2]); }
                        var restMesh = new Mesh { indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16, hideFlags = HideFlags.DontSave };
                        restMesh.vertices = v;
                        restMesh.SetTriangles(rest, 0);
                        var restGo = new GameObject("AuditProbeRest") { layer = ProbeLayer, hideFlags = HideFlags.DontSave };
                        restGo.transform.SetParent(r.transform, false);
                        restGo.AddComponent<MeshCollider>().sharedMesh = restMesh;
                        Physics.SyncTransforms();
                        a0 = a0 || EndSupported(1f);
                        a1 = a1 || EndSupported(-1f);
                        Object.DestroyImmediate(restGo);
                        Object.DestroyImmediate(restMesh);
                        Physics.SyncTransforms();
                    }
                    if (!a0 || !a1)
                    {
                        rep.boardsFloating++;
                        string key = $"{Path(r.transform.parent ? r.transform.parent : r.transform)} [{(r.sharedMaterial ? r.sharedMaterial.name : "")}]";
                        rep.floatingBy.TryGetValue(key, out int fb);
                        rep.floatingBy[key] = fb + 1;
                        rep.Note($"board {hl * 2f:0.00} x {hm * 2f:0.00} x {ht * 2f:0.000} m in {Path(r.transform)} at {centre}: {(a0 || a1 ? "one end" : "both ends")} touch nothing within {Gap * 100f:0.0} cm");
                    }
                }
            }
        }

        // ------------------------------------------------------------------ sheets hung on the interiors' walls
        /// <summary>
        /// Rework 3b (tenth playtest: a yellow panel in front of a barber's back window). Every piece of an enterable
        /// kit building's furniture that is one thin upright sheet (a notice, poster, map, picture, mirror or menu: at
        /// most 4.5 cm deep along its thinnest axis, at least 0.3 m along the other two, upright, its middle at least
        /// 1 m above the building's floor) must have something drawn within 2 cm behind its middle and behind each corner
        /// (3 cm in): the wall, or the board it is printed on. A sheet over a window or a door, or standing off the
        /// wall, is counted. The piece's own meshes are not probes while it is checked, so it never holds itself up.
        /// Merged meshes are read as they are drawn (each furniture piece keeps its own merged mesh and its transform).
        /// </summary>
        static void WallPanels(List<Transform> kitBuildings, Report rep)
        {
            const int mask = 1 << ProbeLayer;
            foreach (var b in kitBuildings)
            {
                var fur = b.Find("Furniture");
                if (!fur || fur.childCount == 0) continue;
                var sheets = new List<(Transform piece, Sheet s)>();
                foreach (Transform piece in fur)
                    if (piece.gameObject.activeInHierarchy && SheetOf(piece, out var s) && s.centre.y - b.position.y >= 1f) sheets.Add((piece, s));
                if (sheets.Count == 0) continue;
                var probes = new Probes();
                try
                {
                    foreach (var r in b.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!IsLod0(r, b)) continue;
                        foreach (var (_, s) in sheets)
                            if (r.bounds.Intersects(new Bounds(s.centre, Vector3.one * (s.hl * 2f + 0.2f)))) { probes.Add(r); break; }
                    }
                    Physics.SyncTransforms();
                    foreach (var (piece, s) in sheets)
                    {
                        rep.panels++;
                        var own = new List<MeshCollider>();
                        foreach (var r in piece.GetComponentsInChildren<MeshRenderer>())
                        {
                            var c = probes.Get(r);
                            if (c && c.enabled) { c.enabled = false; own.Add(c); }
                        }
                        if (own.Count > 0) Physics.SyncTransforms();
                        bool Held(Vector3 q)
                        {
                            foreach (int sg in new[] { 1, -1 })
                                if (Physics.Raycast(q, s.T * sg, s.ht + 0.02f, mask, QueryTriggerInteraction.Ignore)) return true;
                            return false;
                        }
                        int missed = Held(s.centre) ? 0 : 1;
                        foreach (float a in new[] { -1f, 1f })
                        foreach (float c in new[] { -1f, 1f })
                            if (!Held(s.centre + s.M * (a * Mathf.Max(0f, s.hm - 0.03f)) + s.L * (c * Mathf.Max(0f, s.hl - 0.03f)))) missed++;
                        foreach (var c in own) c.enabled = true;
                        if (missed == 0) continue;
                        rep.panelsOffWall++;
                        string key = $"{b.name.Split(' ')[0]}/{piece.name}";
                        rep.panelsOffBy.TryGetValue(key, out int n);
                        rep.panelsOffBy[key] = n + 1;
                        if (rep.panelSpots.Count < 12)
                        {
                            float Free(Vector3 d) => Physics.Raycast(s.centre + d * (s.ht + 0.005f), d, out var h, 3f, mask, QueryTriggerInteraction.Ignore) ? h.distance : 3f;
                            float fp = Free(s.T), fn = Free(-s.T);
                            rep.panelSpots.Add((s.centre, fp >= fn ? s.T : -s.T, Mathf.Max(fp, fn)));
                        }
                        rep.Note($"panel {s.hl * 2f:0.00} x {s.hm * 2f:0.00} m ({piece.name}) in {Path(piece)} at {s.centre}: nothing drawn within 2 cm behind {missed} of its 5 points (over an opening, or off the wall)");
                    }
                }
                finally
                {
                    probes.Clear();
                    Physics.SyncTransforms();
                }
            }
        }

        struct Sheet
        {
            public Vector3 centre, T, M, L;
            public float ht, hm, hl;
        }

        /// <summary>Is this furniture piece, all its meshes together, one thin upright sheet? Measured along the piece's
        /// own axes (the kit builds every box along its piece's axes, and merging keeps the piece's transform).</summary>
        static bool SheetOf(Transform piece, out Sheet s)
        {
            s = default;
            Vector3[] ax = { piece.right, piece.up, piece.forward };
            var mn = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
            var mx = new[] { float.MinValue, float.MinValue, float.MinValue };
            int count = 0;
            bool opaque = false;
            foreach (var r in piece.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                if (!mesh.isReadable) return false;
                // a pane of glass (transparent, or the kit's glossy glass) is a screen, not a panel: a shop counter's
                // glass stands on the counter, off every wall, by design
                foreach (var m in r.sharedMaterials)
                    if (m && m.renderQueue < 2450 && !(m.HasProperty("_SpecStrength") && m.GetFloat("_SpecStrength") >= 0.5f)) opaque = true;
                var l2w = r.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    var p = l2w.MultiplyPoint3x4(v);
                    for (int k = 0; k < 3; k++)
                    {
                        float d = Vector3.Dot(p, ax[k]);
                        if (d < mn[k]) mn[k] = d;
                        if (d > mx[k]) mx[k] = d;
                    }
                    count++;
                }
            }
            if (count == 0 || !opaque) return false;
            var idx = new[] { 0, 1, 2 };
            System.Array.Sort(idx, (p, q) => (mx[p] - mn[p]).CompareTo(mx[q] - mn[q]));
            int it = idx[0], im = idx[1], il = idx[2];
            float ht = (mx[it] - mn[it]) * 0.5f, hm = (mx[im] - mn[im]) * 0.5f, hl = (mx[il] - mn[il]) * 0.5f;
            if (ht * 2f > 0.045f || hm * 2f < 0.3f || Mathf.Abs(ax[it].y) > 0.3f) return false;
            s.centre = ax[0] * ((mn[0] + mx[0]) * 0.5f) + ax[1] * ((mn[1] + mx[1]) * 0.5f) + ax[2] * ((mn[2] + mx[2]) * 0.5f);
            s.T = ax[it]; s.M = ax[im]; s.L = ax[il];
            s.ht = ht; s.hm = hm; s.hl = hl;
            return true;
        }

        // ------------------------------------------------------------------ colliders outside the wall planes
        const float GridCell = 16f;

        static void Colliders(List<Transform> kitBuildings, List<Transform> footprints, IList<Transform> roots, Dictionary<Vector2Int, List<Renderer>> grid, Report rep)
        {
            foreach (var b in kitBuildings)
            {
                // the drawn shell in the building's own space (near detail level)
                bool any = false;
                var shell = new Bounds();
                foreach (var r in b.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!IsLod0(r, b)) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (!mf || !mf.sharedMesh) continue;
                    foreach (var p in Corners(mf.sharedMesh.bounds))
                    {
                        var l = b.InverseTransformPoint(r.transform.TransformPoint(p));
                        if (!any) { shell = new Bounds(l, Vector3.zero); any = true; } else shell.Encapsulate(l);
                    }
                }
                if (!any) continue;
                // this building's drawn meshes as probes, for the colliders' faces (made and dropped per building: all
                // of the town's at once would hold gigabytes of cooked meshes)
                var own = new Probes();
                foreach (var r in b.GetComponentsInChildren<MeshRenderer>()) if (IsLod0(r, b)) own.Add(r);
                var cols = new List<BoxCollider>(b.GetComponentsInChildren<BoxCollider>());
                Physics.SyncTransforms();
                var failed = new List<BoxCollider>();
                InvisibleColliders(cols, Path(b), rep, failed);
                if (failed.Count > 0)
                {
                    // look again with what is drawn round the failures (a sibling of the building may draw them)
                    var cb = failed[0].bounds;
                    foreach (var c in failed) cb.Encapsulate(c.bounds);
                    cb.Expand(0.2f);
                    for (int x = Mathf.FloorToInt(cb.min.x / GridCell); x <= Mathf.FloorToInt(cb.max.x / GridCell); x++)
                    for (int z = Mathf.FloorToInt(cb.min.z / GridCell); z <= Mathf.FloorToInt(cb.max.z / GridCell); z++)
                        if (grid.TryGetValue(new Vector2Int(x, z), out var l))
                            foreach (var r in l) if (r && r.bounds.Intersects(cb)) own.Add(r);
                    Physics.SyncTransforms();
                    InvisibleColliders(failed, Path(b), rep);
                }
                own.Clear();
                foreach (var col in cols)
                {
                    if (col.isTrigger || col.gameObject.layer == ProbeLayer) continue;
                    rep.colliders++;
                    float worst = 0f;
                    foreach (var p in Corners(new Bounds(col.center, col.size)))
                    {
                        var l = b.InverseTransformPoint(col.transform.TransformPoint(p));
                        worst = Mathf.Max(worst, l.x - shell.max.x, shell.min.x - l.x, l.z - shell.max.z, shell.min.z - l.z);
                    }
                    if (worst > Protrude)
                    {
                        rep.collidersProtruding++;
                        rep.Note($"collider {col.name} of {Path(b)} stands {worst:0.00} m outside the drawn walls");
                    }
                }
            }
            foreach (var f in footprints)
            {
                var size = f.lossyScale;
                foreach (var root in roots)
                {
                    if (!root) continue;
                    foreach (var col in root.GetComponentsInChildren<BoxCollider>())
                    {
                        if (col.isTrigger || col.gameObject.layer == ProbeLayer || col.gameObject.layer == Layers.IgnoreRaycast) continue;
                        string n = col.name;
                        if (n.StartsWith("Foundation") || n.StartsWith("Step") || n.StartsWith("Boardwalk") || n.StartsWith("Rail") || n.StartsWith("Roof")) continue;
                        if (!Inside(f, col.bounds.center, -0.05f)) continue;
                        InvisibleColliders(new List<BoxCollider> { col }, f.name.Replace("AuditBuilding ", ""), rep);
                        rep.colliders++;
                        float worst = 0f;
                        foreach (var p in Corners(new Bounds(col.center, col.size)))
                        {
                            var l = Vector3.Scale(f.InverseTransformPoint(col.transform.TransformPoint(p)), size);
                            worst = Mathf.Max(worst, Mathf.Abs(l.x) - size.x * 0.5f, Mathf.Abs(l.z) - size.z * 0.5f);
                        }
                        if (worst > Protrude)
                        {
                            rep.collidersProtruding++;
                            rep.Note($"collider {n} in {f.name} stands {worst:0.00} m outside its walls");
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ colliders with nothing drawn on them
        /// <summary>
        /// A collider you can hit where nothing is drawn: every face of a box collider is sampled (its centre and four
        /// points half way to its corners) and a drawn surface must lie within 4 cm of the face's plane at one of them.
        /// A collider none of whose faces meets a drawn surface is invisible. (The world stream's map audit counts
        /// colliders with no triangle inside their bounds shrunk to 80%; a solid wall's mesh lies on its collider's
        /// faces, not inside it, so that count holds every wall piece that carries its own collider, depending on how
        /// the building is turned: the lessons index's "never build a rotated object's box from its world bounds".)
        /// </summary>
        /// <param name="failed">when given, colliders with nothing drawn on them are only collected there (a first pass
        /// against the building's own meshes); otherwise they are counted</param>
        static void InvisibleColliders(List<BoxCollider> cols, string owner, Report rep, List<BoxCollider> failed = null)
        {
            const int mask = 1 << ProbeLayer;
            const float near = 0.04f;
            foreach (var c in cols)
            {
                if (!c || c.isTrigger || !c.enabled || !c.gameObject.activeInHierarchy || c.gameObject.layer == ProbeLayer) continue;
                if ((Layers.WorldMask & (1 << c.gameObject.layer)) == 0) continue;
                var t = c.transform;
                Vector3 w = t.TransformPoint(c.center);
                var ext = new[] { t.TransformVector(new Vector3(c.size.x * 0.5f, 0, 0)), t.TransformVector(new Vector3(0, c.size.y * 0.5f, 0)), t.TransformVector(new Vector3(0, 0, c.size.z * 0.5f)) };
                int faces = 0, covered = 0;
                for (int a = 0; a < 3; a++)
                {
                    Vector3 u = ext[(a + 1) % 3], v = ext[(a + 2) % 3];
                    if (u.magnitude * v.magnitude * 4f < 0.01f || ext[a].sqrMagnitude < 1e-8f) continue;
                    foreach (int s in new[] { 1, -1 })
                    {
                        Vector3 n = ext[a].normalized * s, fc = w + ext[a] * s;
                        faces++;
                        foreach (var (pu, pv) in new[] { (0f, 0f), (0.5f, 0.5f), (-0.5f, 0.5f), (0.5f, -0.5f), (-0.5f, -0.5f) })
                        {
                            Vector3 p = fc + u * pu + v * pv;
                            if (Physics.Raycast(p + n * near, -n, near * 2f, mask, QueryTriggerInteraction.Ignore) ||
                                Physics.Raycast(p - n * near, n, near * 2f, mask, QueryTriggerInteraction.Ignore)) { covered++; break; }
                        }
                    }
                }
                if (faces == 0) continue;
                if (failed != null) { if (covered == 0) failed.Add(c); else rep.collidersFaceChecked++; continue; }
                rep.collidersFaceChecked++;
                if (covered > 0) continue;
                rep.collidersInvisible++;
                string kind = owner.Split('_', ' ', '(', '/')[0];
                if (owner.Contains("/")) kind = owner.Substring(owner.LastIndexOf('/') + 1).Split('_', ' ', '(')[0];
                rep.invisibleBy.TryGetValue(kind, out int k0);
                rep.invisibleBy[kind] = k0 + 1;
                rep.Note($"collider {c.name} of {owner} ({c.size.x:0.00} x {c.size.y:0.00} x {c.size.z:0.00} m at {w}) has nothing drawn within {near * 100f:0} cm of any face");
            }
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }
    }
}

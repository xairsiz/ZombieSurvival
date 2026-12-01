using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>Shared context + low level helpers for the map generator.</summary>
    public class BuildCtx
    {
        public Catalog cat;
        public Transform buildings, props, vegetation, loot, spawners, regions, roads;
        public System.Random rng = new System.Random(1337);
        public Font font;
        public readonly List<LootContainer> containers = new List<LootContainer>();
        public readonly List<LootSpawnPoint> lootPoints = new List<LootSpawnPoint>();

        public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        public int Ri(int a, int bExclusive) => rng.Next(a, bExclusive);
        public bool Chance(float p) => rng.NextDouble() < p;
        public T Pick<T>(IList<T> list) => list[rng.Next(list.Count)];
    }

    public static class BuildKit
    {
        // ---------------------------------------------------------------- palette
        public static readonly Color[] WallColors =
        {
            new Color(0.93f, 0.88f, 0.76f), new Color(0.66f, 0.76f, 0.62f), new Color(0.6f, 0.7f, 0.82f), new Color(0.9f, 0.66f, 0.58f),
            new Color(0.92f, 0.78f, 0.45f), new Color(0.7f, 0.85f, 0.78f), new Color(0.76f, 0.71f, 0.86f), new Color(0.92f, 0.92f, 0.9f)
        };
        public static readonly Color[] RoofColors =
        {
            new Color(0.66f, 0.3f, 0.25f), new Color(0.35f, 0.38f, 0.44f), new Color(0.45f, 0.32f, 0.24f), new Color(0.25f, 0.45f, 0.48f), new Color(0.5f, 0.2f, 0.2f)
        };
        public static readonly Color Trim = new Color(0.96f, 0.95f, 0.92f);
        public static readonly Color Concrete = new Color(0.63f, 0.61f, 0.58f);
        public static readonly Color FloorWood = new Color(0.62f, 0.45f, 0.31f);
        public static readonly Color Wood = new Color(0.58f, 0.4f, 0.26f);
        public static readonly Color DarkWood = new Color(0.4f, 0.27f, 0.18f);
        public static readonly Color Metal = new Color(0.45f, 0.47f, 0.5f);
        public static readonly Color Olive = new Color(0.4f, 0.44f, 0.29f);
        public static readonly Color DarkOlive = new Color(0.3f, 0.33f, 0.22f);
        public static readonly Color Glass = new Color(0.36f, 0.48f, 0.56f);

        // ---------------------------------------------------------------- primitives with colliders
        public static GameObject Solid(Transform p, string n, Vector3 center, Vector3 size, Color c, float radius = 0.04f, Vector3 euler = default, float outline = 1f, float spec = 0f)
        {
            var go = ModelBuilder.Box(p, n, center, size, c, euler, radius, outline, spec);
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            bc.center = Vector3.zero;
            return go;
        }

        public static GameObject Deco(Transform p, string n, Vector3 center, Vector3 size, Color c, float radius = 0.03f, Vector3 euler = default, float outline = 1f, float spec = 0f)
            => ModelBuilder.Box(p, n, center, size, c, euler, radius, outline, spec);

        public static GameObject Node(Transform p, string n, Vector3 pos, float yaw = 0f)
        {
            var go = new GameObject(n);
            go.transform.SetParent(p, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        public static LootContainer Container(BuildCtx ctx, GameObject go, string tableId, string name, int min = 1, int max = 2, Vector3? drop = null, float empty = 0.15f)
        {
            var lc = go.AddComponent<LootContainer>();
            lc.table = ctx.cat.L(tableId);
            lc.containerName = name;
            lc.minItems = min;
            lc.maxItems = max;
            lc.emptyChance = empty;
            lc.capacity = Mathf.Max(6, max * 3);
            if (!go.GetComponentInChildren<Collider>())
            {
                // MAP010 (ninth playtest item 16): a BoxCollider added to an object whose meshes are its children is a
                // 1 m cube at its pivot. The street kit's crate (0.82 x 0.35 x 0.41 m) has no collider of its own (clutter
                // under 0.4 m is walked over), so every searchable crate stood in an invisible 1 m cube, half in the floor
                // (the building audit found 22). The box is fitted to the drawn near-detail meshes in the object's space.
                var bc = go.AddComponent<BoxCollider>();
                bool any = false;
                Vector3 mn = Vector3.zero, mx = Vector3.zero;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || mf.name.EndsWith("_LOD1") || mf.name.EndsWith("_LOD2")) continue;
                    var b = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
                        var l = go.transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                        if (!any) { mn = mx = l; any = true; } else { mn = Vector3.Min(mn, l); mx = Vector3.Max(mx, l); }
                    }
                }
                if (any)
                {
                    bc.center = (mn + mx) * 0.5f;
                    bc.size = Vector3.Max(mx - mn, Vector3.one * 0.05f);
                }
            }
            ctx.containers.Add(lc);
            return lc;
        }

        /// <summary>Loot spawn point. Stays inside its building/prefab so moving the building moves its loot.</summary>
        public static LootSpawnPoint LootPoint(BuildCtx ctx, Transform parent, Vector3 localPos, string tableId, float chance = 0.65f)
        {
            var go = Node(parent, "Loot_" + tableId, localPos, ctx.R(0, 360));
            var lp = go.AddComponent<LootSpawnPoint>();
            lp.table = ctx.cat.L(tableId);
            lp.spawnChance = chance;
            ctx.lootPoints.Add(lp);
            return lp;
        }

        /// <summary>
        /// Chunky 3D block letters (5x7 pixel font) for signs. Lit and outlined like everything else.
        /// Reads left-to-right when viewed from the node's -Z side (yaw 180 = readable from the building's front).
        /// </summary>
        public static void Text(BuildCtx ctx, Transform p, string text, Vector3 localPos, float yaw, float size, Color color)
        {
            var go = new GameObject("Text_" + text);
            go.transform.SetParent(p, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            float px = size / 7f;
            float advance = px * 6f;
            float width = text.Length * advance - px;
            float x0 = -width * 0.5f;
            for (int ci = 0; ci < text.Length; ci++)
            {
                if (!Glyphs.TryGetValue(char.ToUpperInvariant(text[ci]), out var rows)) continue;
                for (int r = 0; r < 7; r++)
                {
                    string row = rows[r];
                    int c = 0;
                    while (c < 5)
                    {
                        if (row[c] != '#') { c++; continue; }
                        int start = c;
                        while (c < 5 && row[c] == '#') c++;
                        int run = c - start;
                        float cx = x0 + ci * advance + (start + run * 0.5f) * px;
                        float cy = (3f - r) * px;
                        Deco(go.transform, "Px", new Vector3(cx, cy, 0f), new Vector3(run * px * 0.98f, px * 0.98f, px * 0.6f), color, px * 0.2f, default, 0.5f);
                    }
                }
            }
        }

        static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
            ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
            ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
            ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
            ['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
            ['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" },
            ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['J'] = new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." },
            ['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
            ['M'] = new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" },
            ['N'] = new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" },
            ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
            ['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" },
            ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
            ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
            ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
            ['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." },
            ['X'] = new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" },
            ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
            ['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" },
            ['&'] = new[] { ".##..", "#..#.", "#.#..", ".#...", "#.#.#", "#..#.", ".##.#" },
            [' '] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." },
        };

        // ---------------------------------------------------------------- walls with openings
        public struct Opening
        {
            public float center, width, height, sill;
            public bool window;
            public Opening(float c, float w, float h, float s, bool win) { center = c; width = w; height = h; sill = s; window = win; }
            public static Opening Door(float c, float w = 1.5f, float h = 2.35f) => new Opening(c, w, h, 0f, false);
            public static Opening Window(float c, float w = 1.2f, float h = 1.2f, float s = 0.95f) => new Opening(c, w, h, s, true);
        }

        /// <summary>Wall from a to b (local XZ, y = base), split around door and window holes. Windows are empty frames.</summary>
        public static void Wall(Transform p, Vector3 a, Vector3 b, float height, float thick, Color color, List<Opening> openings, Color? trim = null)
        {
            Vector3 d = b - a; d.y = 0;
            float len = d.magnitude;
            if (len < 0.01f) return;
            Vector3 dir = d / len;
            var rot = Quaternion.LookRotation(dir).eulerAngles;
            var tc = trim ?? Trim;
            openings = openings ?? new List<Opening>();
            openings.Sort((x, y) => x.center.CompareTo(y.center));

            void Piece(float s0, float s1, float y0, float y1)
            {
                if (s1 - s0 < 0.02f || y1 - y0 < 0.02f) return;
                Vector3 c = a + dir * ((s0 + s1) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f);
                Solid(p, "Wall", c, new Vector3(thick, y1 - y0, s1 - s0), color, 0.03f, rot);
            }

            float cursor = 0f;
            foreach (var o in openings)
            {
                float s0 = Mathf.Clamp(o.center - o.width * 0.5f, 0, len), s1 = Mathf.Clamp(o.center + o.width * 0.5f, 0, len);
                Piece(cursor, s0, 0, height);
                if (o.sill > 0f) Piece(s0, s1, 0, o.sill);
                Piece(s0, s1, o.sill + o.height, height);
                cursor = s1;

                // frame trim
                float fw = 0.09f, fd = thick + 0.07f;
                Vector3 mid = a + dir * o.center;
                Deco(p, "Trim", mid + Vector3.up * (o.sill + o.height + fw * 0.5f), new Vector3(fd, fw, o.width + fw * 2f), tc, 0.02f, rot);
                Deco(p, "Trim", mid - dir * (o.width * 0.5f + fw * 0.5f) + Vector3.up * (o.sill + o.height * 0.5f), new Vector3(fd, o.height, fw), tc, 0.02f, rot);
                Deco(p, "Trim", mid + dir * (o.width * 0.5f + fw * 0.5f) + Vector3.up * (o.sill + o.height * 0.5f), new Vector3(fd, o.height, fw), tc, 0.02f, rot);
                if (o.window)
                {
                    Deco(p, "Sill", mid + Vector3.up * (o.sill - 0.03f), new Vector3(fd + 0.08f, 0.07f, o.width + 0.2f), tc, 0.02f, rot);
                    // a few broken glass shards stuck in the frame
                    Deco(p, "Shard", mid + Vector3.up * (o.sill + o.height - 0.18f) - dir * (o.width * 0.32f), new Vector3(0.02f, 0.28f, 0.3f), Glass, 0.01f, rot + new Vector3(0, 0, 12), 0.5f, 0.6f);
                }
            }
            Piece(cursor, len, 0, height);
        }

        // ---------------------------------------------------------------- roofs
        public static void GableRoof(Transform p, float w, float d, float wallH, float rise, Color roof, Color gable, float overhang = 0.45f)
        {
            float baseY = wallH;
            // gable triangle fill (ridge along X)
            var g = ModelBuilder.Prism(p, "Gable", new Vector3(0, baseY, 0), d, rise, w - 0.02f, gable, new Vector3(0, 90, 0));
            g.layer = Layers.IgnoreRaycast;
            float half = d * 0.5f;
            float slope = Mathf.Sqrt(half * half + rise * rise);
            float ang = Mathf.Atan2(rise, half) * Mathf.Rad2Deg;
            float thick = 0.16f;
            Vector3 ridgePt = new Vector3(0, baseY + rise, 0);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 v = new Vector3(0, -rise, half * s) / slope;     // down the slope
                Vector3 n = new Vector3(0, half, rise * s) / slope;      // slope normal (up/out)
                Vector3 c = ridgePt + v * ((slope + overhang) * 0.5f) + n * (thick * 0.5f);
                var slab = Deco(p, "RoofSlab", c, new Vector3(w + overhang * 2f, thick, slope + overhang), roof, 0.05f, new Vector3(ang * s, 0, 0));
                slab.layer = Layers.IgnoreRaycast;
            }
            var ridge = Deco(p, "Ridge", new Vector3(0, baseY + rise + 0.08f, 0), new Vector3(w + overhang * 2f + 0.05f, 0.14f, 0.3f), roof * 0.8f, 0.05f);
            ridge.layer = Layers.IgnoreRaycast;
        }

        public static void FlatRoof(Transform p, float w, float d, float wallH, Color roof, Color parapet)
        {
            var slab = Deco(p, "Roof", new Vector3(0, wallH + 0.1f, 0), new Vector3(w + 0.3f, 0.22f, d + 0.3f), roof, 0.05f);
            slab.layer = Layers.IgnoreRaycast;
            float ph = 0.55f, pt = 0.25f;
            Deco(p, "Parapet", new Vector3(0, wallH + ph * 0.5f + 0.15f, d * 0.5f + 0.02f), new Vector3(w + 0.35f, ph, pt), parapet, 0.04f).layer = Layers.IgnoreRaycast;
            Deco(p, "Parapet", new Vector3(0, wallH + ph * 0.5f + 0.15f, -d * 0.5f - 0.02f), new Vector3(w + 0.35f, ph, pt), parapet, 0.04f).layer = Layers.IgnoreRaycast;
            Deco(p, "Parapet", new Vector3(w * 0.5f + 0.02f, wallH + ph * 0.5f + 0.15f, 0), new Vector3(pt, ph, d + 0.3f), parapet, 0.04f).layer = Layers.IgnoreRaycast;
            Deco(p, "Parapet", new Vector3(-w * 0.5f - 0.02f, wallH + ph * 0.5f + 0.15f, 0), new Vector3(pt, ph, d + 0.3f), parapet, 0.04f).layer = Layers.IgnoreRaycast;
            // AC unit for some character
            Deco(p, "ACUnit", new Vector3(w * 0.2f, wallH + 0.6f, -d * 0.15f), new Vector3(1.2f, 0.8f, 1f), new Color(0.75f, 0.76f, 0.78f), 0.06f).layer = Layers.IgnoreRaycast;
        }

        // ---------------------------------------------------------------- shell: foundation + 4 walls + floor + ceiling
        public static void Shell(Transform root, float w, float d, float h, Color wall, List<Opening> front, List<Opening> back, List<Opening> left, List<Opening> right, Color? trim = null, Color? floorColor = null, float thick = 0.2f)
        {
            Solid(root, "Foundation", new Vector3(0, -0.28f, 0), new Vector3(w + 0.3f, 0.66f, d + 0.3f), Concrete, 0.05f);
            Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.3f, 0.04f, d - 0.3f), floorColor ?? FloorWood, 0.01f, default, 0f);
            float hw = w * 0.5f, hd = d * 0.5f, t2 = thick * 0.5f;
            var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            Wall(walls, new Vector3(-hw, 0, hd - t2), new Vector3(hw, 0, hd - t2), h, thick, wall, front, trim);
            Wall(walls, new Vector3(hw, 0, -hd + t2), new Vector3(-hw, 0, -hd + t2), h, thick, wall, back, trim);
            Wall(walls, new Vector3(-hw + t2, 0, -hd + thick), new Vector3(-hw + t2, 0, hd - thick), h, thick, wall, left, trim);
            Wall(walls, new Vector3(hw - t2, 0, hd - thick), new Vector3(hw - t2, 0, -hd + thick), h, thick, wall, right, trim);
            var ceil = Deco(root, "Ceiling", new Vector3(0, h + 0.1f, 0), new Vector3(w, 0.1f, d), new Color(0.93f, 0.92f, 0.88f), 0.02f, default, 0f);
            ceil.layer = Layers.IgnoreRaycast;
            // corner trims
            foreach (var cx in new[] { -hw, hw })
            foreach (var cz in new[] { -hd, hd })
                Deco(root, "CornerTrim", new Vector3(cx, h * 0.5f + 0.05f, cz), new Vector3(0.24f, h, 0.24f), trim ?? Trim, 0.04f);
        }

        // ---------------------------------------------------------------- furniture
        /// <summary>
        /// Kitchen/shop counter made of separate cabinet units. With a loot table, every unit is its own
        /// searchable container (each door = one search).
        /// </summary>
        public static GameObject Counter(Transform p, Vector3 pos, float yaw, float len, Color body, Color top, BuildCtx ctx = null, string lootTable = null, string unitName = "Kitchen Cabinet")
        {
            var n = Node(p, "Counter", pos, yaw);
            int units = Mathf.Max(1, Mathf.FloorToInt(len / 0.6f));
            float unitW = len / units;
            Deco(n.transform, "Top", new Vector3(0, 0.92f, 0.02f), new Vector3(len + 0.06f, 0.06f, 0.68f), top, 0.02f, default, 1f, 0.3f);
            GameObject first = null;
            for (int i = 0; i < units; i++)
            {
                var u = Node(n.transform, "CabinetUnit", new Vector3(-len * 0.5f + unitW * (i + 0.5f), 0, 0));
                Deco(u.transform, "Body", new Vector3(0, 0.45f, 0), new Vector3(unitW - 0.01f, 0.9f, 0.62f), body, 0.03f);
                Deco(u.transform, "Door", new Vector3(0, 0.47f, 0.315f), new Vector3(unitW - 0.08f, 0.7f, 0.02f), body * 0.9f, 0.015f);
                Deco(u.transform, "Handle", new Vector3(unitW * 0.3f, 0.7f, 0.335f), new Vector3(0.03f, 0.1f, 0.02f), Metal, 0.008f);
                var bc = u.AddComponent<BoxCollider>();
                bc.center = new Vector3(0, 0.45f, 0);
                bc.size = new Vector3(unitW - 0.01f, 0.9f, 0.62f);
                if (ctx != null && lootTable != null)
                    Container(ctx, u, lootTable, unitName, 0, 1, null, 0.35f);
                if (!first) first = u;
            }
            return first;
        }

        public static GameObject Fridge(Transform p, Vector3 pos, float yaw)
        {
            var n = Node(p, "Fridge", pos, yaw);
            Solid(n.transform, "Body", new Vector3(0, 0.95f, 0), new Vector3(0.8f, 1.9f, 0.72f), new Color(0.93f, 0.93f, 0.92f), 0.08f, default, 1f, 0.3f);
            Deco(n.transform, "Handle", new Vector3(0.3f, 1.2f, 0.38f), new Vector3(0.04f, 0.5f, 0.04f), Metal, 0.015f);
            Deco(n.transform, "Split", new Vector3(0, 1.35f, 0.362f), new Vector3(0.76f, 0.02f, 0.01f), new Color(0.75f, 0.75f, 0.75f), 0.005f);
            return n;
        }

        public static GameObject Table(Transform p, Vector3 pos, float yaw, Vector3 size, Color c)
        {
            var n = Node(p, "Table", pos, yaw);
            Solid(n.transform, "Top", new Vector3(0, size.y, 0), new Vector3(size.x, 0.07f, size.z), c, 0.025f);
            float lx = size.x * 0.5f - 0.08f, lz = size.z * 0.5f - 0.08f;
            foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
                Deco(n.transform, "Leg", new Vector3(sx * lx, size.y * 0.5f, sz * lz), new Vector3(0.07f, size.y, 0.07f), c * 0.85f, 0.02f);
            return n;
        }

        public static void Chair(Transform p, Vector3 pos, float yaw, Color c)
        {
            var n = Node(p, "Chair", pos, yaw);
            Deco(n.transform, "Seat", new Vector3(0, 0.45f, 0), new Vector3(0.45f, 0.06f, 0.45f), c, 0.02f);
            Deco(n.transform, "Back", new Vector3(0, 0.75f, -0.2f), new Vector3(0.45f, 0.55f, 0.05f), c, 0.02f);
            foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
                Deco(n.transform, "Leg", new Vector3(sx * 0.18f, 0.22f, sz * 0.18f), new Vector3(0.05f, 0.44f, 0.05f), c * 0.85f, 0.015f);
        }

        public static void Bed(Transform p, Vector3 pos, float yaw, Color blanket)
        {
            var n = Node(p, "Bed", pos, yaw);
            Solid(n.transform, "Frame", new Vector3(0, 0.22f, 0), new Vector3(1.5f, 0.36f, 2.05f), DarkWood, 0.05f);
            Deco(n.transform, "Mattress", new Vector3(0, 0.46f, 0.05f), new Vector3(1.4f, 0.18f, 1.9f), new Color(0.95f, 0.94f, 0.9f), 0.07f);
            Deco(n.transform, "Blanket", new Vector3(0, 0.55f, 0.3f), new Vector3(1.44f, 0.06f, 1.35f), blanket, 0.03f);
            Deco(n.transform, "Pillow", new Vector3(0, 0.6f, -0.72f), new Vector3(0.9f, 0.14f, 0.36f), Color.white, 0.06f);
            Deco(n.transform, "Headboard", new Vector3(0, 0.6f, -1.02f), new Vector3(1.55f, 1.0f, 0.08f), DarkWood, 0.03f);
        }

        public static GameObject Cabinet(Transform p, Vector3 pos, float yaw, Vector3 size, Color c)
        {
            var n = Node(p, "Cabinet", pos, yaw);
            Solid(n.transform, "Body", new Vector3(0, size.y * 0.5f, 0), size, c, 0.04f);
            Deco(n.transform, "DoorL", new Vector3(-size.x * 0.24f, size.y * 0.5f, size.z * 0.5f + 0.01f), new Vector3(size.x * 0.44f, size.y * 0.9f, 0.02f), c * 0.9f, 0.015f);
            Deco(n.transform, "DoorR", new Vector3(size.x * 0.24f, size.y * 0.5f, size.z * 0.5f + 0.01f), new Vector3(size.x * 0.44f, size.y * 0.9f, 0.02f), c * 0.9f, 0.015f);
            Deco(n.transform, "Knob", new Vector3(-0.04f, size.y * 0.55f, size.z * 0.5f + 0.03f), new Vector3(0.04f, 0.04f, 0.04f), Metal, 0.015f);
            Deco(n.transform, "Knob", new Vector3(0.04f, size.y * 0.55f, size.z * 0.5f + 0.03f), new Vector3(0.04f, 0.04f, 0.04f), Metal, 0.015f);
            return n;
        }

        public static void Couch(Transform p, Vector3 pos, float yaw, Color c)
        {
            var n = Node(p, "Couch", pos, yaw);
            Solid(n.transform, "Base", new Vector3(0, 0.25f, 0), new Vector3(2.0f, 0.42f, 0.85f), c, 0.1f);
            Deco(n.transform, "Back", new Vector3(0, 0.65f, -0.33f), new Vector3(2.0f, 0.55f, 0.22f), c, 0.1f);
            Deco(n.transform, "ArmL", new Vector3(-0.92f, 0.52f, 0), new Vector3(0.18f, 0.38f, 0.85f), c * 0.92f, 0.08f);
            Deco(n.transform, "ArmR", new Vector3(0.92f, 0.52f, 0), new Vector3(0.18f, 0.38f, 0.85f), c * 0.92f, 0.08f);
            Deco(n.transform, "Cushion", new Vector3(-0.45f, 0.5f, 0.05f), new Vector3(0.86f, 0.12f, 0.66f), c * 1.08f, 0.05f);
            Deco(n.transform, "Cushion", new Vector3(0.45f, 0.5f, 0.05f), new Vector3(0.86f, 0.12f, 0.66f), c * 1.08f, 0.05f);
        }

        public static GameObject Shelf(Transform p, Vector3 pos, float yaw, float len, Color c, BuildCtx ctx, string lootTable, float lootChance = 0.5f)
        {
            var n = Node(p, "Shelf", pos, yaw);
            Solid(n.transform, "Back", new Vector3(0, 0.95f, 0), new Vector3(len, 1.9f, 0.1f), c, 0.02f);
            for (int i = 0; i < 4; i++)
            {
                float y = 0.12f + i * 0.55f;
                Deco(n.transform, "Board", new Vector3(0, y, 0.25f), new Vector3(len, 0.05f, 0.5f), c * 1.05f, 0.015f);
                Deco(n.transform, "Board", new Vector3(0, y, -0.25f), new Vector3(len, 0.05f, 0.5f), c * 1.05f, 0.015f);
            }
            Deco(n.transform, "SideL", new Vector3(-len * 0.5f, 0.95f, 0), new Vector3(0.06f, 1.9f, 1.0f), c * 0.9f, 0.015f);
            Deco(n.transform, "SideR", new Vector3(len * 0.5f, 0.95f, 0), new Vector3(0.06f, 1.9f, 1.0f), c * 0.9f, 0.015f);
            // The back panel is the only solid part for bullets, sight lines and the E key, so things on the boards can
            // be seen and picked up. A second box on the "ignore raycast" layer still stops you walking through it.
            var bulk = Node(n.transform, "Bulk", new Vector3(0, 0.95f, 0));
            bulk.layer = Layers.IgnoreRaycast;
            bulk.AddComponent<BoxCollider>().size = new Vector3(len, 1.9f, 1.0f);
            // goods on shelves (decor) + loot points
            for (int i = 0; i < Mathf.RoundToInt(len); i++)
            {
                float x = -len * 0.5f + 0.5f + i;
                float y = 0.15f + (ctx.Chance(0.5f) ? 0 : 3) * 0.55f;   // stock on the bottom and top boards; the middle two hold loot
                var col = ctx.Pick(WallColors) * 0.95f;
                Deco(n.transform, "Goods", new Vector3(x, y + 0.14f, ctx.Chance(0.5f) ? 0.25f : -0.25f), new Vector3(0.45f, 0.26f, 0.3f), col, 0.03f);
            }
            if (lootTable != null)
            {
                // exact spots on the two middle boards, turned to lie along the shelf so long items don't stick out
                float span = Mathf.Max(0f, len * 0.5f - 0.75f);
                foreach (var (y, z) in new[] { (0.70f, 0.27f), (1.25f, -0.27f), (0.70f, -0.27f), (1.25f, 0.27f) })
                {
                    var lp = LootPoint(ctx, n.transform, new Vector3(ctx.R(-span, span), y, z), lootTable, lootChance * 0.7f);
                    lp.transform.localRotation = Quaternion.Euler(0, 90, 0);
                    lp.exact = true;
                    lp.yawJitter = 6f;
                }
            }
            return n;
        }
    }
}

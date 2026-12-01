using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// What a collider is made of, for footsteps, bullet impacts, casings and tyres.
    ///
    /// Rework 3 (AUD005, ninth playtest item 1 "walking on concrete sounds like walking on metal"): the old rule looked
    /// for words *inside* object names, so "_Combined" (the mesh combiner's name for every merged road, kerb and pavement
    /// mesh) contained "bin" and every street in the game was Metal; "Cardboard" held "car" and "CabinetUnit" "bin" too.
    /// 1,031 road and pavement colliders and 3,684 colliders in all resolved to metal in the built scene
    /// (Tools/Audio/scene_surfaces.js). Now, in this order:
    ///  1. a <see cref="SurfaceTag"/> on the collider or a parent (builders can say what a floor is);
    ///  2. terrain: the dominant paint layer, by its texture and layer names (the regions' terrains paint mud, gravel,
    ///     withered grass... in their own order, so a fixed layer index was wrong outside Morriston);
    ///  3. the material drawn at that point (combined meshes carry their material's name: asphalt, granite kerbs,
    ///     concrete flags, block paving; interiors: carpet, tiles, planks, steel plate);
    ///  4. whole words of the object's name and its three parents (camelCase and punctuation split: "WheelieBin" is a
    ///     bin, "_Combined" is not);
    ///  5. floors: wooden boards indoors, concrete outside.
    /// <see cref="Kind"/> stays the six coarse kinds the effects code knows; <see cref="Ground"/> is the finer surface
    /// that footsteps play.
    /// </summary>
    public static class Surface
    {
        public enum Kind { Concrete, Grass, Dirt, Wood, Metal, Glass }

        /// <summary>The surface under a foot: each has its own recorded step bank.</summary>
        public enum Ground { Concrete, Asphalt, Grass, Dirt, Mud, Gravel, Wood, Metal, Tile, Carpet, Water, Glass }

        // ---- material and texture words (descriptive names: "Ground_concrete_pavement_2.40", "FF_steelPlate") ----------
        // checked in this order; the first table with a matching word wins
        static readonly (Ground g, string[] words)[] MaterialWords =
        {
            (Ground.Water, new[] { "water", "puddle" }),
            (Ground.Carpet, new[] { "carpet", "carpeted", "rug" }),
            // stone before tiles: "granite_tile" is a kerbstone, not a bathroom
            (Ground.Concrete, new[] { "granite", "kerb", "kerbstone", "curb", "flagstone", "flags", "paving", "pavement", "sett", "setts", "cobble", "cobbles", "cobblestone" }),
            (Ground.Tile, new[] { "tile", "tiles", "tiled", "ceramic", "lino", "linoleum", "vinyl", "terrazzo" }),
            (Ground.Wood, new[] { "wood", "wooden", "plank", "planks", "board", "boards", "boardwalk", "floorboard", "floorboards", "timber", "parquet", "laminate", "deck", "decking", "oak", "pine" }),
            (Ground.Metal, new[] { "metal", "steel", "steelplate", "iron", "rust", "rusty", "corrugated", "aluminium", "aluminum", "chrome", "grate", "grating", "treadplate", "diamondplate" }),
            (Ground.Gravel, new[] { "gravel", "pebble", "pebbles", "ballast", "shingle", "rubble", "scree", "rocks", "chippings" }),
            (Ground.Mud, new[] { "mud", "muddy", "softmud", "peat", "sludge", "silt", "slurry" }),
            (Ground.Grass, new[] { "grass", "grassy", "lawn", "turf", "moss", "mossy", "meadow", "withered" }),
            (Ground.Dirt, new[] { "dirt", "soil", "earth", "leaves", "litter", "forest", "sand", "path", "track" }),
            (Ground.Asphalt, new[] { "asphalt", "tarmac", "bitmac", "macadam", "road", "roadpaint", "carriageway" }),
            (Ground.Concrete, new[] { "concrete", "cement", "brick", "stone", "rock", "slab", "screed" }),
        };

        // ---- object words (whole words of the collider's name and three parents) -----------------------------------------
        static readonly HashSet<string> GlassWords = new HashSet<string> { "glass", "window", "windows", "pane", "glazing" };
        static readonly HashSet<string> MetalWords = new HashSet<string> { "car", "cars", "bin", "bins", "lamp", "lamppost", "streetlamp", "barrier", "container", "truck", "engine", "fridge", "rail", "rails", "railing", "railings", "pole", "poles", "van", "bus", "sign", "signpole", "hydrant", "postbox", "phonebox", "workshop", "dumpster", "skip", "barrel", "drum", "locker", "lockers", "caravan", "shutter", "grate", "manhole", "girder", "scaffold", "gantry", "bollard", "steel", "metal", "iron", "tank" };
        static readonly HashSet<string> WoodWords = new HashSet<string> { "cabinet", "table", "shelf", "shelves", "door", "board", "boards", "boardwalk", "plank", "planks", "counter", "crate", "pallet", "bench", "stair", "stairs", "couch", "pew", "workbench", "fence", "barricade", "bookshelf", "drawer", "unit", "deck", "decking", "jetty", "pier", "wooden", "wood", "hut", "shed" };
        static readonly HashSet<string> AsphaltWords = new HashSet<string> { "road", "roads", "carriageway", "carpark", "parking", "tarmac", "asphalt", "junction", "roundabout", "lane", "causeway", "forecourt" };
        static readonly HashSet<string> PavementWords = new HashSet<string> { "pavement", "pavements", "footway", "sidewalk", "kerb", "curb", "plaza", "square", "promenade", "platform", "quay" };
        static readonly HashSet<string> FloorWords = new HashSet<string> { "foundation", "floor", "floors", "step", "steps", "upperfloor", "groundfloor" };

        /// <summary>The coarse kind (impact effects, bullet decals, casings).</summary>
        public static Kind Of(Collider c, Vector3 point) => Coarse(GroundOf(c, point));

        public static Kind Coarse(Ground g)
        {
            switch (g)
            {
                case Ground.Grass: return Kind.Grass;
                case Ground.Dirt: case Ground.Mud: case Ground.Gravel: return Kind.Dirt;
                case Ground.Wood: return Kind.Wood;
                case Ground.Metal: return Kind.Metal;
                case Ground.Glass: return Kind.Glass;
                default: return Kind.Concrete;
            }
        }

        // a collider's surface by its name and material never changes; floors (indoors or out) and terrains do
        static readonly Dictionary<Collider, Ground> cache = new Dictionary<Collider, Ground>();
        static readonly Dictionary<Collider, string> cacheReason = new Dictionary<Collider, string>();
        /// <summary>How the last surface was found (tests, the footstep log): "terrain layer Bog_Mud", "material ...".</summary>
        public static string LastReason { get; private set; } = "";

        public static Ground GroundOf(Collider c, Vector3 point)
        {
            if (!c) { LastReason = "nothing"; return Ground.Concrete; }
            if (c is TerrainCollider) return TerrainGround(c.GetComponent<Terrain>(), point);
            var id = c;
            if (cache.TryGetValue(id, out var known)) { LastReason = cacheReason[id]; return known; }
            var tag = c.GetComponentInParent<SurfaceTag>();
            if (tag) return Remember(id, tag.ground, "tag on " + tag.name);
            if (FromMaterial(c, point, out var gm, out string mat)) return Remember(id, gm, "material " + mat);
            var words = Words(c.transform);
            foreach (var w in words) if (GlassWords.Contains(w)) return Remember(id, Ground.Glass, "name word '" + w + "'");
            foreach (var w in words) if (MetalWords.Contains(w)) return Remember(id, Ground.Metal, "name word '" + w + "'");
            foreach (var w in words) if (WoodWords.Contains(w)) return Remember(id, Ground.Wood, "name word '" + w + "'");
            foreach (var w in words) if (PavementWords.Contains(w)) return Remember(id, Ground.Concrete, "name word '" + w + "'");
            foreach (var w in words) if (AsphaltWords.Contains(w)) return Remember(id, Ground.Asphalt, "name word '" + w + "'");
            foreach (var w in words) if (FloorWords.Contains(w))
                {
                    // house floors: wooden boards indoors, stone or concrete outside (not cached: one collider can be both)
                    bool inside = Indoors(point);
                    LastReason = "floor '" + w + "', " + (inside ? "indoors" : "outdoors");
                    return inside ? Ground.Wood : Ground.Concrete;
                }
            // nothing in the object words: the material words in the name (a "ChapelFloorTiles" or "MudBank" object)
            if (Match(words, out var gn)) return Remember(id, gn, "name (material word)");
            return Remember(id, Ground.Concrete, "default");
        }

        static Ground Remember(Collider id, Ground g, string why)
        {
            cache[id] = g;
            cacheReason[id] = why;
            LastReason = why;
            return g;
        }

        /// <summary>The material drawn on this collider at the point, by its name and its main texture's name.</summary>
        static bool FromMaterial(Collider c, Vector3 point, out Ground g, out string name)
        {
            g = Ground.Concrete; name = null;
            var r = c.GetComponent<Renderer>();
            if (!r) return false;
            var mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) return false;
            Material m = mats[0];
            if (mats.Length > 1 && c is MeshCollider mc && mc.sharedMesh && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh == mc.sharedMesh)
            {
                // several materials on one mesh (a road strip and its kerb): the submesh of the triangle at the point
                var ray = new Ray(point + Vector3.up * 0.25f, Vector3.down);
                if (c.Raycast(ray, out var hit, 1f) && hit.triangleIndex >= 0)
                {
                    var mesh = mc.sharedMesh;
                    int tri = hit.triangleIndex * 3;
                    for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                    {
                        var d = mesh.GetSubMesh(s);
                        if (tri >= d.indexStart && tri < d.indexStart + d.indexCount) { m = mats[s]; break; }
                    }
                }
            }
            if (!m) return false;
            name = m.name;
            if (Match(Tokens(m.name), out g)) return true;
            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
            if (tex && Match(Tokens(tex.name), out g)) { name += " (texture " + tex.name + ")"; return true; }
            return false;
        }

        static bool Match(List<string> tokens, out Ground g)
        {
            foreach (var (gg, ws) in MaterialWords)
                foreach (var w in ws)
                    if (tokens.Contains(w)) { g = gg; return true; }
            g = Ground.Concrete;
            return false;
        }

        /// <summary>Whole lower-case words of an object's name and its three parents.</summary>
        public static List<string> Words(Transform t)
        {
            var list = new List<string>();
            for (int i = 0; i < 4 && t; i++, t = t.parent) list.AddRange(Tokens(t.name));
            return list;
        }

        /// <summary>"Ground_granite_tile_1.20" -> ground, granite, tile; "WheelieBin" -> wheelie, bin; "_Combined" ->
        /// combined. The whole name squashed is added too ("CarPark" -> carpark), so compound words can match.</summary>
        public static List<string> Tokens(string s)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(s)) return list;
            var sb = new System.Text.StringBuilder();
            var whole = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                bool letter = char.IsLetter(ch);
                // a new word at an upper-case letter after a lower-case one (camelCase), or at anything not a letter
                if (!letter || (char.IsUpper(ch) && i > 0 && char.IsLower(s[i - 1])))
                {
                    if (sb.Length > 0) { list.Add(sb.ToString()); sb.Length = 0; }
                    if (!letter) continue;
                }
                char lo = char.ToLowerInvariant(ch);
                sb.Append(lo);
                whole.Append(lo);
            }
            if (sb.Length > 0) list.Add(sb.ToString());
            if (whole.Length > 0 && list.Count > 1) list.Add(whole.ToString());
            return list;
        }

        /// <summary>A roof or ceiling overhead (roofs live on the Ignore Raycast layer).</summary>
        public static bool Indoors(Vector3 p) =>
            Physics.Raycast(p + Vector3.up * 0.5f, Vector3.up, 7f, Layers.WorldMask | (1 << Layers.IgnoreRaycast), QueryTriggerInteraction.Ignore);

        static Ground TerrainGround(Terrain t, Vector3 p)
        {
            if (!t || !t.terrainData) { LastReason = "terrain (no data)"; return Ground.Grass; }
            var d = t.terrainData;
            Vector3 local = p - t.transform.position;
            int x = Mathf.Clamp((int)(local.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
            int z = Mathf.Clamp((int)(local.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
            var a = d.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int l = 1; l < a.GetLength(2); l++) if (a[0, 0, l] > a[0, 0, best]) best = l;
            var layers = d.terrainLayers;
            var layer = layers != null && best < layers.Length ? layers[best] : null;
            if (layer)
            {
                // the texture says what is drawn ("withered_grass" on the bog's dry fen); the layer name says the rest
                if (layer.diffuseTexture && Match(Tokens(layer.diffuseTexture.name), out var gt)) { LastReason = "terrain texture " + layer.diffuseTexture.name; return gt; }
                if (Match(Tokens(layer.name), out var gl)) { LastReason = "terrain layer " + layer.name; return gl; }
                LastReason = "terrain layer " + layer.name + " (unknown)";
            }
            else LastReason = "terrain layer " + best + " (unnamed)";
            // Morriston's terrain builder order, when the layer has no telling name: Grass, Dirt, Pavement, Rubble, Lawn
            switch (best)
            {
                case 1: return Ground.Dirt;
                case 2: return Ground.Concrete;
                case 3: return Ground.Gravel;
                default: return Ground.Grass;
            }
        }

        /// <summary>The step bank for a surface: a recorded boot step per surface (rework 3: asphalt, mud and tiles added;
        /// gravel, carpet and water now played).</summary>
        public static string StepClip(Ground g)
        {
            switch (g)
            {
                case Ground.Asphalt: return "step_asphalt";
                case Ground.Grass: return "step_grass";
                case Ground.Dirt: return "step_dirt";
                case Ground.Mud: return "step_mud";
                case Ground.Gravel: return "step_gravel";
                case Ground.Wood: return "step_wood";
                case Ground.Metal: return "step_metal";
                case Ground.Tile: return "step_tile";
                case Ground.Carpet: return "step_carpet";
                case Ground.Water: return "step_water";
                default: return "step_concrete";       // concrete, paving, kerbs, glass underfoot
            }
        }

        public static string StepClip(Kind k) => StepClip(k == Kind.Grass ? Ground.Grass : k == Kind.Dirt ? Ground.Dirt : k == Kind.Wood ? Ground.Wood : k == Kind.Metal ? Ground.Metal : Ground.Concrete);

        /// <summary>The footstep key for the ground under <paramref name="feet"/>: the probe the player's footsteps use,
        /// with the surface and the collider found. <see cref="LastStep"/> says why.</summary>
        public static string StepKeyUnder(Vector3 feet, out Ground ground, out Collider under)
        {
            under = null;
            ground = Ground.Concrete;
            if (Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, out var hit, 1.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                under = hit.collider;
                ground = GroundOf(hit.collider, hit.point);
            }
            else LastReason = "no ground";
            string key = StepClip(ground);
            LastStep = key + " | " + ground + " | " + (under ? under.name : "-") + " | " + LastReason;
            return key;
        }

        /// <summary>The last footstep's key, surface, collider and reason (tests and the debug log).</summary>
        public static string LastStep { get; private set; } = "";

        public static string ImpactClip(Kind k)
        {
            switch (k)
            {
                case Kind.Metal: return "impact_metal";
                case Kind.Wood: return "impact_wood";
                case Kind.Glass: return "impact_glass";
                case Kind.Grass: case Kind.Dirt: return "impact_dirt";
                default: return "impact_concrete";
            }
        }
    }
}

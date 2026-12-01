using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The UI's own pictograms (rework 2, UI006): status icons (status chips), container and equipment glyphs, small
    /// marks. Each glyph is an original vector drawing on a 24-unit grid (y down, 2-unit padding, strokes at least
    /// 1.6 units), defined here as a signed distance function and rasterised with analytic anti-aliasing: one ink,
    /// solid silhouettes, no faces, no text, no shading. That is what keeps them from reading as emoji (research C1).
    /// The editor bakes them to PNGs in Art/Rework2/ui/Resources/Glyphs (IconBaker); at run time a missing PNG is
    /// painted on the fly, so the HUD never shows an empty plate.
    /// </summary>
    public static class Glyphs
    {
        public const int Grid = 24;
        public const int BakeSize = 128;

        /// <summary>Every glyph id, in the order of the contact sheet.</summary>
        public static readonly string[] Ids =
        {
            "hunger", "thirst", "stamina", "health", "bleeding", "injured", "pain", "infected", "tired", "cold", "hot",
            "wet", "heavy", "panic", "torch", "pills", "noise",
            "ground", "cupboard", "fridge", "car", "body", "crate", "bin", "backpack", "hands", "check", "cross", "lock", "generic",
            "item_can", "item_drink", "item_bottle", "item_bar", "item_crisps", "item_apple", "item_ration", "item_medkit", "item_bandage",
            "item_ammo", "item_gear", "item_scrap", "item_tape", "item_cloth", "item_planks", "item_nails", "item_powder", "item_jerrycan",
            "item_piston", "item_toolbox", "item_sight", "item_muzzle", "item_suppressor", "item_magazine", "item_grip",
            "item_paper", "item_badge"
        };

        static readonly Dictionary<string, Func<Vector2, float>> shapes = new Dictionary<string, Func<Vector2, float>>
        {
            // ------------------------------------------------------------------ status
            // knife and fork, upright and parallel
            ["hunger"] = p =>
            {
                float tines = Min(Seg(p, V(5.4f, 2.6f), V(5.4f, 8.2f), 0.9f), Seg(p, V(8f, 2.6f), V(8f, 8.2f), 0.9f), Seg(p, V(10.6f, 2.6f), V(10.6f, 8.2f), 0.9f));
                float bridge = Poly(p, V(4.5f, 7.4f), V(11.5f, 7.4f), V(11.5f, 9.2f), V(9.4f, 11.8f), V(6.6f, 11.8f), V(4.5f, 9.2f)) - 0.1f;
                float handle = Seg(p, V(8f, 11f), V(8f, 21.4f), 1.35f);
                float blade = Poly(p, V(15.1f, 13.2f), V(15.1f, 4.6f), V(15.9f, 2.7f), V(17.2f, 2.5f), V(18.4f, 3.9f), V(18.9f, 7f), V(18.7f, 13.2f)) - 0.2f;
                float knifeHandle = Seg(p, V(16.9f, 13.4f), V(16.9f, 21.4f), 1.45f);
                return Min(tines, bridge, handle, blade, knifeHandle);
            },
            // a tumbler with a water line
            ["thirst"] = p =>
            {
                float glass = Poly(p, V(4.6f, 2.8f), V(19.4f, 2.8f), V(17.4f, 21.2f), V(6.6f, 21.2f));
                float wall = Mathf.Abs(glass + 1f) - 1f;
                float wave = 11.2f + 0.75f * Mathf.Sin((p.x - 4.5f) * 0.95f);
                float water = Mathf.Max(glass + 3.1f, wave - p.y);
                return Mathf.Min(wall, water);
            },
            // a pair of lungs on a windpipe
            ["stamina"] = p =>
            {
                float pipe = Min(Seg(p, V(12f, 2.4f), V(12f, 10.2f), 1.25f), Seg(p, V(12f, 9.8f), V(9.4f, 13.2f), 1.05f), Seg(p, V(12f, 9.8f), V(14.6f, 13.2f), 1.05f));
                float cut = Min(Seg(p, V(12f, 0f), V(12f, 10.2f), 2.6f), Seg(p, V(12f, 9.8f), V(9.4f, 13.2f), 2.3f), Seg(p, V(12f, 9.8f), V(14.6f, 13.2f), 2.3f));
                float left = Mathf.Max(Ellipse(p, V(7.3f, 13.4f), V(5f, 7.8f)), p.x - 10.4f);
                float right = Mathf.Max(Ellipse(p, V(16.7f, 13.4f), V(5f, 7.8f)), 13.6f - p.x);
                float lobes = Mathf.Max(Mathf.Min(left, right), p.y - 21.2f);
                return Mathf.Min(pipe, Mathf.Max(lobes, -cut));
            },
            // a heart with a pulse line knocked out of it
            ["health"] = p =>
            {
                float heart = Min(Circle(p, V(8.1f, 8.6f), 4.9f), Circle(p, V(15.9f, 8.6f), 4.9f), Poly(p, V(3.6f, 10.6f), V(20.4f, 10.6f), V(12f, 21f)) - 0.4f);
                float pulse = Line(p, 0.95f, V(1f, 13f), V(7.4f, 13f), V(9.2f, 9.6f), V(11.6f, 16.6f), V(13.9f, 8.2f), V(15.8f, 13f), V(23f, 13f));
                return Mathf.Max(heart, -pulse);
            },
            // a drop falling from a short cut
            ["bleeding"] = p =>
            {
                float cut = Line(p, 0.85f, V(4.6f, 4.6f), V(7.6f, 3.1f), V(10.6f, 4.8f), V(13.6f, 3.2f), V(16.6f, 4.8f), V(19.4f, 3.6f));
                float drop = Min(Circle(p, V(12f, 15.8f), 5.2f), Poly(p, V(12f, 7.4f), V(16.95f, 14.3f), V(7.05f, 14.3f)));
                return Mathf.Min(cut, drop);
            },
            // a bone with a crack through it
            ["injured"] = p =>
            {
                Vector2 a = V(6.6f, 17.4f), b = V(17.4f, 6.6f), d = (b - a).normalized, n = new Vector2(d.y, -d.x);
                float bone = Min(Seg(p, a, b, 2.1f),
                    Circle(p, a - d * 0.6f + n * 1.9f, 2.5f), Circle(p, a - d * 0.6f - n * 1.9f, 2.5f),
                    Circle(p, b + d * 0.6f + n * 1.9f, 2.5f), Circle(p, b + d * 0.6f - n * 1.9f, 2.5f));
                Vector2 c = (a + b) * 0.5f;
                float crack = Line(p, 0.8f, c - n * 4.5f - d * 0.6f, c - n * 1.2f + d * 1.1f, c + n * 1.2f - d * 1.1f, c + n * 4.5f + d * 0.6f);
                return Mathf.Max(bone, -crack);
            },
            // an eight-point burst with a hole: a jolt of pain
            ["pain"] = p =>
            {
                var pts = new Vector2[16];
                for (int i = 0; i < 16; i++)
                {
                    float ang = (i * 22.5f - 90f) * Mathf.Deg2Rad;
                    float r = i % 2 == 0 ? 10.2f : 5.2f;
                    pts[i] = new Vector2(12f + Mathf.Cos(ang) * r, 12f + Mathf.Sin(ang) * r);
                }
                return Mathf.Max(Poly(p, pts) - 0.3f, -Circle(p, V(12f, 12f), 2.6f));
            },
            // a round cell with six short spikes
            ["infected"] = p =>
            {
                float cell = Circle(p, V(12f, 12f), 5.6f);
                float spikes = float.MaxValue;
                for (int i = 0; i < 6; i++)
                {
                    float ang = (i * 60f - 90f) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    spikes = Min(spikes, Seg(p, V(12f, 12f) + dir * 5f, V(12f, 12f) + dir * 8.4f, 0.95f), Circle(p, V(12f, 12f) + dir * 9.1f, 1.75f));
                }
                float dots = Min(Circle(p, V(10.2f, 10.6f), 1.15f), Circle(p, V(14.2f, 11.6f), 1.0f), Circle(p, V(11.4f, 14.4f), 0.9f));
                return Mathf.Max(Mathf.Min(cell, spikes), -dots);
            },
            // a crescent moon and a small star
            ["tired"] = p =>
            {
                float moon = Mathf.Max(Circle(p, V(10.6f, 12.6f), 8.4f), -Circle(p, V(15.6f, 8.6f), 7.2f));
                float star = Star4(p, V(18.6f, 16.4f), 3.4f, 0.9f);
                return Mathf.Min(moon, star);
            },
            // a snowflake: six arms with branches
            ["cold"] = p =>
            {
                float d = float.MaxValue;
                for (int i = 0; i < 6; i++)
                {
                    float ang = (i * 60f - 90f) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    var c = V(12f, 12f);
                    d = Mathf.Min(d, Seg(p, c, c + dir * 9.6f, 0.95f));
                    var m = c + dir * 6.4f;
                    var l = new Vector2(dir.x * 0.5f - dir.y * 0.866f, dir.y * 0.5f + dir.x * 0.866f);
                    var rr = new Vector2(dir.x * 0.5f + dir.y * 0.866f, dir.y * 0.5f - dir.x * 0.866f);
                    d = Min(d, Seg(p, m, m + l * 2.9f, 0.85f), Seg(p, m, m + rr * 2.9f, 0.85f));
                }
                return d;
            },
            // a thermometer with heat lines
            ["hot"] = p =>
            {
                float tube = Mathf.Abs(Seg(p, V(9f, 4.2f), V(9f, 14f), 2.7f)) - 0.8f;
                float bulb = Circle(p, V(9f, 17.6f), 4.0f);
                float mercury = Seg(p, V(9f, 7.6f), V(9f, 15f), 1.05f);
                float heat = Min(WavyV(p, 15.6f, 4.2f, 15.2f), WavyV(p, 19.4f, 4.2f, 15.2f));
                return Min(Mathf.Max(tube, -bulb), bulb, mercury, heat);
            },
            // a cloud with three rain lines
            ["wet"] = p =>
            {
                float cloud = Min(Circle(p, V(8.2f, 10f), 4.1f), Circle(p, V(13.2f, 7.8f), 5.1f), Circle(p, V(17.6f, 10.6f), 3.6f), Box(p, V(12.6f, 12f), V(7f, 2.1f), 1.6f));
                cloud = Mathf.Max(cloud, p.y - 14f);
                float rain = Min(Seg(p, V(8.4f, 17f), V(7f, 20.8f), 1.0f), Seg(p, V(12.9f, 17f), V(11.5f, 21.6f), 1.0f), Seg(p, V(17.4f, 17f), V(16f, 20.8f), 1.0f));
                return Mathf.Min(cloud, rain);
            },
            // a pack with a down chevron: heavy load
            ["heavy"] = p =>
            {
                float pack = Box(p, V(12f, 13.6f), V(7f, 7.6f), 2.6f);
                float strap = Mathf.Max(Mathf.Abs(Circle(p, V(12f, 6f), 3f)) - 0.85f, p.y - 6.2f);
                float chevron = Line(p, 1.05f, V(8.4f, 10.6f), V(12f, 14.6f), V(15.6f, 10.6f));
                float pocket = Mathf.Abs(Box(p, V(12f, 18.2f), V(4.2f, 1.9f), 1f)) - 0.6f;
                return Mathf.Min(Mathf.Max(pack, -Mathf.Min(chevron, pocket)), strap);
            },
            // a wide-open eye with alarm lines: panic
            ["panic"] = p =>
            {
                // a lens 19 wide and 10 tall: two circles of r 11.4 whose centres sit 6.4 above and below the middle
                float upper = Circle(p, V(12f, 20.4f), 11.4f), lower = Circle(p, V(12f, 7.6f), 11.4f);
                float eye = Mathf.Max(upper, lower);
                float outline = Mathf.Abs(eye + 0.9f) - 0.9f;
                float iris = Circle(p, V(12f, 14f), 3.6f);
                float pupil = Circle(p, V(12f, 14f), 1.1f);
                float alarm = Min(Seg(p, V(12f, 2.2f), V(12f, 5.2f), 0.9f), Seg(p, V(5.6f, 3.8f), V(7.2f, 6.4f), 0.9f), Seg(p, V(18.4f, 3.8f), V(16.8f, 6.4f), 0.9f));
                return Min(outline, Mathf.Max(iris, -pupil), alarm);
            },
            // a torch with its beam
            ["torch"] = p =>
            {
                // a straight barrel with a squared head and a thumb switch, three rays ahead of the lens
                float body = Box(p, V(7.6f, 14f), V(5f, 2.2f), 1.2f);
                float head = Box(p, V(13.8f, 14f), V(1.9f, 3.4f), 0.7f);
                float button = Box(p, V(7.4f, 11.4f), V(1.4f, 0.9f), 0.5f);
                float beam = Min(Seg(p, V(18f, 14f), V(21.6f, 14f), 0.9f), Seg(p, V(17.6f, 10.6f), V(20.6f, 7.8f), 0.9f), Seg(p, V(17.6f, 17.4f), V(20.6f, 20.2f), 0.9f));
                return Min(body, head, button, beam);
            },
            // a capsule split across the middle, and a scored tablet: painkillers
            ["pills"] = p =>
            {
                Vector2 a = V(5.6f, 15.4f), b = V(14.2f, 6.8f), c = (a + b) * 0.5f, n = new Vector2(1f, 1f).normalized;
                float capsule = Seg(p, a, b, 3.7f);
                float split = Seg(p, c - n * 5f, c + n * 5f, 0.7f);
                float shell = Mathf.Max(Mathf.Abs(capsule + 0.9f) - 0.9f, Vector2.Dot(p - c, new Vector2(1f, -1f).normalized) - 0f);
                float half = Mathf.Max(capsule, -Vector2.Dot(p - c, new Vector2(1f, -1f).normalized));
                float tablet = Mathf.Max(Circle(p, V(17.6f, 17.6f), 3.9f), -Seg(p, V(15f, 20.2f), V(20.2f, 15f), 0.55f));
                return Min(Mathf.Max(Mathf.Min(shell, half), -split), tablet);
            },
            // sound arcs from a point
            ["noise"] = p =>
            {
                var c = V(6f, 12f);
                return Min(Circle(p, c, 2.6f), Arc(p, c, 6.2f, 45f, 0.95f), Arc(p, c, 10.2f, 42f, 0.95f), Arc(p, c, 14.2f, 38f, 0.95f));
            },

            // ------------------------------------------------------------------ containers and equipment
            ["ground"] = p => Min(Seg(p, V(2.6f, 19.6f), V(21.4f, 19.6f), 0.95f), Box(p, V(7.4f, 14.6f), V(3f, 3.2f), 0.8f), Circle(p, V(15.2f, 15.2f), 2.9f), Seg(p, V(18.4f, 12.2f), V(20.6f, 17.4f), 0.9f)),
            ["cupboard"] = p =>
            {
                float frame = Mathf.Abs(Box(p, V(12f, 12f), V(8.4f, 9f), 1.2f)) - 0.85f;
                return Min(frame, Seg(p, V(12f, 3.6f), V(12f, 20.4f), 0.85f), Circle(p, V(9.6f, 12f), 1.1f), Circle(p, V(14.4f, 12f), 1.1f));
            },
            ["fridge"] = p =>
            {
                float frame = Mathf.Abs(Box(p, V(12f, 12f), V(6.6f, 9.6f), 1.6f)) - 0.85f;
                return Min(frame, Seg(p, V(5.8f, 9f), V(18.2f, 9f), 0.85f), Seg(p, V(8.6f, 5f), V(8.6f, 7f), 0.85f), Seg(p, V(8.6f, 11.4f), V(8.6f, 15f), 0.85f));
            },
            ["car"] = p =>
            {
                float body = Min(Box(p, V(12f, 14f), V(10f, 3f), 1.6f), Poly(p, V(6.2f, 11.6f), V(8.6f, 6.6f), V(15.6f, 6.6f), V(18.6f, 11.6f)) - 0.4f);
                float windows = Min(Poly(p, V(8.3f, 10.6f), V(9.6f, 8.2f), V(11.6f, 8.2f), V(11.6f, 10.6f)), Poly(p, V(13f, 10.6f), V(13f, 8.2f), V(15f, 8.2f), V(16.6f, 10.6f)));
                float wheels = Min(Circle(p, V(7f, 17.4f), 2.6f), Circle(p, V(17f, 17.4f), 2.6f));
                float arches = Min(Circle(p, V(7f, 17.4f), 3.6f), Circle(p, V(17f, 17.4f), 3.6f));
                return Mathf.Min(Mathf.Max(body, -Mathf.Min(windows, arches)), wheels);
            },
            ["body"] = p => Min(Circle(p, V(5f, 14.6f), 2.6f), Seg(p, V(8.6f, 15.2f), V(14.6f, 15.6f), 2.2f), Seg(p, V(14.6f, 14.8f), V(21f, 13.6f), 1.2f), Seg(p, V(14.6f, 16.4f), V(20.6f, 17.4f), 1.2f), Seg(p, V(2.6f, 20f), V(21.4f, 20f), 0.8f)),
            ["crate"] = p =>
            {
                float box = Mathf.Abs(Box(p, V(12f, 13.4f), V(8.6f, 7f), 0.8f)) - 0.85f;
                float lid = Seg(p, V(3.4f, 9.6f), V(20.6f, 9.6f), 0.85f);
                float latch = Box(p, V(12f, 10.6f), V(1.6f, 1.8f), 0.4f);
                return Min(box, lid, latch);
            },
            ["bin"] = p =>
            {
                float can = Poly(p, V(6.2f, 7f), V(17.8f, 7f), V(16.6f, 20.4f), V(7.4f, 20.4f)) - 0.3f;
                float ribs = Min(Seg(p, V(10f, 9.8f), V(10.3f, 17.8f), 0.7f), Seg(p, V(14f, 9.8f), V(13.7f, 17.8f), 0.7f));
                float lid = Seg(p, V(4.6f, 4.6f), V(19.4f, 4.6f), 1.1f);
                float handle = Seg(p, V(10.4f, 2.6f), V(13.6f, 2.6f), 0.8f);
                return Min(Mathf.Max(can, -ribs), lid, handle);
            },
            ["backpack"] = p =>
            {
                float pack = Box(p, V(12f, 13.6f), V(7f, 7.6f), 2.6f);
                float strap = Mathf.Max(Mathf.Abs(Circle(p, V(12f, 6f), 3f)) - 0.85f, p.y - 6.2f);
                float pocket = Mathf.Abs(Box(p, V(12f, 16.4f), V(4.4f, 2.8f), 1.2f)) - 0.6f;
                float flap = Seg(p, V(7.6f, 10.2f), V(16.4f, 10.2f), 0.6f);
                return Mathf.Min(Mathf.Max(pack, -Mathf.Min(pocket, flap)), strap);
            },
            // an open hand, palm out (equipment: hands)
            ["hands"] = p =>
            {
                float palm = Box(p, V(12.4f, 15.2f), V(5.2f, 5f), 2.6f);
                float fingers = Min(Seg(p, V(8.4f, 12f), V(8.4f, 5.6f), 1.25f), Seg(p, V(11.2f, 11f), V(11.2f, 3.6f), 1.25f), Seg(p, V(14f, 11f), V(14f, 4.2f), 1.25f), Seg(p, V(16.6f, 12f), V(16.6f, 6.4f), 1.2f));
                float thumb = Seg(p, V(8.2f, 16.4f), V(4.6f, 12.4f), 1.3f);
                return Min(palm, fingers, thumb);
            },
            ["check"] = p => Line(p, 1.35f, V(4.6f, 12.6f), V(9.6f, 17.6f), V(19.6f, 6.4f)),
            // a trend chevron pointing down (drawn flipped for up); not in Ids: it is a mark, painted at run time
            ["chevron"] = p => Line(p, 2.6f, V(4f, 7f), V(12f, 16f), V(20f, 7f)),
            ["cross"] = p => Mathf.Min(Seg(p, V(6f, 6f), V(18f, 18f), 1.35f), Seg(p, V(18f, 6f), V(6f, 18f), 1.35f)),
            ["lock"] = p =>
            {
                float body = Box(p, V(12f, 15.2f), V(6.6f, 5.4f), 1.2f);
                float shackle = Mathf.Max(Mathf.Abs(Seg(p, V(12f, 8.6f), V(12f, 10f), 4.2f)) - 0.95f, p.y - 10.4f);
                return Mathf.Max(Mathf.Min(body, shackle), -Seg(p, V(12f, 14.2f), V(12f, 16.6f), 0.9f));
            },
            ["generic"] = p => Mathf.Max(Poly(p, V(12f, 2.6f), V(21.4f, 12f), V(12f, 21.4f), V(2.6f, 12f)) - 0.6f, -Circle(p, V(12f, 12f), 3f)),

            // ------------------------------------------------------------------ placeholder item pictograms
            // Items whose 3D model is still a primitive stand-in show one of these in the inventory instead of a
            // render of the stand-in (UIIcons.placeholderIcon); the real renders replace them when the item models land.
            ["item_can"] = p =>
            {
                float can = Box(p, V(12f, 12.6f), V(6.8f, 8.8f), 1.4f);
                float rims = Min(Seg(p, V(4f, 6.4f), V(20f, 6.4f), 0.55f), Seg(p, V(4f, 18.8f), V(20f, 18.8f), 0.55f));
                float label = Mathf.Abs(Box(p, V(12f, 12.6f), V(4.2f, 3.2f), 0.8f)) - 0.5f;
                return Mathf.Max(can, -Mathf.Min(rims, label));
            },
            ["item_drink"] = p =>
            {
                float can = Min(Box(p, V(12f, 13.4f), V(5.4f, 8.2f), 1.8f), Box(p, V(12f, 4.6f), V(4.2f, 1.2f), 0.6f));
                float cut = Min(Seg(p, V(5f, 6.8f), V(19f, 6.8f), 0.5f), Seg(p, V(5f, 19.6f), V(19f, 19.6f), 0.5f), Seg(p, V(9.4f, 9.6f), V(9.4f, 17f), 0.6f));
                float tab = Mathf.Abs(Circle(p, V(14f, 2.6f), 1.2f)) - 0.45f;
                return Mathf.Min(Mathf.Max(can, -cut), tab);
            },
            ["item_bottle"] = p =>
            {
                float body = Min(Box(p, V(12f, 3.4f), V(2.1f, 1.3f), 0.4f), Box(p, V(12f, 6.2f), V(1.8f, 1.6f), 0.2f),
                    Poly(p, V(10.2f, 7.4f), V(13.8f, 7.4f), V(16.6f, 10.6f), V(7.4f, 10.6f)), Box(p, V(12f, 15.4f), V(4.6f, 6.2f), 1.6f));
                float ribs = Min(Seg(p, V(6f, 13.2f), V(18f, 13.2f), 0.45f), Seg(p, V(6f, 17.6f), V(18f, 17.6f), 0.45f), Seg(p, V(9f, 4.8f), V(15f, 4.8f), 0.35f));
                return Mathf.Max(body, -ribs);
            },
            ["item_bar"] = p =>
            {
                float bar = Box(p, V(12f, 12f), V(7.6f, 4.4f), 0.5f);
                float crimpL = Poly(p, V(4.6f, 7.6f), V(2.6f, 8.6f), V(3.6f, 10.3f), V(2.6f, 12f), V(3.6f, 13.7f), V(2.6f, 15.4f), V(4.6f, 16.4f));
                float crimpR = Poly(p, V(19.4f, 7.6f), V(21.4f, 8.6f), V(20.4f, 10.3f), V(21.4f, 12f), V(20.4f, 13.7f), V(21.4f, 15.4f), V(19.4f, 16.4f));
                float seams = Min(Seg(p, V(6.2f, 7f), V(6.2f, 17f), 0.45f), Seg(p, V(17.8f, 7f), V(17.8f, 17f), 0.45f), Seg(p, V(9f, 12f), V(15f, 12f), 0.45f));
                return Mathf.Max(Min(bar, crimpL, crimpR), -seams);
            },
            ["item_crisps"] = p =>
            {
                float bag = Poly(p, V(6f, 4.6f), V(18f, 4.6f), V(19.4f, 12f), V(18f, 19.4f), V(6f, 19.4f), V(4.6f, 12f)) - 0.4f;
                float crimp = Min(Line(p, 0.45f, V(5.4f, 6.6f), V(7.4f, 5.8f), V(9.4f, 6.6f), V(11.4f, 5.8f), V(13.4f, 6.6f), V(15.4f, 5.8f), V(17.4f, 6.6f), V(19f, 5.8f)),
                    Line(p, 0.45f, V(5.4f, 17.4f), V(7.4f, 18.2f), V(9.4f, 17.4f), V(11.4f, 18.2f), V(13.4f, 17.4f), V(15.4f, 18.2f), V(17.4f, 17.4f), V(19f, 18.2f)));
                float logo = Mathf.Abs(Circle(p, V(12f, 12f), 2.8f)) - 0.55f;
                return Mathf.Max(bag, -Mathf.Min(crimp, logo));
            },
            ["item_apple"] = p =>
            {
                float apple = Mathf.Max(Min(Circle(p, V(9.4f, 13.6f), 5.6f), Circle(p, V(14.6f, 13.6f), 5.6f)), -Circle(p, V(12f, 7f), 1.8f));
                float stem = Seg(p, V(12f, 8.6f), V(12.9f, 3.8f), 0.8f);
                float leaf = Poly(p, V(13.6f, 5.8f), V(15.8f, 3.2f), V(19f, 3.6f), V(16.8f, 6.4f)) - 0.3f;
                return Min(apple, stem, leaf);
            },
            ["item_medkit"] = p =>
            {
                float caseBox = Box(p, V(12f, 14f), V(9.2f, 6.8f), 1.4f);
                float handle = Mathf.Max(Mathf.Abs(Box(p, V(12f, 6.6f), V(3.4f, 2f), 1.2f)) - 0.85f, p.y - 7.2f);
                float plus = Min(Box(p, V(12f, 14f), V(1.3f, 4.2f), 0.2f), Box(p, V(12f, 14f), V(4.2f, 1.3f), 0.2f));
                return Mathf.Min(Mathf.Max(caseBox, -plus), handle);
            },
            ["item_bandage"] = p =>
            {
                var c = V(10f, 11.4f);
                float roll = Mathf.Max(Circle(p, c, 6.6f), -Circle(p, c, 2.2f));
                float layer = Mathf.Abs(Circle(p, c, 4.3f)) - 0.35f;
                float tail = Poly(p, V(10f, 16.2f), V(21.2f, 15.4f), V(21.2f, 19.6f), V(10f, 18f)) - 0.2f;
                return Mathf.Min(Mathf.Max(roll, -layer), tail);
            },
            ["item_ammo"] = p =>
            {
                float d = float.MaxValue;
                foreach (float x in new[] { 6.6f, 12f, 17.4f })
                {
                    float round = Min(Box(p, V(x, 15f), V(1.9f, 4.6f), 0.3f), Circle(p, V(x, 9.4f), 1.9f), Box(p, V(x, 10.6f), V(1.9f, 1.2f), 0.1f), Box(p, V(x, 20.1f), V(2.3f, 0.6f), 0.2f));
                    float band = Seg(p, V(x - 2.4f, 11.2f), V(x + 2.4f, 11.2f), 0.35f);
                    d = Mathf.Min(d, Mathf.Max(round, -band));
                }
                return d;
            },
            ["item_gear"] = p =>
            {
                var pts = new Vector2[32];
                for (int i = 0; i < 32; i++)
                {
                    float ang = (i * 11.25f + 5.6f) * Mathf.Deg2Rad;
                    float r = (i / 2) % 2 == 0 ? 9.4f : 7f;
                    pts[i] = new Vector2(12f + Mathf.Cos(ang) * r, 12f + Mathf.Sin(ang) * r);
                }
                return Mathf.Max(Poly(p, pts) - 0.2f, -Circle(p, V(12f, 12f), 3.2f));
            },
            ["item_scrap"] = p =>
            {
                float plate = Poly(p, V(3.4f, 9f), V(9f, 4.6f), V(13f, 7.6f), V(19.4f, 4.2f), V(20.8f, 11f), V(17f, 15.4f), V(20f, 19.8f), V(10f, 19.4f), V(6.4f, 16f), V(3f, 17.4f)) - 0.3f;
                // a bend crease across the plate and two rivet holes near its edge (not two dots and a line: a face)
                float holes = Min(Seg(p, V(5.4f, 11.6f), V(18.4f, 14.2f), 0.45f), Circle(p, V(6f, 16.4f), 0.9f), Circle(p, V(17.2f, 7.4f), 0.9f));
                return Mathf.Max(plate, -holes);
            },
            ["item_tape"] = p =>
            {
                var c = V(10.6f, 11.2f);
                float roll = Mathf.Max(Circle(p, c, 7.6f), -Circle(p, c, 3.6f));
                float tail = Poly(p, V(13.6f, 17.6f), V(21.4f, 14.6f), V(22f, 17.4f), V(14.8f, 20.6f));
                return Mathf.Min(roll, tail);
            },
            ["item_sight"] = p =>
            {
                float body = Min(Box(p, V(12f, 18f), V(8.4f, 1.3f), 0.4f), Box(p, V(12f, 11f), V(6.6f, 4.6f), 1.8f), Box(p, V(8.6f, 16f), V(1.3f, 1.4f), 0.2f), Box(p, V(15.4f, 16f), V(1.3f, 1.4f), 0.2f));
                float lens = Mathf.Abs(Circle(p, V(12f, 11f), 2.6f)) - 0.6f;
                return Mathf.Min(Mathf.Max(body, -Circle(p, V(12f, 11f), 3.2f)), Mathf.Min(lens, Circle(p, V(12f, 11f), 0.9f)));
            },
            ["item_suppressor"] = p =>
            {
                float tube = Min(Box(p, V(13f, 12f), V(8.4f, 3f), 1.2f), Box(p, V(3.4f, 12f), V(1.4f, 1.9f), 0.3f));
                float seams = Min(Seg(p, V(9f, 8f), V(9f, 16f), 0.45f), Seg(p, V(17f, 8f), V(17f, 16f), 0.45f));
                return Mathf.Max(tube, -seams);
            },
            ["item_muzzle"] = p =>
            {
                float body = Min(Box(p, V(13.6f, 12f), V(6f, 4f), 1f), Box(p, V(5.4f, 12f), V(2.4f, 2.6f), 0.3f));
                float vents = Min(Box(p, V(11f, 9.8f), V(0.8f, 1.5f), 0.4f), Box(p, V(14f, 9.8f), V(0.8f, 1.5f), 0.4f), Box(p, V(17f, 9.8f), V(0.8f, 1.5f), 0.4f), Seg(p, V(20f, 12f), V(22f, 12f), 0.7f));
                return Mathf.Max(body, -vents);
            },
            ["item_magazine"] = p =>
            {
                float mag = Poly(p, V(8.4f, 3f), V(14.4f, 3f), V(15.6f, 11.6f), V(18.6f, 20.4f), V(12.6f, 21.6f), V(10.2f, 13f)) - 0.5f;
                float window = Seg(p, V(11.9f, 7f), V(13.2f, 13.4f), 0.5f);
                float lip = Seg(p, V(9f, 5.2f), V(14f, 5.2f), 0.4f);
                return Mathf.Max(mag, -Mathf.Min(window, lip));
            },
            ["item_grip"] = p =>
            {
                Vector2 a = V(4.6f, 18.6f), b = V(19.4f, 5.4f), d = (b - a).normalized, n = new Vector2(-d.y, d.x);
                float handle = Seg(p, a, b, 3f);
                float wraps = float.MaxValue;
                for (int k = 1; k <= 4; k++)
                {
                    var m = a + (b - a) * (k / 5f);
                    wraps = Mathf.Min(wraps, Seg(p, m - n * 4f + d * 0.6f, m + n * 4f - d * 0.6f, 0.4f));
                }
                return Mathf.Max(handle, -wraps);
            },
            // a written sheet with a folded corner (rework 2 integration: blueprints and radio transcripts)
            ["item_paper"] = p =>
            {
                float sheet = Box(p, V(12f, 12f), V(6.6f, 8.8f), 0.5f);
                float corner = Poly(p, V(14.2f, 2.6f), V(19.2f, 2.6f), V(19.2f, 7.6f));
                float lines = Min(Seg(p, V(8f, 9.6f), V(13.6f, 9.6f), 0.55f), Seg(p, V(8f, 12.6f), V(16f, 12.6f), 0.55f),
                                  Seg(p, V(8f, 15.6f), V(16f, 15.6f), 0.55f), Seg(p, V(8f, 18.4f), V(13f, 18.4f), 0.55f));
                return Mathf.Max(Mathf.Max(sheet, -corner), -lines);
            },
            // a round pin badge with a raised rim (rework 2 integration: the collectible badges)
            ["item_badge"] = p =>
            {
                var c = V(12f, 12.4f);
                float disc = Circle(p, c, 8.2f);
                float groove = Mathf.Abs(Circle(p, c, 5.8f)) - 0.6f;
                float star = Circle(p, c, 2.2f);
                return Mathf.Min(Mathf.Max(disc, -groove), star);
            },
            ["item_cloth"] = p =>
            {
                float cloth = Mathf.Max(Box(p, V(12f, 13f), V(8.8f, 6.8f), 1.4f), -Poly(p, V(16.4f, 5f), V(22f, 5f), V(22f, 10.6f)));
                float folds = Min(Seg(p, V(3f, 11f), V(21f, 11f), 0.5f), Seg(p, V(12f, 11f), V(12f, 20.6f), 0.5f), Seg(p, V(16.4f, 6.4f), V(20.6f, 10.6f), 0.5f));
                return Mathf.Max(cloth, -folds);
            },
            ["item_planks"] = p =>
            {
                float planks = Min(Box(p, V(12f, 8.4f), V(9.6f, 2.8f), 0.4f), Box(p, V(12f, 15.6f), V(9.6f, 2.8f), 0.4f));
                float grain = Min(Seg(p, V(5f, 7.8f), V(11f, 8.6f), 0.35f), Seg(p, V(13f, 15f), V(19f, 16f), 0.35f), Circle(p, V(16f, 8.4f), 0.8f), Circle(p, V(7f, 15.6f), 0.8f));
                return Mathf.Max(planks, -grain);
            },
            ["item_nails"] = p =>
            {
                float d = float.MaxValue;
                foreach (var (x, top) in new[] { (7f, 4f), (12f, 3f), (17f, 4.6f) })
                    d = Min(d, Box(p, V(x, top), V(2.3f, 0.8f), 0.3f), Seg(p, V(x, top), V(x, 18.6f), 0.8f), Poly(p, V(x - 0.8f, 18.4f), V(x + 0.8f, 18.4f), V(x, 21.4f)));
                return d;
            },
            ["item_powder"] = p =>
            {
                float tin = Min(Box(p, V(12f, 14.4f), V(7f, 6.4f), 1.2f), Box(p, V(12f, 6.8f), V(7.8f, 1.5f), 0.6f));
                float flame = Poly(p, V(12f, 10.2f), V(14.6f, 14.4f), V(13.4f, 17.8f), V(10.6f, 17.8f), V(9.4f, 14.4f)) - 0.2f;
                float seam = Seg(p, V(4.6f, 8.8f), V(19.4f, 8.8f), 0.4f);
                return Mathf.Max(tin, -Mathf.Min(flame, seam));
            },
            ["item_toolbox"] = p =>
            {
                float box = Box(p, V(12f, 14.6f), V(9.4f, 5.8f), 0.8f);
                float handle = Mathf.Max(Mathf.Abs(Box(p, V(12f, 7.6f), V(3.8f, 2.2f), 1f)) - 0.85f, p.y - 8.8f);
                float lid = Seg(p, V(2f, 11.8f), V(22f, 11.8f), 0.45f);
                return Mathf.Min(Mathf.Max(box, -lid), Mathf.Min(handle, Box(p, V(12f, 12.4f), V(1.5f, 1.5f), 0.3f)));
            },
            ["item_jerrycan"] = p =>
            {
                float body = Poly(p, V(4.6f, 6.2f), V(15.4f, 6.2f), V(19.4f, 10.2f), V(19.4f, 21.4f), V(4.6f, 21.4f)) - 0.6f;
                float marks = Min(Seg(p, V(7.4f, 12f), V(16.6f, 19f), 0.5f), Seg(p, V(16.6f, 12f), V(7.4f, 19f), 0.5f), Box(p, V(8.6f, 8.6f), V(2.4f, 0.9f), 0.4f));
                float spout = Seg(p, V(16.4f, 6.4f), V(20.4f, 2.6f), 1.2f);
                return Mathf.Min(Mathf.Max(body, -marks), spout);
            },
            ["item_piston"] = p =>
            {
                float head = Min(Box(p, V(12f, 7.6f), V(6.6f, 4f), 1f), Box(p, V(12f, 12.6f), V(5.6f, 2.4f), 0.4f));
                float rings = Min(Seg(p, V(4f, 6f), V(20f, 6f), 0.45f), Seg(p, V(4f, 8.4f), V(20f, 8.4f), 0.45f));
                float rod = Min(Seg(p, V(12f, 14f), V(12f, 19f), 1.9f), Mathf.Max(Circle(p, V(12f, 19.4f), 2.9f), -Circle(p, V(12f, 19.4f), 1.2f)));
                return Mathf.Min(Mathf.Max(head, -rings), rod);
            },
            ["item_ration"] = p =>
            {
                float pouch = Mathf.Max(Box(p, V(12f, 12f), V(7.6f, 8.6f), 0.8f), -Min(Poly(p, V(3.4f, 5f), V(6f, 3f), V(3.4f, 3f)), Poly(p, V(20.6f, 5f), V(18f, 3f), V(20.6f, 3f))));
                float marks = Min(Seg(p, V(4f, 6.6f), V(20f, 6.6f), 0.45f), Mathf.Abs(Box(p, V(12f, 13.4f), V(4.4f, 3.6f), 0.6f)) - 0.5f);
                return Mathf.Max(pouch, -marks);
            },
        };

        public static bool Has(string id) => id != null && shapes.ContainsKey(id);

        /// <summary>Signed distance of a glyph at a point of the 24-unit grid (negative inside).</summary>
        public static float Distance(string id, Vector2 p) => shapes.TryGetValue(id, out var f) ? f(p) : 1e3f;

        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        /// <summary>The glyph texture: the baked PNG from Resources/Glyphs, or one painted now (white on clear).</summary>
        public static Texture2D Get(string id)
        {
            if (string.IsNullOrEmpty(id)) id = "generic";
            if (cache.TryGetValue(id, out var t) && t) return t;
            t = Resources.Load<Texture2D>("Glyphs/" + id);
            if (!t)
            {
                if (!shapes.ContainsKey(id)) return id == "generic" ? null : Get("generic");
                t = Paint(id, 96);
            }
            cache[id] = t;
            return t;
        }

        /// <summary>Rasterises a glyph: white, coverage in alpha, mipmapped (it is drawn at 18 to 64 px).</summary>
        public static Texture2D Paint(string id, int size)
        {
            var px = PaintPixels(id, size);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Glyph_" + id, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        /// <summary>The raw pixels (row 0 at the bottom, as Texture2D wants them).</summary>
        public static Color32[] PaintPixels(string id, int size)
        {
            var f = shapes[id];
            var px = new Color32[size * size];
            float unitsPerPx = (float)Grid / size;
            float pxPerUnit = size / (float)Grid;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // 2x2 samples, each with its own analytic edge: clean corners where two shapes meet
                    float a = 0f;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                        {
                            var p = new Vector2((x + 0.25f + 0.5f * sx) * unitsPerPx, (size - 1 - y + 0.25f + 0.5f * sy) * unitsPerPx);
                            a += Mathf.Clamp01(0.5f - f(p) * pxPerUnit * 2f);
                        }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 0.25f * 255f));
                }
            return px;
        }

        /// <summary>Share of the live area (2..22 units) a glyph covers, 0..1 (tests: not a blob, not a hairline).</summary>
        public static float Coverage(string id, int size = 64)
        {
            var px = PaintPixels(id, size);
            int lo = Mathf.RoundToInt(size * 2f / Grid), hi = Mathf.RoundToInt(size * 22f / Grid);
            double sum = 0; int n = 0;
            for (int y = lo; y < hi; y++) for (int x = lo; x < hi; x++) { sum += px[y * size + x].a / 255.0; n++; }
            return (float)(sum / Mathf.Max(1, n));
        }

        // ------------------------------------------------------------------ distance functions
        static Vector2 V(float x, float y) => new Vector2(x, y);
        static float Min(float a, float b) => Mathf.Min(a, b);
        static float Min(float a, float b, float c) => Mathf.Min(a, Mathf.Min(b, c));
        static float Min(float a, float b, float c, float d) => Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d));
        static float Min(float a, float b, float c, float d, float e) => Mathf.Min(Min(a, b, c, d), e);
        static float Min(float a, float b, float c, float d, float e, float f) => Mathf.Min(Min(a, b, c, d), Mathf.Min(e, f));

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

        /// <summary>A capsule: the segment a-b thickened by r (round caps).</summary>
        static float Seg(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, ba.sqrMagnitude));
            return (pa - ba * h).magnitude - r;
        }

        /// <summary>A polyline stroked with half-width r.</summary>
        static float Line(Vector2 p, float r, params Vector2[] pts)
        {
            float d = float.MaxValue;
            for (int i = 0; i + 1 < pts.Length; i++) d = Mathf.Min(d, Seg(p, pts[i], pts[i + 1], r));
            return d;
        }

        /// <summary>Rounded box: centre, half size, corner radius.</summary>
        static float Box(Vector2 p, Vector2 c, Vector2 half, float rad)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(rad, rad);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - rad;
        }

        /// <summary>Approximate ellipse distance (good near the edge, which is all the rasteriser needs).</summary>
        static float Ellipse(Vector2 p, Vector2 c, Vector2 r)
        {
            Vector2 q = p - c;
            float k0 = new Vector2(q.x / r.x, q.y / r.y).magnitude;
            float k1 = new Vector2(q.x / (r.x * r.x), q.y / (r.y * r.y)).magnitude;
            return k1 < 1e-6f ? -Mathf.Min(r.x, r.y) : k0 * (k0 - 1f) / k1;
        }

        /// <summary>Exact distance to a closed polygon.</summary>
        static float Poly(Vector2 p, params Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i], w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        /// <summary>An arc of a circle opening to the right (+x), half-angle in degrees, stroked with half-width w.</summary>
        static float Arc(Vector2 p, Vector2 c, float r, float halfAngle, float w)
        {
            Vector2 q = p - c;
            float ang = Mathf.Atan2(q.y, q.x) * Mathf.Rad2Deg;
            if (Mathf.Abs(ang) <= halfAngle) return Mathf.Abs(q.magnitude - r) - w;
            float a = halfAngle * Mathf.Deg2Rad;
            var e1 = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            var e2 = c + new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * r;
            return Mathf.Min((p - e1).magnitude, (p - e2).magnitude) - w;
        }

        /// <summary>A four-point sparkle.</summary>
        static float Star4(Vector2 p, Vector2 c, float r, float inner)
        {
            return Poly(p, c + V(0, -r), c + V(inner, -inner), c + V(r, 0), c + V(inner, inner), c + V(0, r), c + V(-inner, inner), c + V(-r, 0), c + V(-inner, -inner));
        }

        /// <summary>A vertical wavy line (heat shimmer) from y0 to y1 at x.</summary>
        static float WavyV(Vector2 p, float x, float y0, float y1)
        {
            var pts = new Vector2[9];
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / (float)(pts.Length - 1);
                pts[i] = new Vector2(x + Mathf.Sin(t * Mathf.PI * 2f) * 1.1f, Mathf.Lerp(y0, y1, t));
            }
            return Line(p, 0.85f, pts);
        }
    }
}

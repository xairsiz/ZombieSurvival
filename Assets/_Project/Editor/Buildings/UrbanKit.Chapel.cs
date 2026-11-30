using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;
using static ZS.EditorTools.HouseKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// Welsh nonconformist chapels from the rework-2 kit (MAP007, research W7 and Cadw's "Chapels in Wales"):
    ///  - grand: a renamed, altered stand-in for Morriston's great chapel. A three-bay pedimented temple front with four
    ///    pairs of columns on pedestals, an entablature and a pediment with a roundel; an arched central doorway with a
    ///    round window over it; two tiers of tall round-headed windows; and an engaged square tower on the right with an
    ///    octagonal steeple (an asymmetric silhouette, never a central spire);
    ///  - plain: a gable-entry rubble chapel with a name-and-date plaque, round-headed windows, a round gable light and
    ///    a forecourt railing; a third of them boarded up (closed chapels are an everyday Welsh sight).
    /// Every name is invented. The footprint, the door and the interior (pews, pulpit, relief station) stay as before.
    /// </summary>
    public static partial class UrbanKit
    {
        static readonly string[] ChapelNames = { "BETHESDA 1868", "SALEM 1859", "HERMON 1874", "CARMEL 1862", "SOAR 1881", "BETHEL 1855", "NAZARETH 1879", "MORIAH 1866" };

        static void ChapelKit(Transform root, BuildCtx ctx, float w, float d, string name, bool grand)
        {
            w = Mathf.Clamp(w, 8f, 30f); d = Mathf.Clamp(d, 10f, 40f);
            var rng = new System.Random(ctx.rng.Next());
            var pal = new Palette
            {
                wallTag = "stone", wall = grand ? new Color(0.5f, 0.45f, 0.4f) : new Color(0.48f, 0.5f, 0.5f),
                dressTag = "kerb", dress = grand ? new Color(0.74f, 0.71f, 0.64f) : new Color(0.66f, 0.64f, 0.6f),
                stackTag = "stone", slate = new Color(0.32f, 0.34f, 0.38f), joinery = new Color(0.78f, 0.77f, 0.72f),
                door = new Color(0.22f, 0.16f, 0.12f),
            };
            if (!grand && rng.NextDouble() < 0.35)
            {
                // a rendered "hero front" chapel: painted render, cheap rubble sides (Cadw)
                pal.dressTag = "plaster"; pal.dress = new Color(0.8f, 0.78f, 0.72f);
            }
            var k = new Kit(root, pal, rng);
            bool derelict = !grand && k.Chance(0.35f);
            float hw = w * 0.5f, hd = d * 0.5f;
            float towerW = grand && w >= 16f ? 5.2f : 0f;
            // the tower is engaged against the nave's side wall, on the right as you face the front (local -x)
            float nx0 = -hw + towerW, nx1 = hw;
            float nw = nx1 - nx0, ncx = (nx0 + nx1) * 0.5f;
            float H = grand ? 11f : 7f, t = grand ? 0.6f : 0.5f;
            float frontZ = grand ? hd - 1.1f : hd;
            float pitch = grand ? 28f : 35f;
            string plaque = grand ? "BETHESDA 1871" : ChapelNames[k.rng.Next(ChapelNames.Length)];

            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.8f, 0.03f);
            // ---------------------------------------------------------------- the nave: front, sides, back
            var front = new Frame(new Vector3(ncx, 0, frontZ), 0f);
            var door = new Hole(0f, 2.2f, 0f, grand ? 4.0f : 3.4f);
            var holes = new List<Hole> { door };
            var bayWins = new List<Hole>();
            if (grand)
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    bayWins.Add(new Hole(s * nw * 0.31f, 1.5f, 1.4f, 3.0f));
                    bayWins.Add(new Hole(s * nw * 0.31f, 1.5f, 5.9f, 3.4f));
                }
                bayWins.Add(new Hole(0f, 2.0f, 5.9f, 2.6f));      // over the door: the round-headed light of the gallery
            }
            else
                foreach (float s in new[] { -1f, 1f }) bayWins.Add(new Hole(s * Mathf.Min(nw * 0.3f, 3.2f), 1.2f, 1.6f, 3.2f));
            holes.AddRange(bayWins);
            Wall(k, Near, front, -nw * 0.5f, nw * 0.5f, -0.3f, H, t, pal.wallTag, pal.wall, holes, true);
            foreach (var h in bayWins) ChapelWindow(k, front, h, t, derelict);
            ChapelDoor(k, front, door, t, derelict);

            // sides: tall round-headed windows between pilaster strips
            int bays = Mathf.Max(2, Mathf.FloorToInt((frontZ + hd - 3f) / 4.2f));
            foreach (float s in new[] { -1f, 1f })
            {
                float sx = s < 0 ? nx0 : nx1;
                var side = new Frame(new Vector3(sx, 0, (frontZ - hd) * 0.5f), s < 0 ? -90f : 90f);
                float len = frontZ + hd;
                var sh = new List<Hole>();
                for (int i = 0; i < bays; i++)
                {
                    float x = -len * 0.5f + len * (i + 0.5f) / bays;
                    if (grand) { sh.Add(new Hole(x, 1.4f, 1.4f, 2.6f)); sh.Add(new Hole(x, 1.4f, 5.6f, 3.6f)); }
                    else sh.Add(new Hole(x, 1.2f, 1.6f, 3.2f));
                }
                Wall(k, Near, side, -len * 0.5f, len * 0.5f, -0.3f, H, t, pal.wallTag, pal.wall, new List<Hole>(sh), true);
                foreach (var h in sh) ChapelWindow(k, side, h, t, derelict);
                for (int i = 0; i <= bays; i++)
                {
                    float x = -len * 0.5f + len * i / bays;
                    k.Box(Near, "Pilaster", pal.dressTag, side.P(x, H * 0.5f - 0.15f, 0.06f), new Vector3(0.5f, H + 0.3f, 0.12f), pal.dress, side.q, false, 0f, 0.012f);
                }
                var cb = KitMeshes.BoundsOf("Cornice_big");
                k.Piece(Near, "Cornice_big", side.P(cb.center.x < 0 ? len * 0.5f : -len * 0.5f, H - 0.36f, 0f), side.q, new Vector3(len, 1f, 1f), null, null, pal.dressTag, pal.dress);
                Rainwater(k, side, -len * 0.5f, len * 0.5f, H - 0.4f, len * 0.5f - 0.4f);
            }
            var backF = new Frame(new Vector3(ncx, 0, -hd), 180f);
            Wall(k, Near, backF, -nw * 0.5f, nw * 0.5f, -0.3f, H, t, pal.wallTag, pal.wall, new List<Hole> { new Hole(0f, 1.1f, 0f, 2.525f) }, true);
            FrontDoor(k, backF, new Hole(0f, 1.1f, 0f, 2.525f), t, false, "DoorPanel4", pal.door, "lintel", false);
            k.Box(L2, "Nave", pal.wallTag, new Vector3(ncx, (H - 0.3f) * 0.5f, (frontZ - hd) * 0.5f), new Vector3(nw, H + 0.3f, frontZ + hd), pal.wall, false, 0f, 0.004f);

            // ---------------------------------------------------------------- roof (gable to the street)
            float ridge = ChapelRoof(k, ncx, nw, frontZ, -hd, H, pitch);

            // ---------------------------------------------------------------- the front's dress
            if (grand) TempleFront(k, front, nw, H, pitch);
            else
            {
                // corner pilasters, a moulded band at the eaves line carried across as a broken pediment base
                foreach (float s in new[] { -1f, 1f })
                    k.Box(Near, "Pilaster", pal.dressTag, front.P(s * (nw * 0.5f - 0.3f), H * 0.5f - 0.15f, 0.08f), new Vector3(0.6f, H + 0.3f, 0.16f), pal.dress, front.q, false, 0f, 0.014f);
                var cb = KitMeshes.BoundsOf("Cornice_string");
                k.Piece(Near, "Cornice_string", front.P(cb.center.x < 0 ? nw * 0.5f : -nw * 0.5f, H - 0.1f, 0f), front.q, new Vector3(nw, 1.4f, 1.4f), null, null, pal.dressTag, pal.dress);
                // round gable light
                float gy = H + (nw * 0.5f) * Mathf.Tan(pitch * Mathf.Deg2Rad) * 0.42f;
                Roundel(k, front, 0f, gy, 0.55f);
            }
            // the name-and-date plaque (centre of the front)
            float plY = grand ? 9.2f : door.Top + 0.75f;
            k.Box(Near, "Plaque", pal.dressTag, front.P(0f, plY, 0.04f), new Vector3(2.6f, 0.75f, 0.08f), pal.dress * 1.05f, front.q, false, 0f, 0.01f);
            var pm = SignPainter.Get(plaque, pal.dress * 1.05f, new Color(0.2f, 0.19f, 0.18f), 2.4f / 0.6f, SignPainter.Style.Plaque);
            ChapelSign(root, front, new Vector3(0f, plY, 0.082f), 2.4f, 0.6f, pm);

            // ---------------------------------------------------------------- tower and steeple (grand)
            if (towerW > 0f) Tower(k, new Vector3(-hw + towerW * 0.5f, 0, frontZ - towerW * 0.5f + 0.4f), towerW, H, ridge);
            k.Finish();

            // ---------------------------------------------------------------- inside
            var fur = Furniture(root);
            Deco(root, "Floor", new Vector3(ncx, 0.07f, (frontZ - hd) * 0.5f), new Vector3(nw - t * 2f, 0.04f, frontZ + hd - t * 2f), FloorWood * 0.8f, 0.01f, default, 0f);
            Deco(root, "Ceiling", new Vector3(ncx, H - 0.05f, (frontZ - hd) * 0.5f), new Vector3(nw - t * 2f, 0.08f, frontZ + hd - t * 2f), new Color(0.78f, 0.76f, 0.7f), 0.01f, default, 0f);
            ChapelInterior(root, ctx, ncx, nw - t * 2f, frontZ + hd - t * 2f, (frontZ - hd) * 0.5f, grand);
        }

        static void ChapelWindow(Kit k, Frame f, Hole h, float t, bool derelict)
        {
            var pal = k.pal;
            // the opening is rectangular in the wall; the arch is made by the surround and a spandrel infill
            float sc = h.w / 1.3f, sy = h.h / 3.3f;
            var pos = f.P(h.x, h.sill, -0.14f);
            k.Piece(L0, derelict && k.Chance(0.5f) ? "WinArch" : "WinArch", pos, f.q, new Vector3(sc, sy, 1f), pal.joinery, GlassTone(k));
            k.Piece(L1, "WinArch_lod1", pos, f.q, new Vector3(sc, sy, 1f), pal.joinery, GlassTone(k));
            k.Piece(Near, "ArchSurround", f.P(h.x, h.sill, 0.0f), f.q, new Vector3(sc, sy, 1f), null, null, pal.dressTag, pal.dress);
            // spandrels: the wall corners above the arch's springing, filled flush with the wall
            float r = h.w * 0.5f;
            foreach (float s in new[] { -1f, 1f })
                Slab(k, Near, "Spandrel", pal.wallTag, new[] { f.P(h.x + s * r, h.Top, 0f), f.P(h.x + s * r, h.Top - 0.65f * sy * 0.85f, 0f), f.P(h.x + s * r * 0.35f, h.Top, 0f) }, f.q * new Vector3(0f, 0f, -(t - 0.05f)), pal.wall);
            k.Box(Near, "Sill", pal.dressTag, f.P(h.x, h.sill - 0.04f, 0.01f), new Vector3(h.w + 0.3f, 0.1f, 0.3f), pal.dress, f.q, false, 0f, 0.014f);
            k.Box(Near, "Void", "none", f.P(h.x, h.sill + h.h * 0.5f, -t + 0.03f), new Vector3(h.w, h.h, 0.02f), new Color(0.02f, 0.02f, 0.02f), f.q);
            if (derelict) k.Piece(L0 | L1, "Boards1_W", f.P(h.x, h.sill, 0.07f), f.q, new Vector3(h.w / 1.25f, h.h * 0.75f / 1.5f, 1f));
            k.Box(L2, "Glass", "none", f.P(h.x, h.sill + h.h * 0.5f, -0.06f), new Vector3(h.w, h.h, 0.04f), new Color(0.04f, 0.045f, 0.05f), f.q, false, Glossy, 0.002f);
        }

        static void ChapelDoor(Kit k, Frame f, Hole h, float t, bool derelict)
        {
            var pal = k.pal;
            float sc = h.w / 1.3f, sy = h.h / 3.3f;
            k.Piece(Near, "ArchSurround", f.P(h.x, 0f, 0f), f.q, new Vector3(sc, sy, 1f), null, null, pal.dressTag, pal.dress);
            float r = h.w * 0.5f;
            foreach (float s in new[] { -1f, 1f })
                Slab(k, Near, "Spandrel", pal.wallTag, new[] { f.P(h.x + s * r, h.Top, 0f), f.P(h.x + s * r, h.Top - 0.65f * sy * 0.85f, 0f), f.P(h.x + s * r * 0.35f, h.Top, 0f) }, f.q * new Vector3(0f, 0f, -(t - 0.05f)), pal.wall);
            // the leaves stand open against the reveals (the chapel is a relief station: people came and went)
            foreach (float s in new[] { -1f, 1f })
            {
                var rot = f.q * Quaternion.Euler(0, s < 0 ? -90f : 90f, 0);
                var hinge = f.P(h.x + s * (h.w * 0.5f - 0.05f), 0.05f, -t - 0.03f);
                k.Piece(L0, "DoorPanel4", hinge + rot * new Vector3(s < 0 ? -0.55f : 0.55f, 0, 0), rot, new Vector3(1.1f / 0.86f, (h.h - 0.9f) / 2.04f, 1f), pal.door);
            }
            k.Box(Near, "Step", pal.dressTag, f.P(h.x, -0.08f, 0.35f), new Vector3(h.w + 1.2f, 0.22f, 0.7f), pal.dress, f.q, false, 0f, 0.02f);
            k.Collider("StepCollider", f.P(h.x, -0.08f, 0.35f), new Vector3(h.w + 1.2f, 0.22f, 0.7f), f.q);
            k.Box(L2, "Door", "paint", f.P(h.x, h.h * 0.5f, -0.2f), new Vector3(h.w, h.h, 0.05f), new Color(0.04f, 0.04f, 0.04f), f.q, false, 0f, 0.002f);
        }

        static void Roundel(Kit k, Frame f, float x, float y, float r)
        {
            int n = 16;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                k.Box(Near, "Roundel", k.pal.dressTag, f.P(x + Mathf.Cos(a) * (r + 0.1f), y + Mathf.Sin(a) * (r + 0.1f), 0.03f), new Vector3(0.22f, (r + 0.1f) * 2f * Mathf.PI / n + 0.02f, 0.1f), k.pal.dress, f.q * Quaternion.Euler(0, 0, a * Mathf.Rad2Deg), false, 0f, 0.01f);
            }
            k.Box(Near, "RoundelGlass", "none", f.P(x, y, -0.05f), new Vector3(r * 1.7f, r * 1.7f, 0.03f), new Color(0.04f, 0.045f, 0.05f), f.q, false, Glossy, 0.2f);
        }

        /// <summary>The nave roof: ridge along Z (gable to the street), slate on thick slabs, gable fills front and back.</summary>
        static float ChapelRoof(Kit k, float cx, float nw, float zf, float zb, float H, float pitch)
        {
            float half = nw * 0.5f, rise = half * Mathf.Tan(pitch * Mathf.Deg2Rad), ridgeY = H + rise;
            float slope = half / Mathf.Cos(pitch * Mathf.Deg2Rad), thick = 0.14f, len = zf - zb + 0.6f;
            foreach (float s in new[] { 1f, -1f })
            {
                var down = new Vector3(s * Mathf.Cos(pitch * Mathf.Deg2Rad), -Mathf.Sin(pitch * Mathf.Deg2Rad), 0);
                var nrm = new Vector3(s * Mathf.Sin(pitch * Mathf.Deg2Rad), Mathf.Cos(pitch * Mathf.Deg2Rad), 0);
                float l = slope + 0.4f;
                var c = new Vector3(cx, ridgeY, (zf + zb) * 0.5f) + down * (l * 0.5f - 0.03f) + nrm * thick * 0.5f;
                k.Box(All, "Roof", "slate", c, new Vector3(l, thick, len), k.pal.slate, Quaternion.Euler(0, 0, -s * pitch), false, 0f, 0.01f);
            }
            foreach (float z in new[] { zf - 0.3f, zb + 0.3f })
            {
                var g = ModelBuilder.Prism(k.l0, "Gable#" + k.pal.wallTag, new Vector3(cx, H - 0.01f, z), nw, rise + 0.02f, 0.6f, k.pal.wall);
                Object.Instantiate(g, k.l1).name = g.name;
                Object.Instantiate(g, k.l2).name = g.name;
            }
            // ridge
            k.Box(Near, "Ridge", "plaster", new Vector3(cx, ridgeY + thick + 0.03f, (zf + zb) * 0.5f), new Vector3(0.26f, 0.14f, len), new Color(0.24f, 0.24f, 0.25f), false, 0f, 0.04f);
            return ridgeY;
        }

        /// <summary>The grand chapel's temple front: four pairs of columns on pedestals, entablature, pediment, roundel.</summary>
        static void TempleFront(Kit k, Frame f, float nw, float H, float pitch)
        {
            var pal = k.pal;
            float r = 0.4f, ped = 1.3f, capH = 0.72f * (r / 0.43f), baseH = 0.44f * (r / 0.5f);
            float entB = H - 1.3f, shaftB = ped + baseH, shaftT = entB - capH;
            float[] pairs = { -0.44f, -0.16f, 0.16f, 0.44f };
            foreach (float p in pairs)
            {
                float pcx = p * nw;
                k.Box(All, "Pedestal", pal.dressTag, f.P(pcx, ped * 0.5f - 0.15f, 0.55f), new Vector3(2.0f, ped + 0.3f, 1.1f), pal.dress, f.q, true, 0f, 0.02f);
                foreach (float s in new[] { -0.5f, 0.5f })
                {
                    var c = f.P(pcx + s, 0, 0.55f);
                    float bs = r / 0.5f;
                    k.Piece(L0, "ColBase", c + Vector3.up * ped, f.q, Vector3.one * bs, null, null, pal.dressTag, pal.dress);
                    k.Piece(L0, "ColShaft", c + Vector3.up * shaftB, f.q, new Vector3(bs, shaftT - shaftB, bs), null, null, pal.dressTag, pal.dress);
                    k.Piece(L0, "ColCap", c + Vector3.up * shaftT, f.q, Vector3.one * (r / 0.43f) * 0.86f, null, null, pal.dressTag, pal.dress);
                    k.Piece(L1, "ColShaft_lod1", c + Vector3.up * ped, f.q, new Vector3(bs, entB - ped, bs), null, null, pal.dressTag, pal.dress);
                    k.Box(L2, "Column", pal.dressTag, c + Vector3.up * (ped + entB) * 0.5f, new Vector3(r * 2f, entB - ped, r * 2f), pal.dress, f.q, false, 0f, 0.004f);
                }
            }
            // entablature: architrave and frieze, then the big cornice
            k.Box(All, "Entablature", pal.dressTag, f.P(0, entB + 0.62f, 0.5f), new Vector3(nw + 0.4f, 1.24f, 1.2f), pal.dress, f.q, false, 0f, 0.02f);
            k.Box(L0, "Fascia", pal.dressTag, f.P(0, entB + 0.2f, 1.11f), new Vector3(nw + 0.4f, 0.08f, 0.03f), pal.dress * 0.95f, f.q, false, 0f, 0.004f);
            var cb = KitMeshes.BoundsOf("Cornice_big");
            k.Piece(Near, "Cornice_big", f.P(cb.center.x < 0 ? nw * 0.5f + 0.4f : -nw * 0.5f - 0.4f, H - 0.05f, 1.1f), f.q, new Vector3(nw + 0.8f, 1f, 1f), null, null, pal.dressTag, pal.dress);
            // pediment: tympanum and raking cornices
            float half = nw * 0.5f + 0.4f, rise = half * Mathf.Tan(pitch * Mathf.Deg2Rad);
            float py = H + 0.33f;
            Slab(k, All, "Tympanum", pal.dressTag, new[] { f.P(-half, py, 1.0f), f.P(half, py, 1.0f), f.P(0, py + rise, 1.0f) }, f.q * new Vector3(0f, 0f, -1f), pal.dress);
            foreach (float s in new[] { -1f, 1f })
            {
                var a = f.P(s * (half + 0.15f), py - 0.05f, 1.2f);
                var b = f.P(0, py + rise + 0.18f, 1.2f);
                var mid = (a + b) * 0.5f;
                float len = Vector3.Distance(a, b);
                k.Box(Near, "RakingCornice", pal.dressTag, mid + Vector3.up * 0.1f, new Vector3(len, 0.32f, 0.5f), pal.dress * 1.02f, f.q * Quaternion.Euler(0, 0, -s * pitch), false, 0f, 0.02f);
            }
            Roundel(k, new Frame(f.P(0, 0, 1.02f), f.q), 0f, py + rise * 0.42f, 0.6f);
            // finial block at the apex
            k.Box(Near, "Acroterion", pal.dressTag, f.P(0, py + rise + 0.55f, 1.0f), new Vector3(0.9f, 0.7f, 0.6f), pal.dress, f.q, false, 0f, 0.03f);
        }

        /// <summary>The engaged square tower: stages with string courses, louvred belfry openings, a clock, an octagonal
        /// drum and steeple with a finial.</summary>
        static void Tower(Kit k, Vector3 c, float tw, float naveH, float ridge)
        {
            var pal = k.pal;
            float top = Mathf.Max(ridge + 4f, naveH + 10f);
            k.Box(All, "Tower", pal.wallTag, c + Vector3.up * (top - 0.3f) * 0.5f, new Vector3(tw, top + 0.3f, tw), pal.wall, true, 0f, 0.02f);
            // stages
            foreach (float y in new[] { naveH - 0.4f, naveH + (top - naveH) * 0.5f, top - 0.2f })
                k.Box(Near, "StringCourse", pal.dressTag, c + Vector3.up * y, new Vector3(tw + 0.24f, 0.28f, tw + 0.24f), pal.dress, false, 0f, 0.02f);
            // quoins on the corners
            for (float y = 0.2f; y < top - 0.6f; y += 0.62f)
                foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    k.Box(L0, "Quoin", pal.dressTag, c + new Vector3(sx * (tw * 0.5f - 0.18f), y + 0.15f, sz * (tw * 0.5f - 0.18f)), new Vector3(((int)(y / 0.62f)) % 2 == 0 ? 0.42f : 0.38f, 0.3f, ((int)(y / 0.62f)) % 2 == 0 ? 0.38f : 0.42f) + new Vector3(0.04f, 0, 0.04f), pal.dress, false, 0f, 0.01f);
            // four faces: a long round-headed window low, the belfry opening with louvres, a clock
            for (int i = 0; i < 4; i++)
            {
                var f = new Frame(c + Quaternion.Euler(0, i * 90f, 0) * new Vector3(0, 0, tw * 0.5f), i * 90f);
                float by = naveH + (top - naveH) * 0.5f + 0.5f;
                var bh = new Hole(0f, 1.4f, by, 3.0f);
                k.Piece(Near, "ArchSurround", f.P(0, bh.sill, 0f), f.q, new Vector3(1.4f / 1.3f, 3.0f / 3.3f, 1f), null, null, pal.dressTag, pal.dress);
                k.Box(Near, "BelfryDark", "none", f.P(0, by + 1.2f, 0.005f), new Vector3(1.4f, 2.4f, 0.02f), new Color(0.02f, 0.02f, 0.02f), f.q, false, 0f, 0.002f);
                for (int j = 0; j < 8; j++)
                    k.Box(L0, "Louvre", "planks", f.P(0, by + 0.25f + j * 0.28f, 0.04f), new Vector3(1.3f, 0.05f, 0.18f), new Color(0.35f, 0.3f, 0.25f), f.q * Quaternion.Euler(35f, 0, 0), false, 0f, 0.004f);
                float cy = naveH + 1.6f;
                k.Cyl(Near, "ClockFace", "plaster", f.P(0, cy, 0.05f), 0.8f, 0.08f, new Color(0.8f, 0.78f, 0.72f), f.q * Quaternion.Euler(90f, 0, 0));
                k.Cyl(L0, "ClockRim", "metal", f.P(0, cy, 0.02f), 0.88f, 0.05f, new Color(0.1f, 0.1f, 0.1f), f.q * Quaternion.Euler(90f, 0, 0));
                k.Box(L0, "ClockHand", "none", f.P(0.12f, cy + 0.2f, 0.08f), new Vector3(0.06f, 0.6f, 0.02f), new Color(0.05f, 0.05f, 0.05f), f.q * Quaternion.Euler(0, 0, -25f), false, 0f, 0.005f);
                k.Box(L0, "ClockHand", "none", f.P(-0.15f, cy - 0.05f, 0.08f), new Vector3(0.05f, 0.42f, 0.02f), new Color(0.05f, 0.05f, 0.05f), f.q * Quaternion.Euler(0, 0, 95f), false, 0f, 0.005f);
                var lw = new Hole(0f, 1.0f, 2.2f, 3.0f);
                // the tower is solid: its windows sit on the face (they were inside the tower and only their arches showed)
                k.Piece(L0, "WinArch", f.P(0, lw.sill, 0.11f), f.q, new Vector3(1.0f / 1.3f, 3.0f / 3.3f, 1f), pal.joinery, GlassTone(k));
                k.Piece(Near, "ArchSurround", f.P(0, lw.sill, 0f), f.q, new Vector3(1.0f / 1.3f, 3.0f / 3.3f, 1f), null, null, pal.dressTag, pal.dress);
            }
            // octagonal drum, then the steeple
            float dr = tw * 0.42f, dh = 2.6f;
            k.Box(All, "Drum", pal.dressTag, c + Vector3.up * (top + dh * 0.5f), new Vector3(dr * 1.7f, dh, dr * 1.7f), pal.dress, false, 0f, 0.02f);
            k.Box(Near, "Drum", pal.dressTag, c + Vector3.up * (top + dh * 0.5f), new Vector3(dr * 1.7f, dh, dr * 1.7f), pal.dress, Quaternion.Euler(0, 45f, 0), false, 0f, 0.02f);
            float sh = 15f;
            k.Piece(All, "Steeple", c + Vector3.up * (top + dh), Quaternion.Euler(0, 22.5f, 0), new Vector3(dr * 1.05f, sh, dr * 1.05f), null, null);
            k.Piece(L0 | L1, "Finial", c + Vector3.up * (top + dh + sh - 0.3f), Quaternion.identity, Vector3.one * 1.4f);
        }

        static void ChapelSign(Transform root, Frame f, Vector3 local, float w, float h, Material mat)
        {
            var facade = root.Find("Facade");
            if (!facade) facade = Node(root, "Facade", Vector3.zero).transform;
            SignPainter.Face(facade, "Text_Plaque", f.P(local) - facade.localPosition, f.q, w, h, mat);
        }

        /// <summary>Pews, pulpit and the relief station (the old chapel's interior, in the nave's own rectangle).</summary>
        static void ChapelInterior(Transform root, BuildCtx ctx, float cx, float iw, float id, float cz, bool grand)
        {
            var fur = Furniture(root);
            float hw = iw * 0.5f, hd = id * 0.5f;
            int rows = Mathf.FloorToInt((id - 7f) / 1.8f);
            for (int i = 0; i < rows; i++)
            {
                Solid(fur, "PewL", new Vector3(cx - hw * 0.45f, 0.3f, cz - hd + 4f + i * 1.8f), new Vector3(hw * 0.75f, 0.5f, 0.6f), DarkWood, 0.04f);
                Solid(fur, "PewR", new Vector3(cx + hw * 0.45f, 0.3f, cz - hd + 4f + i * 1.8f), new Vector3(hw * 0.75f, 0.5f, 0.6f), DarkWood, 0.04f);
            }
            Solid(fur, "Pulpit", new Vector3(cx, 0.9f, cz - hd + 1.6f), new Vector3(2.2f, 1.8f, 1.2f), DarkWood, 0.05f);
            for (int i = 0; i < (grand ? 4 : 2); i++)
            {
                var crate = Props.Crate(ctx, fur, new Vector3(cx - hw + 1f + i * 1.1f, 0.07f, cz - hd + 1.2f), ctx.R(-10, 10), new Color(0.6f, 0.55f, 0.42f), 0.75f);
                Container(ctx, crate, i % 2 == 0 ? "lt_clinic" : "lt_store", "Relief Supplies", 1, 2, null, 0.15f);
                Deco(crate.transform, "Cross", new Vector3(0, 0.76f, 0), new Vector3(0.3f, 0.01f, 0.1f), new Color(0.85f, 0.15f, 0.12f), 0.005f, default, 0f);
            }
            if (grand)
                for (int i = 0; i < 4; i++)
                    Solid(fur, "Cot", new Vector3(cx + hw - 1.4f, 0.3f, cz - hd + 3f + i * 2.2f), new Vector3(0.8f, 0.4f, 1.9f), BuildKit.Olive, 0.05f);
        }
    }
}

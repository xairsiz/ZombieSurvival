using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Reads Editor/MapData/morriston_osm.txt (OpenStreetMap data converted to local meters:
    /// x = east, z = north, origin near Woodfield Street) and the elevation grid.
    /// Map data © OpenStreetMap contributors (ODbL).
    /// </summary>
    public class OsmData
    {
        public class Way
        {
            public Dictionary<string, string> tags = new Dictionary<string, string>();
            public List<Vector2> pts = new List<Vector2>();
            public string Tag(string k) => tags.TryGetValue(k, out var v) ? v : null;
            public bool Has(string k) => tags.ContainsKey(k);
            public bool Closed => pts.Count > 3 && (pts[0] - pts[pts.Count - 1]).sqrMagnitude < 0.01f;
            public string Name => Tag("name");
        }

        public readonly List<Way> ways = new List<Way>();
        public readonly List<Way> nodes = new List<Way>();

        public const string DataDir = "Assets/_Project/Editor/MapData";

        public static OsmData Load()
        {
            var d = new OsmData();
            var inv = CultureInfo.InvariantCulture;
            foreach (var raw in File.ReadAllLines(Path.Combine(DataDir, "morriston_osm.txt")))
            {
                if (raw.Length < 3 || raw[0] == '#') continue;
                var parts = raw.Split('\t');
                if (parts.Length < 3) continue;
                var w = new Way();
                foreach (var kv in parts[1].Split(';'))
                {
                    int i = kv.IndexOf('=');
                    if (i > 0) w.tags[kv.Substring(0, i)] = kv.Substring(i + 1);
                }
                foreach (var c in parts[2].Split(' '))
                {
                    var xy = c.Split(',');
                    if (xy.Length == 2) w.pts.Add(new Vector2(float.Parse(xy[0], inv), float.Parse(xy[1], inv)));
                }
                if (parts[0] == "W") d.ways.Add(w); else d.nodes.Add(w);
            }
            return d;
        }

        // ------------------------------------------------------------------ elevation
        public class Elevation
        {
            public int n;
            public float half, offsetZ;
            public float[] h;
            public float min = float.MaxValue, max = float.MinValue;

            /// <summary>Real elevation in meters at local (x,z), bilinear.</summary>
            public float Sample(float x, float z)
            {
                float gz = z + offsetZ;
                float fx = Mathf.Clamp((x + half) / (2f * half) * (n - 1), 0, n - 1.001f);
                float fz = Mathf.Clamp((gz + half) / (2f * half) * (n - 1), 0, n - 1.001f);
                int ix = (int)fx, iz = (int)fz;
                float tx = fx - ix, tz = fz - iz;
                // smoothstep the weights for softer hills
                tx = tx * tx * (3 - 2 * tx);
                tz = tz * tz * (3 - 2 * tz);
                float a = h[iz * n + ix], b = h[iz * n + ix + 1], c = h[(iz + 1) * n + ix], dd = h[(iz + 1) * n + ix + 1];
                return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, dd, tx), tz);
            }
        }

        public static Elevation LoadElevation(float osmLat)
        {
            var txt = File.ReadAllText(Path.Combine(DataDir, "morriston_elevation.json"));
            var inv = CultureInfo.InvariantCulture;
            string Field(string name)
            {
                int i = txt.IndexOf("\"" + name + "\":") + name.Length + 3;
                int j = i;
                while (j < txt.Length && (char.IsDigit(txt[j]) || txt[j] == '.' || txt[j] == '-')) j++;
                return txt.Substring(i, j - i);
            }
            var e = new Elevation
            {
                n = int.Parse(Field("n"), inv),
                half = float.Parse(Field("half"), inv)
            };
            float gridLat = float.Parse(Field("latC"), inv);
            e.offsetZ = (osmLat - gridLat) * 110540f;
            int s = txt.IndexOf('[') + 1, t = txt.IndexOf(']');
            var vals = txt.Substring(s, t - s).Split(',');
            e.h = new float[vals.Length];
            float last = 30f;
            for (int i = 0; i < vals.Length; i++)
            {
                e.h[i] = vals[i] == "null" ? last : float.Parse(vals[i], inv);
                last = e.h[i];
                e.min = Mathf.Min(e.min, e.h[i]);
                e.max = Mathf.Max(e.max, e.h[i]);
            }
            return e;
        }

        // ------------------------------------------------------------------ geometry helpers
        public static float SegDist(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        public static float PolylineDistance(Vector2 p, List<Vector2> pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Count - 1; i++) best = Mathf.Min(best, SegDist(p, pts[i], pts[i + 1], out _));
            return best;
        }

        public static bool PointInPolygon(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if (((poly[i].y > p.y) != (poly[j].y > p.y)) &&
                    (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Minimum-area oriented rectangle around a footprint (tries every edge direction).</summary>
        public static void FitRect(List<Vector2> poly, out Vector2 center, out Vector2 size, out float angleDeg)
        {
            float bestArea = float.MaxValue;
            center = Vector2.zero; size = Vector2.one; angleDeg = 0;
            for (int i = 0; i < poly.Count - 1; i++)
            {
                Vector2 e = poly[i + 1] - poly[i];
                if (e.sqrMagnitude < 0.25f) continue;
                Vector2 ax = e.normalized, ay = new Vector2(-ax.y, ax.x);
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                foreach (var p in poly)
                {
                    float px = Vector2.Dot(p, ax), py = Vector2.Dot(p, ay);
                    minX = Mathf.Min(minX, px); maxX = Mathf.Max(maxX, px);
                    minY = Mathf.Min(minY, py); maxY = Mathf.Max(maxY, py);
                }
                float area = (maxX - minX) * (maxY - minY);
                if (area < bestArea)
                {
                    bestArea = area;
                    size = new Vector2(maxX - minX, maxY - minY);
                    center = ax * ((minX + maxX) * 0.5f) + ay * ((minY + maxY) * 0.5f);
                    angleDeg = Mathf.Atan2(ax.y, ax.x) * Mathf.Rad2Deg;
                }
            }
        }
    }

    /// <summary>Oriented rectangle footprint used for overlap tests while placing buildings.</summary>
    public struct Footprint
    {
        public Vector2 c, ax, ay;   // center, unit axes
        public float hx, hy;         // half extents

        public static Footprint Make(Vector2 center, Vector2 forward, float width, float depth)
        {
            var f = forward.normalized;
            return new Footprint { c = center, ay = f, ax = new Vector2(f.y, -f.x), hx = width * 0.5f, hy = depth * 0.5f };
        }

        public Vector2[] Corners()
        {
            return new[] { c + ax * hx + ay * hy, c - ax * hx + ay * hy, c - ax * hx - ay * hy, c + ax * hx - ay * hy };
        }

        public bool Overlaps(in Footprint o)
        {
            foreach (var axis in new[] { ax, ay, o.ax, o.ay })
            {
                float a = Project(this, axis, out float ar), b = Project(o, axis, out float br);
                if (Mathf.Abs(a - b) > ar + br) return false;
            }
            return true;
        }

        static float Project(in Footprint f, Vector2 axis, out float radius)
        {
            radius = Mathf.Abs(Vector2.Dot(f.ax, axis)) * f.hx + Mathf.Abs(Vector2.Dot(f.ay, axis)) * f.hy;
            return Vector2.Dot(f.c, axis);
        }

        public bool Contains(Vector2 p)
        {
            var d = p - c;
            return Mathf.Abs(Vector2.Dot(d, ax)) <= hx && Mathf.Abs(Vector2.Dot(d, ay)) <= hy;
        }
    }
}

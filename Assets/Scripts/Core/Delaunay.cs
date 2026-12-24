using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Bowyer-Watson Delaunay triangulation (plain C#, no UnityEngine).
    ///
    /// Why it is needed: choosing room links from the complete graph gave absurdly long
    /// corridors across the map. Delaunay pairs each room only with its spatial neighbours.
    /// The MST and loop edges are picked from that smaller set, so corridors stay local
    /// and readable.
    ///
    /// Determinism: no randomness, so the output is fixed as long as the input order is.
    /// Floating point comparisons use double; the points are grid cells (integers), so
    /// threshold problems do not come up in practice.
    /// </summary>
    public static class Delaunay
    {
        private struct Tri
        {
            public int A, B, C;
            public Tri(int a, int b, int c) { A = a; B = b; C = c; }
            public bool Uses(int v) { return A == v || B == v || C == v; }
        }

        /// <summary>
        /// Unique edges of the Delaunay triangulation of the points.
        /// With fewer than 3 points, or all points on one line, there are no triangles;
        /// the list is then empty and the caller has to use a fallback.
        /// Edges are normalised (A &lt; B) and sorted by (A, B).
        /// </summary>
        public static List<Edge> Edges(IList<Cell> points)
        {
            var result = new List<Edge>();
            int n = points.Count;
            if (n < 3) return result;

            // Super triangle around all points: its corners have the indices n, n+1, n+2
            double minX = points[0].X, maxX = minX, minY = points[0].Y, maxY = minY;
            for (int i = 1; i < n; i++)
            {
                if (points[i].X < minX) minX = points[i].X;
                if (points[i].X > maxX) maxX = points[i].X;
                if (points[i].Y < minY) minY = points[i].Y;
                if (points[i].Y > maxY) maxY = points[i].Y;
            }
            double dx = maxX - minX, dy = maxY - minY;
            double span = (dx > dy ? dx : dy);
            if (span < 1.0) span = 1.0;
            double midX = (minX + maxX) * 0.5, midY = (minY + maxY) * 0.5;

            // Super triangle corners; far enough from the points not to affect the result
            var sx = new double[] { midX - 20.0 * span, midX, midX + 20.0 * span };
            var sy = new double[] { midY - 20.0 * span, midY + 20.0 * span, midY - 20.0 * span };

            var tris = new List<Tri> { Oriented(n, n + 1, n + 2, points, sx, sy, n) };

            var polygon = new List<long>();   // edges on the border of the hole (packed)
            var bad = new List<int>();

            for (int p = 0; p < n; p++)
            {
                bad.Clear();
                polygon.Clear();

                for (int t = 0; t < tris.Count; t++)
                    if (InCircumcircle(tris[t], points, sx, sy, n, points[p].X, points[p].Y))
                        bad.Add(t);

                if (bad.Count == 0) continue;   // numerical edge case: skip the point

                // Edges of the hole that appear only once form its border
                for (int i = 0; i < bad.Count; i++)
                {
                    Tri t = tris[bad[i]];
                    ToggleEdge(polygon, t.A, t.B);
                    ToggleEdge(polygon, t.B, t.C);
                    ToggleEdge(polygon, t.C, t.A);
                }

                for (int i = bad.Count - 1; i >= 0; i--) tris.RemoveAt(bad[i]);

                for (int i = 0; i < polygon.Count; i++)
                {
                    int a = (int)(polygon[i] >> 32);
                    int b = (int)(polygon[i] & 0xFFFFFFFF);
                    tris.Add(Oriented(a, b, p, points, sx, sy, n));
                }
            }

            // Drop the triangles that touch a corner of the super triangle
            var seen = new HashSet<long>();
            for (int t = 0; t < tris.Count; t++)
            {
                Tri tri = tris[t];
                if (tri.Uses(n) || tri.Uses(n + 1) || tri.Uses(n + 2)) continue;
                Collect(result, seen, points, tri.A, tri.B);
                Collect(result, seen, points, tri.B, tri.C);
                Collect(result, seen, points, tri.C, tri.A);
            }

            // Fixed order: the order of the triangle list is a detail that must not leak out
            result.Sort(delegate (Edge x, Edge y)
            {
                if (x.A != y.A) return x.A.CompareTo(y.A);
                return x.B.CompareTo(y.B);
            });
            return result;
        }

        private static void Collect(List<Edge> result, HashSet<long> seen, IList<Cell> pts, int a, int b)
        {
            int lo = a < b ? a : b, hi = a < b ? b : a;
            long key = ((long)lo << 32) | (uint)hi;
            if (!seen.Add(key)) return;
            result.Add(new Edge(lo, hi, DungeonGenerator.Manhattan(pts[lo], pts[hi])));
        }

        /// <summary>Adds the edge, or removes it if already there (an edge shared by two triangles is not border).</summary>
        private static void ToggleEdge(List<long> polygon, int a, int b)
        {
            int lo = a < b ? a : b, hi = a < b ? b : a;
            long key = ((long)lo << 32) | (uint)hi;
            int at = polygon.IndexOf(key);
            if (at >= 0) polygon.RemoveAt(at); else polygon.Add(key);
        }

        private static double PX(int i, IList<Cell> pts, double[] sx, int n) { return i < n ? pts[i].X : sx[i - n]; }
        private static double PY(int i, IList<Cell> pts, double[] sy, int n) { return i < n ? pts[i].Y : sy[i - n]; }

        /// <summary>Makes the triangle counter-clockwise: the circumcircle test depends on it.</summary>
        private static Tri Oriented(int a, int b, int c, IList<Cell> pts, double[] sx, double[] sy, int n)
        {
            double ax = PX(a, pts, sx, n), ay = PY(a, pts, sy, n);
            double bx = PX(b, pts, sx, n), by = PY(b, pts, sy, n);
            double cx = PX(c, pts, sx, n), cy = PY(c, pts, sy, n);
            double cross = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            return cross < 0.0 ? new Tri(a, c, b) : new Tri(a, b, c);
        }

        /// <summary>Is the point inside the triangle's circumcircle? The triangle must be counter-clockwise.</summary>
        private static bool InCircumcircle(Tri t, IList<Cell> pts, double[] sx, double[] sy, int n, double px, double py)
        {
            double adx = PX(t.A, pts, sx, n) - px, ady = PY(t.A, pts, sy, n) - py;
            double bdx = PX(t.B, pts, sx, n) - px, bdy = PY(t.B, pts, sy, n) - py;
            double cdx = PX(t.C, pts, sx, n) - px, cdy = PY(t.C, pts, sy, n) - py;

            double ab = adx * bdy - bdx * ady;
            double bc = bdx * cdy - cdx * bdy;
            double ca = cdx * ady - adx * cdy;

            double alift = adx * adx + ady * ady;
            double blift = bdx * bdx + bdy * bdy;
            double clift = cdx * cdx + cdy * cdy;

            return alift * bc + blift * ca + clift * ab > 0.0;
        }
    }
}

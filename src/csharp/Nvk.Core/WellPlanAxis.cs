using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>
    /// Ось котлована на плане. Линия идёт по центрам подошвы
    /// и выходит на метр за бровку с обеих сторон.
    /// </summary>
    public static class WellPlanAxis
    {
        public const double PastBerm = 1.0;

        public static bool Ends(
            IList<IList<WellPt>> floors,
            IList<IList<WellPt>> berms,
            double ax, double ay,
            out WellPt a, out WellPt b)
        {
            return Ends(floors, berms, ax, ay, PastBerm, out a, out b);
        }

        public static bool Ends(
            IList<IList<WellPt>> floors,
            IList<IList<WellPt>> berms,
            double ax, double ay,
            double extra,
            out WellPt a, out WellPt b)
        {
            a = new WellPt();
            b = new WellPt();
            if (extra < 0.0) extra = 0.0;
            var centers = new List<WellPt>();
            if (floors != null)
            {
                for (int i = 0; i < floors.Count; i++)
                {
                    double cx, cy;
                    if (!WellPitGeom.PolyCentroid(floors[i], out cx, out cy)) continue;
                    centers.Add(new WellPt(cx, cy, MeanZ(floors[i])));
                }
            }
            if (centers.Count == 0) return false;

            double ox, oy, oz, ux, uy;
            if (!Direction(centers, ax, ay, out ox, out oy, out oz, out ux, out uy))
                return false;

            double t0, t1;
            int hits = CrossSpan(berms, ox, oy, ux, uy, out t0, out t1);
            if (hits < 2 || t1 - t0 < 0.05)
            {
                double p0, p1;
                if (!Project(berms, ox, oy, ux, uy, out p0, out p1))
                    ProjectCenters(centers, ox, oy, ux, uy, out p0, out p1);
                t0 = p0;
                t1 = p1;
            }
            if (t1 < t0)
            {
                double swap = t0;
                t0 = t1;
                t1 = swap;
            }
            a = new WellPt(ox + ux * (t0 - extra), oy + uy * (t0 - extra), oz);
            b = new WellPt(ox + ux * (t1 + extra), oy + uy * (t1 + extra), oz);
            return true;
        }

        static bool Direction(List<WellPt> centers, double ax, double ay,
            out double ox, out double oy, out double oz, out double ux, out double uy)
        {
            oz = 0.0;
            for (int i = 0; i < centers.Count; i++) oz += centers[i].Z;
            oz /= centers.Count;
            if (centers.Count == 1)
            {
                ox = centers[0].X;
                oy = centers[0].Y;
                return Unit(ax, ay, out ux, out uy);
            }
            int i0 = 0, i1 = 1;
            double best = -1.0;
            for (int i = 0; i < centers.Count; i++)
            {
                for (int j = i + 1; j < centers.Count; j++)
                {
                    double dx = centers[j].X - centers[i].X;
                    double dy = centers[j].Y - centers[i].Y;
                    double d = dx * dx + dy * dy;
                    if (d <= best) continue;
                    best = d;
                    i0 = i;
                    i1 = j;
                }
            }
            ox = centers[i0].X;
            oy = centers[i0].Y;
            if (best < 0.0025)
                return Unit(ax, ay, out ux, out uy);
            return Unit(centers[i1].X - ox, centers[i1].Y - oy, out ux, out uy);
        }

        static bool Unit(double x, double y, out double ux, out double uy)
        {
            double len = Math.Sqrt(x * x + y * y);
            if (len < 1e-9)
            {
                ux = 1.0;
                uy = 0.0;
                return true;
            }
            ux = x / len;
            uy = y / len;
            return true;
        }

        static double MeanZ(IList<WellPt> ring)
        {
            if (ring == null || ring.Count == 0) return 0.0;
            double z = 0.0;
            int n = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                z += ring[i].Z;
                n++;
            }
            return n > 0 ? z / n : 0.0;
        }

        static int CrossSpan(IList<IList<WellPt>> rings, double ox, double oy, double ux, double uy,
            out double t0, out double t1)
        {
            t0 = 0.0;
            t1 = 0.0;
            int n = 0;
            if (rings == null) return 0;
            for (int r = 0; r < rings.Count; r++)
            {
                var p = rings[r];
                if (p == null) continue;
                int m = EdgeCount(p);
                if (m < 2) continue;
                for (int i = 0; i < m; i++)
                {
                    double t;
                    if (!Cross(ox, oy, ux, uy, p[i], p[(i + 1) % m], out t)) continue;
                    if (n == 0)
                    {
                        t0 = t;
                        t1 = t;
                    }
                    else
                    {
                        if (t < t0) t0 = t;
                        if (t > t1) t1 = t;
                    }
                    n++;
                }
            }
            return n;
        }

        static int EdgeCount(IList<WellPt> p)
        {
            int n = p.Count;
            if (n >= 4)
            {
                double dx = p[0].X - p[n - 1].X;
                double dy = p[0].Y - p[n - 1].Y;
                if (dx * dx + dy * dy < 1e-8) n--;
            }
            return n;
        }

        /// <summary>Параметр t пересечения луча O+tU с отрезком. s на отрезке.</summary>
        static bool Cross(double ox, double oy, double ux, double uy, WellPt a, WellPt b, out double t)
        {
            t = 0.0;
            double ex = b.X - a.X;
            double ey = b.Y - a.Y;
            double c = ux * ey - uy * ex;
            if (Math.Abs(c) < 1e-12) return false;
            double dx = a.X - ox;
            double dy = a.Y - oy;
            t = (dx * ey - ex * dy) / c;
            double s = -(ux * dy - uy * dx) / c;
            return s >= -1e-8 && s <= 1.0 + 1e-8;
        }

        static bool Project(IList<IList<WellPt>> rings, double ox, double oy, double ux, double uy,
            out double t0, out double t1)
        {
            t0 = 0.0;
            t1 = 0.0;
            bool any = false;
            if (rings == null) return false;
            for (int r = 0; r < rings.Count; r++)
            {
                var p = rings[r];
                if (p == null) continue;
                for (int i = 0; i < p.Count; i++)
                {
                    double t = (p[i].X - ox) * ux + (p[i].Y - oy) * uy;
                    if (!any)
                    {
                        t0 = t1 = t;
                        any = true;
                    }
                    else
                    {
                        if (t < t0) t0 = t;
                        if (t > t1) t1 = t;
                    }
                }
            }
            return any;
        }

        static void ProjectCenters(List<WellPt> centers, double ox, double oy, double ux, double uy,
            out double t0, out double t1)
        {
            t0 = 0.0;
            t1 = 0.0;
            for (int i = 0; i < centers.Count; i++)
            {
                double t = (centers[i].X - ox) * ux + (centers[i].Y - oy) * uy;
                if (i == 0) t0 = t1 = t;
                else
                {
                    if (t < t0) t0 = t;
                    if (t > t1) t1 = t;
                }
            }
        }
    }
}

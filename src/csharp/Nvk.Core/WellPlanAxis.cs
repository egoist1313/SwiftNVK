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
                    if (floors[i] == null || floors[i].Count < 3) continue;
                    centers.Add(Interior(floors[i]));
                }
            }
            if (centers.Count == 0) return false;

            double ox, oy, oz, ux, uy;
            if (!Direction(centers, ax, ay, out ox, out oy, out oz, out ux, out uy))
                return false;

            double t0, t1;
            if (!Project(berms, ox, oy, ux, uy, out t0, out t1))
            {
                t0 = 0.0;
                t1 = 0.0;
            }
            for (int i = 0; i < centers.Count; i++)
            {
                double t = (centers[i].X - ox) * ux + (centers[i].Y - oy) * uy;
                if (t < t0) t0 = t;
                if (t > t1) t1 = t;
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

        /// <summary>
        /// Центр подошвы. Площадной центр считается от первой вершины:
        /// на координатах съёмки абсолютная формула у самопересечения
        /// уезжает за контур. Если центр вне рамки вершин — среднее вершин.
        /// </summary>
        static WellPt Interior(IList<WellPt> ring)
        {
            double z = MeanZ(ring);
            double x, y;
            if (!LocalCentroid(ring, out x, out y) || !InBox(ring, x, y))
                Average(ring, out x, out y);
            return new WellPt(x, y, z);
        }

        static bool LocalCentroid(IList<WellPt> p, out double x, out double y)
        {
            x = 0.0;
            y = 0.0;
            if (p == null || p.Count < 3) return false;
            int n = EdgeCount(p);
            if (n < 3) return false;
            double x0 = p[0].X, y0 = p[0].Y;
            double sum = 0.0, cx = 0.0, cy = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ax = p[i].X - x0, ay = p[i].Y - y0;
                var b = p[(i + 1) % n];
                double bx = b.X - x0, by = b.Y - y0;
                double cross = ax * by - bx * ay;
                sum += cross;
                cx += (ax + bx) * cross;
                cy += (ay + by) * cross;
            }
            if (Math.Abs(sum) < 1e-8) return false;
            x = x0 + cx / (3.0 * sum);
            y = y0 + cy / (3.0 * sum);
            return true;
        }

        static bool InBox(IList<WellPt> p, double x, double y)
        {
            int n = EdgeCount(p);
            if (n < 1) return false;
            double minx = p[0].X, maxx = p[0].X, miny = p[0].Y, maxy = p[0].Y;
            for (int i = 1; i < n; i++)
            {
                if (p[i].X < minx) minx = p[i].X;
                if (p[i].X > maxx) maxx = p[i].X;
                if (p[i].Y < miny) miny = p[i].Y;
                if (p[i].Y > maxy) maxy = p[i].Y;
            }
            const double pad = 0.05;
            return x >= minx - pad && x <= maxx + pad && y >= miny - pad && y <= maxy + pad;
        }

        static void Average(IList<WellPt> p, out double x, out double y)
        {
            x = 0.0;
            y = 0.0;
            int n = EdgeCount(p);
            if (n < 1) return;
            for (int i = 0; i < n; i++)
            {
                x += p[i].X;
                y += p[i].Y;
            }
            x /= n;
            y /= n;
        }

        /// <summary>
        /// Масштаб типа линии, чтобы длинный штрих CENTER2 читался.
        /// На листе это миллиметры бумаги, в модели — метры.
        /// </summary>
        public static double DashScale(double dash, double ltScale, bool paper)
        {
            if (dash < 1e-6) dash = 0.75;
            if (ltScale < 1e-6) ltScale = 1.0;
            double want = paper ? 8.0 : 1.2;
            double s = want / (dash * ltScale);
            if (s < 0.05) s = 0.05;
            if (s > 40.0) s = 40.0;
            return s;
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
    }
}

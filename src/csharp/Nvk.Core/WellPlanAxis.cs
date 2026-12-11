using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>
    /// Оси колодца на плане. У каждого колодца две линии: вдоль подошвы
    /// и перпендикуляр к ней через центр колодца. Обе на метр за общую бровку.
    /// </summary>
    public static class WellPlanAxis
    {
        public struct Seg
        {
            public WellPt A;
            public WellPt B;
        }

        public const double PastBerm = 1.0;

        /// <summary>Две оси на колодец: вдоль подошвы и перпендикуляр через центр.</summary>
        public static List<Seg> Each(
            IList<WellPt> wells,
            IList<WellPt> footings,
            IList<double> ax,
            IList<double> ay,
            IList<IList<WellPt>> berms)
        {
            var list = new List<Seg>();
            int n = wells != null ? wells.Count : 0;
            for (int i = 0; i < n; i++)
            {
                var one = new List<WellPt> { wells[i] };
                var foot = new List<WellPt>();
                if (footings != null && i < footings.Count)
                    foot.Add(footings[i]);
                double ux = 1.0;
                double uy = 0.0;
                if (ax != null && ay != null && i < ax.Count && i < ay.Count)
                {
                    ux = ax[i];
                    uy = ay[i];
                }
                WellPt a, b;
                if (!Ends(one, foot, berms, ux, uy, out a, out b)) continue;
                list.Add(new Seg { A = a, B = b });
                WellPt c, d;
                if (Perp(wells[i], a, b, berms, out c, out d))
                    list.Add(new Seg { A = c, B = d });
            }
            return list;
        }

        /// <summary>
        /// Перпендикуляр к уже построенной оси. Проходит через центр колодца
        /// и выступает на extra метров за бровку.
        /// </summary>
        public static bool Perp(
            WellPt origin, WellPt axisA, WellPt axisB,
            IList<IList<WellPt>> berms,
            out WellPt a, out WellPt b)
        {
            return Perp(origin, axisA, axisB, berms, PastBerm, out a, out b);
        }

        public static bool Perp(
            WellPt origin, WellPt axisA, WellPt axisB,
            IList<IList<WellPt>> berms, double extra,
            out WellPt a, out WellPt b)
        {
            a = new WellPt();
            b = new WellPt();
            if (extra < 0.0) extra = 0.0;
            double ux, uy;
            Unit(axisA.Y - axisB.Y, axisB.X - axisA.X, out ux, out uy);
            double t0, t1;
            if (!Project(berms, origin.X, origin.Y, ux, uy, out t0, out t1))
            {
                t0 = 0.0;
                t1 = 0.0;
            }
            if (t0 > 0.0) t0 = 0.0;
            if (t1 < 0.0) t1 = 0.0;
            if (t1 < t0)
            {
                double swap = t0;
                t0 = t1;
                t1 = swap;
            }
            a = new WellPt(origin.X + ux * (t0 - extra), origin.Y + uy * (t0 - extra), origin.Z);
            b = new WellPt(origin.X + ux * (t1 + extra), origin.Y + uy * (t1 + extra), origin.Z);
            return true;
        }

        public static bool Ends(
            IList<WellPt> wells,
            IList<WellPt> footings,
            IList<IList<WellPt>> berms,
            double ax, double ay,
            out WellPt a, out WellPt b)
        {
            return Ends(wells, footings, berms, ax, ay, PastBerm, out a, out b);
        }

        public static bool Ends(
            IList<WellPt> wells,
            IList<WellPt> footings,
            IList<IList<WellPt>> berms,
            double ax, double ay,
            double extra,
            out WellPt a, out WellPt b)
        {
            a = new WellPt();
            b = new WellPt();
            if (extra < 0.0) extra = 0.0;
            var centers = new List<WellPt>();
            Collect(wells, footings, centers);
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

        /// <summary>
        /// Центр колодца и, если середина его подошвы дальше 2 см,
        /// эта середина. Направление тогда идёт через обе точки.
        /// Совпали — направление берётся из оси этого колодца.
        /// </summary>
        static void Collect(IList<WellPt> wells, IList<WellPt> footings, List<WellPt> centers)
        {
            int n = wells != null ? wells.Count : 0;
            for (int i = 0; i < n; i++)
                centers.Add(wells[i]);
            if (n != 1 || footings == null || footings.Count == 0) return;
            double dx = footings[0].X - wells[0].X;
            double dy = footings[0].Y - wells[0].Y;
            if (dx * dx + dy * dy > 0.0004)
                centers.Add(footings[0]);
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

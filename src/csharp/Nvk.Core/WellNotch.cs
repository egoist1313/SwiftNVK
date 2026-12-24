using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>
    /// Котлован колодца на продольнике трубы: шахта уже вычтена по радиусу,
    /// здесь отступ и откос с вкладки колодца. Низ луча — дно траншеи у колодца.
    /// </summary>
    public static class WellNotch
    {
        public sealed class Site
        {
            public double Center;
            public double Radius;
            public double Gap;
            public double Slope;
            public double ZToe;
        }

        public struct Ray
        {
            public double X0, Z0, X1, Z1;
        }

        public static bool UseSlope(ProfileKind kind)
        {
            return kind == ProfileKind.Razrabotka || kind == ProfileKind.Zasypka;
        }

        public static List<Site> Sites(Chain chain, IList<ChZ> trench, double gap, double slope)
        {
            var list = new List<Site>();
            if (chain == null || chain.Segs == null) return list;
            if (gap < 0.0) gap = 0.0;
            if (slope < 0.0) slope = 0.0;
            if (gap < 1e-9 && slope < 1e-12) return list;
            var best = new Dictionary<int, Site>();
            double ch = 0.0;
            for (int i = 0; i < chain.Segs.Count; i++)
            {
                var s = chain.Segs[i];
                Consider(best, ch, s.ShaftR(true), gap, slope, trench);
                ch += s.Length2d;
                Consider(best, ch, s.ShaftR(false), gap, slope, trench);
            }
            foreach (var s in best.Values) list.Add(s);
            list.Sort((a, b) => a.Center.CompareTo(b.Center));
            return list;
        }

        /// <summary>Отметка, выше которой точка пикета x лежит в котловане.</summary>
        public static double CutZ(double x, Site s)
        {
            if (s == null) return double.PositiveInfinity;
            double hb = s.Radius + Math.Max(0.0, s.Gap);
            double d = Math.Abs(x - s.Center);
            if (d <= hb + 1e-12) return s.ZToe;
            if (s.Slope <= 1e-12) return double.PositiveInfinity;
            return s.ZToe + (d - hb) / s.Slope;
        }

        public static double FreeThickness(double x, double zBot, double zTop, IList<Site> sites)
        {
            double zCut = double.PositiveInfinity;
            if (sites != null)
            {
                for (int i = 0; i < sites.Count; i++)
                {
                    double z = CutZ(x, sites[i]);
                    if (z < zCut) zCut = z;
                }
            }
            double hi = zTop < zCut ? zTop : zCut;
            double h = hi - zBot;
            return h < 0.0 ? 0.0 : h;
        }

        public static double FreeArea(IList<ChZ> top, IList<ChZ> bot, double ch0, double ch1, IList<Site> sites)
        {
            if (top == null || bot == null || ch1 <= ch0 + 1e-9) return 0.0;
            var breaks = Breaks(top, bot, ch0, ch1, sites);
            double area = 0.0, prevX = double.NaN, prevH = 0.0;
            foreach (double x in breaks)
            {
                double h = FreeThickness(x, Interp(bot, x), Interp(top, x), sites);
                if (!double.IsNaN(prevX) && x > prevX + 1e-12)
                    area += 0.5 * (h + prevH) * (x - prevX);
                prevX = x;
                prevH = h;
            }
            return area < 0.0 ? 0.0 : area;
        }

        public static List<List<ChZ>> Rings(IList<ChZ> top, IList<ChZ> bot, double ch0, double ch1, IList<Site> sites)
        {
            var rings = new List<List<ChZ>>();
            if (top == null || bot == null || ch1 <= ch0 + 1e-9) return rings;
            var breaks = Breaks(top, bot, ch0, ch1, sites);
            List<ChZ> up = null, lo = null;
            bool live = false;
            double prev = double.NaN;
            foreach (double x in breaks)
            {
                double zb = Interp(bot, x);
                double zt = Interp(top, x);
                double h = FreeThickness(x, zb, zt, sites);
                bool now = h > 1e-8;
                if (now && !live)
                {
                    up = new List<ChZ>();
                    lo = new List<ChZ>();
                    if (!double.IsNaN(prev))
                    {
                        double zbP = Interp(bot, prev);
                        up.Add(new ChZ(prev, zbP));
                        lo.Add(new ChZ(prev, zbP));
                    }
                }
                if (now || live)
                {
                    up.Add(new ChZ(x, zb + h));
                    lo.Add(new ChZ(x, zb));
                }
                if (!now && live)
                {
                    rings.Add(Close(up, lo));
                    up = null;
                    lo = null;
                }
                live = now;
                prev = x;
            }
            if (live && up != null && up.Count >= 2)
                rings.Add(Close(up, lo));
            return rings;
        }

        public static double Half(double radius, double gap, double slope, double z, double zToe)
        {
            double hb = radius + Math.Max(0.0, gap);
            double extra = Math.Max(0.0, z - zToe) * Math.Max(0.0, slope);
            return hb + extra;
        }

        public static void Rays(Site s, double zTop, out Ray left, out Ray right)
        {
            double hb = s.Radius + Math.Max(0.0, s.Gap);
            double ht = Half(s.Radius, s.Gap, s.Slope, zTop, s.ZToe);
            left = new Ray { X0 = s.Center - hb, Z0 = s.ZToe, X1 = s.Center - ht, Z1 = zTop };
            right = new Ray { X0 = s.Center + hb, Z0 = s.ZToe, X1 = s.Center + ht, Z1 = zTop };
        }

        /// <summary>
        /// Черточка откоса от линии низа до линии верха. Оба конца лежат на своих ломаных,
        /// не на горизонтали через центр колодца.
        /// </summary>
        public static void Span(Site s, bool left, IList<ChZ> top, IList<ChZ> bot,
            out double x0, out double z0, out double x1, out double z1)
        {
            double hb = s == null ? 0.0 : s.Radius + Math.Max(0.0, s.Gap);
            double toe = s == null ? 0.0 : (left ? s.Center - hb : s.Center + hb);
            double zToe = s == null ? 0.0 : s.ZToe;
            double x, z;
            if (s != null && Cross(s, left, bot, out x, out z))
            {
                x0 = x;
                z0 = z;
            }
            else
            {
                x0 = toe;
                z0 = bot != null && bot.Count > 0 ? Interp(bot, toe) : zToe;
            }
            if (s != null && Cross(s, left, top, out x, out z))
            {
                x1 = x;
                z1 = z;
            }
            else
            {
                x1 = toe;
                z1 = top != null && top.Count > 0 ? Interp(top, toe) : zToe;
            }
        }

        /// <summary>
        /// Ближайшее к подошве пересечение откоса с ломаной, на внешней стороне.
        /// Вертикальный откос — отметка ломаной на линии подошвы.
        /// </summary>
        public static bool Cross(Site s, bool left, IList<ChZ> line, out double x, out double z)
        {
            x = 0.0;
            z = 0.0;
            if (s == null || line == null || line.Count < 2) return false;
            double hb = s.Radius + Math.Max(0.0, s.Gap);
            double xToe = left ? s.Center - hb : s.Center + hb;
            if (s.Slope <= 1e-12)
            {
                if (!Covers(line, xToe)) return false;
                x = xToe;
                z = Interp(line, xToe);
                return true;
            }
            double m = s.Slope;
            double best = double.MaxValue;
            bool found = false;
            for (int i = 0; i < line.Count - 1; i++)
            {
                double xA = line[i].Ch, zA = line[i].Z;
                double xB = line[i + 1].Ch, zB = line[i + 1].Z;
                double dx = xB - xA;
                if (Math.Abs(dx) < 1e-12) continue;
                double k = (zB - zA) / dx;
                double den = left ? k + 1.0 / m : k - 1.0 / m;
                if (Math.Abs(den) < 1e-12) continue;
                double xx = left
                    ? (s.ZToe + xToe / m - zA + k * xA) / den
                    : (s.ZToe - xToe / m - zA + k * xA) / den;
                if (left)
                {
                    if (xx > xToe + 1e-8) continue;
                }
                else if (xx < xToe - 1e-8) continue;
                if (!OnSeg(xx, xA, xB)) continue;
                double zz = zA + k * (xx - xA);
                if (zz < s.ZToe - 1e-4) continue;
                double dist = Math.Abs(xx - xToe);
                if (dist < best)
                {
                    best = dist;
                    x = xx;
                    z = zz;
                    found = true;
                }
            }
            return found;
        }

        static bool Covers(IList<ChZ> line, double x)
        {
            double lo = line[0].Ch, hi = line[line.Count - 1].Ch;
            if (hi < lo) { double t = lo; lo = hi; hi = t; }
            for (int i = 1; i < line.Count; i++)
            {
                double a = line[i - 1].Ch, b = line[i].Ch;
                if (b < a) { double t = a; a = b; b = t; }
                if (a < lo) lo = a;
                if (b > hi) hi = b;
            }
            return x >= lo - 1e-6 && x <= hi + 1e-6;
        }

        static void Consider(Dictionary<int, Site> best, double c, double r, double gap, double slope, IList<ChZ> trench)
        {
            if (r < 0.05) return;
            int key = (int)Math.Round(c * 1000.0);
            Site old;
            if (best.TryGetValue(key, out old))
            {
                if (r > old.Radius) old.Radius = r;
                return;
            }
            best[key] = new Site
            {
                Center = c,
                Radius = r,
                Gap = gap,
                Slope = slope,
                ZToe = Interp(trench, c)
            };
        }

        static SortedSet<double> Breaks(IList<ChZ> top, IList<ChZ> bot, double ch0, double ch1, IList<Site> sites)
        {
            var breaks = new SortedSet<double> { ch0, ch1 };
            AddVerts(breaks, top, ch0, ch1);
            AddVerts(breaks, bot, ch0, ch1);
            if (sites == null) return breaks;
            for (int i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                double hb = s.Radius + Math.Max(0.0, s.Gap);
                AddBreak(breaks, s.Center - hb, ch0, ch1);
                AddBreak(breaks, s.Center + hb, ch0, ch1);
                AddCrossings(breaks, top, s, ch0, ch1);
                AddCrossings(breaks, bot, s, ch0, ch1);
            }
            return breaks;
        }

        static void AddVerts(SortedSet<double> breaks, IList<ChZ> pts, double ch0, double ch1)
        {
            if (pts == null) return;
            for (int i = 0; i < pts.Count; i++)
                AddBreak(breaks, pts[i].Ch, ch0, ch1);
        }

        static void AddBreak(SortedSet<double> breaks, double x, double ch0, double ch1)
        {
            if (x > ch0 + 1e-9 && x < ch1 - 1e-9) breaks.Add(x);
        }

        static void AddCrossings(SortedSet<double> breaks, IList<ChZ> pts, Site s, double ch0, double ch1)
        {
            if (pts == null || pts.Count < 2 || s == null || s.Slope <= 1e-12) return;
            double hb = s.Radius + Math.Max(0.0, s.Gap);
            double m = s.Slope;
            double rightC = s.Center + hb;
            double leftC = s.Center - hb;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                double xA = pts[i].Ch, zA = pts[i].Z;
                double xB = pts[i + 1].Ch, zB = pts[i + 1].Z;
                double dx = xB - xA;
                if (Math.Abs(dx) < 1e-12) continue;
                double k = (zB - zA) / dx;
                double denR = k - 1.0 / m;
                if (Math.Abs(denR) > 1e-12)
                {
                    double x = (s.ZToe - zA + k * xA - rightC / m) / denR;
                    if (x >= rightC - 1e-8 && OnSeg(x, xA, xB))
                        AddBreak(breaks, x, ch0, ch1);
                }
                double denL = k + 1.0 / m;
                if (Math.Abs(denL) > 1e-12)
                {
                    double x = (s.ZToe + leftC / m - zA + k * xA) / denL;
                    if (x <= leftC + 1e-8 && OnSeg(x, xA, xB))
                        AddBreak(breaks, x, ch0, ch1);
                }
            }
        }

        static bool OnSeg(double x, double xA, double xB)
        {
            double lo = xA < xB ? xA : xB;
            double hi = xA < xB ? xB : xA;
            return x >= lo - 1e-8 && x <= hi + 1e-8;
        }

        static List<ChZ> Close(List<ChZ> up, List<ChZ> lo)
        {
            var ring = new List<ChZ>(up.Count + lo.Count);
            ring.AddRange(up);
            for (int i = lo.Count - 1; i >= 0; i--)
                ring.Add(lo[i]);
            return ring;
        }

        static double Interp(IList<ChZ> pts, double ch)
        {
            if (pts == null || pts.Count == 0) return 0.0;
            if (ch <= pts[0].Ch) return pts[0].Z;
            int last = pts.Count - 1;
            if (ch >= pts[last].Ch) return pts[last].Z;
            for (int i = 0; i < last; i++)
            {
                if (pts[i].Ch <= ch && pts[i + 1].Ch >= ch)
                {
                    double span = pts[i + 1].Ch - pts[i].Ch;
                    if (span < 1e-9) return pts[i + 1].Z;
                    return pts[i].Z + (ch - pts[i].Ch) / span * (pts[i + 1].Z - pts[i].Z);
                }
            }
            return pts[last].Z;
        }
    }
}

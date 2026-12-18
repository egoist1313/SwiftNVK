using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>Поперечная геометрия траншеи в метрах (ось трубы x=0).</summary>
    public static class TrenchGeom
    {
        public static double Osh(StationElevations e)
        {
            return Math.Floor(e.TrenchBottom - 2.0);
        }

        public static double HalfBottom(SectionGeom g)
        {
            return g.TrenchW * 0.5;
        }

        public static double BottomLeft(SectionGeom g)
        {
            if (g != null && g.TrenchLeft > 1e-9) return g.TrenchLeft;
            return HalfBottom(g);
        }

        public static double BottomRight(SectionGeom g)
        {
            if (g != null && g.TrenchRight > 1e-9) return g.TrenchRight;
            return HalfBottom(g);
        }

        /// <summary>Полуширина по откосу на отметке z. Ниже дна = полуширина дна.</summary>
        public static double XAt(SectionGeom g, double mSlope, double z)
        {
            double zb = g.Elev.TrenchBottom;
            return HalfBottom(g) + mSlope * Math.Max(0.0, z - zb);
        }

        public static double XAtLeft(SectionGeom g, double mSlope, double z)
        {
            if (mSlope < 0.0) mSlope = 0.0;
            double zb = g.Elev.TrenchBottom;
            return BottomLeft(g) + mSlope * Math.Max(0.0, z - zb);
        }

        public static double XAtRight(SectionGeom g, double mSlope, double z)
        {
            if (mSlope < 0.0) mSlope = 0.0;
            double zb = g.Elev.TrenchBottom;
            return BottomRight(g) + mSlope * Math.Max(0.0, z - zb);
        }

        public static double XTop(SectionGeom g, double mSlope)
        {
            return XAt(g, mSlope, g.Elev.Surface);
        }

        public static double XTopLeft(SectionGeom g, double mSlope)
        {
            return XAtLeft(g, mSlope, g.Elev.Surface);
        }

        public static double XTopRight(SectionGeom g, double mSlope)
        {
            return XAtRight(g, mSlope, g.Elev.Surface);
        }

        /// <summary>Полуширина по откосу на уровне сырого TIN (Surface + Pavement).</summary>
        public static double XTopRaw(SectionGeom g, double mSlope)
        {
            return XAt(g, mSlope, g.Elev.Surface + g.Pavement);
        }

        public static double XTopRawLeft(SectionGeom g, double mSlope)
        {
            return XAtLeft(g, mSlope, g.Elev.Surface + g.Pavement);
        }

        public static double XTopRawRight(SectionGeom g, double mSlope)
        {
            return XAtRight(g, mSlope, g.Elev.Surface + g.Pavement);
        }

        /// <summary>Z земли (сырой TIN) в поперечнике на расстоянии T. = SurfZAt + Pavement.</summary>
        public static double SurfZAtRaw(SectionGeom g, double t)
        {
            return SurfZAt(g, t) + g.Pavement;
        }

        public static double ZCenter(SectionGeom g)
        {
            return g.Elev.Invert + g.Elev.Diam * 0.5;
        }

        /// <summary>Z земли в поперечнике на расстоянии T от оси. Линейно по SurfPts.</summary>
        public static double SurfZAt(SectionGeom g, double t)
        {
            return SampleZ(g.SurfPts, t, g.Elev.Surface);
        }

        /// <summary>Z второй TIN. Нет проб — NaN, вызывающий остаётся на бровке.</summary>
        public static double FillZAt(SectionGeom g, double t)
        {
            if (g == null) return double.NaN;
            return SampleZ(g.FillPts, t, double.NaN);
        }

        /// <summary>
        /// Потолок обратной засыпки. Выше бровки не поднимается:
        /// между этой отметкой и TIN откосов засыпки нет.
        /// </summary>
        public static double BackfillZ(SectionGeom g, double t)
        {
            double berm = SurfZAt(g, t);
            double z = FillZAt(g, t);
            if (double.IsNaN(z)) return berm;
            if (z > berm) return berm;
            return z;
        }

        /// <summary>
        /// Точка откоса, где он встречает потолок засыпки.
        /// Нет второй поверхности — сама бровка.
        /// </summary>
        public static void BackfillDaylight(SectionGeom g, double xPit, double zBot, double xBerm, double zDay,
            out double xHit, out double zHit)
        {
            xHit = xBerm;
            zHit = zDay;
            if (g == null || g.FillPts == null || g.FillPts.Count == 0) return;
            double span = xBerm - xPit;
            if (Math.Abs(span) < 1e-6)
            {
                zHit = BackfillZ(g, xBerm);
                if (zHit < zBot) zHit = zBot;
                return;
            }
            int n = 16;
            double prevU = 0.0;
            double prevSlope = zBot;
            double prevCap = BackfillZ(g, xPit);
            if (prevSlope >= prevCap - 1e-6)
            {
                xHit = xPit;
                zHit = prevCap > zBot ? prevCap : zBot;
                return;
            }
            for (int i = 1; i <= n; i++)
            {
                double u = i / (double)n;
                double x = xPit + span * u;
                double zSlope = zBot + (zDay - zBot) * u;
                double zCap = BackfillZ(g, x);
                if (zSlope + 1e-9 >= zCap)
                {
                    double f0 = prevSlope - prevCap;
                    double f1 = zSlope - zCap;
                    double t = Math.Abs(f1 - f0) < 1e-12 ? 1.0 : f0 / (f0 - f1);
                    if (t < 0.0) t = 0.0;
                    if (t > 1.0) t = 1.0;
                    double uu = prevU + (u - prevU) * t;
                    xHit = xPit + span * uu;
                    zHit = zBot + (zDay - zBot) * uu;
                    double zc = BackfillZ(g, xHit);
                    if (zc < zHit) zHit = zc;
                    if (zHit < zBot) zHit = zBot;
                    return;
                }
                prevU = u;
                prevSlope = zSlope;
                prevCap = zCap;
            }
            zHit = BackfillZ(g, xBerm);
            if (zHit > zDay) zHit = zDay;
            if (zHit < zBot) zHit = zBot;
        }

        static double SampleZ(List<SurfPt> src, double t, double fallback)
        {
            if (src == null || src.Count == 0) return fallback;
            var s = new List<SurfPt>(src);
            s.Sort((a, b) => a.T.CompareTo(b.T));
            if (t <= s[0].T) return s[0].Z;
            if (t >= s[s.Count - 1].T) return s[s.Count - 1].Z;
            for (int i = 0; i < s.Count - 1; i++)
            {
                if (t >= s[i].T && t <= s[i + 1].T)
                {
                    double dt = s[i + 1].T - s[i].T;
                    double u = dt < 1e-12 ? 0.0 : (t - s[i].T) / dt;
                    return s[i].Z + u * (s[i + 1].Z - s[i].Z);
                }
            }
            return fallback;
        }

        /// <summary>
        /// Контур котлована как pc-draw-layers: бровки ±xTop по TIN-pav, дно ±bHalf.
        /// m=0 → вертикальные стенки (xTop=bHalf), не диагональ на всю полуширину проб.
        /// Использует Surface = TIN - pav (без одежды).
        /// </summary>
        public static List<CsPt> EarthOutline(SectionGeom g, double mSlope)
        {
            return EarthOutline(g, mSlope, mSlope);
        }

        public static List<CsPt> EarthOutline(SectionGeom g, double mLeft, double mRight)
        {
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double zBot = g.Elev.TrenchBottom;
            double bL = BottomLeft(g);
            double bR = BottomRight(g);
            double xTopL = XTopLeft(g, mLeft);
            double xTopR = XTopRight(g, mRight);
            double zL = Math.Max(zBot, SurfZAt(g, -xTopL));
            double zR = Math.Max(zBot, SurfZAt(g, xTopR));
            return new List<CsPt>
            {
                new CsPt(-xTopL, zL),
                new CsPt(-bL, zBot),
                new CsPt(bR, zBot),
                new CsPt(xTopR, zR)
            };
        }

        /// <summary>Контур котлована до L0. Разработка берёт его целиком, вместе с одеждой.</summary>
        public static List<CsPt> EarthOutlineRaw(SectionGeom g, double mSlope)
        {
            return EarthOutlineRaw(g, mSlope, mSlope);
        }

        public static List<CsPt> EarthOutlineRaw(SectionGeom g, double mLeft, double mRight)
        {
            if (g.Pavement < 1e-6) return EarthOutline(g, mLeft, mRight);
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double zBot = g.Elev.TrenchBottom;
            double bL = BottomLeft(g);
            double bR = BottomRight(g);
            double xTopL = XTopRawLeft(g, mLeft);
            double xTopR = XTopRawRight(g, mRight);
            double zL = Math.Max(zBot, SurfZAtRaw(g, -xTopL));
            double zR = Math.Max(zBot, SurfZAtRaw(g, xTopR));
            return new List<CsPt>
            {
                new CsPt(-xTopL, zL),
                new CsPt(-bL, zBot),
                new CsPt(bR, zBot),
                new CsPt(xTopR, zR)
            };
        }

        /// <summary>L5 до L0. Пусто, только если верх не выше защиты.</summary>
        public static List<CsPt> BackfillOutlineRaw(SectionGeom g, double mSlope)
        {
            return BackfillOutlineRaw(g, mSlope, mSlope);
        }

        public static List<CsPt> BackfillOutlineRaw(SectionGeom g, double mLeft, double mRight)
        {
            if (g == null || g.Elev == null) return new List<CsPt>();
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double zZ = g.Elev.ZashTop;
            double x0L = XTopRawLeft(g, mLeft);
            double x0R = XTopRawRight(g, mRight);
            double zL = Math.Max(zZ, SurfZAtRaw(g, -x0L));
            double zR = Math.Max(zZ, SurfZAtRaw(g, x0R));
            if (zL <= zZ + 1e-9 && zR <= zZ + 1e-9) return new List<CsPt>();
            double xZL = XAtLeft(g, mLeft, zZ);
            double xZR = XAtRight(g, mRight, zZ);
            return new List<CsPt>
            {
                new CsPt(-xZL, zZ),
                new CsPt(-x0L, zL),
                new CsPt(x0R, zR),
                new CsPt(xZR, zZ)
            };
        }

        /// <summary>Шапка L6→L0 внутри котлована. Пусто, если одежды нет.</summary>
        public static List<CsPt> PavementFill(SectionGeom g, double mLeft, double mRight)
        {
            if (g == null || g.Elev == null || g.Pavement < 1e-6) return new List<CsPt>();
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double x6L = XTopLeft(g, mLeft);
            double x6R = XTopRight(g, mRight);
            double x0L = XTopRawLeft(g, mLeft);
            double x0R = XTopRawRight(g, mRight);
            double z6L = SurfZAt(g, -x6L);
            double z6R = SurfZAt(g, x6R);
            double z0L = SurfZAtRaw(g, -x0L);
            double z0R = SurfZAtRaw(g, x0R);
            if (z0L <= z6L + 1e-9 && z0R <= z6R + 1e-9) return new List<CsPt>();
            return new List<CsPt>
            {
                new CsPt(-x0L, z0L),
                new CsPt(-x6L, z6L),
                new CsPt(x6R, z6R),
                new CsPt(x0R, z0R)
            };
        }

        public static List<CsPt> BackfillOutline(SectionGeom g, double mSlope)
        {
            return BackfillOutline(g, mSlope, mSlope);
        }

        public static List<CsPt> BackfillOutline(SectionGeom g, double mLeft, double mRight)
        {
            if (!g.Elev.HasBackfill) return new List<CsPt>();
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double zZ = g.Elev.ZashTop;
            double xZL = XAtLeft(g, mLeft, zZ);
            double xZR = XAtRight(g, mRight, zZ);
            double xTopL = XTopLeft(g, mLeft);
            double xTopR = XTopRight(g, mRight);
            double zL = Math.Max(zZ, SurfZAt(g, -xTopL));
            double zR = Math.Max(zZ, SurfZAt(g, xTopR));
            return new List<CsPt>
            {
                new CsPt(-xZL, zZ),
                new CsPt(-xTopL, zL),
                new CsPt(xTopR, zR),
                new CsPt(xZR, zZ)
            };
        }

        /// <summary>
        /// Контур L5 как pc-zasypka-build-poly: бровки + точки TIN внутри котлована.
        /// Площадь по-прежнему считается по BackfillOutline (4 точки).
        /// </summary>
        public static List<CsPt> BackfillDrawPoly(SectionGeom g, double mSlope)
        {
            return BackfillDrawPoly(g, mSlope, mSlope);
        }

        public static List<CsPt> BackfillDrawPoly(SectionGeom g, double mLeft, double mRight)
        {
            var box = BackfillOutline(g, mLeft, mRight);
            if (box.Count < 4) return box;
            if (g.SurfPts == null || g.SurfPts.Count == 0) return box;
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double xTopL = XTopLeft(g, mLeft);
            double xTopR = XTopRight(g, mRight);
            var mid = new List<SurfPt>();
            foreach (var p in g.SurfPts)
            {
                if (p.T > -xTopL + 1e-9 && p.T < xTopR - 1e-9)
                    mid.Add(p);
            }
            mid.Sort((a, b) => a.T.CompareTo(b.T));
            var pts = new List<CsPt>(4 + mid.Count);
            pts.Add(box[0]);
            pts.Add(box[1]);
            foreach (var p in mid)
                pts.Add(new CsPt(p.T, Math.Max(g.Elev.ZashTop, p.Z)));
            pts.Add(box[2]);
            pts.Add(box[3]);
            return pts;
        }

        /// <summary>
        /// L0 (rawTin) или L6 (TIN−одежда) по всей ширине сечения.
        /// Без зажима к L1 — как на продольнике: линия остаётся на TIN.
        /// </summary>
        public static List<CsPt> SurfaceLine(SectionGeom g, bool rawTin)
        {
            double pav = rawTin ? Math.Max(0.0, g.Pavement) : 0.0;
            if (g.SurfPts != null && g.SurfPts.Count >= 2)
            {
                var s = new List<SurfPt>(g.SurfPts);
                s.Sort((a, b) => a.T.CompareTo(b.T));
                var all = new List<CsPt>(s.Count);
                foreach (var p in s)
                    all.Add(new CsPt(p.T, p.Z + pav));
                return all;
            }
            double z = g.Elev.Surface + pav;
            double x = Math.Max(XTop(g, 0.0), 1.0);
            return new List<CsPt> { new CsPt(-x, z), new CsPt(x, z) };
        }

        /// <summary>
        /// L6 сплошная на L1 и L5 (pc-draw-surface). Разрыв в котловане только на L2–L4.
        /// </summary>
        public static bool GapSurface(int level)
        {
            return level >= 2 && level < 5;
        }

        /// <summary>
        /// Крылья L0/L6 с разрывом в котловане ±xTop (как pc-draw-surface на L2–L4).
        /// До засыпки земли в яме нет — линии обрываются у стенки.
        /// </summary>
        public static void SurfaceWings(SectionGeom g, bool rawTin, double mSlope, out List<CsPt> left, out List<CsPt> right)
        {
            SurfaceWings(g, rawTin, mSlope, mSlope, out left, out right);
        }

        public static void SurfaceWings(SectionGeom g, bool rawTin, double mLeft, double mRight,
            out List<CsPt> left, out List<CsPt> right)
        {
            left = new List<CsPt>();
            right = new List<CsPt>();
            var all = SurfaceLine(g, rawTin);
            if (all == null || all.Count < 2) return;
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double xTopL = rawTin ? XTopRawLeft(g, mLeft) : XTopLeft(g, mLeft);
            double xTopR = rawTin ? XTopRawRight(g, mRight) : XTopRight(g, mRight);
            double zL = rawTin ? SurfZAtRaw(g, -xTopL) : SurfZAt(g, -xTopL);
            double zR = rawTin ? SurfZAtRaw(g, xTopR) : SurfZAt(g, xTopR);
            foreach (var p in all)
            {
                if (p.X < -xTopL - 1e-9) left.Add(p);
            }
            left.Add(new CsPt(-xTopL, zL));
            right.Add(new CsPt(xTopR, zR));
            foreach (var p in all)
            {
                if (p.X > xTopR + 1e-9) right.Add(p);
            }
        }

        /// <summary>Полоса одежды L6→L0 по точкам TIN. Пусто если pav=0.</summary>
        public static List<CsPt> PavementPoly(SectionGeom g)
        {
            if (g == null || g.Pavement < 1e-6) return new List<CsPt>();
            var l6 = SurfaceLine(g, false);
            var l0 = SurfaceLine(g, true);
            if (l6.Count < 2 || l0.Count < 2) return new List<CsPt>();
            var poly = new List<CsPt>(l6.Count + l0.Count);
            for (int i = 0; i < l6.Count; i++) poly.Add(l6[i]);
            for (int i = l0.Count - 1; i >= 0; i--) poly.Add(l0[i]);
            return poly;
        }

        /// <summary>
        /// L4 в точке x: L2≤L4≤L6; если местный L6 &lt; L2 — L4 на L2.
        /// Ось и стенки считаются по одному правилу.
        /// </summary>
        public static double ZashZAt(SectionGeom g, double x)
        {
            double sand = g.Elev.SandTop;
            return LineClamp.AfterScatterZash(g.Elev.ZashTop, sand, SurfZAt(g, x));
        }

        /// <summary>
        /// Контур защиты: верх min(L4, местный L6), низ L2.
        /// Пусто — L4 лежит на L2, штриховки нет.
        /// </summary>
        public static List<CsPt> ZashOutline(SectionGeom g, double mSlope)
        {
            return ZashOutline(g, mSlope, mSlope);
        }

        public static List<CsPt> ZashOutline(SectionGeom g, double mLeft, double mRight)
        {
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double sand = g.Elev.SandTop;
            double z4 = LineClamp.AfterScatterZash(g.Elev.ZashTop, sand, g.Elev.Surface);
            if (z4 <= sand + 1e-9) return new List<CsPt>();

            double xInvL = XAtLeft(g, mLeft, sand);
            double xInvR = XAtRight(g, mRight, sand);
            double xZL = XAtLeft(g, mLeft, z4);
            double xZR = XAtRight(g, mRight, z4);
            var xs = new List<double> { -xZL, -xInvL, xInvR, xZR };
            if (g.SurfPts != null)
            {
                foreach (var p in g.SurfPts)
                {
                    if (p.T > -xZL + 1e-9 && p.T < xZR - 1e-9)
                        xs.Add(p.T);
                }
            }
            xs.Sort();
            var top = new List<CsPt>();
            double prev = double.NaN;
            foreach (double x in xs)
            {
                if (!double.IsNaN(prev) && Math.Abs(x - prev) < 1e-9) continue;
                prev = x;
                top.Add(new CsPt(x, ZashZAt(g, x)));
            }

            bool any = false;
            for (int i = 0; i < top.Count; i++)
            {
                if (top[i].Z > sand + 1e-9) { any = true; break; }
            }
            if (!any || top.Count < 2) return new List<CsPt>();

            var poly = new List<CsPt>(top.Count + 2);
            for (int i = 0; i < top.Count; i++) poly.Add(top[i]);
            poly.Add(new CsPt(xInvR, sand));
            poly.Add(new CsPt(-xInvL, sand));
            return poly;
        }

        /// <summary>
        /// Прямоугольник подсыпки: низ на подошве, высота Bedding, полуширина
        /// не шире дна и стенки на верхе подушки. Те же числа, что у размера.
        /// </summary>
        public static SandPad SandPadOf(SectionGeom g, double sandHalf, double m)
        {
            return SandPadOf(g, sandHalf, m, m);
        }

        public static SandPad SandPadOf(SectionGeom g, double sandHalf, double mLeft, double mRight)
        {
            return SandPadOf(g, sandHalf, mLeft, mRight, double.NaN);
        }

        /// <summary>
        /// Верх песка остаётся с чертежа, низ садится на дно котлована.
        /// Меняется только высота разработки.
        /// </summary>
        public static void SeatOnPit(StationElevations e, double thick)
        {
            if (e == null) return;
            if (double.IsNaN(thick) || thick < 0.0) thick = 0.0;
            e.SetDrawn(e.SandTop - thick, e.SandTop, e.Invert, e.PipeTop, e.ZashTop, e.Surface);
        }

        /// <summary>Подставить факт дна котлована и факта верха песка.</summary>
        public static void SeatSand(StationElevations e, double floor, double top)
        {
            if (e == null) return;
            if (double.IsNaN(floor)) floor = e.TrenchBottom;
            if (double.IsNaN(top)) top = e.SandTop;
            if (top < floor) top = floor;
            e.SetDrawn(floor, top, e.Invert, e.PipeTop, e.ZashTop, e.Surface);
        }

        /// <summary>
        /// thick — высота из V=a*b*H. Верх подушки — отметка с чертежа, низ на дне котлована.
        /// NaN — высота из настроек, низ на подошве.
        /// </summary>
        public static SandPad SandPadOf(SectionGeom g, double sandHalf, double mLeft, double mRight, double thick)
        {
            var pad = new SandPad();
            if (g == null || g.Elev == null) return pad;
            double design = g.Elev.Bedding;
            double bed = double.IsNaN(thick) ? design : thick;
            if (bed < 0.0) bed = 0.0;
            if (bed < 1e-4) return pad;
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            double z1 = double.IsNaN(thick) ? g.Elev.TrenchBottom + bed : g.Elev.SandTop;
            double z0 = z1 - bed;
            double bL = BottomLeft(g);
            double bR = BottomRight(g);
            double half = sandHalf > 1e-6 ? sandHalf : Math.Max(bL, bR);
            double xL = XAtLeft(g, mLeft, z1);
            double xR = XAtRight(g, mRight, z1);
            if (bL > 1e-4 && half > bL) half = bL;
            if (bR > 1e-4 && half > bR) half = bR;
            if (xL > 1e-4 && half > xL) half = xL;
            if (xR > 1e-4 && half > xR) half = xR;
            if (half < 0.05) return pad;
            pad.Half = half;
            pad.Z0 = z0;
            pad.Z1 = z1;
            pad.Ok = true;
            return pad;
        }

        /// <summary>
        /// Песок обратной засыпки колодца от подошвы (или выше подсыпки)
        /// до поверхности земли, на всю ширину котлована. Шахта — дырка.
        /// Местный грунт сверху не кладётся.
        /// </summary>
        public static WellFillBands WellFillBands(SectionGeom g, double mSlope, double wellR)
        {
            return WellFillBands(g, mSlope, mSlope, wellR, double.NaN);
        }

        public static WellFillBands WellFillBands(SectionGeom g, double mLeft, double mRight, double wellR)
        {
            return WellFillBands(g, mLeft, mRight, wellR, double.NaN);
        }

        /// <summary>
        /// sandRaise &gt; 0 поднимает низ песка над подошвой на эту высоту.
        /// Подсыпка рисуется отдельно. NaN — песок от подошвы.
        /// Верх — поверхность земли, не вторая TIN.
        /// </summary>
        public static WellFillBands WellFillBands(SectionGeom g, double mLeft, double mRight,
            double wellR, double sandRaise)
        {
            return WellFillBands(g, mLeft, mRight, wellR, sandRaise, double.NaN, double.NaN);
        }

        /// <summary>
        /// sandHalf задан — контур огибает подушку и забирает клинья между ней и откосом.
        /// NaN — низ горизонтальный над подсыпкой.
        /// </summary>
        public static WellFillBands WellFillBands(SectionGeom g, double mLeft, double mRight,
            double wellR, double sandRaise, double sandHalf, double sandThick)
        {
            var bands = new WellFillBands();
            if (g == null || g.Elev == null) return bands;
            if (g.SurfPts == null || g.SurfPts.Count < 2) return bands;
            if (mLeft < 0.0) mLeft = 0.0;
            if (mRight < 0.0) mRight = 0.0;
            if (wellR < 0.0) wellR = 0.0;
            double zBot = g.Elev.TrenchBottom;
            double zCut = zBot;
            if (!double.IsNaN(sandRaise) && sandRaise > 1e-4) zCut = zBot + sandRaise;
            double bL = BottomLeft(g);
            double bR = BottomRight(g);
            var pad = new SandPad();
            bool around = false;
            if (!double.IsNaN(sandHalf))
            {
                pad = SandPadOf(g, sandHalf, mLeft, mRight, sandThick);
                around = pad.Ok && PadSlack(g, mLeft, mRight, pad) > 1e-3;
                if (around) zCut = pad.Z1;
            }
            double xTopL = XTopLeft(g, mLeft);
            double xTopR = XTopRight(g, mRight);
            double zDayL = SurfZAt(g, -xTopL);
            double zDayR = SurfZAt(g, xTopR);
            if (double.IsNaN(zDayL) || zDayL < zCut) zDayL = zCut;
            if (double.IsNaN(zDayR) || zDayR < zCut) zDayR = zCut;
            var sand = new List<CsPt>();
            BandAdd(sand, -xTopL, zDayL);
            if (around)
                BandAroundPad(sand, g, mLeft, mRight, bL, bR, zBot, xTopL, xTopR, zDayL, zDayR, pad);
            else
            {
                double xCutL, xCutR;
                if (!SlopeAtZ(-bL, zBot, -xTopL, zDayL, zCut, out xCutL)) xCutL = -bL;
                if (!SlopeAtZ(bR, zBot, xTopR, zDayR, zCut, out xCutR)) xCutR = bR;
                BandAdd(sand, xCutL, zCut);
                BandAdd(sand, xCutR, zCut);
            }
            BandAdd(sand, xTopR, zDayR);
            BandSpan(sand, g, xTopR, -xTopL, zBot, false);
            BandFinish(sand);
            if (BandArea(sand) > 1e-4) bands.Sand = sand;
            var hole = ShaftHole(g, wellR, zCut);
            if (hole != null) bands.SandHoles.Add(hole);
            return bands;
        }

        /// <summary>Зазор между подушкой и откосом или подошвой. Ноль — обходить нечего.</summary>
        static double PadSlack(SectionGeom g, double mLeft, double mRight, SandPad pad)
        {
            double wallL = XAtLeft(g, mLeft, pad.Z1) - pad.Half;
            double wallR = XAtRight(g, mRight, pad.Z1) - pad.Half;
            double floorL = BottomLeft(g) - pad.Half;
            double floorR = BottomRight(g) - pad.Half;
            return Math.Max(Math.Max(wallL, wallR), Math.Max(floorL, floorR));
        }

        /// <summary>
        /// От бровки по откосу до подошвы, вдоль дна до подушки, по её боку и верху.
        /// Клинья между прямоугольником песка и стенкой остаются внутри контура.
        /// </summary>
        static void BandAroundPad(List<CsPt> sand, SectionGeom g, double mLeft, double mRight,
            double bL, double bR, double zBot, double xTopL, double xTopR, double zDayL, double zDayR, SandPad pad)
        {
            double xWallL, xWallR;
            if (!SlopeAtZ(-bL, zBot, -xTopL, zDayL, pad.Z1, out xWallL))
                xWallL = -XAtLeft(g, mLeft, pad.Z1);
            if (!SlopeAtZ(bR, zBot, xTopR, zDayR, pad.Z1, out xWallR))
                xWallR = XAtRight(g, mRight, pad.Z1);
            BandAdd(sand, xWallL, pad.Z1);
            BandAdd(sand, -bL, zBot);
            BandAdd(sand, -pad.Half, zBot);
            BandAdd(sand, -pad.Half, pad.Z0);
            BandAdd(sand, -pad.Half, pad.Z1);
            BandAdd(sand, pad.Half, pad.Z1);
            BandAdd(sand, pad.Half, pad.Z0);
            BandAdd(sand, pad.Half, zBot);
            BandAdd(sand, bR, zBot);
            BandAdd(sand, xWallR, pad.Z1);
        }

        /// <summary>
        /// Прямоугольник шахты внутри засыпки: от верха подсыпки до земли.
        /// Уже дна и на 1 см ниже поверхности, чтобы контур дырки не совпал с наружным.
        /// </summary>
        static List<CsPt> ShaftHole(SectionGeom g, double wellR, double zCut)
        {
            if (g == null || wellR < 0.05) return null;
            double r = wellR;
            double bL = BottomLeft(g);
            double bR = BottomRight(g);
            if (bL > 0.05 && r > bL - 0.02) r = bL - 0.02;
            if (bR > 0.05 && r > bR - 0.02) r = bR - 0.02;
            if (r < 0.05) return null;
            double zL = SurfZAt(g, -r);
            double zR = SurfZAt(g, r);
            double zTop = zL < zR ? zL : zR;
            if (double.IsNaN(zTop)) return null;
            zTop -= 0.02;
            double z0 = zCut + 0.01;
            if (zTop - z0 < 0.05) return null;
            return new List<CsPt>
            {
                new CsPt(-r, z0),
                new CsPt(-r, zTop),
                new CsPt(r, zTop),
                new CsPt(r, z0)
            };
        }

        static bool SlopeAtZ(double x0, double z0, double x1, double z1, double z, out double x)
        {
            x = x0;
            double dz = z1 - z0;
            if (Math.Abs(dz) < 1e-9) return Math.Abs(z - z0) < 1e-4;
            double u = (z - z0) / dz;
            if (u < -1e-4 || u > 1.0001) return false;
            if (u < 0.0) u = 0.0;
            if (u > 1.0) u = 1.0;
            x = x0 + (x1 - x0) * u;
            return true;
        }

        static void BandSpan(List<CsPt> pts, SectionGeom g, double x0, double x1, double zBot, bool cap)
        {
            double span = x1 - x0;
            double len = Math.Abs(span);
            if (len < 1e-4) return;
            int n = (int)Math.Ceiling(len / 0.25);
            if (n < 1) n = 1;
            if (n > 64) n = 64;
            for (int i = 1; i <= n; i++)
            {
                double u = i / (double)n;
                double x = x0 + span * u;
                double z = cap ? BackfillZ(g, x) : SurfZAt(g, x);
                if (double.IsNaN(z) || z < zBot) z = zBot;
                BandAdd(pts, x, z);
            }
        }

        static void BandAdd(List<CsPt> pts, double x, double z)
        {
            if (pts.Count > 0)
            {
                var p = pts[pts.Count - 1];
                if (Math.Abs(p.X - x) < 1e-4 && Math.Abs(p.Z - z) < 1e-4) return;
            }
            pts.Add(new CsPt(x, z));
        }

        static void BandFinish(List<CsPt> pts)
        {
            if (pts.Count >= 2)
            {
                var a = pts[0];
                var b = pts[pts.Count - 1];
                if (Math.Abs(a.X - b.X) < 1e-4 && Math.Abs(a.Z - b.Z) < 1e-4)
                    pts.RemoveAt(pts.Count - 1);
            }
            if (BandSigned(pts) < 0.0) pts.Reverse();
        }

        static double BandArea(List<CsPt> pts)
        {
            return Math.Abs(BandSigned(pts));
        }

        static double BandSigned(List<CsPt> pts)
        {
            if (pts == null || pts.Count < 3) return 0.0;
            double a = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                var q = pts[(i + 1) % pts.Count];
                a += pts[i].X * q.Z - q.X * pts[i].Z;
            }
            return a * 0.5;
        }
    }

    /// <summary>Песок засыпки до поверхности земли. Дырка — шахта. Грунт по бокам не заполняется.</summary>
    public sealed class WellFillBands
    {
        public List<CsPt> Sand = new List<CsPt>();
        public List<CsPt> SoilLeft = new List<CsPt>();
        public List<CsPt> SoilRight = new List<CsPt>();
        public List<List<CsPt>> SandHoles = new List<List<CsPt>>();
    }

    /// <summary>Подсыпка на сечении: полуширина и отметки низа и верха.</summary>
    public struct SandPad
    {
        public double Half;
        public double Z0;
        public double Z1;
        public bool Ok;
    }

    public struct CsPt
    {
        public double X;
        public double Z;
        public CsPt(double x, double z) { X = x; Z = z; }
    }

    public struct SurfPt
    {
        public double T;
        public double Z;
        public SurfPt(double t, double z) { T = t; Z = z; }
    }
}

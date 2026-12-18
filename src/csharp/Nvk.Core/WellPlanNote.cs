using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nvk.Core
{
    /// <summary>Одна сторона размера котлована: бровка сверху и слева, подошва снизу и справа.</summary>
    public sealed class PitSideDim
    {
        public string Side;
        public bool Berm;
        public double X1, Y1, X2, Y2;
        public double DimX, DimY;
        public double Rotation;
        public double Length;
    }

    /// <summary>
    /// Четыре размера плана: сверху и слева бровка, снизу и справа подошва.
    /// Площадь считается из этих длин, а не отдельным случайным сдвигом.
    /// </summary>
    public sealed class PitPlanFacts
    {
        public double Top, Left, Bottom, Right;
        public double FactTop, FactLeft, FactBottom, FactRight;

        public double BermScale
        {
            get { return SideScale(FactTop, Top) * SideScale(FactLeft, Left); }
        }

        public double FloorScale
        {
            get { return SideScale(FactBottom, Bottom) * SideScale(FactRight, Right); }
        }

        public static double SideScale(double fact, double design)
        {
            if (design < 0.05 || fact < 0.01) return 1.0;
            return fact / design;
        }

        /// <summary>
        /// Прямоугольник даёт произведение фактических сторон.
        /// Прочий контур сохраняет свою форму и масштабируется обеими сторонами.
        /// </summary>
        public double Area(double designArea, bool berm)
        {
            if (designArea < 0.0) return 0.0;
            return designArea * (berm ? BermScale : FloorScale);
        }
    }

    /// <summary>
    /// План колодца: квадрат ситуации, номер сечения по колодцу,
    /// размеры бровки и подошвы.
    /// </summary>
    public static class WellPlanNote
    {
        public const double SitSquare = 3.0;
        public const double TextMm = 2.5;

        /// <summary>Знак разреза длиннее хорды бровки в этом месте. Минимум 2.5.</summary>
        public const double SectionWidthFactor = 2.5;

        /// <summary>
        /// Слот «Д размеры» для стороны плана.
        /// Справа тот же слот, что у фактической ширины подошвы.
        /// </summary>
        public static int SlotOf(string side)
        {
            if (side == "top") return 21;
            if (side == "left") return 22;
            if (side == "bottom") return 23;
            if (side == "right") return 3;
            return 20;
        }

        /// <summary>Длина на размере: проект плюс равномерный сдвиг в ±amp.</summary>
        public static double FactLength(double measured, double amp, int seed, int slot)
        {
            if (measured < 0.05) return measured;
            if (amp <= 1e-12) return measured;
            double fact = WellAlbum.Fact(measured, amp, seed, slot);
            if (fact < 0.01) return measured;
            return fact;
        }

        /// <summary>
        /// Полная ширина остаётся fact (проект ± amp).
        /// Две стороны от оси получают разный коэффициент и не совпадают.
        /// </summary>
        public static void SplitScale(double neg, double pos, double fact, double amp, int seed, int slot,
            out double kNeg, out double kPos)
        {
            if (neg < 0.05) neg = 0.05;
            if (pos < 0.05) pos = 0.05;
            double design = neg + pos;
            if (fact < 0.05 || double.IsNaN(fact) || double.IsInfinity(fact)) fact = design;
            double left = fact * (neg / design);
            double right = fact - left;
            if (amp > 1e-12)
            {
                double bias = WellAlbum.Fact(0.0, amp, seed, slot + 40);
                double minAbs = amp * 0.25;
                if (minAbs < 0.02) minAbs = 0.02;
                if (Math.Abs(bias) < minAbs)
                    bias = (bias < 0.0 ? -1.0 : 1.0) * minAbs;
                left += bias;
                right -= bias;
                if (Math.Abs(left - right) < minAbs)
                {
                    double push = (minAbs - Math.Abs(left - right)) * 0.5;
                    if (left >= right)
                    {
                        left += push;
                        right -= push;
                    }
                    else
                    {
                        left -= push;
                        right += push;
                    }
                }
            }
            const double floor = 0.05;
            if (left < floor)
            {
                right -= floor - left;
                left = floor;
            }
            if (right < floor)
            {
                left -= floor - right;
                right = floor;
            }
            if (left < floor) left = floor;
            if (right < floor) right = floor;
            kNeg = left / neg;
            kPos = right / pos;
        }

        /// <summary>Расстояния кольца от точки поперёк оси: отрицательная и положительная стороны.</summary>
        public static bool AcrossReach(IList<WellPt> ring, double ox, double oy,
            double px, double py, out double neg, out double pos)
        {
            neg = 0.0;
            pos = 0.0;
            if (ring == null || ring.Count == 0) return false;
            double pl = Math.Sqrt(px * px + py * py);
            if (pl < 1e-12)
            {
                px = 0.0;
                py = 1.0;
                pl = 1.0;
            }
            px /= pl;
            py /= pl;
            double minC = 1e99;
            double maxC = -1e99;
            for (int i = 0; i < ring.Count; i++)
            {
                double c = (ring[i].X - ox) * px + (ring[i].Y - oy) * py;
                if (c < minC) minC = c;
                if (c > maxC) maxC = c;
            }
            neg = minC < 0.0 ? -minC : 0.0;
            pos = maxC > 0.0 ? maxC : 0.0;
            return neg > 0.05 && pos > 0.05;
        }

        /// <summary>
        /// Хорда одного кольца по лучу через точку. Плюс — правая сторона сечения.
        /// Кольцо без двух пересечений хорды не даёт.
        /// </summary>
        public static bool Chord(double x, double y, double dx, double dy, IList<WellPt> ring,
            out double left, out double right)
        {
            left = double.NaN;
            right = double.NaN;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9)
            {
                dx = 0.0;
                dy = 1.0;
                len = 1.0;
            }
            dx /= len;
            dy /= len;
            double tNeg, tPos;
            if (!NearestHits(x, y, dx, dy, ring, out tNeg, out tPos)) return false;
            left = -tNeg;
            right = tPos;
            return left > 1e-4 && right > 1e-4;
        }

        /// <summary>
        /// Хорда по линии разреза. Берётся кольцо, внутри которого точка.
        /// Если точка в нескольких кольцах, остаётся большая хорда: это нижняя
        /// граница объединения, а не габарит всего котлована.
        /// </summary>
        public static bool ChordThrough(double x, double y, double dx, double dy,
            IList<IList<WellPt>> rings, out double left, out double right)
        {
            left = double.NaN;
            right = double.NaN;
            if (rings == null) return false;
            bool any = false;
            double best = -1.0;
            for (int i = 0; i < rings.Count; i++)
            {
                var ring = rings[i];
                if (ring == null || ring.Count < 3) continue;
                if (!WellPitGeom.PointInPoly(ring, x, y)) continue;
                double l, r;
                if (!Chord(x, y, dx, dy, ring, out l, out r)) continue;
                double span = l + r;
                if (any && span <= best) continue;
                any = true;
                best = span;
                left = l;
                right = r;
            }
            return any;
        }

        /// <summary>
        /// Подошва сечения — хорда дна по разрезу, бровка — хорда бровки.
        /// Сторона без хорды остаётся проектной. depth — Surface + Pavement − подошва,
        /// как у ширины по верху XTopRaw. Откос каждой стороны выходит на свою бровку.
        /// </summary>
        public static void ApplyCut(ref double left, ref double right, ref double slopeL, ref double slopeR,
            double depth, double floorL, double floorR, double bermL, double bermR)
        {
            if (left < 0.0) left = 0.0;
            if (right < 0.0) right = 0.0;
            if (double.IsNaN(slopeL) || slopeL < 0.0) slopeL = 0.0;
            if (double.IsNaN(slopeR) || slopeR < 0.0) slopeR = 0.0;
            if (SideOk(floorL)) left = floorL;
            if (SideOk(floorR)) right = floorR;
            if (depth <= 0.05) return;
            if (!SideOk(bermL) || !SideOk(bermR)) return;
            double runL = bermL - left;
            double runR = bermR - right;
            if (runL < 0.0) runL = 0.0;
            if (runR < 0.0) runR = 0.0;
            slopeL = runL / depth;
            slopeR = runR / depth;
        }

        static bool SideOk(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v) && v > 1e-4;
        }

        static double Ratio(double fact, double design)
        {
            if (design < 0.05 || fact < 0.01 || double.IsNaN(fact) || double.IsInfinity(fact))
                return 1.0;
            return fact / design;
        }

        /// <summary>
        /// «Д размеры» двигает котлован: бровка и подошва растягиваются
        /// до тех четырёх длин, которые раньше писались только в тексте размера.
        /// Поперёк оси левая и правая стороны сдвигаются по-разному.
        /// Ось колодца остаётся на месте. Z не меняется.
        /// Точка, которая уже лежит на полилинии ограничения, остаётся на ней.
        /// kFloorNeg и kFloorPos — коэффициенты подошвы от оси, ими тянется песок.
        /// </summary>
        public static void ApplyAsBuilt(WellPitShape shape, double ox, double oy, double amp, int seed,
            WellPitCfg cfg, out double kFloorA, out double kFloorC, out double kBermA, out double kBermC,
            out double kFloorNeg, out double kFloorPos)
        {
            kFloorA = 1.0;
            kFloorC = 1.0;
            kBermA = 1.0;
            kBermC = 1.0;
            kFloorNeg = 1.0;
            kFloorPos = 1.0;
            if (shape == null) return;
            IList<WellPt> berm = shape.Berm;
            IList<WellPt> floor = shape.Outer;
            if ((floor == null || floor.Count < 3) && shape.Bottoms != null)
            {
                for (int i = 0; i < shape.Bottoms.Count; i++)
                {
                    if (shape.Bottoms[i] != null && shape.Bottoms[i].Count >= 3)
                    {
                        floor = shape.Bottoms[i];
                        break;
                    }
                }
            }
            double bermNeg = 1.0, bermPos = 1.0, floorNeg = 1.0, floorPos = 1.0;
            if (amp > 1e-12)
            {
                var facts = FactsOf(berm, floor, shape.Ax, shape.Ay, shape.Px, shape.Py, amp, seed);
                kBermA = Ratio(facts.FactTop, facts.Top);
                kBermC = Ratio(facts.FactLeft, facts.Left);
                kFloorA = Ratio(facts.FactBottom, facts.Bottom);
                kFloorC = Ratio(facts.FactRight, facts.Right);
                bermNeg = kBermC;
                bermPos = kBermC;
                floorNeg = kFloorC;
                floorPos = kFloorC;
                double n, p;
                if (facts.FactLeft > 0.05 && AcrossReach(berm, ox, oy, shape.Px, shape.Py, out n, out p))
                    SplitScale(n, p, facts.FactLeft, amp, seed, SlotOf("left"), out bermNeg, out bermPos);
                if (facts.FactRight > 0.05 && AcrossReach(floor, ox, oy, shape.Px, shape.Py, out n, out p))
                    SplitScale(n, p, facts.FactRight, amp, seed, SlotOf("right"), out floorNeg, out floorPos);
            }
            kFloorNeg = floorNeg;
            kFloorPos = floorPos;
            var seen = new HashSet<object>();
            StretchOne(seen, shape.Berm, ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kBermA, bermNeg, bermPos, cfg);
            if (shape.Berms != null)
            {
                for (int i = 0; i < shape.Berms.Count; i++)
                    StretchOne(seen, shape.Berms[i], ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kBermA, bermNeg, bermPos, cfg);
            }
            StretchOne(seen, shape.Outer, ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kFloorA, floorNeg, floorPos, cfg);
            StretchOne(seen, shape.Inner, ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kFloorA, floorNeg, floorPos, cfg);
            if (shape.Bottoms != null)
            {
                for (int i = 0; i < shape.Bottoms.Count; i++)
                    StretchOne(seen, shape.Bottoms[i], ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kFloorA, floorNeg, floorPos, cfg);
            }
            if (shape.Steps != null)
            {
                for (int i = 0; i < shape.Steps.Count; i++)
                    StretchOne(seen, shape.Steps[i], ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kFloorA, floorNeg, floorPos, cfg);
            }
            if (shape.SlopeRays != null)
            {
                for (int i = 0; i < shape.SlopeRays.Count; i++)
                {
                    var ray = shape.SlopeRays[i];
                    if (ray == null || ray.Length == 0) continue;
                    StretchHeld(cfg, ray, ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kFloorA, floorNeg, floorPos, 0, 1);
                    StretchHeld(cfg, ray, ox, oy, shape.Ax, shape.Ay, shape.Px, shape.Py, kBermA, bermNeg, bermPos, 1, ray.Length);
                }
            }
            shape.AlongHalf *= kFloorA;
            shape.AcrossHalf *= kFloorC;
            shape.InnerHalf *= kFloorA;
            shape.BermAlong *= kBermA;
            shape.BermAcross *= kBermC;
            WellPitGeom.RefreshTicks(shape, cfg);
        }

        static void StretchOne(HashSet<object> seen, IList<WellPt> ring, double ox, double oy,
            double ax, double ay, double px, double py, double kAlong, double kNeg, double kPos, WellPitCfg cfg)
        {
            if (ring == null || ring.Count == 0) return;
            if (seen != null && !seen.Add(ring)) return;
            StretchHeld(cfg, ring, ox, oy, ax, ay, px, py, kAlong, kNeg, kPos, 0, ring.Count);
        }

        /// <summary>Сдвиг «Д размеры», кроме точек на линии ограничения.</summary>
        static void StretchHeld(WellPitCfg cfg, IList<WellPt> ring, double ox, double oy,
            double ax, double ay, double px, double py, double kAlong, double kNeg, double kPos, int from, int to)
        {
            if (ring == null || ring.Count == 0) return;
            if (from < 0) from = 0;
            if (to > ring.Count) to = ring.Count;
            bool[] hold = null;
            double[] sx = null, sy = null;
            if (cfg != null && ((cfg.Fences != null && cfg.Fences.Count > 0)
                || (cfg.Fence != null && cfg.Fence.Count >= 2)))
            {
                hold = new bool[ring.Count];
                sx = new double[ring.Count];
                sy = new double[ring.Count];
                for (int i = from; i < to; i++)
                {
                    var p = ring[i];
                    if (!WellPitGeom.PointOnAnyFence(cfg, p.X, p.Y, 0.001))
                        continue;
                    hold[i] = true;
                    sx[i] = p.X;
                    sy[i] = p.Y;
                }
            }
            Stretch(ring, ox, oy, ax, ay, px, py, kAlong, kNeg, kPos, from, to);
            if (hold == null) return;
            for (int i = from; i < to; i++)
            {
                if (!hold[i]) continue;
                var p = ring[i];
                p.X = sx[i];
                p.Y = sy[i];
                ring[i] = p;
            }
        }

        /// <summary>Растяжение в осях котлована. along — по оси, across — поперёк, одинаково в обе стороны.</summary>
        public static void Stretch(IList<WellPt> ring, double ox, double oy,
            double ax, double ay, double px, double py, double kAlong, double kAcross)
        {
            Stretch(ring, ox, oy, ax, ay, px, py, kAlong, kAcross, kAcross, 0, ring != null ? ring.Count : 0);
        }

        /// <summary>Поперёк оси минус и плюс тянутся разными коэффициентами. Z сохраняется.</summary>
        public static void Stretch(IList<WellPt> ring, double ox, double oy,
            double ax, double ay, double px, double py, double kAlong, double kNeg, double kPos)
        {
            Stretch(ring, ox, oy, ax, ay, px, py, kAlong, kNeg, kPos, 0, ring != null ? ring.Count : 0);
        }

        static void Stretch(IList<WellPt> ring, double ox, double oy,
            double ax, double ay, double px, double py, double kAlong, double kNeg, double kPos, int from, int to)
        {
            if (ring == null || ring.Count == 0) return;
            if (from < 0) from = 0;
            if (to > ring.Count) to = ring.Count;
            if (to <= from) return;
            if (Math.Abs(kAlong - 1.0) < 1e-12 && Math.Abs(kNeg - 1.0) < 1e-12 && Math.Abs(kPos - 1.0) < 1e-12)
                return;
            double al = Math.Sqrt(ax * ax + ay * ay);
            if (al < 1e-12) { ax = 1.0; ay = 0.0; al = 1.0; }
            ax /= al;
            ay /= al;
            double pl = Math.Sqrt(px * px + py * py);
            if (pl < 1e-12) { px = -ay; py = ax; pl = 1.0; }
            px /= pl;
            py /= pl;
            for (int i = from; i < to; i++)
            {
                var p = ring[i];
                double dx = p.X - ox;
                double dy = p.Y - oy;
                double a = dx * ax + dy * ay;
                double c = dx * px + dy * py;
                double kC = c >= 0.0 ? kPos : kNeg;
                p.X = ox + ax * (a * kAlong) + px * (c * kC);
                p.Y = oy + ay * (a * kAlong) + py * (c * kC);
                ring[i] = p;
            }
        }

        /// <summary>
        /// Те же четыре длины, что пишутся на размерах плана.
        /// Зерно и слоты совпадают с Dimlfac размера.
        /// </summary>
        public static PitPlanFacts FactsOf(IList<WellPt> berm, IList<WellPt> floor,
            double ax, double ay, double px, double py, double amp, int seed)
        {
            var facts = new PitPlanFacts();
            if (amp < 0.0) amp = 0.0;
            var dims = Sides(berm, floor, ax, ay, px, py, 0.4);
            for (int i = 0; i < dims.Count; i++)
            {
                var d = dims[i];
                if (d == null) continue;
                double fact = FactLength(d.Length, amp, seed, SlotOf(d.Side));
                if (d.Side == "top")
                {
                    facts.Top = d.Length;
                    facts.FactTop = fact;
                }
                else if (d.Side == "left")
                {
                    facts.Left = d.Length;
                    facts.FactLeft = fact;
                }
                else if (d.Side == "bottom")
                {
                    facts.Bottom = d.Length;
                    facts.FactBottom = fact;
                }
                else if (d.Side == "right")
                {
                    facts.Right = d.Length;
                    facts.FactRight = fact;
                }
            }
            return facts;
        }

        public static string SectionTitle(int wellNo, bool cut)
        {
            int n = wellNo < 1 ? 1 : wellNo;
            string kind = cut ? "Разрез" : "Сечение";
            string s = n.ToString(CultureInfo.InvariantCulture);
            return kind + " " + s + "-" + s;
        }

        /// <summary>Концы линии в блоке !Разрез, мм. Полная ширина по умолчанию 28.</summary>
        public const double SectionTipMm = 14.0;

        /// <summary>Длина штриха стрелки в блоке, мм. На листе остаётся этой.</summary>
        public const double SectionArrowMm = 10.0;

        /// <summary>Масштаб вставки: 1 мм блока = N/1000 м модели. 1:200 → 0.2.</summary>
        public static double SectionPaperScale(double planN)
        {
            if (planN < 1.0) planN = 200.0;
            return planN / 1000.0;
        }

        /// <summary>
        /// Ширина разреза — абсолютная длина по бровке и сидит по центру вставки.
        /// Масштаб блока меняет стрелки и текст, на ширину и на центр не влияет.
        /// Знак длиннее хорды: SectionWidthFactor, лишнее поровну с обеих сторон.
        /// </summary>
        public static double SectionInsertShift(double cutLen, double paperScale)
        {
            return 0.0;
        }

        /// <summary>Концы знака: та же ось, длина хорды × SectionWidthFactor, центр на середине.</summary>
        public static void SectionMarkEnds(double x1, double y1, double x2, double y2,
            out double ax, out double ay, out double bx, out double by)
        {
            double mx = (x1 + x2) * 0.5;
            double my = (y1 + y2) * 0.5;
            double dx = x2 - x1;
            double dy = y2 - y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            double factor = SectionWidthFactor < 1.0 ? 1.0 : SectionWidthFactor;
            if (len < 1e-9)
            {
                ax = x1;
                ay = y1;
                bx = x2;
                by = y2;
                return;
            }
            double h = len * factor * 0.5;
            double ux = dx / len;
            double uy = dy / len;
            ax = mx - ux * h;
            ay = my - uy * h;
            bx = mx + ux * h;
            by = my + uy * h;
        }

        /// <summary>Второе сечение двойного котлована: первое, повёрнутое на +90°.</summary>
        public static void Rotate90(double x, double y, out double rx, out double ry)
        {
            rx = -y;
            ry = x;
        }

        /// <summary>Знак разреза на плане: точка, угол в радианах, номер.</summary>
        public struct SeenCut
        {
            public double X;
            public double Y;
            public double Ang;
            public string Number;
        }

        /// <summary>Дальше этого колодец и чужой разрез не пара.</summary>
        public const double CutMatchM = 15.0;

        /// <summary>
        /// Каждому колодцу ближайший знак разреза. Один знак — одному колодцу.
        /// dx, dy — направление разреза. number остаётся null, если знака нет.
        /// </summary>
        public static int AssignCuts(IList<double> xs, IList<double> ys, IList<SeenCut> cuts,
            double[] dx, double[] dy, string[] number)
        {
            int n = xs != null ? xs.Count : 0;
            if (ys != null && ys.Count < n) n = ys.Count;
            if (dx != null && dx.Length < n) n = dx.Length;
            if (dy != null && dy.Length < n) n = dy.Length;
            if (number != null && number.Length < n) n = number.Length;
            if (dx != null)
                for (int i = 0; i < dx.Length; i++) dx[i] = 0.0;
            if (dy != null)
                for (int i = 0; i < dy.Length; i++) dy[i] = 0.0;
            if (number != null)
                for (int i = 0; i < number.Length; i++) number[i] = null;
            if (n == 0 || cuts == null || cuts.Count == 0 || xs == null || ys == null) return 0;
            var dist = new List<double>();
            var wi = new List<int>();
            var ci = new List<int>();
            for (int w = 0; w < n; w++)
            {
                for (int c = 0; c < cuts.Count; c++)
                {
                    double ddx = cuts[c].X - xs[w];
                    double ddy = cuts[c].Y - ys[w];
                    double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                    if (d > CutMatchM) continue;
                    dist.Add(d);
                    wi.Add(w);
                    ci.Add(c);
                }
            }
            var order = new int[dist.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => dist[a].CompareTo(dist[b]));
            var usedW = new bool[n];
            var usedC = new bool[cuts.Count];
            int hit = 0;
            for (int k = 0; k < order.Length; k++)
            {
                int p = order[k];
                int w = wi[p];
                int c = ci[p];
                if (usedW[w] || usedC[c]) continue;
                double ux = Math.Cos(cuts[c].Ang);
                double uy = Math.Sin(cuts[c].Ang);
                if (ux * ux + uy * uy < 1e-8) continue;
                usedW[w] = true;
                usedC[c] = true;
                dx[w] = ux;
                dy[w] = uy;
                number[w] = cuts[c].Number ?? "";
                hit++;
            }
            return hit;
        }

        /// <summary>
        /// Оси почти совпадают, включая встречное направление.
        /// Тогда на двойном котловане остаётся одно сечение.
        /// </summary>
        public static bool SectionParallel(double ax, double ay, double bx, double by)
        {
            double al = Math.Sqrt(ax * ax + ay * ay);
            double bl = Math.Sqrt(bx * bx + by * by);
            if (al < 1e-9 || bl < 1e-9) return true;
            double d = Math.Abs((ax * bx + ay * by) / (al * bl));
            if (d > 1.0) d = 1.0;
            return d >= Math.Cos(20.0 * Math.PI / 180.0);
        }

        /// <summary>
        /// Общая траншея двух колодцев: одна и та же труба, в том числе встречная.
        /// Сечение тогда поперёк этой оси у каждого, а не вдоль траншеи.
        /// </summary>
        public static bool SharedTrench(IList<double> ax, IList<double> ay, IList<double> bx, IList<double> by,
            out double tx, out double ty)
        {
            tx = 1.0;
            ty = 0.0;
            if (ax == null || ay == null || bx == null || by == null) return false;
            int n = ax.Count < ay.Count ? ax.Count : ay.Count;
            int m = bx.Count < by.Count ? bx.Count : by.Count;
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < m; j++)
                {
                    if (!SectionParallel(ax[i], ay[i], bx[j], by[j])) continue;
                    double len = Math.Sqrt(ax[i] * ax[i] + ay[i] * ay[i]);
                    if (len < 1e-9) continue;
                    tx = ax[i] / len;
                    ty = ay[i] / len;
                    return true;
                }
            }
            return false;
        }

        public static double SectionArrowModel(double paperScale)
        {
            if (paperScale < 1e-9) paperScale = 0.2;
            return SectionArrowMm * paperScale;
        }

        public static List<WellPt> Square(double x, double y, double side)
        {
            double h = side * 0.5;
            if (h < 0.05) h = SitSquare * 0.5;
            return new List<WellPt>
            {
                new WellPt(x - h, y - h, 0.0),
                new WellPt(x + h, y - h, 0.0),
                new WellPt(x + h, y + h, 0.0),
                new WellPt(x - h, y + h, 0.0)
            };
        }

        public static string FormatRing(IList<WellPt> ring)
        {
            if (ring == null || ring.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < ring.Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(ring[i].X.ToString("0.###", CultureInfo.InvariantCulture));
                sb.Append(',');
                sb.Append(ring[i].Y.ToString("0.###", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static List<WellPt> ParseRing(string text)
        {
            var ring = new List<WellPt>();
            if (string.IsNullOrWhiteSpace(text)) return ring;
            var parts = text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                var xy = parts[i].Split(',');
                if (xy.Length < 2) continue;
                double x, y;
                if (!double.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x))
                    continue;
                if (!double.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                    continue;
                ring.Add(new WellPt(x, y, 0.0));
            }
            return ring;
        }

        public static bool RingOk(IList<WellPt> ring)
        {
            if (ring == null || ring.Count < 3) return false;
            double minX = 1e99, minY = 1e99, maxX = -1e99, maxY = -1e99;
            for (int i = 0; i < ring.Count; i++)
            {
                if (ring[i].X < minX) minX = ring[i].X;
                if (ring[i].Y < minY) minY = ring[i].Y;
                if (ring[i].X > maxX) maxX = ring[i].X;
                if (ring[i].Y > maxY) maxY = ring[i].Y;
            }
            return maxX - minX >= 1.0 && maxY - minY >= 1.0;
        }

        /// <summary>
        /// Отрезок сечения через колодец поперёк котлована.
        /// Берётся ближайшее пересечение с бровкой с каждой стороны.
        /// </summary>
        public static void CutSpan(double x, double y, double px, double py, double half,
            IList<WellPt> ring, out double x1, out double y1, out double x2, out double y2)
        {
            double dx = px, dy = py;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9)
            {
                dx = 0.0;
                dy = 1.0;
                len = 1.0;
            }
            dx /= len;
            dy /= len;
            if (half < 0.2) half = 1.5;
            double tNeg, tPos;
            if (!NearestHits(x, y, dx, dy, ring, out tNeg, out tPos))
            {
                tNeg = -half;
                tPos = half;
            }
            x1 = x + dx * tNeg;
            y1 = y + dy * tNeg;
            x2 = x + dx * tPos;
            y2 = y + dy * tPos;
        }

        /// <summary>
        /// Сверху и слева — бровка, снизу и справа — подошва.
        /// Ось along ложится горизонтально на лист, across — вверх.
        /// </summary>
        public static List<PitSideDim> Sides(IList<WellPt> berm, IList<WellPt> floor,
            double ax, double ay, double px, double py, double gap)
        {
            var list = new List<PitSideDim>();
            if (berm == null || berm.Count < 3) return list;
            if (gap < 0.05) gap = 0.05;
            Norm(ref ax, ref ay, 1.0, 0.0);
            if (px * px + py * py < 1e-12)
            {
                px = -ay;
                py = ax;
            }
            else Norm(ref px, ref py, -ay, ax);
            double ox = 0.0, oy = 0.0;
            for (int i = 0; i < berm.Count; i++)
            {
                ox += berm[i].X;
                oy += berm[i].Y;
            }
            ox /= berm.Count;
            oy /= berm.Count;
            double minAb, maxAb, minCb, maxCb;
            if (!Span(berm, ox, oy, ax, ay, px, py, out minAb, out maxAb, out minCb, out maxCb))
                return list;
            Add(list, "top", true, ox, oy, ax, ay, px, py,
                minAb, maxCb, maxAb, maxCb, 0.5 * (minAb + maxAb), maxCb + gap, Math.Atan2(ay, ax));
            Add(list, "left", true, ox, oy, ax, ay, px, py,
                minAb, minCb, minAb, maxCb, minAb - gap, 0.5 * (minCb + maxCb), Math.Atan2(py, px));
            if (floor == null || floor.Count < 3) return list;
            double minAf, maxAf, minCf, maxCf;
            if (!Span(floor, ox, oy, ax, ay, px, py, out minAf, out maxAf, out minCf, out maxCf))
                return list;
            Add(list, "bottom", false, ox, oy, ax, ay, px, py,
                minAf, minCf, maxAf, minCf, 0.5 * (minAf + maxAf), minCb - gap, Math.Atan2(ay, ax));
            Add(list, "right", false, ox, oy, ax, ay, px, py,
                maxAf, minCf, maxAf, maxCf, maxAb + gap, 0.5 * (minCf + maxCf), Math.Atan2(py, px));
            return list;
        }

        static void Add(List<PitSideDim> list, string side, bool bermSide,
            double ox, double oy, double ax, double ay, double px, double py,
            double a1, double c1, double a2, double c2, double ad, double cd, double rot)
        {
            double x1 = ox + ax * a1 + px * c1;
            double y1 = oy + ay * a1 + py * c1;
            double x2 = ox + ax * a2 + px * c2;
            double y2 = oy + ay * a2 + py * c2;
            double len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            if (len < 0.05) return;
            list.Add(new PitSideDim
            {
                Side = side,
                Berm = bermSide,
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                DimX = ox + ax * ad + px * cd,
                DimY = oy + ay * ad + py * cd,
                Rotation = rot,
                Length = len
            });
        }

        static bool Span(IList<WellPt> pts, double ox, double oy,
            double ax, double ay, double px, double py,
            out double minA, out double maxA, out double minC, out double maxC)
        {
            minA = 1e99;
            maxA = -1e99;
            minC = 1e99;
            maxC = -1e99;
            int n = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                double dx = pts[i].X - ox;
                double dy = pts[i].Y - oy;
                double a = dx * ax + dy * ay;
                double c = dx * px + dy * py;
                if (a < minA) minA = a;
                if (a > maxA) maxA = a;
                if (c < minC) minC = c;
                if (c > maxC) maxC = c;
                n++;
            }
            return n >= 2 && maxA - minA >= 0.05 && maxC - minC >= 0.05;
        }

        static void Norm(ref double x, ref double y, double dx, double dy)
        {
            double l = Math.Sqrt(x * x + y * y);
            if (l < 1e-12)
            {
                x = dx;
                y = dy;
                l = Math.Sqrt(x * x + y * y);
            }
            if (l < 1e-12) l = 1.0;
            x /= l;
            y /= l;
        }

        static bool NearestHits(double x, double y, double dx, double dy, IList<WellPt> ring,
            out double tNeg, out double tPos)
        {
            tNeg = 0.0;
            tPos = 0.0;
            if (ring == null || ring.Count < 3) return false;
            bool hasN = false, hasP = false;
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % n];
                double ex = b.X - a.X;
                double ey = b.Y - a.Y;
                double den = dx * ey - dy * ex;
                if (Math.Abs(den) < 1e-10) continue;
                double rx = a.X - x;
                double ry = a.Y - y;
                double t = (rx * ey - ry * ex) / den;
                double u = (rx * dy - ry * dx) / den;
                if (u < -1e-6 || u > 1.0 + 1e-6) continue;
                if (t < -1e-4)
                {
                    if (!hasN || t > tNeg) tNeg = t;
                    hasN = true;
                }
                else if (t > 1e-4)
                {
                    if (!hasP || t < tPos) tPos = t;
                    hasP = true;
                }
            }
            return hasN && hasP;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Nvk.Core
{
    /// <summary>
    /// Площади альбома колодца. Штриховка листа — тот контур, чья площадь
    /// стоит в формуле этого листа.
    /// Песок — прямоугольник подушки. Объём = его площадь × толщина.
    /// Разработка — призма котлована (Sбровки + Sподошвы) / 2 × H.
    /// Траншея труб из призмы вычитается: её объём уже на листах трубы.
    /// Засыпка — призма котлована минус песок. Подушка закрывает круг колодца,
    /// второй раз его не вычитаем.
    /// </summary>
    public static class WellAlbum
    {
        public const string LayPesok = "Кол. песок";
        public const string LayRazrab = "Кол. разработка";
        public const string LayPolozh = "Кол. положение";
        public const string LayZasyp = "Кол. засыпка";

        public static readonly string[] LayoutNames =
        {
            LayPesok, LayRazrab, LayPolozh, LayZasyp
        };

        static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        public static string TitleOf(int sheet, string names, string net)
        {
            string head;
            switch (sheet)
            {
                case 0: head = "Устройство песчаного основания под монтаж колодцев"; break;
                case 1: head = "Разработка котлована под монтаж колодцев"; break;
                case 2: head = "Планово-высотное положение колодцев"; break;
                default: head = "Обратная засыпка котлована колодцев"; break;
            }
            if (!string.IsNullOrWhiteSpace(names)) head += " " + names.Trim();
            if (!string.IsNullOrWhiteSpace(net)) head += " (Сеть " + net.Trim() + ")";
            return head;
        }

        public static string JoinNames(IList<string> names)
        {
            if (names == null || names.Count == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < names.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(names[i])) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(names[i].Trim());
            }
            return sb.ToString();
        }

        /// <summary>
        /// Площадь подушки после Д по ширине. Квадрат масштабируется
        /// квадратом отношения ширин, чтобы S на листе совпала со схемой.
        /// </summary>
        public static double SandAreaFact(double designArea, double designWidth, double factWidth)
        {
            if (designArea < 0.0) designArea = 0.0;
            if (designWidth < 1e-6 || factWidth < 0.0) return designArea;
            double k = factWidth / designWidth;
            return designArea * k * k;
        }

        public static string Num(double v)
        {
            return Math.Round(v, 2).ToString("0.00", Ru);
        }

        public static string SandFormula(IList<double> areas, double thick)
        {
            double h = Math.Round(thick, 2);
            if (h < 0.0) h = 0.0;
            var parts = new StringBuilder();
            double sum = 0.0;
            int n = areas == null ? 0 : areas.Count;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Round(areas[i], 2);
                if (a < 0.0) a = 0.0;
                double v = Math.Round(SandVolume(a, h), 2);
                sum += v;
                if (parts.Length > 0) parts.Append("+");
                parts.Append(Num(a)).Append("×").Append(Num(h));
            }
            sum = Math.Round(sum, 2);
            return "Объем песчаного основания: S×h=" + parts + "=" + Num(sum) + " м3";
        }

        public static string ExcavationFormula(
            IList<double> sBerm, IList<double> sFloor,
            IList<double> hLeft, IList<double> hRight, IList<double> trenchArea)
        {
            var parts = new StringBuilder();
            double sum = 0.0;
            int n = sBerm == null ? 0 : sBerm.Count;
            for (int i = 0; i < n; i++)
            {
                double sb = i < sBerm.Count ? sBerm[i] : 0.0;
                double sf = sFloor != null && i < sFloor.Count ? sFloor[i] : 0.0;
                double hl = hLeft != null && i < hLeft.Count ? hLeft[i] : 0.0;
                double hr = hRight != null && i < hRight.Count ? hRight[i] : 0.0;
                double tr = trenchArea != null && i < trenchArea.Count ? trenchArea[i] : 0.0;
                double v = Math.Round(ExcavationVolume(sb, sf, hl, hr, tr), 2);
                sum += v;
                if (parts.Length > 0) parts.Append("+");
                parts.Append(Num(v));
            }
            sum = Math.Round(sum, 2);
            return "Объем разработки котлована: (Sбр+Sпод)/2×Hср−Sтр×Hср="
                + parts + "=" + Num(sum) + " м3";
        }

        public static string BackfillFormula(double excavation, double sand)
        {
            double e = Math.Round(excavation, 2);
            double s = Math.Round(sand, 2);
            double v = Math.Round(BackfillVolume(e, s), 2);
            return "Объем обратной засыпки: Vразработки−Vоснования="
                + Num(e) + "−" + Num(s) + "=" + Num(v) + " м3";
        }

        public static double RoundedExcavation(
            double sBerm, double sFloor, double hLeft, double hRight, double trenchArea)
        {
            return Math.Round(ExcavationVolume(sBerm, sFloor, hLeft, hRight, trenchArea), 2);
        }

        public static double RoundedSand(double area, double thick)
        {
            return Math.Round(SandVolume(Math.Round(area, 2), Math.Round(thick, 2)), 2);
        }

        public const string TrenchNote = "*Объем котлована дан за вычетом объемов траншей";

        public static string Legend(int sheet)
        {
            switch (sheet)
            {
                case 0: return "— песок";
                case 1: return "— Объем учтенный в траншее трубы";
                case 2: return "";
                default:
                    return "— Грунт обратной засыпки\\P— Объем учтенный в траншее трубы";
            }
        }

        public static string Tolerance(int sheet)
        {
            switch (sheet)
            {
                case 0:
                    return "Допустимые отклонения по СП 45.13330.2017, приложение М, табл. М.1, п. 15: ширина насыпи ±15 см, отметки ±5 см.";
                case 1:
                    return "Допустимые отклонения по СП 45.13330.2017, табл. 6.3, п. 5: отметки дна −/+5 см.";
                case 2:
                    return "Допустимые отклонения по СП 70.13330.2012, табл. 6.4, п. 3: смещение оси 0,01 м, наклон 1%, глубина ±30 см.";
                default:
                    return "Допустимые отклонения по СП 45.13330.2017, табл. 6.3, п. 5: отметки ±5 см.";
            }
        }

        public static string Boiler()
        {
            return "Система координат МСК-74. Высота Балтийская 1977.\\P"
                + "Прибор Leica FlexLine TS07.\\P"
                + "ГОСТ Р 51872-2024, СП 126.13330.2017.\\P"
                + "199,69 — проектная отметка, Д199,69 — фактическая.\\P"
                + "Номер колодца. Номер точки отбора.";
        }

        public static string PlasticLine(int count, double diamM)
        {
            if (count < 1) return "";
            double mm = diamM > 20.0 ? diamM : diamM * 1000.0;
            int d = (int)Math.Round(mm);
            if (d < 1) d = 1000;
            return "Количество канализационных пластиковых колодцев ∅"
                + d.ToString(CultureInfo.InvariantCulture) + " — " + count.ToString() + " шт.";
        }

        /// <summary>
        /// Слои плана альбома. Траншейная заливка NVK-MH-РАЗРАБОТКА и
        /// NVK-MH-HATCH-TR на этих четырёх листах выключены: площадь
        /// разработки — котлован, не траншея трубы.
        /// </summary>
        public static bool PlanLayerOn(int sheet, string layer)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            if (Eq(layer, "NVK-MH-HATCH-TR") || Eq(layer, "NVK-MH-РАЗРАБОТКА")
                || Eq(layer, "NVK-MH-HATCH-BF"))
                return false;
            switch (sheet)
            {
                case 0:
                    return Eq(layer, "NVK-MH-SAND") || Eq(layer, "NVK-MH-PIT")
                        || Eq(layer, "NVK-MH-TXT") || Eq(layer, "NVK-MH-BERM")
                        || Eq(layer, "NVK-MH-КОЛ-ПЕСОК");
                case 1:
                    return Eq(layer, "NVK-MH-BERM") || Eq(layer, "NVK-MH-PIT")
                        || Eq(layer, "NVK-MH-SLOPE") || Eq(layer, "NVK-MH-TXT")
                        || Eq(layer, "NVK-MH-PIPE-C") || Eq(layer, "NVK-MH-PIPE-R")
                        || Eq(layer, "NVK-MH-КОЛ-S");
                case 2:
                    return Eq(layer, "NVK-MH-PIT") || Eq(layer, "NVK-MH-TXT")
                        || Eq(layer, "NVK-MH-HATCH-WELL") || Eq(layer, "NVK-MH-PIPE-C")
                        || Eq(layer, "NVK-MH-КОЛ-Z");
                default:
                    return Eq(layer, "NVK-MH-BERM") || Eq(layer, "NVK-MH-TXT")
                        || Eq(layer, "NVK-MH-PIPE-R") || Eq(layer, "NVK-MH-КОЛ-ЗАС");
            }
        }

        static bool Eq(string layer, string name)
        {
            return string.Equals(layer, name, StringComparison.OrdinalIgnoreCase);
        }

        public static double SandVolume(double sandArea, double thickness)
        {
            if (sandArea < 0.0 || thickness < 0.0) return 0.0;
            return sandArea * thickness;
        }

        public static double PitPrism(double sBerm, double sFloor, double hLeft, double hRight)
        {
            if (sBerm < 0.0) sBerm = 0.0;
            if (sFloor < 0.0) sFloor = 0.0;
            double h = (hLeft + hRight) * 0.5;
            if (h < 0.0) h = 0.0;
            return (sBerm + sFloor) * 0.5 * h;
        }

        /// <summary>Площадь subjects, которая лежит внутри outer. Шаг сетки в метрах.</summary>
        public static double AreaInside(IList<WellPt> outer, IList<List<WellPt>> subjects, double step)
        {
            if (outer == null || outer.Count < 3 || subjects == null || subjects.Count == 0) return 0.0;
            if (step < 0.05) step = 0.05;
            double minX = 1e99, minY = 1e99, maxX = -1e99, maxY = -1e99;
            for (int i = 0; i < outer.Count; i++)
            {
                if (outer[i].X < minX) minX = outer[i].X;
                if (outer[i].Y < minY) minY = outer[i].Y;
                if (outer[i].X > maxX) maxX = outer[i].X;
                if (outer[i].Y > maxY) maxY = outer[i].Y;
            }
            double cell = step * step;
            double area = 0.0;
            for (double x = minX + step * 0.5; x < maxX; x += step)
            {
                for (double y = minY + step * 0.5; y < maxY; y += step)
                {
                    if (!WellPitGeom.PointInPoly(outer, x, y)) continue;
                    if (!InAny(subjects, x, y)) continue;
                    area += cell;
                }
            }
            return area;
        }

        public static double ExcavationVolume(double sBerm, double sFloor, double hLeft, double hRight,
            double trenchAreaInside)
        {
            double pit = PitPrism(sBerm, sFloor, hLeft, hRight);
            double h = (hLeft + hRight) * 0.5;
            if (h < 0.0) h = 0.0;
            if (trenchAreaInside < 0.0) trenchAreaInside = 0.0;
            double cut = trenchAreaInside * h;
            if (cut > pit) cut = pit;
            return pit - cut;
        }

        public static double BackfillVolume(double excavation, double sand)
        {
            if (excavation < 0.0) excavation = 0.0;
            if (sand < 0.0) sand = 0.0;
            double v = excavation - sand;
            return v > 0.0 ? v : 0.0;
        }

        /// <summary>Действительное = проект + равномерный сдвиг в ±amp. Зерно от ручки.</summary>
        public static double Fact(double design, double amp, int seed, int slot)
        {
            if (amp <= 1e-12) return design;
            var r = new Random(seed * 397 + slot * 17 + 1);
            double u = r.NextDouble() * 2.0 - 1.0;
            return design + u * amp;
        }

        public static int SeedOf(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return 1;
            int h = 17;
            for (int i = 0; i < handle.Length; i++)
                h = h * 31 + handle[i];
            if (h == 0) h = 1;
            return h < 0 ? -h : h;
        }

        /// <summary>
        /// Точка отбора внутри keep и снаружи каждого avoid.
        /// Разработка: keep — подошва, avoid — траншея.
        /// Песок: keep — прямоугольник песка, avoid пустой.
        /// </summary>
        public static bool SamplePoint(IList<WellPt> keep, IList<List<WellPt>> avoid,
            int seed, out double x, out double y)
        {
            x = 0.0;
            y = 0.0;
            if (keep == null || keep.Count < 3) return false;
            double minX = 1e99, minY = 1e99, maxX = -1e99, maxY = -1e99;
            for (int i = 0; i < keep.Count; i++)
            {
                if (keep[i].X < minX) minX = keep[i].X;
                if (keep[i].Y < minY) minY = keep[i].Y;
                if (keep[i].X > maxX) maxX = keep[i].X;
                if (keep[i].Y > maxY) maxY = keep[i].Y;
            }
            if (maxX - minX < 1e-6 || maxY - minY < 1e-6) return false;
            var r = new Random(seed == 0 ? 1 : seed);
            for (int n = 0; n < 80; n++)
            {
                double px = minX + r.NextDouble() * (maxX - minX);
                double py = minY + r.NextDouble() * (maxY - minY);
                if (!WellPitGeom.PointInPoly(keep, px, py)) continue;
                if (avoid != null && InAny(avoid, px, py)) continue;
                x = px;
                y = py;
                return true;
            }
            return false;
        }

        static bool InAny(IList<List<WellPt>> rings, double x, double y)
        {
            if (rings == null) return false;
            for (int i = 0; i < rings.Count; i++)
            {
                var p = rings[i];
                if (p != null && p.Count >= 3 && WellPitGeom.PointInPoly(p, x, y))
                    return true;
            }
            return false;
        }
    }
}

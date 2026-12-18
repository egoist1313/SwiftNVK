using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Nvk.Core
{
    /// <summary>Площади и средние высоты одного колодца для трёх листов.</summary>
    public sealed class WellSlice
    {
        public double SBerm;
        public double SBermGross;
        public double STrenchBerm;
        public double SFloor;
        public double SFloorGross;
        public double STrenchFloor;
        public double HExc;
        public double SandTop;
        public double SandBot;
        public double HSand;
        public double SCapGross;
        public double SWellFloor;
        public double SWellCap;
        public double HSoilSand;
        public double HSoilBerm;
        public double BfTop;
        public double BfBot;
        public double HBf;
    }

    /// <summary>
    /// Площади альбома колодца. Три горизонтали: бровка котлована,
    /// поверхность песка, подошва.
    /// Разработка — бровка и подошва минус траншея (колодец остаётся в выемке).
    /// Песок — прямоугольник подушки: объём V=a*b*H, стороны контура и толщина.
    /// Засыпка — бровка и поверхность песка минус траншея и минус часть
    /// колодца, которая шире траншеи.
    /// Засыпка: (S1+S2)/2*Hср. Разработка печатает (Sбр+Sпод)/2*Hср.
    /// Штриховка песка на плане — прямоугольник подушки, его контур не режется.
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

        /// <summary>Один колодец — «колодца», несколько — «колодцев».</summary>
        public static string WellWord(int count)
        {
            return count == 1 ? "колодца" : "колодцев";
        }

        public static bool HasWellMark(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.IndexOf("%%СЕТЬ%%", StringComparison.Ordinal) >= 0) return true;
            if (text.IndexOf("%%NET%%", StringComparison.Ordinal) >= 0) return true;
            if (text.IndexOf("%%КОЛОДЦЫ%%", StringComparison.Ordinal) >= 0) return true;
            if (text.IndexOf("%%ОКОНЧ%%", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>
        /// Метки в тексте блока: %%СЕТЬ%%, %%КОЛОДЦЫ%%, %%ОКОНЧ%%.
        /// Пустое значение метку не трогает.
        /// </summary>
        public static string ApplyWellMarks(string text, string net, string wells, int count)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string t = text;
            if (!string.IsNullOrEmpty(net))
            {
                t = t.Replace("%%СЕТЬ%%", net);
                t = t.Replace("%%NET%%", net);
            }
            if (!string.IsNullOrEmpty(wells))
                t = t.Replace("%%КОЛОДЦЫ%%", wells);
            if (count > 0)
                t = t.Replace("%%ОКОНЧ%%", WellWord(count));
            return t;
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

        /// <summary>
        /// Площади альбома из четырёх размеров плана.
        /// Бровка — верх и лево, подошва и песок — низ и право. Высоты не меняются.
        /// </summary>
        public static void ScaleToPlanDims(WellSlice s, double bermScale, double floorScale)
        {
            if (s == null) return;
            if (bermScale < 0.0) bermScale = 0.0;
            if (floorScale < 0.0) floorScale = 0.0;
            s.SBerm *= bermScale;
            s.SBermGross *= bermScale;
            s.BfTop *= bermScale;
            s.SFloor *= floorScale;
            s.SFloorGross *= floorScale;
            s.SandBot *= floorScale;
            s.SCapGross *= floorScale;
            s.SandTop *= floorScale;
            s.BfBot *= floorScale;
            s.SWellFloor = s.SFloorGross - s.SandBot;
            if (s.SWellFloor < 0.0) s.SWellFloor = 0.0;
            s.SWellCap = s.SCapGross - s.SandTop;
            if (s.SWellCap < 0.0) s.SWellCap = 0.0;
        }

        public static string Num(double v)
        {
            return Math.Round(v, 2).ToString("0.00", Ru);
        }

        /// <summary>
        /// Схема песка: ширина и высота — те числа, которые пишутся на рёбрах.
        /// Левая и правая половины в сумме дают ширину.
        /// </summary>
        public static SchemeBox SandBox(double factWidth, double factThick)
        {
            var b = new SchemeBox();
            b.Width = factWidth < 0.0 ? 0.0 : factWidth;
            b.Height = factThick < 0.0 ? 0.0 : factThick;
            b.Left = b.Width * 0.5;
            b.Right = b.Width - b.Left;
            return b;
        }

        /// <summary>
        /// Схема котлована. Низ и глубины — подписываемые факты.
        /// Верх шире низа на проектный вылет откоса, масштабированный шириной низа.
        /// </summary>
        public static PitBox PitBoxOf(double floorFact, double floorDesign, double bermDesign,
            double depthL, double depthR)
        {
            var p = new PitBox();
            p.Bot = floorFact < 0.0 ? 0.0 : floorFact;
            p.HeightL = depthL < 0.0 ? 0.0 : depthL;
            p.HeightR = depthR < 0.0 ? 0.0 : depthR;
            double extra = 0.0;
            if (floorDesign > 0.05 && bermDesign > floorDesign)
                extra = (bermDesign - floorDesign) * (p.Bot / floorDesign);
            p.Top = p.Bot + extra;
            return p;
        }

        /// <summary>Подписи схемы колодца одной выноской.</summary>
        public static string WellSchemeNote(double rim, double bot, double height, double left, double right)
        {
            return "Д" + Num(rim)
                + "\\PД" + Num(bot)
                + "\\PH=" + Num(height)
                + "\\PД" + Num(left)
                + "\\PД" + Num(right);
        }

        /// <summary>Схема колодца: половины и высота — длины нарисованных рёбер.</summary>
        public static WellBox WellBoxOf(double halfL, double halfR, double height)
        {
            var w = new WellBox();
            w.Left = halfL < 0.0 ? 0.0 : halfL;
            w.Right = halfR < 0.0 ? 0.0 : halfR;
            w.Height = height < 0.0 ? 0.0 : height;
            w.Width = w.Left + w.Right;
            return w;
        }

        /// <summary>
        /// Высота подсыпки на разрезе: проект и факт второй строкой размера.
        /// Факт = проект + Д. «\X» — вторая строка размера AutoCAD.
        /// </summary>
        public static string ThickDim(double design, double fact)
        {
            if (design < 0.0) design = 0.0;
            if (fact < 0.0) fact = 0.0;
            return Num(design) + "\\XД" + Num(fact);
        }

        /// <summary>Объём подушки: V = a * b * H.</summary>
        public static string SandFormula(IList<double> sideA, IList<double> sideB, IList<double> thick)
        {
            var parts = new StringBuilder();
            double sum = 0.0;
            int n = sideA == null ? 0 : sideA.Count;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Round(sideA[i], 2);
                double b = sideB != null && i < sideB.Count ? Math.Round(sideB[i], 2) : 0.0;
                double z = thick != null && i < thick.Count ? Math.Round(thick[i], 2) : 0.0;
                if (a < 0.0) a = 0.0;
                if (b < 0.0) b = 0.0;
                if (z < 0.0) z = 0.0;
                sum += Math.Round(a * b * z, 2);
                if (parts.Length > 0) parts.Append("+");
                parts.Append(Num(a)).Append("*").Append(Num(b)).Append("*").Append(Num(z));
            }
            sum = Math.Round(sum, 2);
            if (parts.Length == 0) parts.Append("0,00");
            return "Объем песчаного основания: V=a*b*H=" + parts + "=" + Num(sum) + " м3";
        }

        /// <summary>Две соседние стороны прямоугольника. a — первое ребро, b — следующее.</summary>
        public static bool RectSides(IList<WellPt> ring, out double a, out double b)
        {
            a = 0.0;
            b = 0.0;
            if (ring == null || ring.Count < 3) return false;
            int n = ring.Count;
            double dx = ring[n - 1].X - ring[0].X;
            double dy = ring[n - 1].Y - ring[0].Y;
            if (n > 3 && dx * dx + dy * dy < 1e-8) n--;
            if (n < 3) return false;
            a = Edge(ring[0], ring[1]);
            b = Edge(ring[1], ring[2]);
            return a > 1e-4 && b > 1e-4;
        }

        static double Edge(WellPt p, WellPt q)
        {
            double dx = q.X - p.X;
            double dy = q.Y - p.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static double BoxVolume(double a, double b, double h)
        {
            if (a < 0.0) a = 0.0;
            if (b < 0.0) b = 0.0;
            if (h < 0.0) h = 0.0;
            return Math.Round(Math.Round(a, 2) * Math.Round(b, 2) * Math.Round(h, 2), 2);
        }

        public static string ExcavationFormula(
            IList<double> sBerm, IList<double> sTrench, IList<double> sFloor, IList<double> h)
        {
            var parts = new StringBuilder();
            double sum = 0.0;
            int n = sBerm == null ? 0 : sBerm.Count;
            for (int i = 0; i < n; i++)
            {
                double sb = Math.Round(sBerm[i], 2);
                double sf = sFloor != null && i < sFloor.Count ? Math.Round(sFloor[i], 2) : 0.0;
                double z = h != null && i < h.Count ? Math.Round(h[i], 2) : 0.0;
                if (sb < 0.0) sb = 0.0;
                if (sf < 0.0) sf = 0.0;
                if (z < 0.0) z = 0.0;
                double v = Math.Round((sb + sf) * 0.5 * z, 2);
                sum += v;
                if (parts.Length > 0) parts.Append("+");
                parts.Append("(").Append(Num(sb)).Append("+").Append(Num(sf)).Append(")/2*").Append(Num(z));
            }
            sum = Math.Round(sum, 2);
            if (parts.Length == 0) parts.Append("0,00");
            return "Объем разработки котлована: (Sбр+Sпод)/2*Hср=" + parts + "=" + Num(sum) + " м3";
        }

        /// <summary>Sбровка и Sподошва — полные площади, без вычета траншеи.</summary>
        public static string LeaderRazr(double berm, double trench, double floor, double floorTrench, double h)
        {
            return ThreeLines(berm, floor, h);
        }

        /// <summary>Песок: две стороны подушки и толщина. Объём на листе — V=a*b*H.</summary>
        public static string LeaderSand(double a, double b, double h)
        {
            return SideLine("a", a) + "\\P" + SideLine("b", b) + "\\P" + SideLine("h", h);
        }

        static string SideLine(string name, double v)
        {
            if (v < 0.0) v = 0.0;
            return name + "=" + Num(v) + "м";
        }

        static string ThreeLines(double berm, double floor, double h)
        {
            return FullArea("Sбровка", berm)
                + "\\P" + FullArea("Sподошва", floor)
                + "\\P" + HeightLine("Hср", h);
        }

        /// <summary>Вид снимка листа: песок, разработка, положение, засыпка.</summary>
        public static ProfileKind SheetKind(int sheet)
        {
            switch (sheet)
            {
                case 0: return ProfileKind.Pesok;
                case 1: return ProfileKind.Razrabotka;
                case 2: return ProfileKind.Truba;
                default: return ProfileKind.Zasypka;
            }
        }

        public static bool IsWellLayout(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < LayoutNames.Length; i++)
            {
                if (string.Equals(name, LayoutNames[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Графа наименования штампа, как на альбоме колодцев:
        /// «Исполнительный чертеж сети … . работа колодцев».
        /// </summary>
        /// <summary>
        /// Шапка листа: «Исполнительный чертеж сети канализации К2.»
        /// Без названия работы — оно остаётся в графе штампа.
        /// </summary>
        public static string SheetHead(string net)
        {
            string type = SheetCodes.TypeName(net);
            string who = "";
            if (!string.IsNullOrWhiteSpace(type)) who = type.Trim();
            if (!string.IsNullOrWhiteSpace(net))
            {
                string n = net.Trim();
                if (who.Length > 0 && who.IndexOf(n, StringComparison.OrdinalIgnoreCase) < 0)
                    who += " " + n;
                else if (who.Length == 0)
                    who = n;
            }
            if (who.Length == 0) return "Исполнительный чертеж.";
            return "Исполнительный чертеж сети " + who + ".";
        }

        public static string StampLine(int sheet, string names, string net)
        {
            string work = TitleOf(sheet, names, "");
            return SheetHead(net) + " " + work;
        }

        /// <summary>Условные обозначения листа. Д — факт, без Д — проект.</summary>
        public static string SignLegend(int sheet)
        {
            switch (sheet)
            {
                case 0:
                    return "Условные обозначения\\P— песчаная подготовка";
                case 1:
                    return "Условные обозначения\\P— бровка котлована\\P— подошва котлована";
                case 2:
                    return "Условные обозначения\\P— колодец\\PД — фактический размер, без Д — проект";
                default:
                    return "Условные обозначения\\P— грунт обратной засыпки\\P— песчаная подготовка";
            }
        }

        /// <summary>
        /// Местный грунт: основание на поверхности песка и бровка котлована, одна Hср.
        /// </summary>
        public static string LeaderZas(double cap, double wellCap, double h,
            double berm, double trench)
        {
            return "Местный грунт:"
                + "\\P" + FullArea("Sосн", cap)
                + "\\P" + FullArea("Sбровка", berm)
                + "\\P" + HeightLine("Hср", h);
        }

        public static double RoundedBermMinusTrench(double berm, double trench, double floor, double h)
        {
            double sb = Math.Round(berm, 2);
            double sf = Math.Round(floor, 2);
            double z = Math.Round(h, 2);
            if (sb < 0.0) sb = 0.0;
            if (sf < 0.0) sf = 0.0;
            if (z < 0.0) z = 0.0;
            return Math.Round((sb + sf) * 0.5 * z, 2);
        }

        static string FullArea(string name, double gross)
        {
            double g = Math.Round(gross, 2);
            if (g < 0.0) g = 0.0;
            return name + "=" + Num(g) + "м2";
        }

        static string HeightLine(string name, double h)
        {
            return name + "=" + Num(h) + "м";
        }

        public static string BackfillFormula(IList<double> tops, IList<double> bots, IList<double> hs)
        {
            return PrismText("Объем обратной засыпки: (Sбр+Sпес)/2*Hср=", tops, bots, hs);
        }

        /// <summary>(S1+S2)/2*H по уже округлённым до 0,01 операндам.</summary>
        public static double RoundedPrism(double s1, double s2, double h)
        {
            double a = Math.Round(s1, 2);
            double b = Math.Round(s2, 2);
            double c = Math.Round(h, 2);
            if (a < 0.0) a = 0.0;
            if (b < 0.0) b = 0.0;
            if (c < 0.0) c = 0.0;
            return Math.Round((a + b) * 0.5 * c, 2);
        }

        static string PrismText(string head, IList<double> a, IList<double> b, IList<double> h)
        {
            var parts = new StringBuilder();
            double sum = 0.0;
            int n = a == null ? 0 : a.Count;
            for (int i = 0; i < n; i++)
            {
                double x = Math.Round(a[i], 2);
                double y = b != null && i < b.Count ? Math.Round(b[i], 2) : 0.0;
                double z = h != null && i < h.Count ? Math.Round(h[i], 2) : 0.0;
                if (x < 0.0) x = 0.0;
                if (y < 0.0) y = 0.0;
                if (z < 0.0) z = 0.0;
                double v = Math.Round((x + y) * 0.5 * z, 2);
                sum += v;
                if (parts.Length > 0) parts.Append("+");
                parts.Append("(").Append(Num(x)).Append("+").Append(Num(y))
                    .Append(")/2*").Append(Num(z));
            }
            sum = Math.Round(sum, 2);
            if (parts.Length == 0) parts.Append("0,00");
            return head + parts + "=" + Num(sum) + " м3";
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

        public const string CharTableTitle = "Таблица координат характерных точек";
        public const string SampTableTitle = "Таблица точек отбора проб";
        /// <summary>Бровка только листа засыпки. На остальных листах чёрная NVK-MH-BERM.</summary>
        public const string LayerBermBlue = "NVK-MH-BERM-С";
        public const string LayerDim = "NVK-MH-РАЗМ";
        public const string LayerSec = "NVK-MH-СЕЧ";
        /// <summary>Ось котлована на плане, CENTER2.</summary>
        public const string LayerAxis = "NVK-MH-ОСЬ";
        /// <summary>Круг колодца на плане разработки и песка, DASHED.</summary>
        public const string LayerWellDash = "NVK-MH-КРУГ";
        /// <summary>Круг колодца на плане колодца, сплошная, вес 0,30.</summary>
        public const string LayerWellSolid = "NVK-MH-КРУГ-К";
        /// <summary>Выноска точки отбора на плане песка.</summary>
        public const string LayerSampSand = "NVK-MH-ПРОБ-П";
        /// <summary>Выноска точки отбора на плане разработки.</summary>
        public const string LayerSampPit = "NVK-MH-ПРОБ-Р";
        /// <summary>Круг чужого колодца на конце трубы. В окно плана своего колодца не входит.</summary>
        public const string LayerHatchWell = "NVK-MH-HATCH-WELL";
        /// <summary>Котлован, бровка, откос. Дальше этого от колодца альбома — чужой кусок.</summary>
        public const double PlanGeomNearM = 25.0;
        /// <summary>Подпись и размер плана. Размер сечения отсекается раньше, по метке MHCS.</summary>
        public const double PlanNoteNearM = 15.0;
        /// <summary>Свой круг колодца сидит на центре. Круг на конце трубы дальше.</summary>
        public const double PlanDiskNearM = 2.5;
        /// <summary>Полка выноски отбора за контуром, м.</summary>
        public const double SampShelfOut = 0.5;
        /// <summary>Видовые таблиц характерных точек и отбора проб.</summary>
        public const int TableScale = 1000;

        public static string PlasticLine(int count, double diamM)
        {
            if (count < 1) return "";
            double mm = diamM > 20.0 ? diamM : diamM * 1000.0;
            int d = (int)Math.Round(mm);
            if (d < 1) d = 1000;
            return "Количество канализационных пластиковых колодцев ∅"
                + d.ToString(CultureInfo.InvariantCulture) + " — " + count.ToString() + " шт.";
        }

        public enum PlanExtentKind { Geom, Note, Disk }

        /// <summary>
        /// Что это для окна плана. Круг колодца считается отдельно:
        /// на том же слое лежат круги дальних концов труб.
        /// </summary>
        public static PlanExtentKind PlanExtentKindOf(string layer)
        {
            if (Eq(layer, LayerHatchWell)) return PlanExtentKind.Disk;
            if (Eq(layer, "NVK-MH-TXT") || Eq(layer, LayerDim) || Eq(layer, LayerSec)
                || Eq(layer, "NVK-MH-КОЛ-S") || Eq(layer, "NVK-MH-КОЛ-Z")
                || Eq(layer, "NVK-MH-В-РАЗР") || Eq(layer, "NVK-MH-В-ПЕСОК") || Eq(layer, "NVK-MH-В-ЗАС")
                || Eq(layer, LayerSampSand) || Eq(layer, LayerSampPit))
                return PlanExtentKind.Note;
            return PlanExtentKind.Geom;
        }

        /// <summary>
        /// Объект входит в окно плана, если он у одного из колодцев альбома.
        /// Пустой список колодцев ничего не отсекает: окно тогда собирает вызывающий.
        /// </summary>
        public static bool PlanExtentTakes(double x0, double y0, double x1, double y1,
            PlanExtentKind kind, double[] xs, double[] ys)
        {
            if (xs == null || ys == null || xs.Length == 0 || ys.Length == 0) return true;
            double limit = PlanGeomNearM;
            if (kind == PlanExtentKind.Note) limit = PlanNoteNearM;
            else if (kind == PlanExtentKind.Disk) limit = PlanDiskNearM;
            int n = xs.Length < ys.Length ? xs.Length : ys.Length;
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(xs[i]) || double.IsNaN(ys[i])) continue;
                if (DistPointBox(xs[i], ys[i], x0, y0, x1, y1) <= limit + 1e-9)
                    return true;
            }
            return false;
        }

        static double DistPointBox(double x, double y, double x0, double y0, double x1, double y1)
        {
            if (x1 < x0) { double t = x0; x0 = x1; x1 = t; }
            if (y1 < y0) { double t = y0; y0 = y1; y1 = t; }
            double dx = 0.0;
            if (x < x0) dx = x0 - x;
            else if (x > x1) dx = x - x1;
            double dy = 0.0;
            if (y < y0) dy = y0 - y;
            else if (y > y1) dy = y - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Слои плана альбома. Траншейная заливка NVK-MH-РАЗРАБОТКА и
        /// NVK-MH-HATCH-TR на этих четырёх листах выключены: площадь
        /// разработки — котлован, не траншея трубы.
        /// </summary>
        public static bool PlanLayerOn(int sheet, string layer)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            if (PlanView.IsFence(layer)) return false;
            if (Eq(layer, "NVK-MH-HATCH-TR") || Eq(layer, "NVK-MH-РАЗРАБОТКА")
                || Eq(layer, "NVK-MH-HATCH-BF"))
                return false;
            if (Eq(layer, LayerAxis)) return true;
            switch (sheet)
            {
                case 0:
                    return Eq(layer, "NVK-MH-SAND") || Eq(layer, "NVK-MH-PIT")
                        || Eq(layer, "NVK-MH-TXT") || Eq(layer, "NVK-MH-BERM")
                        || Eq(layer, "NVK-MH-SLOPE")
                        || Eq(layer, "NVK-MH-КОЛ-ПЕСОК") || Eq(layer, "NVK-MH-В-ПЕСОК")
                        || Eq(layer, LayerWellDash) || Eq(layer, LayerSampSand)
                        || Eq(layer, LayerDim) || Eq(layer, LayerSec);
                case 1:
                    return Eq(layer, "NVK-MH-BERM") || Eq(layer, "NVK-MH-PIT")
                        || Eq(layer, "NVK-MH-SLOPE") || Eq(layer, "NVK-MH-TXT")
                        || Eq(layer, "NVK-MH-PIPE-C") || Eq(layer, "NVK-MH-PIPE-R")
                        || Eq(layer, "NVK-MH-В-РАЗР")
                        || Eq(layer, LayerWellDash) || Eq(layer, LayerSampPit)
                        || Eq(layer, LayerDim) || Eq(layer, LayerSec);
                case 2:
                    return Eq(layer, "NVK-MH-PIT") || Eq(layer, "NVK-MH-TXT")
                        || Eq(layer, "NVK-MH-BERM") || Eq(layer, "NVK-MH-SLOPE")
                        || Eq(layer, "NVK-MH-HATCH-WELL") || Eq(layer, "NVK-MH-PIPE-C")
                        || Eq(layer, LayerWellSolid)
                        || Eq(layer, LayerDim) || Eq(layer, LayerSec);
                default:
                    return Eq(layer, LayerBermBlue) || Eq(layer, "NVK-MH-PIT")
                        || Eq(layer, "NVK-MH-TXT")
                        || Eq(layer, "NVK-MH-PIPE-R") || Eq(layer, "NVK-MH-ЗАСЫПКА")
                        || Eq(layer, LayerDim) || Eq(layer, LayerSec);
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

        /// <summary>Площадь outer минус куски cuts, которые в него попали. Без двойного счёта.</summary>
        public static double NetArea(IList<WellPt> outer, IList<List<WellPt>> cuts, double step)
        {
            if (outer == null || outer.Count < 3) return 0.0;
            double full = WellPitGeom.PolyArea(outer);
            if (cuts == null || cuts.Count == 0) return full;
            double cut = AreaInside(outer, cuts, step);
            double net = full - cut;
            return net > 0.0 ? net : 0.0;
        }

        /// <summary>
        /// Среднее sample по клеткам outer, которые не попали в avoid.
        /// NaN, если таких клеток нет.
        /// </summary>
        public static double MeanOutside(IList<WellPt> outer, IList<List<WellPt>> avoid,
            Func<double, double, double> sample, double step)
        {
            if (outer == null || outer.Count < 3 || sample == null) return double.NaN;
            if (step < 0.05) step = 0.05;
            double minX = 1e99, minY = 1e99, maxX = -1e99, maxY = -1e99;
            for (int i = 0; i < outer.Count; i++)
            {
                if (outer[i].X < minX) minX = outer[i].X;
                if (outer[i].Y < minY) minY = outer[i].Y;
                if (outer[i].X > maxX) maxX = outer[i].X;
                if (outer[i].Y > maxY) maxY = outer[i].Y;
            }
            double sum = 0.0;
            int n = 0;
            for (double x = minX + step * 0.5; x < maxX; x += step)
            {
                for (double y = minY + step * 0.5; y < maxY; y += step)
                {
                    if (!WellPitGeom.PointInPoly(outer, x, y)) continue;
                    if (InAny(avoid, x, y)) continue;
                    double v = sample(x, y);
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    sum += v;
                    n++;
                }
            }
            if (n <= 0) return double.NaN;
            return sum / n;
        }

        /// <summary>
        /// Площади бровки и основания полные. Колодец вычитается из песка и засыпки.
        /// </summary>
        public static WellSlice Measure(
            IList<WellPt> berm, IList<WellPt> floor, IList<WellPt> cap,
            IList<List<WellPt>> trenches, IList<WellPt> disk,
            Func<double, double, double> ground, Func<double, double, double> sandZ,
            double floorZ, double bedding, double step)
        {
            var s = new WellSlice();
            if (bedding < 0.0) bedding = 0.0;
            var diskCuts = new List<List<WellPt>>();
            if (disk != null && disk.Count >= 3)
                diskCuts.Add(new List<WellPt>(disk));
            s.SBermGross = WellPitGeom.PolyArea(berm);
            s.STrenchBerm = 0.0;
            s.SBerm = s.SBermGross < 0.0 ? 0.0 : s.SBermGross;
            s.SFloorGross = WellPitGeom.PolyArea(floor);
            s.STrenchFloor = 0.0;
            s.SFloor = s.SFloorGross < 0.0 ? 0.0 : s.SFloorGross;
            s.SCapGross = WellPitGeom.PolyArea(cap);
            s.SandTop = NetArea(cap, diskCuts, step);
            s.SWellCap = s.SCapGross - s.SandTop;
            if (s.SWellCap < 0.0) s.SWellCap = 0.0;
            s.SandBot = NetArea(floor, diskCuts, step);
            s.SWellFloor = s.SFloorGross - s.SandBot;
            if (s.SWellFloor < 0.0) s.SWellFloor = 0.0;
            s.BfTop = NetArea(berm, diskCuts, step);
            s.BfBot = NetArea(cap, diskCuts, step);
            s.HExc = MeanOutside(floor, null, delegate(double x, double y)
            {
                return GroundH(ground, x, y, floorZ);
            }, step);
            if (double.IsNaN(s.HExc))
            {
                s.HExc = MeanOutside(berm, null, delegate(double x, double y)
                {
                    return GroundH(ground, x, y, floorZ);
                }, step);
            }
            if (double.IsNaN(s.HExc) || s.HExc < 0.0) s.HExc = 0.0;
            s.HSand = MeanOutside(floor, diskCuts, delegate(double x, double y)
            {
                return SandH(sandZ, x, y, floorZ);
            }, step);
            if (double.IsNaN(s.HSand) || s.HSand < 0.0) s.HSand = 0.0;
            s.HBf = MeanOutside(berm, diskCuts, delegate(double x, double y)
            {
                return BackH(ground, sandZ, x, y, floorZ);
            }, step);
            if (double.IsNaN(s.HBf) || s.HBf < 0.0) s.HBf = 0.0;
            s.HSoilSand = MeanOutside(cap, diskCuts, delegate(double x, double y)
            {
                return BackH(ground, sandZ, x, y, floorZ);
            }, step);
            if (double.IsNaN(s.HSoilSand) || s.HSoilSand < 0.0) s.HSoilSand = 0.0;
            s.HSoilBerm = MeanOutside(berm, null, delegate(double x, double y)
            {
                return BackH(ground, sandZ, x, y, floorZ);
            }, step);
            if (double.IsNaN(s.HSoilBerm) || s.HSoilBerm < 0.0) s.HSoilBerm = 0.0;
            return s;
        }

        static List<List<WellPt>> Live(IList<List<WellPt>> src)
        {
            var o = new List<List<WellPt>>();
            if (src == null) return o;
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] != null && src[i].Count >= 3) o.Add(src[i]);
            }
            return o;
        }

        static double GroundH(Func<double, double, double> ground, double x, double y, double floorZ)
        {
            if (ground == null) return double.NaN;
            double g = ground(x, y);
            if (double.IsNaN(g) || g < -500.0 || g > 10000.0) return double.NaN;
            double h = g - floorZ;
            return h > 0.0 ? h : 0.0;
        }

        static double SandH(Func<double, double, double> sandZ, double x, double y, double floorZ)
        {
            if (sandZ == null) return double.NaN;
            double c = sandZ(x, y);
            if (double.IsNaN(c) || c < -500.0 || c > 10000.0) return double.NaN;
            if (c < floorZ) c = floorZ;
            return c - floorZ;
        }

        static double BackH(Func<double, double, double> ground, Func<double, double, double> sandZ,
            double x, double y, double floorZ)
        {
            if (ground == null || sandZ == null) return double.NaN;
            double g = ground(x, y);
            if (double.IsNaN(g) || g < -500.0 || g > 10000.0) return double.NaN;
            double c = sandZ(x, y);
            if (double.IsNaN(c) || c < -500.0 || c > 10000.0) return double.NaN;
            if (c < floorZ) c = floorZ;
            double h = g - c;
            return h > 0.0 ? h : 0.0;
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

        /// <summary>Зерно факта альбома: соль, ноль становится 1, знак снимается.</summary>
        public static int FactSeed(string handle, int salt)
        {
            int seed = SeedOf(handle);
            if (salt != 0) seed ^= salt;
            if (seed == 0) seed = 1;
            if (seed < 0) seed = -seed;
            return seed;
        }

        /// <summary>
        /// Толщина подушки от сдвига дна. Сдвиг больше нуля — дно выше, песка меньше.
        /// Низ песка и дно котлована — одна отметка.
        /// sandAmp больше нуля ограничивает изменение толщины. Ноль ограничение снимает.
        /// </summary>
        public static void SandFromBottom(double designThick, double designBot, double bottomDelta,
            double sandAmp, out double thick, out double bottom)
        {
            if (designThick < 0.0) designThick = 0.0;
            double dThick = -bottomDelta;
            if (sandAmp > 1e-12)
            {
                if (dThick > sandAmp) dThick = sandAmp;
                if (dThick < -sandAmp) dThick = -sandAmp;
            }
            thick = designThick + dThick;
            if (thick < 0.0) thick = 0.0;
            bottom = designBot + bottomDelta;
        }

        /// <summary>
        /// Низ песка — дно котлована. Верх — проект плюс разбег отметки.
        /// «Д песок» ограничивает только долю толщины от сдвига дна.
        /// </summary>
        public static void SandLayer(double designThick, double designBot, double bottomDelta,
            double topDelta, double sandAmp, out double thick, out double bottom, out double top)
        {
            SandFromBottom(designThick, designBot, bottomDelta, sandAmp, out thick, out bottom);
            if (double.IsNaN(topDelta)) topDelta = 0.0;
            top = bottom + thick + topDelta;
            if (top < bottom) top = bottom;
            thick = top - bottom;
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

        /// <summary>Зерно точки отбора. Песок — лист 0, разработка — остальные.</summary>
        public static int SampleSeed(string handle, int salt, int sheet)
        {
            int seed = SeedOf(handle);
            if (salt != 0) seed ^= salt;
            if (seed == 0) seed = 1;
            if (seed < 0) seed = -seed;
            return seed + (sheet == 0 ? 101 : 307);
        }

        /// <summary>Подпись выноски, та же, что строка таблицы: т1, т2.</summary>
        public static string SampleLabel(int n)
        {
            if (n < 1) n = 1;
            return "т" + n.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Полка за контуром. Луч из центра колодца через точку отбора,
        /// затем outM после выхода из кольца.
        /// </summary>
        public static void SampleShelf(double wx, double wy, double sx, double sy,
            IList<WellPt> ring, double outM, out double tx, out double ty)
        {
            if (outM < 0.0) outM = 0.0;
            double dx = sx - wx;
            double dy = sy - wy;
            double len = Math.Sqrt(dx * dx + dy * dy);
            double ux;
            double uy;
            if (len < 1e-6)
            {
                ux = 0.0;
                uy = 1.0;
                len = 0.0;
            }
            else
            {
                ux = dx / len;
                uy = dy / len;
            }
            double exit = RayExit(wx, wy, ux, uy, ring);
            double reach = exit > len ? exit : len;
            tx = wx + ux * (reach + outM);
            ty = wy + uy * (reach + outM);
        }

        static double RayExit(double ox, double oy, double ux, double uy, IList<WellPt> ring)
        {
            if (ring == null || ring.Count < 2) return 0.0;
            double best = 0.0;
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % n];
                double ex = b.X - a.X;
                double ey = b.Y - a.Y;
                double det = ux * ey - uy * ex;
                if (Math.Abs(det) < 1e-12) continue;
                double rx = a.X - ox;
                double ry = a.Y - oy;
                double t = (rx * ey - ry * ex) / det;
                double u = (uy * rx - ux * ry) / det;
                if (t < -1e-6) continue;
                if (u < -1e-6 || u > 1.0 + 1e-6) continue;
                if (t > best) best = t;
            }
            return best;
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

    public struct SchemeBox
    {
        public double Width, Height, Left, Right;
    }

    public struct PitBox
    {
        public double Bot, Top, HeightL, HeightR;
    }

    public struct WellBox
    {
        public double Left, Right, Width, Height;
    }
}

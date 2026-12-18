using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>Поворот плана и набор слоёв видового экрана.</summary>
    public static class PlanView
    {
        /// <summary>
        /// Габарит окна в системе, повёрнутой на deg градусов против часовой.
        /// Центр тот же, ширина/высота — осевой ящик повёрнутых углов.
        /// </summary>
        public static void RotatedSize(double x0, double y0, double x1, double y1,
            double deg, out double w, out double h)
        {
            if (x1 < x0) { double t = x0; x0 = x1; x1 = t; }
            if (y1 < y0) { double t = y0; y0 = y1; y1 = t; }
            w = x1 - x0;
            h = y1 - y0;
            if (w < 0.0) w = 0.0;
            if (h < 0.0) h = 0.0;
            if (Math.Abs(deg) < 1e-9) return;
            double rad = deg * Math.PI / 180.0;
            double c = Math.Cos(rad), s = Math.Sin(rad);
            double cx = 0.5 * (x0 + x1), cy = 0.5 * (y0 + y1);
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            Corner(x0, y0); Corner(x1, y0); Corner(x1, y1); Corner(x0, y1);
            w = maxX - minX;
            h = maxY - minY;
            if (w < 0.0) w = 0.0;
            if (h < 0.0) h = 0.0;

            void Corner(double x, double y)
            {
                double dx = x - cx, dy = y - cy;
                double vx = dx * c + dy * s;
                double vy = -dx * s + dy * c;
                if (vx < minX) minX = vx;
                if (vy < minY) minY = vy;
                if (vx > maxX) maxX = vx;
                if (vy > maxY) maxY = vy;
            }
        }

        public static List<string> SplitLayers(string s)
        {
            var r = new List<string>();
            if (string.IsNullOrWhiteSpace(s)) return r;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in s.Split(new[] { ';', ',', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string n = raw.Trim();
                if (n.Length == 0) continue;
                if (!seen.Add(n)) continue;
                r.Add(n);
            }
            return r;
        }

        public static string JoinLayers(IList<string> names)
        {
            if (names == null || names.Count == 0) return "";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parts = new List<string>();
            for (int i = 0; i < names.Count; i++)
            {
                string n = names[i] != null ? names[i].Trim() : "";
                if (n.Length == 0 || !seen.Add(n)) continue;
                parts.Add(n);
            }
            return string.Join(";", parts);
        }

        /// <summary>
        /// Угол направления p0→p1 в градусах, против часовой от мировой X.
        /// Совпадающие точки — 0.
        /// </summary>
        public static double AngleDeg(double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0, dy = y1 - y0;
            if (dx * dx + dy * dy < 1e-18) return 0.0;
            return Math.Atan2(dy, dx) * 180.0 / Math.PI;
        }

        /// <summary>
        /// TwistAngle видового: ось X плана (градусы от мировой X) становится горизонталью листа.
        /// </summary>
        public static double TwistRad(double xAxisDeg)
        {
            return -xAxisDeg * Math.PI / 180.0;
        }

        /// <summary>Оси квадратов ближе этого угла (и разворот на 180°) — одно направление.</summary>
        public const double FloorParallelDeg = 20.0;

        public enum FloorPlanKind
        {
            None = 0,
            Square = 1,
            Majority = 2,
            Centers = 3
        }

        /// <summary>Ось одного квадрата подошвы и центр колодца.</summary>
        public struct FloorVote
        {
            public double Deg;
            public double X;
            public double Y;

            public FloorVote(double deg, double x, double y)
            {
                Deg = deg;
                X = x;
                Y = y;
            }
        }

        /// <summary>Выбранная ось плана колодцев.</summary>
        public struct FloorPlanAxis
        {
            public double Deg;
            public FloorPlanKind Kind;
            public int Votes;
            public int Total;
        }

        /// <summary>
        /// Ось видового плана колодцев. Один колодец — его квадрат подошвы.
        /// Несколько — направление, которое есть у большинства квадратов.
        /// Без большинства — линия через центры первого и последнего.
        /// </summary>
        public static FloorPlanAxis FloorPlan(IList<FloorVote> wells)
        {
            var axis = new FloorPlanAxis();
            if (wells == null || wells.Count == 0) return axis;
            axis.Total = wells.Count;
            int bestI = 0;
            int bestC = 0;
            bool tie = false;
            for (int i = 0; i < wells.Count; i++)
            {
                int c = 0;
                for (int j = 0; j < wells.Count; j++)
                    if (SameSquare(wells[i].Deg, wells[j].Deg)) c++;
                if (c > bestC)
                {
                    bestC = c;
                    bestI = i;
                    tie = false;
                }
                else if (c == bestC && !SameSquare(wells[i].Deg, wells[bestI].Deg))
                    tie = true;
            }
            if (!tie && bestC * 2 > wells.Count)
            {
                axis.Deg = wells[bestI].Deg;
                axis.Kind = bestC == wells.Count ? FloorPlanKind.Square : FloorPlanKind.Majority;
                axis.Votes = bestC;
                return axis;
            }
            double x0 = wells[0].X, y0 = wells[0].Y;
            double x1 = wells[wells.Count - 1].X, y1 = wells[wells.Count - 1].Y;
            double dx = x1 - x0, dy = y1 - y0;
            if (dx * dx + dy * dy < 1e-12)
            {
                axis.Deg = wells[bestI].Deg;
                axis.Kind = FloorPlanKind.Square;
                axis.Votes = bestC;
                return axis;
            }
            axis.Deg = AngleDeg(x0, y0, x1, y1);
            axis.Kind = FloorPlanKind.Centers;
            axis.Votes = 2;
            return axis;
        }

        /// <summary>Квадрат не имеет направления: 110° и 290° — одна сторона.</summary>
        public static bool SameSquare(double aDeg, double bDeg)
        {
            double d = Math.Abs(aDeg - bDeg) % 360.0;
            if (d > 180.0) d = 360.0 - d;
            if (d > 90.0) d = 180.0 - d;
            return d <= FloorParallelDeg + 1e-9;
        }

        /// <summary>
        /// Поворот видового плана колодцев. Ось подошвы ложится горизонтально.
        /// Поворот ПСК трубных листов этот видовой не крутит.
        /// </summary>
        public static double WellSheetTwistDeg(double planRotDeg, bool hasAxis, double axisDeg)
        {
            if (hasAxis) return axisDeg;
            return planRotDeg;
        }

        /// <summary>
        /// Две точки, заданные в этом сеансе, крутят план.
        /// Угол из настроек прошлого котлована сам лист не крутит.
        /// </summary>
        public static bool UseSessionPlanPick(bool pickedThisSession, bool savedOn)
        {
            return pickedThisSession && savedOn;
        }

        /// <summary>Поворот текста/полки выноски: вдоль оси X плана, радианы.</summary>
        public static double LeaderRotRad(double xAxisDeg)
        {
            return xAxisDeg * Math.PI / 180.0;
        }

        /// <summary>Единичная ось X плана (мировые координаты).</summary>
        public static void AxisUnit(double xAxisDeg, out double ux, out double uy)
        {
            double r = LeaderRotRad(xAxisDeg);
            ux = Math.Cos(r);
            uy = Math.Sin(r);
        }

        /// <summary>Единичная ось Y плана: перпендикуляр оси X, вверх на листе.</summary>
        public static void PerpUnit(double xAxisDeg, out double px, out double py)
        {
            double ux, uy;
            AxisUnit(xAxisDeg, out ux, out uy);
            px = -uy;
            py = ux;
        }

        /// <summary>Смещение вдоль оси Y плана (полка над объектом на листе).</summary>
        public static void Offset(double x, double y, double xAxisDeg, double dist,
            out double ox, out double oy)
        {
            double px, py;
            PerpUnit(xAxisDeg, out px, out py);
            ox = x + px * dist;
            oy = y + py * dist;
        }

        /// <summary>Миллиметры бумаги → метры модели при масштабе 1:scaleN.</summary>
        public static double PaperMmToModel(double mm, double scaleN)
        {
            if (scaleN < 1.0) scaleN = 500.0;
            return mm * scaleN / 1000.0;
        }

        /// <summary>Видовой ситуационного плана, 1:N.</summary>
        public const int SitScale = 5000;

        /// <summary>Высота текста «Предъявляемый участок» в метрах модели при SitScale.</summary>
        public static double SitPaperM(double textMm)
        {
            return PaperMmToModel(textMm, SitScale);
        }

        /// <summary>
        /// Подъём середины текста над остриём, м.
        /// 0,8 высоты: при 2,5 мм и 1:1000 это была полка +2 м.
        /// </summary>
        public static double SitShelfM(double textMm)
        {
            return SitPaperM(textMm) * 0.8;
        }

        public const string LayerMh = "NVK-PLAN-MH";
        public const string LayerSamp = "NVK-PLAN-SAMP";
        /// <summary>Размеры между колодцами. На ситуационном ВЭ заморожен.</summary>
        public const string LayerDim = "NVK-PLAN-DIM";
        /// <summary>Ситуационный коридор и выноска «Предъявляемый участок». PipeBuild: PB-PlanSituation.</summary>
        public const string LayerSit = "NVK-PLAN-SIT";
        public const string SitLabel = "Предъявляемый участок";
        /// <summary>Гражданский слой покрытия на плане. На всех пяти ВЭ всегда оттаян.</summary>
        public const string LayerCover = "Покрытия";
        /// <summary>Полилиния ограничения котлована. На видовых экранах не показывается.</summary>
        public const string LayerFence = "NVK-MH-ОГРАН";

        public static bool IsSampLeader(string layer)
        {
            return !string.IsNullOrEmpty(layer)
                && string.Equals(layer, LayerSamp, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsFence(string layer)
        {
            return !string.IsNullOrEmpty(layer)
                && string.Equals(layer, LayerFence, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSit(string layer)
        {
            return !string.IsNullOrEmpty(layer)
                && string.Equals(layer, LayerSit, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Аннотативный масштаб выноски: тот, что у её видового.
        /// Ситуация 1:5000, план трубы — масштаб плана трубы, план колодца — масштаб плана колодца.
        /// 0 — это не выноска плана, шкалы не трогаем.
        /// </summary>
        public static int LeaderAnnoN(string layer, double pipePlan, double wellPlan)
        {
            if (string.IsNullOrEmpty(layer)) return 0;
            if (IsSit(layer)) return SitScale;
            if (Same(layer, LayerMh) || Same(layer, LayerSamp))
                return NormScale(pipePlan, 500);
            if (WellPlanLeader(layer))
                return NormScale(wellPlan, 200);
            return 0;
        }

        static bool WellPlanLeader(string layer)
        {
            return Same(layer, "NVK-MH-TXT")
                || Same(layer, "NVK-MH-В-РАЗР")
                || Same(layer, "NVK-MH-В-ПЕСОК")
                || Same(layer, "NVK-MH-В-ЗАС")
                || Same(layer, WellAlbum.LayerSampSand)
                || Same(layer, WellAlbum.LayerSampPit);
        }

        /// <summary>
        /// Аннотативный масштаб размера плана: тот, что у видового плана.
        /// Труба — масштаб плана трубы, колодец — масштаб плана колодца.
        /// 0 — это не размер плана.
        /// </summary>
        public static int DimAnnoN(string layer, double pipePlan, double wellPlan)
        {
            if (string.IsNullOrEmpty(layer)) return 0;
            if (Same(layer, LayerDim))
                return NormScale(pipePlan, 500);
            if (Same(layer, WellAlbum.LayerDim))
                return NormScale(wellPlan, 200);
            return 0;
        }

        static int NormScale(double n, int fallback)
        {
            int v = (int)Math.Round(n);
            if (v < 1) return fallback;
            return v;
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsCover(string layer)
        {
            return !string.IsNullOrEmpty(layer)
                && string.Equals(layer, LayerCover, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>0, Defpoints и Покрытия — на ВЭ плана всегда включены.</summary>
        public static bool IsAlwaysOn(string layer)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            if (layer == "0") return true;
            if (string.Equals(layer, "Defpoints", StringComparison.OrdinalIgnoreCase))
                return true;
            return IsCover(layer);
        }

        /// <summary>Слои NVK-* плюс 0 и Defpoints. Ситуационник наш, на ВЭ по умолчанию выключен.</summary>
        public static bool IsOurs(string layer)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            if (layer == "0") return true;
            if (string.Equals(layer, "Defpoints", StringComparison.OrdinalIgnoreCase))
                return true;
            return layer.StartsWith("NVK-", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Пустой список — наши слои кроме ситуационника; Покрытия, 0, Defpoints всегда.
        /// Иначе — имена из списка плюс всегда-включённые. NVK-PLAN-SIT только если в списке.
        /// </summary>
        public static bool IsOn(string layer, IList<string> on)
        {
            return IsOn(layer, on, false);
        }

        /// <summary>
        /// freezeSamp — на плане трубы слой отбора всегда выключен.
        /// </summary>
        public static bool IsOn(string layer, IList<string> on, bool freezeSamp)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            if (IsFence(layer)) return false;
            if (freezeSamp && IsSampLeader(layer)) return false;
            if (IsSit(layer))
            {
                if (on == null || on.Count == 0) return false;
                for (int i = 0; i < on.Count; i++)
                {
                    if (string.Equals(on[i], layer, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            if (IsAlwaysOn(layer)) return true;
            if (on == null || on.Count == 0) return IsOurs(layer);
            for (int i = 0; i < on.Count; i++)
            {
                if (string.Equals(on[i], layer, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Слой виден на видовом плана. Пустой список — как траншея:
        /// наши NVK-*, слой 0, Defpoints и Покрытия. Чужие слои чертежа выключены.
        /// Для NVK-MH-* при пустом списке решает mhWhenDefault (альбом колодца).
        /// Список с панели перекрывает это правило.
        /// </summary>
        public static bool ThawOnPlan(string layer, IList<string> on, bool freezeSamp, bool? mhWhenDefault)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            if (IsFence(layer)) return false;
            bool custom = on != null && on.Count > 0;
            if (!custom && mhWhenDefault.HasValue
                && layer.StartsWith("NVK-MH-", StringComparison.OrdinalIgnoreCase))
                return mhWhenDefault.Value;
            return IsOn(layer, on, freezeSamp);
        }

        /// <summary>
        /// План альбома колодца: те же правила, что у траншеи, но слой
        /// «Покрытия» на этом видовом выключен.
        /// </summary>
        public static bool ThawOnWellPlan(string layer, IList<string> on, bool freezeSamp, bool? mhWhenDefault)
        {
            if (IsCover(layer)) return false;
            return ThawOnPlan(layer, on, freezeSamp, mhWhenDefault);
        }
    }
}

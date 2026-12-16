using System;

namespace Nvk.Core
{
    /// <summary>Прямоугольник на листе, мм. Центр и размеры.</summary>
    public struct WellPaper
    {
        public double Cx;
        public double Cy;
        public double W;
        public double H;

        public WellPaper(double cx, double cy, double w, double h)
        {
            Cx = cx;
            Cy = cy;
            W = w;
            H = h;
        }
    }

    /// <summary>
    /// Лист колодца как в альбоме «Колодцы 16,19,76,77»:
    /// крупный план справа сверху, ситуация слева, широкая полоса схем.
    /// Координаты образца сдвинуты на угол рамки 510.14, −20.45,
    /// чтобы лечь в кадр снимка 0…420 × 0…297. Выступ за лист обрезается.
    /// </summary>
    public static class WellSheetLayout
    {
        public const double OriginX = 510.14;
        public const double OriginY = -20.45;
        const double Margin = 4.0;

        public static WellPaper Plan(int sheet, double fw, double fh)
        {
            switch (sheet)
            {
                case 0: return Fit(772.5, 221.5, 192.3, 80.2, fw, fh);
                case 1: return Fit(785.3, 223.9, 221.0, 86.0, fw, fh);
                case 2: return Fit(776.1, 217.3, 187.9, 78.3, fw, fh);
                default: return Fit(783.9, 216.7, 210.3, 79.6, fw, fh);
            }
        }

        public static WellPaper Sit(double fw, double fh)
        {
            return Fit(589.1, 213.9, 125.0, 104.3, fw, fh);
        }

        public static WellPaper Band(int sheet, double fw, double fh)
        {
            switch (sheet)
            {
                case 2: return Fit(719.5, 125.9, 420.7, 54.4, fw, fh);
                case 3: return Fit(727.6, 150.9, 395.0, 81.1, fw, fh);
                default: return Fit(737.2, 150.9, 455.6, 81.1, fw, fh);
            }
        }

        /// <summary>Запасное поле объёма. Живой текст садится методом VolumeOnStamp.</summary>
        public static WellPaper Volume()
        {
            return new WellPaper(320.0, 92.0, 180.0, 28.0);
        }

        /// <summary>
        /// Формула над штампом 185×55. Низ-право: 2 мм левее правого края
        /// и 2.6 мм выше верхней линии. Высота текста 2.5.
        /// </summary>
        public static void VolumeOnStamp(double left, double right, double top,
            out double x, out double y, out double width, out double height)
        {
            x = right - 2.0;
            y = top + 2.6;
            width = Math.Max(12.0, (right - left) - 7.4);
            height = 2.5;
        }

        /// <summary>
        /// Примечание как на листе 111.pdf: низ-лево, левый край 22 мм,
        /// верх блока 74.3 мм. Высота 2.5, чтобы 16 строк сели над рамкой.
        /// </summary>
        public static void NoteOnSheet(out double x, out double y, out double width, out double height)
        {
            x = 22.0;
            y = 74.3;
            width = 175.0;
            height = 2.5;
        }

        /// <summary>
        /// Шапка сверху по центру внутренней рамки. Точка — верх текста,
        /// 2 мм ниже верхней линии рамки. Высота 2.5, как у графы штампа.
        /// </summary>
        public static void TitleOnFrame(double left, double right, double top,
            out double x, out double y, out double width, out double height)
        {
            x = (left + right) * 0.5;
            y = top - 2.0;
            width = 200.0;
            if (right - left < 220.0) width = Math.Max(40.0, (right - left) - 20.0);
            height = 2.5;
        }

        /// <summary>
        /// Подпись «План М1:N» садится под шапку: 6 мм зазора и полвысоты
        /// двух строк. Если шапка ниже подписи, подпись не поднимается.
        /// </summary>
        public static double PlanCaptionY(double spawnedY, double titleY, double titleH)
        {
            if (titleH < 0.5) titleH = 2.5;
            double bottom = titleY - titleH;
            double want = bottom - 6.0 - 3.2;
            return want < spawnedY ? want : spawnedY;
        }

        /// <summary>
        /// Рамка по содержимому: центр как у якоря, размер needW×needH.
        /// Якорь только ставит место. Если рамка не влезает в лист — сдвиг
        /// к полю, лишнее обрезается по краю листа.
        /// </summary>
        public static WellPaper PlaceIn(WellPaper region, double needW, double needH, double fw, double fh)
        {
            if (fw < 50.0) fw = 420.0;
            if (fh < 50.0) fh = 297.0;
            if (needW < 12.0) needW = 12.0;
            if (needH < 12.0) needH = 12.0;
            double x0 = Margin, y0 = Margin, x1 = fw - Margin, y1 = fh - Margin;
            double cx = region.Cx;
            double cy = region.Cy;
            double left = cx - needW * 0.5;
            double right = cx + needW * 0.5;
            double bot = cy - needH * 0.5;
            double top = cy + needH * 0.5;
            if (left < x0) { right += x0 - left; left = x0; }
            if (right > x1) { left -= right - x1; right = x1; }
            if (bot < y0) { top += y0 - bot; bot = y0; }
            if (top > y1) { bot -= top - y1; top = y1; }
            if (left < x0) left = x0;
            if (bot < y0) bot = y0;
            if (right > x1) right = x1;
            if (top > y1) top = y1;
            if (right < left + 8.0) right = left + 8.0;
            if (top < bot + 8.0) top = bot + 8.0;
            return new WellPaper((left + right) * 0.5, (bot + top) * 0.5, right - left, top - bot);
        }

        /// <summary>
        /// Ряд рамок в полосе. Каждая своего размера. Группа по центру
        /// полосы, если влезает; иначе от левого края. Вертикаль — центр полосы.
        /// </summary>
        public static WellPaper[] Row(WellPaper band, double[] widths, double[] heights, double gap, double fw, double fh)
        {
            int nw = widths == null ? 0 : widths.Length;
            int nh = heights == null ? 0 : heights.Length;
            int n = nw < nh ? nw : nh;
            var r = new WellPaper[n];
            if (n == 0) return r;
            if (gap < 0.0) gap = 0.0;
            double total = 0.0;
            for (int i = 0; i < n; i++)
            {
                double w = widths[i] < 12.0 ? 12.0 : widths[i];
                total += w;
                if (i > 0) total += gap;
            }
            double left = band.Cx - band.W * 0.5;
            if (total <= band.W + 1e-6)
                left = band.Cx - total * 0.5;
            double x = left;
            for (int i = 0; i < n; i++)
            {
                double w = widths[i] < 12.0 ? 12.0 : widths[i];
                double h = heights[i] < 12.0 ? 12.0 : heights[i];
                var slot = new WellPaper(x + w * 0.5, band.Cy, w, h);
                r[i] = PlaceIn(slot, w, h, fw, fh);
                x += w + gap;
            }
            return r;
        }

        /// <summary>Каталог точек слева, выше примечания штампа.</summary>
        public static WellPaper Catalog()
        {
            return new WellPaper(110.0, 108.0, 170.0, 30.0);
        }

        public static WellPaper Samples()
        {
            return new WellPaper(110.0, 76.0, 170.0, 22.0);
        }

        static WellPaper Fit(double rawCx, double rawCy, double w, double h, double fw, double fh)
        {
            if (fw < 50.0) fw = 420.0;
            if (fh < 50.0) fh = 297.0;
            double cx = rawCx - OriginX;
            double cy = rawCy - OriginY;
            double left = cx - w * 0.5;
            double right = cx + w * 0.5;
            double bot = cy - h * 0.5;
            double top = cy + h * 0.5;
            double x0 = Margin;
            double y0 = Margin;
            double x1 = fw - Margin;
            double y1 = fh - Margin;
            if (left < x0) left = x0;
            if (right > x1) right = x1;
            if (bot < y0) bot = y0;
            if (top > y1) top = y1;
            if (right < left + 8.0) right = left + 8.0;
            if (top < bot + 8.0) top = bot + 8.0;
            return new WellPaper((left + right) * 0.5, (bot + top) * 0.5, right - left, top - bot);
        }
    }
}

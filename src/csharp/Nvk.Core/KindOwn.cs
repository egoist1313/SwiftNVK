using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>
    /// Прямоугольник графики одного уровня (L1…L5).
    /// Таблица и подписи лежат ниже линий, на общих слоях NVK-TBL / NVK-MARK.
    /// </summary>
    public struct KindBox
    {
        public int Level;
        public double MinX, MinY, MaxX, MaxY;
        public bool Set;

        public void Include(double x0, double y0, double x1, double y1)
        {
            if (x1 < x0) { double t = x0; x0 = x1; x1 = t; }
            if (y1 < y0) { double t = y0; y0 = y1; y1 = t; }
            if (!Set)
            {
                MinX = x0; MinY = y0; MaxX = x1; MaxY = y1;
                Set = true;
                return;
            }
            if (x0 < MinX) MinX = x0;
            if (y0 < MinY) MinY = y0;
            if (x1 > MaxX) MaxX = x1;
            if (y1 > MaxY) MaxY = y1;
        }

        /// <summary>Как лист: таблица вниз, подписи чуть влево. Не вправо на сетку сечений.</summary>
        public KindBox ExpandForSheet()
        {
            var b = this;
            if (!Set) return b;
            double h = MaxY - MinY;
            if (h < 0) h = 0;
            b.MinY -= System.Math.Max(80.0, 0.8 * h);
            b.MinX -= 25.0;
            b.MaxX += 5.0;
            b.MaxY += 5.0;
            return b;
        }

        public bool Contains(double x, double y)
        {
            if (!Set) return false;
            return x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
        }
    }

    /// <summary>Чей это объект на общем слое: чей растянутый прямоугольник его накрыл.</summary>
    public static class KindOwn
    {
        /// <summary>1…5, либо 0 если точка ни к одному уровню не относится.</summary>
        public static int Of(double x, double y, IList<KindBox> boxes)
        {
            if (boxes == null) return 0;
            int best = 0;
            double bestD = double.MaxValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                if (!b.Set || b.Level < 1) continue;
                if (!b.ExpandForSheet().Contains(x, y)) continue;
                double cx = 0.5 * (b.MinX + b.MaxX);
                double cy = 0.5 * (b.MinY + b.MaxY);
                double dx = x - cx;
                double dy = y - cy;
                double d = dx * dx + dy * dy;
                if (d < bestD)
                {
                    bestD = d;
                    best = b.Level;
                }
            }
            return best;
        }
    }
}

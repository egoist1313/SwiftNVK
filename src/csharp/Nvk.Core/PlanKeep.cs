using System;
using System.Globalization;

namespace Nvk.Core
{
    /// <summary>
    /// Какую выноску и какой размер плана оставить при следующем прогоне.
    /// Метка размера не зависит от направления участка.
    /// </summary>
    public static class PlanKeep
    {
        public static string DimMark(string aName, double ax, double ay, string bName, double bx, double by)
        {
            string a = Slot(aName, ax, ay);
            string b = Slot(bName, bx, by);
            if (string.Compare(a, b, StringComparison.OrdinalIgnoreCase) > 0)
            {
                string t = a;
                a = b;
                b = t;
            }
            return "DIM:" + a + ">" + b;
        }

        /// <summary>
        /// Ближайший неиспользованный размер: середина выносных к середине пролёта.
        /// Дальше maxDist м — это уже другой размер.
        /// </summary>
        public static int Closest(double ax, double ay, double bx, double by,
            double[] x1, double[] y1, double[] x2, double[] y2, bool[] used, double maxDist)
        {
            if (x1 == null || y1 == null || x2 == null || y2 == null) return -1;
            double mx = 0.5 * (ax + bx);
            double my = 0.5 * (ay + by);
            if (maxDist < 0.0) maxDist = 0.0;
            double lim = maxDist * maxDist;
            int best = -1;
            double bestD = lim;
            int n = x1.Length;
            for (int i = 0; i < n; i++)
            {
                if (i >= y1.Length || i >= x2.Length || i >= y2.Length) continue;
                if (used != null && i < used.Length && used[i]) continue;
                double cx = 0.5 * (x1[i] + x2[i]);
                double cy = 0.5 * (y1[i] + y2[i]);
                double dx = cx - mx;
                double dy = cy - my;
                double d = dx * dx + dy * dy;
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }
            return best;
        }

        static string Slot(string name, double x, double y)
        {
            if (!string.IsNullOrEmpty(name) && name != "—") return name.Trim();
            return x.ToString("0.00", CultureInfo.InvariantCulture)
                + ","
                + y.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}

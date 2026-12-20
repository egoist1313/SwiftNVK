using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>
    /// Поправка факта вдоль трубы. Концы — свойства, середина сохраняет ряд разброса.
    /// </summary>
    public sealed class PipeFactShift
    {
        public string Handle;
        public double Ch0;
        public double Ch1;
        public double D0Bot, D1Bot;
        public double D0Sand, D1Sand;
        public double D0Inv, D1Inv;
        public double D0Zash, D1Zash;
        public double D0Surf, D1Surf;
    }

    public static class FactShift
    {
        public const double Same = 0.0005;

        /// <summary>0, если свойство совпало с рассчитанной отметкой.</summary>
        public static double Delta(double stored, double rolled)
        {
            double d = stored - rolled;
            if (d < Same && d > -Same) return 0.0;
            return d;
        }

        public static double Lerp(double t, double d0, double d1)
        {
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            return d0 + (d1 - d0) * t;
        }

        /// <summary>Слой ряда: 0 дно, 1 песок, 2 лоток, 3 защита, 4 засыпка. Верх трубы идёт с лотком.</summary>
        public static int LayerOf(HeightSrc src)
        {
            switch (src)
            {
                case HeightSrc.TrenchBottom: return 0;
                case HeightSrc.SandTop: return 1;
                case HeightSrc.Invert:
                case HeightSrc.PipeTop: return 2;
                case HeightSrc.ZashTop: return 3;
                case HeightSrc.Surface: return 4;
                default: return -1;
            }
        }

        public static PipeFactShift Find(IList<PipeFactShift> rows, double ch)
        {
            if (rows == null) return null;
            PipeFactShift last = null;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                if (ch + 1e-6 < r.Ch0 || ch > r.Ch1 + 1e-6) continue;
                last = r;
                if (ch < r.Ch1 - 1e-6) return r;
            }
            return last;
        }

        public static double Extra(IList<PipeFactShift> rows, double ch, int layer)
        {
            var r = Find(rows, ch);
            if (r == null || layer < 0) return 0.0;
            double len = r.Ch1 - r.Ch0;
            double t = len > 1e-9 ? (ch - r.Ch0) / len : 0.0;
            switch (layer)
            {
                case 0: return Lerp(t, r.D0Bot, r.D1Bot);
                case 1: return Lerp(t, r.D0Sand, r.D1Sand);
                case 2: return Lerp(t, r.D0Inv, r.D1Inv);
                case 3: return Lerp(t, r.D0Zash, r.D1Zash);
                case 4: return Lerp(t, r.D0Surf, r.D1Surf);
                default: return 0.0;
            }
        }
    }
}

using System;
using System.Globalization;

namespace Nvk.Core
{
    /// <summary>
    /// Диаметр трубы. Размер Civil (уже в метрах) задаёт и чертёж, и радиус лотка.
    /// Ноль значит, что в отметке точки уже лежит лоток: радиус не вычитается,
    /// а рисуемый диаметр читается из текста размера или описания.
    /// </summary>
    public static class PipeDiam
    {
        public static void Resolve(double sizedMeters, out double diam, out double radius, params string[] texts)
        {
            if (sizedMeters > 0.0)
            {
                diam = sizedMeters;
                radius = sizedMeters * 0.5;
                return;
            }
            diam = FromText(texts);
            radius = 0.0;
        }

        public static double FromText(params string[] texts)
        {
            if (texts == null) return 0.0;
            for (int i = 0; i < texts.Length; i++)
            {
                double mm = FirstMm(texts[i]);
                if (mm <= 0.0) mm = FirstMark(texts[i]);
                if (mm > 0.0) return mm / 1000.0;
            }
            return 0.0;
        }

        static double FirstMm(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0.0;
            for (int i = 0; i < s.Length; i++)
            {
                if (!char.IsDigit(s[i])) continue;
                int after = ReadNumber(s, i, out double val);
                if (after < 0) continue;
                int j = SkipSpace(s, after);
                if (IsMm(s, j) && InRange(val)) return val;
                i = after - 1;
            }
            return 0.0;
        }

        static double FirstMark(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0.0;
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsLetter(s[i - 1])) continue;
                int len = MarkLen(s, i);
                if (len <= 0) continue;
                int j = SkipSpace(s, i + len);
                int after = ReadNumber(s, j, out double val);
                if (after >= 0 && InRange(val)) return val;
            }
            return 0.0;
        }

        static int MarkLen(string s, int i)
        {
            if (i >= s.Length) return 0;
            char a = s[i];
            if (a == '\u00D8' || a == '\u00F8' || a == '\u2205' || a == '\u2300') return 1;
            if (i + 1 >= s.Length) return 0;
            char b = s[i + 1];
            if ((a == 'D' || a == 'd') && (b == 'N' || b == 'n')) return 2;
            if ((a == 'Д' || a == 'д') && (b == 'У' || b == 'у' || b == 'Н' || b == 'н')) return 2;
            return 0;
        }

        static bool IsMm(string s, int j)
        {
            if (j + 1 >= s.Length) return false;
            char a = s[j];
            char b = s[j + 1];
            bool mm = (a == 'м' || a == 'М') && (b == 'м' || b == 'М');
            bool latin = (a == 'm' || a == 'M') && (b == 'm' || b == 'M');
            if (!mm && !latin) return false;
            return j + 2 >= s.Length || !char.IsLetter(s[j + 2]);
        }

        static bool InRange(double mm)
        {
            return mm >= 20.0 && mm <= 4000.0;
        }

        static int SkipSpace(string s, int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            return i;
        }

        static int ReadNumber(string s, int i, out double val)
        {
            val = 0.0;
            if (i >= s.Length || !char.IsDigit(s[i])) return -1;
            int j = i;
            while (j < s.Length && char.IsDigit(s[j])) j++;
            if (j < s.Length && (s[j] == '.' || s[j] == ',') && j + 1 < s.Length && char.IsDigit(s[j + 1]))
            {
                j++;
                while (j < s.Length && char.IsDigit(s[j])) j++;
            }
            string raw = s.Substring(i, j - i).Replace(',', '.');
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                return -1;
            return j;
        }
    }
}

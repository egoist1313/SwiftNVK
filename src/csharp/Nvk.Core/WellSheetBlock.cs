using System;
using System.Collections.Generic;
using System.Text;

namespace Nvk.Core
{
    /// <summary>
    /// Четыре заготовки листов колодцев. На лист встаёт копия и сразу
    /// перестаёт быть блоком. Своя версия — копия этих имён с суффиксом.
    /// </summary>
    public static class WellSheetBlock
    {
        public const string Prefix = "NVK-ЛИСТ-";
        public const string Layer = "NVK-ПРИМ";
        public const string StandardLabel = "стандарт";

        static readonly string[] Stems = { "ПЕСОК", "РАЗРАБОТКА", "КОЛОДЕЦ", "ЗАСЫПКА" };

        public static string Stem(int sheet)
        {
            if (sheet < 0 || sheet >= Stems.Length) sheet = Stems.Length - 1;
            return Stems[sheet];
        }

        public static int SheetIndex(string stem)
        {
            if (string.IsNullOrWhiteSpace(stem)) return -1;
            for (int i = 0; i < Stems.Length; i++)
            {
                if (string.Equals(Stems[i], stem, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        public static string StandardName(int sheet)
        {
            return Prefix + Stem(sheet);
        }

        public static string VersionName(int sheet, string suffix)
        {
            string name = StandardName(sheet);
            if (string.IsNullOrWhiteSpace(suffix)) return name;
            return name + "-" + suffix.Trim();
        }

        public static bool Split(string blockName, out string stem, out string suffix)
        {
            stem = "";
            suffix = "";
            if (string.IsNullOrWhiteSpace(blockName)) return false;
            if (!blockName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;
            string rest = blockName.Substring(Prefix.Length);
            for (int i = 0; i < Stems.Length; i++)
            {
                if (rest.Equals(Stems[i], StringComparison.OrdinalIgnoreCase))
                {
                    stem = Stems[i];
                    suffix = "";
                    return true;
                }
                string head = Stems[i] + "-";
                if (rest.StartsWith(head, StringComparison.OrdinalIgnoreCase) && rest.Length > head.Length)
                {
                    stem = Stems[i];
                    suffix = rest.Substring(head.Length);
                    return true;
                }
            }
            return false;
        }

        public static List<string> Suffixes(IEnumerable<string> blockNames)
        {
            var list = new List<string>();
            list.Add("");
            if (blockNames == null) return list;
            foreach (string name in blockNames)
            {
                string stem, suf;
                if (!Split(name, out stem, out suf)) continue;
                if (ContainsSuffix(list, suf)) continue;
                list.Add(suf);
            }
            list.Sort(CompareSuffix);
            return list;
        }

        public static string NextSuffix(IList<string> suffixes)
        {
            int n = 1;
            if (suffixes != null)
            {
                for (int i = 0; i < suffixes.Count; i++)
                {
                    int k;
                    if (int.TryParse(suffixes[i], out k) && k > n) n = k;
                }
            }
            return (n + 1).ToString();
        }

        public static string LabelOf(string suffix)
        {
            return string.IsNullOrEmpty(suffix) ? StandardLabel : suffix;
        }

        public static string SuffixFromLabel(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return "";
            if (label.Equals(StandardLabel, StringComparison.OrdinalIgnoreCase)) return "";
            return label.Trim();
        }

        /// <summary>Имя копии для блока. Пустая строка — имя не годится.</summary>
        public static string CleanSuffix(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new StringBuilder();
            bool gap = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == ' ' || ch == '\t')
                {
                    if (sb.Length == 0 || gap) continue;
                    sb.Append(' ');
                    gap = true;
                    continue;
                }
                gap = false;
                if (BadBlockChar(ch)) continue;
                sb.Append(ch);
                if (sb.Length >= 40) break;
            }
            while (sb.Length > 0 && (sb[sb.Length - 1] == ' ' || sb[sb.Length - 1] == '-' || sb[sb.Length - 1] == '.'))
                sb.Length--;
            while (sb.Length > 0 && sb[0] == '-')
                sb.Remove(0, 1);
            return sb.ToString();
        }

        static bool BadBlockChar(char ch)
        {
            if (ch < 32) return true;
            switch (ch)
            {
                case '<': case '>': case '/': case '\\': case '"': case ':':
                case ';': case '?': case '*': case '|': case ',': case '=': case '`':
                    return true;
            }
            return false;
        }

        static bool ContainsSuffix(List<string> list, string suf)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i] ?? "", suf ?? "", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static int CompareSuffix(string a, string b)
        {
            if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) return 0;
            if (string.IsNullOrEmpty(a)) return -1;
            if (string.IsNullOrEmpty(b)) return 1;
            int ia, ib;
            bool na = int.TryParse(a, out ia);
            bool nb = int.TryParse(b, out ib);
            if (na && nb) return ia.CompareTo(ib);
            if (na) return -1;
            if (nb) return 1;
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}

using System;
using System.Collections.Generic;

namespace Nvk.Core
{
    /// <summary>
    /// Коды штампа: %%NET%% %%SEG%% %%TOL%% %%TYPE%%.
    /// Шаблон хранится, на листе — поле CustomDP, значения обновляются каждый прогон.
    /// Несколько участков: «40-41-42; 67-68».
    /// </summary>
    public static class SheetCodes
    {
        public const string Net = "%%NET%%";
        public const string Seg = "%%SEG%%";
        public const string Tol = "%%TOL%%";
        public const string Type = "%%TYPE%%";

        public const string PropNet = "NVK_NET";
        public const string PropSeg = "NVK_SEG";
        public const string PropTol = "NVK_TOL";
        public const string PropType = "NVK_TYPE";

        public static string FieldCode(string prop)
        {
            if (string.IsNullOrEmpty(prop)) return "";
            return "%<\\AcVar CustomDP." + prop + ">%";
        }

        public static string ToFieldText(string template)
        {
            if (string.IsNullOrEmpty(template)) return template ?? "";
            string t = template;
            t = ReplaceAll(t, Net, FieldCode(PropNet));
            t = ReplaceAll(t, Seg, FieldCode(PropSeg));
            t = ReplaceAll(t, Tol, FieldCode(PropTol));
            t = ReplaceAll(t, Type, FieldCode(PropType));
            return t;
        }

        public static string Subst(string text, string net, string seg, string tol, string type)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string t = text;
            t = ReplaceAll(t, Net, net ?? "");
            t = ReplaceAll(t, Seg, seg ?? "");
            t = ReplaceAll(t, Tol, tol ?? "");
            t = ReplaceAll(t, Type, type ?? "");
            return t;
        }

        /// <summary>
        /// Имя сети в подписи штампа. Код %%NET%% и уже подставленное «(Сеть К2)».
        /// </summary>
        public static string PutNet(string text, string net, string type)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string t = Subst(text, net ?? "", "", "", type ?? "");
            const string mark = "(Сеть ";
            int i = 0;
            while (i < t.Length)
            {
                int at = t.IndexOf(mark, i, StringComparison.OrdinalIgnoreCase);
                if (at < 0) break;
                int close = t.IndexOf(')', at + mark.Length);
                if (close < 0) break;
                string neu = "(Сеть " + (net ?? "") + ")";
                t = t.Substring(0, at) + neu + t.Substring(close + 1);
                i = at + neu.Length;
            }
            return t;
        }

        public static bool HasCode(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf(Net, StringComparison.Ordinal) >= 0
                || text.IndexOf(Seg, StringComparison.Ordinal) >= 0
                || text.IndexOf(Tol, StringComparison.Ordinal) >= 0
                || text.IndexOf(Type, StringComparison.Ordinal) >= 0;
        }

        public static bool HasField(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("CustomDP.NVK_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Обратно из поля CustomDP в %%SEG%% и остальные (восстановить шаблон).</summary>
        public static string FromFieldText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string t = StripField(text, PropNet, Net);
            t = StripField(t, PropSeg, Seg);
            t = StripField(t, PropTol, Tol);
            t = StripField(t, PropType, Type);
            return t;
        }

        static string StripField(string text, string prop, string code)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(prop)) return text;
            string needle = "CustomDP." + prop;
            int i = 0;
            var sb = new System.Text.StringBuilder();
            while (i < text.Length)
            {
                int hit = text.IndexOf(needle, i, StringComparison.OrdinalIgnoreCase);
                if (hit < 0)
                {
                    sb.Append(text, i, text.Length - i);
                    break;
                }
                int lt = text.LastIndexOf("%<", hit, StringComparison.Ordinal);
                int gt = text.IndexOf(">%", hit, StringComparison.Ordinal);
                if (lt >= i && gt > hit)
                {
                    sb.Append(text, i, lt - i);
                    sb.Append(code);
                    i = gt + 2;
                }
                else
                {
                    sb.Append(text, i, hit + needle.Length - i);
                    i = hit + needle.Length;
                }
            }
            return sb.ToString();
        }

        /// <summary>Уникальные имена через «; ». Пример: 40-41-42; 67-68.</summary>
        public static string JoinParts(IList<string> parts)
        {
            if (parts == null || parts.Count == 0) return "";
            var seen = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                string s = parts[i];
                if (string.IsNullOrWhiteSpace(s)) continue;
                s = s.Trim();
                bool dup = false;
                for (int j = 0; j < seen.Count; j++)
                {
                    if (string.Equals(seen[j], s, StringComparison.OrdinalIgnoreCase))
                    { dup = true; break; }
                }
                if (!dup) seen.Add(s);
            }
            if (seen.Count == 0) return "";
            return string.Join("; ", seen.ToArray());
        }

        public static string TypeNameMany(IList<string> nets)
        {
            bool water = false, sewer = false;
            if (nets != null)
            {
                for (int i = 0; i < nets.Count; i++)
                {
                    if (IsWater(nets[i])) water = true;
                    if (IsSewer(nets[i])) sewer = true;
                }
            }
            if (water && sewer) return "водоснабжения; канализации";
            if (water) return "водоснабжения";
            if (sewer) return "канализации";
            return "";
        }

        public static string TolTextMany(IList<string> nets)
        {
            bool water = false, sewer = false;
            if (nets != null)
            {
                for (int i = 0; i < nets.Count; i++)
                {
                    if (IsWater(nets[i])) water = true;
                    if (IsSewer(nets[i])) sewer = true;
                }
            }
            if (water && !sewer) return TolText("В1");
            if (sewer && !water) return TolText("К1");
            if (water && sewer) return TolText("В1") + "\\P\\P" + TolText("К1");
            return "";
        }

        public static string TypeName(string net)
        {
            if (IsWater(net)) return "водоснабжения";
            if (IsSewer(net)) return "канализации";
            return "";
        }

        public static string TolText(string net)
        {
            if (IsWater(net))
            {
                return "Допустимые отклонения:\\P"
                    + "(СП 129.13330.2019)\\P"
                    + "п. 6.1.6 Максимальные отклонения от проектного положения:\\P"
                    + "Напорные трубопроводы:\\P"
                    + "  -  ось трубопровода в плане \\U+00B1100мм\\P"
                    + "  -  отметки верха трубопровода \\U+00B130мм";
            }
            if (IsSewer(net))
            {
                return "Допустимые отклонения:\\P"
                    + "(СП 129.13330.2019)\\P"
                    + "п. 6.1.6 Максимальные отклонения от проектного положения:\\P"
                    + "Безнапорные трубопроводы:\\P"
                    + "  -  отметки лотков \\U+00B15мм";
            }
            return "";
        }

        public static bool IsWater(string net)
        {
            return MatchNet(net, "В1", "В2", "B1", "B2");
        }

        public static bool IsSewer(string net)
        {
            return MatchNet(net, "К1", "К2", "K1", "K2");
        }

        static bool MatchNet(string net, params string[] keys)
        {
            if (string.IsNullOrEmpty(net) || keys == null) return false;
            string n = net.ToUpperInvariant();
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i].ToUpperInvariant();
                if (n.StartsWith(k, StringComparison.Ordinal) || n.EndsWith(k, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static string ReplaceAll(string text, string old, string neu)
        {
            if (string.IsNullOrEmpty(old) || text.IndexOf(old, StringComparison.Ordinal) < 0)
                return text;
            return text.Replace(old, neu ?? "");
        }
    }
}

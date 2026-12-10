using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Nvk.Core
{
    /// <summary>
    /// Примечания листов колодцев. Несколько текстовых вариантов
    /// в папке профиля, одни на все чертежи и сеансы.
    /// </summary>
    public static class WellNotes
    {
        public const string DefaultName = "Колодцы";
        public const string ShortName = "Кратко";
        const string ActiveFile = "active.txt";

        public const string DefaultBody =
            "Примечание:\n" +
            "1. Система координат - МСК-74.\n" +
            "  Система высот - Балтийская 1977г.\n" +
            "2. Съемка произведена тахеометром Leica FlexLine\n" +
            "TS07 2\" R500 Arctic, заводской №L252576277,\n" +
            "свидетельство о поверке №С-ЕВЕ/29-09-2025/469334494\n" +
            "до 28.09.2026г., от пунктов ГРО: ГРО-6, ГРО-7, ГРО-12.\n" +
            "3. Съемка оформлена по ГОСТ Р51872-2024 \"ДОКУМЕНТАЦИЯ\n" +
            "ИСПОЛНИТЕЛЬНАЯ ГЕОДЕЗИЧЕСКАЯ\"\n" +
            "Работы выполнены по СП 126.13330.2017 \"ГЕОДЕЗИЧЕСКИЕ РАБОТЫ В\n" +
            "СТРОИТЕЛЬСТВЕ\"\n" +
            "Допустимые отклонения:\n" +
            "СП45.13330.2017 Приложение М табл. М.1 п.15\n" +
            "Отклонения геометрических размеров насыпей;\n" +
            "-ширины насыпей по верху и по низу ±15см\n" +
            "-отметок поверхностей насыпей ±5см\n";

        public const string ShortBody =
            "Примечание:\n" +
            "1. Система координат - МСК-74.\n" +
            "  Система высот - Балтийская 1977г.\n";

        public static void Ensure(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var names = Names(dir);
            if (names.Count == 0)
            {
                Write(dir, DefaultName, DefaultBody);
                Write(dir, ShortName, ShortBody);
                WriteActive(dir, DefaultName);
                return;
            }
            string active = ReadActive(dir);
            if (string.IsNullOrEmpty(active) || !names.Exists(n => Same(n, active)))
                WriteActive(dir, names[0]);
        }

        public static List<string> Names(string dir)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            string[] files = Directory.GetFiles(dir, "*.txt");
            for (int i = 0; i < files.Length; i++)
            {
                string file = Path.GetFileName(files[i]);
                if (Same(file, ActiveFile)) continue;
                string name = Path.GetFileNameWithoutExtension(files[i]);
                if (string.IsNullOrWhiteSpace(name)) continue;
                list.Add(name.Trim());
            }
            list.Sort(StringComparer.CurrentCultureIgnoreCase);
            return list;
        }

        public static string ActiveName(string dir)
        {
            Ensure(dir);
            var names = Names(dir);
            string active = ReadActive(dir);
            for (int i = 0; i < names.Count; i++)
                if (Same(names[i], active)) return names[i];
            return names.Count > 0 ? names[0] : DefaultName;
        }

        public static void SetActive(string dir, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            Ensure(dir);
            string clean = Safe(name);
            if (!File.Exists(PathOf(dir, clean))) return;
            WriteActive(dir, clean);
        }

        public static string Body(string dir)
        {
            return BodyOf(dir, ActiveName(dir));
        }

        public static string BodyOf(string dir, string name)
        {
            string path = PathOf(dir, name);
            if (!File.Exists(path)) return "";
            return File.ReadAllText(path, Encoding.UTF8);
        }

        public static string PathOf(string dir, string name)
        {
            return Path.Combine(dir ?? "", Safe(name) + ".txt");
        }

        /// <summary>Копия текущего текста под новым именем. Она становится выбранной.</summary>
        public static string AddCopy(string dir)
        {
            Ensure(dir);
            string body = Body(dir);
            string name = "Примечание 2";
            for (int n = 2; n < 200; n++)
            {
                name = "Примечание " + n.ToString();
                if (!File.Exists(PathOf(dir, name))) break;
            }
            Write(dir, name, body);
            WriteActive(dir, name);
            return name;
        }

        /// <summary>Тело файла в содержимое MText: перевод строки — \P.</summary>
        public static string ToMText(string body)
        {
            if (string.IsNullOrEmpty(body)) return "";
            var sb = new StringBuilder(body.Length + 8);
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (c == '\r') continue;
                if (c == '\n')
                {
                    sb.Append("\\P");
                    continue;
                }
                if (c == '\\' || c == '{' || c == '}') sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }

        static void Write(string dir, string name, string body)
        {
            File.WriteAllText(PathOf(dir, name), body ?? "", new UTF8Encoding(true));
        }

        static void WriteActive(string dir, string name)
        {
            File.WriteAllText(Path.Combine(dir, ActiveFile), Safe(name), new UTF8Encoding(true));
        }

        static string ReadActive(string dir)
        {
            string path = Path.Combine(dir, ActiveFile);
            if (!File.Exists(path)) return "";
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text == null) return "";
            text = text.Trim();
            if (text.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(0, text.Length - 4);
            return text.Trim();
        }

        static string Safe(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return DefaultName;
            name = name.Trim();
            char[] bad = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool skip = false;
                for (int k = 0; k < bad.Length; k++)
                    if (c == bad[k]) { skip = true; break; }
                sb.Append(skip ? '_' : c);
            }
            string s = sb.ToString().Trim();
            if (s.Length == 0 || Same(s, "active")) return DefaultName;
            return s;
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}

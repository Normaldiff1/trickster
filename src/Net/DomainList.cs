using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Пользовательский домен: приводит ввод (URL, порт, путь, звёздочку, регистр, точку в конце) к имени хоста,
    /// отсекает то, что нельзя отдавать движку: IP-адреса, односложные имена и публичные суффиксы — иначе одна
    /// запись вроде «com» перехватила бы целую зону. Живёт отдельно от UI, чтобы правила проверялись офлайн.
    /// </summary>
    internal static class DomainList
    {
        /// <summary>Публичные суффиксы: их нельзя добавлять целиком (перехватили бы чужие сайты).</summary>
        private static readonly string[] PublicSuffixes = new string[]
        {
            // национальные зоны второго уровня
            "co.uk", "org.uk", "ac.uk", "gov.uk", "com.au", "net.au", "org.au", "co.nz",
            "com.br", "com.tr", "com.cn", "com.tw", "com.hk", "com.sg", "co.jp", "co.kr",
            "co.in", "co.za", "com.ua", "com.pl", "co.il", "com.mx", "com.ar", "com.pe",
            "com.ru", "org.ru", "net.ru", "pp.ru", "msk.ru", "spb.ru",
            "com.by", "com.kz", "com.am", "com.ge", "com.az", "com.uz", "com.kg",
            // частные суффиксы, которые ведут себя как зона: один сайт — много чужих поддоменов
            "github.io", "gitlab.io", "blogspot.com", "appspot.com", "pages.dev",
            "vercel.app", "netlify.app", "herokuapp.com", "web.app", "firebaseapp.com",
            "azurewebsites.net", "cloudfront.net", "onrender.com", "workers.dev", "glitch.me"
        };

        /// <summary>Приводит ввод пользователя к домену. false — вернули причину в error, domain == null.</summary>
        public static bool TryNormalize(string raw, out string domain, out string error)
        {
            domain = null;
            error = null;
            if (raw == null) { error = "пустое значение"; return false; }
            string s = raw.Trim();
            if (s.Length == 0) { error = "пустое значение"; return false; }
            if (s.Length > 2048) { error = "слишком длинная строка"; return false; }

            int scheme = s.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0) s = s.Substring(scheme + 3);
            int cut = s.IndexOfAny(new char[] { '/', '\\', '?', '#' });
            if (cut >= 0) s = s.Substring(0, cut);
            int at = s.LastIndexOf('@');
            if (at >= 0) s = s.Substring(at + 1);
            if (s.StartsWith("*.", StringComparison.Ordinal)) s = s.Substring(2);
            else if (s.StartsWith(".", StringComparison.Ordinal)) s = s.Substring(1);
            int colon = s.IndexOf(':');
            if (colon >= 0) s = s.Substring(0, colon);
            s = s.Trim().TrimEnd('.');
            if (s.Length == 0) { error = "не похоже на домен"; return false; }
            if (s.IndexOf('*') >= 0) { error = "шаблоны со звёздочкой не поддерживаются"; return false; }

            s = s.ToLowerInvariant();
            foreach (char c in s)
            {
                if (c == '.' || c == '-') continue;
                if (char.IsLetterOrDigit(c)) continue;
                error = "в домене есть недопустимый символ «" + c + "»";
                return false;
            }

            string ascii;
            try { ascii = new IdnMapping().GetAscii(s); }
            catch (ArgumentException) { error = "некорректное имя домена"; return false; }

            if (ascii.Length > 253) { error = "домен длиннее 253 символов"; return false; }
            IPAddress ip;
            if (IPAddress.TryParse(ascii, out ip)) { error = "это IP-адрес, а не домен"; return false; }

            string[] labels = ascii.Split('.');
            if (labels.Length < 2) { error = "нужен домен с зоной, например mega.co.nz"; return false; }
            foreach (string label in labels)
            {
                if (label.Length == 0) { error = "пустая часть домена (две точки подряд)"; return false; }
                if (label.Length > 63) { error = "часть домена длиннее 63 символов"; return false; }
                if (label[0] == '-' || label[label.Length - 1] == '-')
                { error = "часть домена начинается или кончается дефисом"; return false; }
            }

            string zone = labels[labels.Length - 1];
            if (zone.Length < 2) { error = "зона домена слишком короткая"; return false; }
            bool zoneHasLetter = false;
            foreach (char c in zone) if (c >= 'a' && c <= 'z') zoneHasLetter = true;
            if (!zoneHasLetter) { error = "зона домена должна содержать буквы"; return false; }

            foreach (string suffix in PublicSuffixes)
            {
                if (string.Equals(ascii, suffix, StringComparison.Ordinal))
                { error = "«" + suffix + "» — публичный суффикс, а не сайт"; return false; }
            }

            domain = ascii;
            return true;
        }

        /// <summary>Ищет домен среди строк списка; возвращает совпавшую строку или null.</summary>
        public static string FindInLines(IEnumerable<string> lines, string domain)
        {
            if (lines == null || domain == null) return null;
            foreach (string raw in lines)
            {
                string line = EntryHost(raw);
                if (line == null) continue;
                if (string.Equals(line, domain, StringComparison.OrdinalIgnoreCase)) return line;
            }
            return null;
        }

        /// <summary>
        /// Запись, которая уже покрывает домен: сам домен или его родитель.
        /// `example.com` покрывает `www.example.com`, но не `notexample.com`.
        /// </summary>
        public static string FindCovering(IEnumerable<string> lines, string domain)
        {
            if (lines == null || domain == null) return null;
            string best = null;
            foreach (string raw in lines)
            {
                string line = EntryHost(raw);
                if (line == null) continue;
                if (!HostMatches(domain, line)) continue;
                if (best == null || line.Length < best.Length) best = line;
            }
            return best;
        }

        /// <summary>Строка списка без комментария, хвоста и zapret-префикса; null — не запись.</summary>
        public static string EntryHost(string raw)
        {
            if (raw == null) return null;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') return null;
            int sp = line.IndexOfAny(new char[] { ' ', '\t' });
            if (sp > 0) line = line.Substring(0, sp);
            if (line.StartsWith("^", StringComparison.Ordinal)) line = line.Substring(1);
            if (line.StartsWith("*.", StringComparison.Ordinal)) line = line.Substring(2);
            else if (line.StartsWith(".", StringComparison.Ordinal)) line = line.Substring(1);
            line = line.TrimEnd('.');
            return line.Length == 0 ? null : line;
        }

        /// <summary>Запись для списка: `^домен` — так и zapret, и Трикстер понимают её как «домен + поддомены».</summary>
        public static string ToTargetEntry(string domain)
        {
            return "^" + domain;
        }

        /// <summary>Явно ли запись распространяется на поддомены: `^домен`, `*.домен`.</summary>
        public static bool CoversSubdomains(string raw)
        {
            string line = (raw ?? "").Trim();
            return line.StartsWith("^", StringComparison.Ordinal) || line.StartsWith("*.", StringComparison.Ordinal);
        }

        /// <summary>Совпадает ли хост с записью списка: сам хост или его поддомен (без ложного «notexample.com»).</summary>
        public static bool HostMatches(string host, string entry)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(entry)) return false;
            if (string.Equals(host, entry, StringComparison.OrdinalIgnoreCase)) return true;
            if (host.Length <= entry.Length) return false;
            if (!host.EndsWith("." + entry, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>Текст файла с добавленной строкой: завершает файл переводом строки, пустых строк не плодит.</summary>
        public static string AppendLine(string existing, string domain)
        {
            string text = existing == null ? "" : existing.Replace("\r\n", "\n");
            if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal)) text += "\n";
            return text + domain + "\n";
        }

        /// <summary>
        /// Объединение двух копий списка по нормализованному имени: строки primary идут первыми,
        /// из secondary добавляется только то, чего там нет. Комментарии сохраняются один раз.
        /// Нужно, чтобы живой файл и пользовательский снимок не теряли записи друг друга.
        /// </summary>
        public static string MergeLines(string primary, string secondary)
        {
            List<string> result = new List<string>();
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> comments = new HashSet<string>(StringComparer.Ordinal);
            MergeInto(result, index, comments, primary);
            MergeInto(result, index, comments, secondary);
            if (result.Count == 0) return "";
            return string.Join("\n", result.ToArray()) + "\n";
        }

        private static void MergeInto(List<string> result, Dictionary<string, int> index,
                                      HashSet<string> comments, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string host = EntryHost(line);
                if (host == null)
                {
                    if (comments.Add(line)) result.Add(line);
                    continue;
                }
                int at;
                if (!index.TryGetValue(host, out at))
                {
                    index[host] = result.Count;
                    result.Add(line);
                    continue;
                }
                // `^домен` сильнее голой записи: при объединении копий покрытие поддоменов теряться не должно
                if (!CoversSubdomains(result[at]) && CoversSubdomains(line)) result[at] = line;
            }
        }

        /// <summary>Сколько содержательных строк в тексте списка (комментарии и пустые не считаются).</summary>
        public static int CountDomains(string text)
        {
            if (text == null) return 0;
            int n = 0;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                n++;
            }
            return n;
        }
    }
}
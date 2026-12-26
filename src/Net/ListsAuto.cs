using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Чистые функции автообновления списков из Flowseal: проверка скачанного, разбор hosts,
    /// дополнение doh-hosts.txt / doh-pins.txt без потери чужих строк. Вынесены из UI,
    /// чтобы правила проверялись офлайн в --selftest.
    /// </summary>
    internal static class ListsAuto
    {
        /// <summary>Похож ли текст на список доменов или CIDR; lines — число содержательных строк.</summary>
        public static bool LooksLikeList(string text, bool cidr, int minLines, out int lines)
        {
            lines = 0;
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') >= 0 || text.IndexOf('\0') >= 0) return false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                if (line.Length > 255) return false;
                if (cidr)
                {
                    int slash = line.IndexOf('/');
                    if (slash <= 0 || slash != line.LastIndexOf('/') || slash == line.Length - 1) return false;
                    string addrPart = line.Substring(0, slash);
                    if (addrPart.IndexOf('.') < 0 && addrPart.IndexOf(':') < 0) return false;
                    IPAddress addr;
                    if (!IPAddress.TryParse(addrPart, out addr)) return false;
                    int prefix;
                    int maxPrefix = addr.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
                    if (!int.TryParse(line.Substring(slash + 1), out prefix) || prefix < 0 || prefix > maxPrefix) return false;
                }
                else
                {
                    foreach (char ch in line)
                        if (char.IsWhiteSpace(ch) || ch == '<' || ch == '>' || ch == '"' || ch == '\\' || ch == ';' || ch == '|')
                            return false;
                    string host = line.StartsWith("^", StringComparison.Ordinal) ? line.Substring(1) : line;
                    if (host.StartsWith("*.", StringComparison.Ordinal)) host = host.Substring(2);
                    if (host.Length == 0 || host.IndexOf('.') < 0) return false;
                    foreach (char ch in host)
                        if (!(char.IsLetterOrDigit(ch) || ch == '.' || ch == '-' || ch == '_' || ch == '*')) return false;
                }
                lines++;
            }
            return lines >= minLines;
        }

        /// <summary>Единый вид текста для сравнения и записи: LF, без хвостовых пустых строк, один перевод строки в конце.</summary>
        public static string Normalize(string text)
        {
            if (text == null) return "";
            string s = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n', ' ', '\t');
            return s.Length == 0 ? "" : s + "\n";
        }

        /// <summary>Разбор hosts-файла: домен → IPv4-адреса в порядке появления. count — число принятых строк.</summary>
        public static Dictionary<string, List<string>> ParseHosts(string text, out int count)
        {
            Dictionary<string, List<string>> map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            count = 0;
            if (string.IsNullOrEmpty(text)) return map;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                IPAddress ip;
                if (!IPAddress.TryParse(parts[0], out ip) || ip.AddressFamily != AddressFamily.InterNetwork) continue;
                string addr = ip.ToString();
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("#", StringComparison.Ordinal) || parts[i].StartsWith(";", StringComparison.Ordinal)) break;
                    string host = parts[i].Trim().ToLowerInvariant();
                    if (!IsHostName(host)) continue;
                    List<string> ips;
                    if (!map.TryGetValue(host, out ips)) { ips = new List<string>(); map[host] = ips; }
                    if (!ips.Contains(addr)) ips.Add(addr);
                    count++;
                }
            }
            return map;
        }

        private static bool IsHostName(string host)
        {
            if (string.IsNullOrEmpty(host) || host.Length > 253 || host.IndexOf('.') < 0) return false;
            foreach (char ch in host)
                if (!(char.IsLetterOrDigit(ch) || ch == '.' || ch == '-' || ch == '_')) return false;
            return true;
        }

        /// <summary>Дополняет doh-hosts.txt недостающими доменами; существующие строки и комментарии не трогает.</summary>
        public static string MergeDohHosts(string current, IEnumerable<string> domains, out int added)
        {
            added = 0;
            string text = current ?? "";
            HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                have.Add(line);
            }
            StringBuilder sb = null;
            foreach (string d in domains)
            {
                string host = (d ?? "").Trim().ToLowerInvariant();
                if (host.Length == 0 || have.Contains(host)) continue;
                if (sb == null) sb = new StringBuilder();
                sb.Append(host).Append("\n");
                have.Add(host);
                added++;
            }
            if (sb == null) return text;
            string head = text.Replace("\r\n", "\n");
            if (head.Length > 0 && !head.EndsWith("\n", StringComparison.Ordinal)) head += "\n";
            return head + sb.ToString();
        }

        /// <summary>Дополняет doh-pins.txt адресами из hosts: существующим доменам дописывает новые IP,
        /// новые домены добавляет строками «домен=ip1,ip2». Комментарии и порядок строк сохраняются.</summary>
        public static string MergeDohPins(string current, Dictionary<string, List<string>> pins, out int addedDomains, out int addedIps)
        {
            addedDomains = 0;
            addedIps = 0;
            List<string> lines = new List<string>();
            Dictionary<string, int> where = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> origHosts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string text = current ?? "";
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string t = raw.Trim();
                if (t.Length > 0 && !t.StartsWith("#", StringComparison.Ordinal))
                {
                    int eq = t.IndexOf('=');
                    if (eq > 0)
                    {
                        string host = t.Substring(0, eq).Trim();
                        if (host.Length > 0 && !where.ContainsKey(host))
                        {
                            where[host] = lines.Count;
                            origHosts[host] = host;
                        }
                    }
                }
                lines.Add(raw);
            }
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            if (pins == null) return lines.Count == 0 ? "" : string.Join("\n", lines.ToArray()) + "\n";
            foreach (KeyValuePair<string, List<string>> kv in pins)
            {
                string host = (kv.Key ?? "").Trim().ToLowerInvariant();
                if (host.Length == 0 || kv.Value == null) continue;
                int at;
                if (where.TryGetValue(host, out at))
                {
                    string t = lines[at].Trim();
                    string comment = "";
                    int hash = t.IndexOf('#');
                    if (hash >= 0) { comment = t.Substring(hash).TrimEnd(); t = t.Substring(0, hash).TrimEnd(); }
                    int eq = t.IndexOf('=');
                    string right = eq >= 0 ? t.Substring(eq + 1) : "";
                    List<string> ips = new List<string>();
                    foreach (string ip in right.Split(new char[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        IPAddress parsed;
                        if (ip.Length > 15 || !IPAddress.TryParse(ip, out parsed) || parsed.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (!ips.Contains(ip)) ips.Add(ip);
                    }
                    bool changed = false;
                    foreach (string ip in kv.Value)
                    {
                        if (ips.Contains(ip)) continue;
                        ips.Add(ip);
                        addedIps++;
                        changed = true;
                    }
                    if (changed) lines[at] = origHosts[host] + "=" + string.Join(",", ips.ToArray()) + (comment.Length > 0 ? " " + comment : "");
                }
                else
                {
                    List<string> ips = new List<string>();
                    foreach (string ip in kv.Value) if (!ips.Contains(ip)) ips.Add(ip);
                    if (ips.Count == 0) continue;
                    where[host] = lines.Count;
                    origHosts[host] = host;
                    lines.Add(host + "=" + string.Join(",", ips.ToArray()));
                    addedDomains++;
                    addedIps += ips.Count;
                }
            }
            return lines.Count == 0 ? "" : string.Join("\n", lines.ToArray()) + "\n";
        }

        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>Офлайн-проверка для --selftest. null — всё в порядке, иначе описание сломанного места.</summary>
        public static string SelfCheck()
        {
            int n;
            if (!LooksLikeList("^dns.google\ncloudflare-ech.com\nyoutube.com\n", false, 3, out n) || n != 3) return "домены не приняты";
            if (LooksLikeList("<html><body>404</body></html>", false, 1, out n)) return "HTML принят за список доменов";
            if (LooksLikeList("a.com\nb.com\n", false, 3, out n)) return "слишком короткий список принят";
            if (LooksLikeList("bad line.com\nexample.com\nx.com\n", false, 2, out n)) return "строка с пробелом принята";
            if (LooksLikeList("dns.google\n", true, 1, out n)) return "домен принят за CIDR";
            if (!LooksLikeList("1.0.0.0/24\n2c0f:f7f8::/32\n::/128\n", true, 3, out n) || n != 3) return "CIDR не приняты";
            if (LooksLikeList("1.0.0.0/33\n2.0.0.0/8\n3.0.0.0/8\n", true, 3, out n)) return "CIDR с префиксом 33 принят";
            if (LooksLikeList("..../32\naaaa/32\n1.2.3.999/24\n", true, 1, out n)) return "CIDR с недопустимым адресом принят";

            int count;
            Dictionary<string, List<string>> hosts = ParseHosts(
                "# c\n149.154.167.220 t.me\n149.154.167.220 api.telegram.org\n162.159.138.232 discord.com\n162.159.137.232 discord.com\n::1 bad.host\n1.2.3.4\n", out count);
            if (count != 4 || hosts.Count != 3) return "hosts разобран неверно: строк " + count + ", доменов " + hosts.Count;
            if (hosts["discord.com"].Count != 2 || hosts["discord.com"][1] != "162.159.137.232") return "адреса discord.com не в порядке";
            Dictionary<string, List<string>> commented = ParseHosts("1.2.3.4 example.com # reserve fake.example\n", out count);
            if (count != 1 || commented.Count != 1 || commented.ContainsKey("fake.example")) return "hosts: комментарий после адреса принят за домен";

            int added;
            string curHosts = "# шапка\nyoutube.com\nvk.com";
            string mh = MergeDohHosts(curHosts, new string[] { "youtube.com", "t.me", "discord.com", "t.me" }, out added);
            if (added != 2) return "добавлено доменов " + added + " вместо 2";
            if (!mh.StartsWith("# шапка\nyoutube.com\nvk.com\n", StringComparison.Ordinal) || mh.IndexOf("\nt.me\ndiscord.com\n", StringComparison.Ordinal) < 0)
                return "doh-hosts: результат не тот: " + mh;
            string same = MergeDohHosts(mh, new string[] { "youtube.com", "t.me" }, out added);
            if (added != 0 || same != mh) return "doh-hosts: повторное добавление изменило файл";

            int addDom, addIp;
            string curPins = "# c\nmedia.discordapp.net=1.1.1.1\nt.me=149.154.167.220,10.0.0.1";
            Dictionary<string, List<string>> pinMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            pinMap["t.me"] = new List<string>(new string[] { "149.154.167.220", "10.0.0.2" });
            pinMap["discord.com"] = new List<string>(new string[] { "162.159.138.232", "162.159.137.232" });
            string mp = MergeDohPins(curPins, pinMap, out addDom, out addIp);
            string[] ml = mp.Split('\n');
            if (addDom != 1 || addIp != 3) return "doh-pins: добавлено доменов " + addDom + ", адресов " + addIp;
            if (ml.Length < 4 || ml[0] != "# c" || ml[1] != "media.discordapp.net=1.1.1.1") return "doh-pins: чужие строки изменились";
            if (ml[2] != "t.me=149.154.167.220,10.0.0.1,10.0.0.2") return "doh-pins: существующая строка не дополнена: " + ml[2];
            if (ml[3] != "discord.com=162.159.138.232,162.159.137.232") return "doh-pins: новый домен не добавлен: " + ml[3];
            MergeDohPins(mp, pinMap, out addDom, out addIp);
            if (addDom != 0 || addIp != 0) return "doh-pins: повторное добавление не идемпотентно";
            Dictionary<string, List<string>> pinCase = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            pinCase["a.com"] = new List<string>(new string[] { "3.3.3.3" });
            string mpCase = MergeDohPins("A.COM=1.1.1.1 # old 2.2.2.2\n", pinCase, out addDom, out addIp);
            if (addDom != 0 || addIp != 1 || mpCase != "A.COM=1.1.1.1,3.3.3.3 # old 2.2.2.2\n") return "doh-pins: комментарий или регистр имени потеряны: " + mpCase;

            if (Sha256Hex(Encoding.ASCII.GetBytes("abc")) != "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") return "SHA-256 не совпал с эталоном";
            return null;
        }
    }
}

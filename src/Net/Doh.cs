using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Security;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{

    /// <summary>DNS-over-HTTPS: Cloudflare, если не ответил — Google.</summary>
    internal static class Doh
    {
        private static readonly Dictionary<string, string[]> Cache = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> CacheAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Шаблоны DoH-серверов; {0} — имя домена. Порядок = порядок попыток.</summary>
        public static string[] Servers = new string[]
        {
            "https://cloudflare-dns.com/dns-query?name={0}&type=A",
            "https://dns.google/resolve?name={0}&type=A"
        };

        public static string[] Resolve(string host)
        {
            lock (Cache)
            {
                string[] c;
                DateTime at;
                if (Cache.TryGetValue(host, out c) && CacheAt.TryGetValue(host, out at) &&
                    (DateTime.UtcNow - at).TotalMinutes < 10) return c;
            }

            // собираем ответы со всех DoH-серверов: нужен запас адресов,
            // потому что часть из них может быть недоступна у провайдера
            List<string> all = new List<string>();
            foreach (string tpl in Servers)
            {
                if (string.IsNullOrEmpty(tpl) || tpl.IndexOf("{0}") < 0) continue;
                string[] res = Query(string.Format(tpl, Uri.EscapeDataString(host)));
                if (res == null) continue;
                foreach (string ip in res) if (!all.Contains(ip)) all.Add(ip);
                if (all.Count >= 8) break;
            }

            string[] result = all.Count > 0 ? all.ToArray() : null;
            if (result != null) lock (Cache) { Cache[host] = result; CacheAt[host] = DateTime.UtcNow; }
            return result;
        }

        /// <summary>Быстрая проверка «адрес вообще отвечает» по TCP.</summary>
        public static bool TcpAlive(string ip, int port, int ms)
        {
            try
            {
                IPAddress a;
                if (!IPAddress.TryParse(ip, out a)) return false;
                System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient();
                try
                {
                    IAsyncResult ar = c.BeginConnect(a, port, null, null);
                    using (WaitHandle wh = ar.AsyncWaitHandle)
                    {
                        if (!wh.WaitOne(ms)) return false;
                    }
                    c.EndConnect(ar);
                    return true;
                }
                finally { try { c.Close(); } catch { } }
            }
            catch { return false; }
        }

        /// <summary>Проверка адреса по TLS: полный хендшейк с проверкой сертификата для указанного SNI.
        /// TCP-соединение может открыться к заблокированному по DPI адресу, а TLS — нет;
        /// Alert или чужой сертификат «живым» не считаются.</summary>
        public static bool TlsAlive(string ip, int port, int ms, string sni)
        {
            try
            {
                IPAddress a;
                if (!IPAddress.TryParse(ip, out a)) return false;
                Stopwatch sw = Stopwatch.StartNew();
                System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient();
                try
                {
                    IAsyncResult ar = c.BeginConnect(a, port, null, null);
                    using (WaitHandle wh = ar.AsyncWaitHandle)
                    {
                        if (!wh.WaitOne(ms)) return false;
                    }
                    c.EndConnect(ar);
                    int left = ms - (int)sw.ElapsedMilliseconds;
                    if (left <= 0) return false;
                    SslProtocols protos = SslProtocols.Tls12;
                    try { protos = (SslProtocols)((int)protos | 12288); } catch { }
                    using (SslStream ssl = new SslStream(c.GetStream(), false))
                    {
                        // проверка сертификата штатная: MITM/чужой сервер не должен считаться живым
                        IAsyncResult auth = ssl.BeginAuthenticateAsClient(sni ?? "", null, protos, false, null, null);
                        using (WaitHandle wh2 = auth.AsyncWaitHandle)
                        {
                            if (!wh2.WaitOne(left)) return false;
                        }
                        ssl.EndAuthenticateAsClient(auth);
                        return ssl.IsAuthenticated;
                    }
                }
                finally { try { c.Close(); } catch { } }
            }
            catch { return false; }
        }

        /// <summary>Живые адреса из списка (параллельно), не больше max. Для порта 443 — TLS-проба
        /// с SNI и проверкой сертификата именно запрошенного имени.</summary>
        public static List<string> AliveIps(string[] ips, int port, int ms, int max, string sni)
        {
            List<string> alive = new List<string>();
            if (ips == null || ips.Length == 0 || max <= 0) return alive;
            bool[] okArr = new bool[ips.Length];
            List<Task> tasks = new List<Task>();
            for (int i = 0; i < ips.Length; i++)
            {
                int idx = i;
                tasks.Add(Task.Factory.StartNew(delegate
                {
                    okArr[idx] = port == 443 ? TlsAlive(ips[idx], port, ms, sni) : TcpAlive(ips[idx], port, ms);
                }));
            }
            try { Task.WaitAll(tasks.ToArray(), ms * 2 + 3000); } catch { }
            for (int i = 0; i < ips.Length; i++)
            {
                if (!okArr[i]) continue;
                alive.Add(ips[i]);
                if (alive.Count >= max) break;
            }
            return alive;
        }

        public static void ClearCache() { lock (Cache) { Cache.Clear(); CacheAt.Clear(); } }

        private static string[] Query(string url)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Accept = "application/dns-json";
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                req.UserAgent = "Trickster/" + Program.AppVersion;
                using (WebResponse resp = req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    List<string> ips = new List<string>();
                    foreach (Match m in Regex.Matches(json, "\"type\"\\s*:\\s*1\\b[^}]*?\"data\"\\s*:\\s*\"(\\d+\\.\\d+\\.\\d+\\.\\d+)\""))
                        if (!ips.Contains(m.Groups[1].Value)) ips.Add(m.Groups[1].Value);
                    if (ips.Count == 0)
                        foreach (Match m in Regex.Matches(json, "\"data\"\\s*:\\s*\"(\\d+\\.\\d+\\.\\d+\\.\\d+)\""))
                            if (!ips.Contains(m.Groups[1].Value)) ips.Add(m.Groups[1].Value);
                    return ips.ToArray();
                }
            }
            catch { return null; }
        }
    }
}

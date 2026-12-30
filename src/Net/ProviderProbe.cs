using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Trickster
{
    // ------------------------------------------------------------ проба провайдера
    //
    // Что именно блокируется на текущем подключении: для каждого домена — адреса из системного
    // DNS против DoH, TCP 443 и TLS с нужным SNI. Только измерение: настройки, списки, движок
    // не трогаются. Классификация и разбор DoH — чистые функции, их проверяет --selftest без сети.

    internal sealed class ProviderHostResult
    {
        public string Host = "";
        public string[] SystemIps = new string[0];
        public string[] DohIps = new string[0];
        public string ProbedIp = "";
        public bool TcpOk;
        public long TcpMs;
        public string TcpError = "";
        public bool TlsOk;
        public long TlsMs;
        public string TlsError = "";
        public string Kind = "";          // tls-ok | tls-fail | tcp-fail | dns-fail | cancelled
    }

    internal sealed class ProviderReport
    {
        public string NetKey = "";
        public DateTime When;
        public bool BypassOn;
        public bool Cancelled;
        public readonly List<ProviderHostResult> Hosts = new List<ProviderHostResult>();
    }

    internal static class ProviderProbe
    {
        public static readonly string[] DefaultHosts = new string[]
        {
            "discord.com",
            "gateway.discord.gg",
            "cdn.discordapp.com",
            "media.discordapp.net",
            "www.youtube.com",
            "i.ytimg.com",
            "rr5---sn-ug5onuxaxjvh-n8v6.googlevideo.com",
            "telegram.org",
            "api.telegram.org",
            "instagram.com",
            "x.com",
            "rutracker.org",
            "api.nuget.org",
            "api.deepseek.com"
        };

        private const int DnsTimeoutMs = 5000;
        private const int DohTimeoutMs = 5000;

        /// <summary>Классификация по фактам: есть адреса → TCP → TLS. Чистая функция.</summary>
        public static string Classify(bool hasIps, bool tcpOk, bool tlsOk)
        {
            if (!hasIps) return "dns-fail";
            if (!tcpOk) return "tcp-fail";
            if (!tlsOk) return "tls-fail";
            return "tls-ok";
        }

        /// <summary>IPv4-адреса из ответа DoH (dns-json): только записи type=1.</summary>
        public static string[] ParseDohA(string json)
        {
            List<string> ips = new List<string>();
            if (string.IsNullOrEmpty(json)) return ips.ToArray();
            foreach (Match m in Regex.Matches(json, @"\{[^{}]*\}", RegexOptions.Singleline))
            {
                string obj = m.Value;
                if (!Regex.IsMatch(obj, @"""type""\s*:\s*1\b")) continue;
                Match d = Regex.Match(obj, @"""data""\s*:\s*""([^""]+)""");
                if (!d.Success) continue;
                IPAddress ip;
                if (!IPAddress.TryParse(d.Groups[1].Value, out ip)) continue;
                if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                string s = ip.ToString();
                if (!ips.Contains(s)) ips.Add(s);
            }
            return ips.ToArray();
        }

        public static string[] ResolveSystem(string host, int timeoutMs, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return new string[0];
            try
            {
                // ponytail: Dns.GetHostAddresses не отменяется — ждём не дольше timeoutMs, задача-сирота
                // доигрывает сама (её позднее исключение не наблюдаем; .NET 4.5+ его не роняет)
                Task<string[]> t = Task.Factory.StartNew(delegate
                {
                    List<string> list = new List<string>();
                    foreach (IPAddress a in (TricksterEngine.ResolveHostDirect(host, timeoutMs) ?? new IPAddress[0]))
                        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) list.Add(a.ToString());
                    return list.ToArray();
                });
                if (!t.Wait(timeoutMs) || t.IsFaulted) return new string[0];
                return t.Result;
            }
            catch { return new string[0]; }
        }

        public static string[] ResolveDoh(string host, int timeoutMs, CancellationToken ct)
        {
            string[] servers = new string[]
            {
                "https://cloudflare-dns.com/dns-query?name=" + Uri.EscapeDataString(host) + "&type=A",
                "https://dns.google/resolve?name=" + Uri.EscapeDataString(host) + "&type=A"
            };
            foreach (string url in servers)
            {
                if (ct.IsCancellationRequested) return new string[0];
                HttpWebRequest req = null;
                CancellationTokenRegistration reg = default(CancellationTokenRegistration);
                try
                {
                    req = (HttpWebRequest)WebRequest.Create(url);
                    req.Accept = "application/dns-json";
                    req.Timeout = timeoutMs;
                    req.ReadWriteTimeout = timeoutMs;
                    req.UserAgent = "Trickster-provider-probe";
                    // Отмена закрытия формы прерывает активный HTTP-запрос, а не ждёт таймаут
                    HttpWebRequest captured = req;
                    reg = ct.Register(delegate { try { captured.Abort(); } catch { } });
                    using (WebResponse resp = req.GetResponse())
                    using (System.IO.StreamReader sr = new System.IO.StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string[] ips = ParseDohA(sr.ReadToEnd());
                        if (ips.Length > 0) return ips;
                    }
                }
                catch (WebException wex)
                {
                    // Ответ с HTTP 4xx/5xx приходит в исключении: закрываем, иначе соединение ждёт GC
                    if (wex.Response != null) { try { wex.Response.Close(); } catch { } }
                }
                catch { }
                finally { reg.Dispose(); }
            }
            return new string[0];
        }

        /// <summary>Прервана ли проба на этом хосте: отмена бывает и на TCP, и на TLS.</summary>
        public static bool IsCancelled(ProbeHop h)
        {
            return h != null && (h.TcpFailureKind == 4 || h.TlsFailureKind == 4);
        }

        public static ProviderHostResult ProbeHost(string host, CancellationToken ct)
        {
            ProviderHostResult r = new ProviderHostResult();
            r.Host = host;
            if (ct.IsCancellationRequested) { r.Kind = "cancelled"; return r; }
            r.SystemIps = ResolveSystem(host, DnsTimeoutMs, ct);
            r.DohIps = ResolveDoh(host, DohTimeoutMs, ct);
            if (ct.IsCancellationRequested) { r.Kind = "cancelled"; return r; }
            // Системный DNS — основной путь; если он молчит, пробуем адрес из DoH,
            // иначе блокировку DNS не отличить от блокировки IP.
            string[] probeIps = r.SystemIps.Length > 0 ? r.SystemIps : r.DohIps;
            if (probeIps.Length == 0) { r.Kind = Classify(false, false, false); return r; }
            r.ProbedIp = probeIps[0];
            ProbeHop h = IpSniProbe.ProbeOne(probeIps[0], host, true, ct);
            r.TcpOk = h.TcpOk; r.TcpMs = h.TcpMs; r.TcpError = h.TcpError;
            r.TlsOk = h.TlsOk; r.TlsMs = h.TlsMs; r.TlsError = h.TlsError;
            r.Kind = IsCancelled(h) ? "cancelled" : Classify(true, h.TcpOk, h.TlsOk);
            return r;
        }

        public static ProviderReport Run(string[] hosts, CancellationToken ct)
        {
            ProviderReport rep = new ProviderReport();
            rep.When = DateTime.Now;
            if (hosts == null) return rep;
            foreach (string host in hosts)
            {
                if (ct.IsCancellationRequested) { rep.Cancelled = true; break; }
                ProviderHostResult h = ProbeHost(host, ct);
                rep.Hosts.Add(h);
                if (h.Kind == "cancelled") { rep.Cancelled = true; break; }
            }
            return rep;
        }

        public static string JoinIps(string[] ips)
        {
            if (ips == null || ips.Length == 0) return "нет";
            return string.Join(", ", ips);
        }

        public static bool SameIps(string[] a, string[] b)
        {
            List<string> x = new List<string>(a ?? new string[0]);
            List<string> y = new List<string>(b ?? new string[0]);
            if (x.Count != y.Count) return false;
            x.Sort(StringComparer.Ordinal);
            y.Sort(StringComparer.Ordinal);
            for (int i = 0; i < x.Count; i++) if (!string.Equals(x[i], y[i], StringComparison.Ordinal)) return false;
            return true;
        }

        public static string Summary(ProviderReport rep)
        {
            int ok = 0, tlsFail = 0, tcpFail = 0, dnsFail = 0, cancelled = 0, sysDnsEmpty = 0;
            foreach (ProviderHostResult h in rep.Hosts)
            {
                if (h.Kind == "tls-ok") ok++;
                else if (h.Kind == "tls-fail") tlsFail++;
                else if (h.Kind == "tcp-fail") tcpFail++;
                else if (h.Kind == "dns-fail") dnsFail++;
                else if (h.Kind == "cancelled") cancelled++;
                if (h.Kind != "cancelled" && h.Kind != "dns-fail" && h.SystemIps.Length == 0 && h.DohIps.Length > 0) sysDnsEmpty++;
            }
            string s = "tls-ok " + ok + " · tls-fail " + tlsFail + " · tcp-fail " + tcpFail + " · dns-fail " + dnsFail;
            if (sysDnsEmpty > 0) s += " · системный DNS пуст " + sysDnsEmpty + " (проверен адрес из DoH)";
            if (cancelled > 0) s += " · прервано " + cancelled;
            if (rep.Cancelled) s += " (отчёт неполный)";
            return s;
        }

        public static string BuildMarkdown(ProviderReport rep)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Проба провайдера — " + (string.IsNullOrEmpty(rep.NetKey) ? "сеть не определена" : rep.NetKey));
            sb.AppendLine();
            sb.AppendLine("Дата: " + rep.When.ToString("yyyy-MM-dd HH:mm:ss") +
                " · движок: " + (rep.BypassOn ? "включён (картина с движком)" : "выключен") +
                " · хостов: " + rep.Hosts.Count);
            if (rep.Cancelled) sb.AppendLine("Проба прервана — отчёт неполный.");
            sb.AppendLine();
            sb.AppendLine("| хост | DNS системы | DoH | проверен IP | TCP 443 | TLS | итог |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            foreach (ProviderHostResult h in rep.Hosts)
            {
                string tcp = h.Kind == "dns-fail" ? "—" : (h.TcpOk ? "ok, " + h.TcpMs + " мс" : "нет: " + h.TcpError);
                string tls = (h.Kind == "dns-fail" || !h.TcpOk) ? "—" : (h.TlsOk ? "ok, " + h.TlsMs + " мс" : "нет: " + h.TlsError);
                // «проверен адрес из DoH» — только если проверка реально состоялась (отмена до TCP/TLS — не проверен)
                string sys = h.SystemIps.Length == 0 && h.DohIps.Length > 0 && h.Kind != "cancelled" && !string.IsNullOrEmpty(h.ProbedIp)
                    ? "нет (проверен адрес из DoH)" : JoinIps(h.SystemIps);
                sb.AppendLine("| " + Cell(h.Host) + " | " + Cell(sys) + " | " + Cell(JoinIps(h.DohIps)) +
                    " | " + Cell(string.IsNullOrEmpty(h.ProbedIp) ? "—" : h.ProbedIp) +
                    " | " + Cell(tcp) + " | " + Cell(tls) + " | " + Cell(h.Kind) + " |");
            }
            sb.AppendLine();
            sb.AppendLine("Итог: " + Summary(rep));
            sb.AppendLine();
            sb.AppendLine("tls-ok — TCP и TLS проходят; tls-fail — TCP открылся, TLS не завершился (сброс, таймаут, ошибка сертификата или протокола — не обязательно фильтрация по имени);");
            sb.AppendLine("tcp-fail — TCP 443 не открывается (похоже на ограничение по IP); dns-fail — нет адресов ни из системного DNS, ни из DoH.");
            sb.AppendLine("Проверяется только адрес из колонки «проверен IP» (первый из системного DNS, а если он пуст — из DoH).");
            sb.AppendLine("Проба не доказывает причину: один замер, адрес и имя меняются вместе. Для сравнения выключай движок.");
            return sb.ToString();
        }

        private static string Cell(string s)
        {
            if (s == null) return "";
            return s.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }

        public static string SelfTest()
        {
            try
            {
                if (Classify(false, false, false) != "dns-fail") return "provider-probe: FAIL classify dns";
                if (Classify(true, false, false) != "tcp-fail") return "provider-probe: FAIL classify tcp";
                if (Classify(true, true, false) != "tls-fail") return "provider-probe: FAIL classify tls";
                if (Classify(true, true, true) != "tls-ok") return "provider-probe: FAIL classify ok";
                string[] ips = ParseDohA("{\"Status\":0,\"Answer\":[{\"name\":\"a\",\"type\":5,\"data\":\"x\"},{\"name\":\"a\",\"type\":1,\"TTL\":60,\"data\":\"1.2.3.4\"},{\"name\":\"a\",\"type\":1,\"data\":\"1.2.3.4\"}]}");
                if (ips.Length != 1 || ips[0] != "1.2.3.4") return "provider-probe: FAIL doh parse";
                ProviderReport rep = new ProviderReport();
                rep.NetKey = "gw:10.0.0.1"; rep.When = new DateTime(2026, 1, 2, 3, 4, 5); rep.BypassOn = false;
                ProviderHostResult h = new ProviderHostResult();
                h.Host = "example.com"; h.SystemIps = new string[] { "93.184.216.34" }; h.DohIps = new string[] { "93.184.216.34" };
                h.ProbedIp = "93.184.216.34"; h.TcpOk = true; h.TlsOk = false; h.TlsError = "сброс (RST)"; h.Kind = "tls-fail";
                rep.Hosts.Add(h);
                string md = BuildMarkdown(rep);
                if (md.IndexOf("gw:10.0.0.1", StringComparison.Ordinal) < 0 || md.IndexOf("tls-fail", StringComparison.Ordinal) < 0)
                    return "provider-probe: FAIL markdown";
                if (md.IndexOf("| проверен IP |", StringComparison.Ordinal) < 0 ||
                    md.IndexOf("| example.com | 93.184.216.34 | 93.184.216.34 | 93.184.216.34 |", StringComparison.Ordinal) < 0)
                    return "provider-probe: FAIL markdown probed ip";
                if (Summary(rep) != "tls-ok 0 · tls-fail 1 · tcp-fail 0 · dns-fail 0") return "provider-probe: FAIL summary";
                if (!SameIps(new string[] { "1.1.1.1", "2.2.2.2" }, new string[] { "2.2.2.2", "1.1.1.1" })) return "provider-probe: FAIL same ips";
                ProbeHop tcpCancel = new ProbeHop(); tcpCancel.TcpFailureKind = 4;
                ProbeHop tlsCancel = new ProbeHop(); tlsCancel.TcpOk = true; tlsCancel.TlsFailureKind = 4;
                ProbeHop okHop = new ProbeHop(); okHop.TcpOk = true; okHop.TlsOk = true;
                if (!IsCancelled(tcpCancel) || !IsCancelled(tlsCancel) || IsCancelled(okHop) || IsCancelled(null))
                    return "provider-probe: FAIL cancel detection";
                ProviderHostResult noDns = new ProviderHostResult(); noDns.Kind = "tls-ok"; noDns.DohIps = new string[] { "1.2.3.4" };
                ProviderReport rep2 = new ProviderReport(); rep2.Hosts.Add(noDns);
                if (Summary(rep2).IndexOf("системный DNS пуст 1", StringComparison.Ordinal) < 0) return "provider-probe: FAIL dns empty note";
                ProviderHostResult cancelledDoh = new ProviderHostResult(); cancelledDoh.Host = "c.example";
                cancelledDoh.Kind = "cancelled"; cancelledDoh.DohIps = new string[] { "1.2.3.4" };
                ProviderReport rep3 = new ProviderReport(); rep3.Hosts.Add(cancelledDoh);
                if (BuildMarkdown(rep3).IndexOf("проверен адрес из DoH", StringComparison.Ordinal) >= 0)
                    return "provider-probe: FAIL cancelled doh note";
                return "provider-probe: OK (classify, DoH parse, markdown, summary, cancel)";
            }
            catch (Exception ex) { return "provider-probe: FAIL " + ex.Message; }
        }
    }
}

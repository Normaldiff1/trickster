using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        // ------------------------------------------------------- DNS через DoH

        private string[] _dohHosts = DohHosts;
        private bool _autoIp = true;
        private ToggleSwitch _tgAutoIp;
        private System.Windows.Forms.Timer _autoIpTimer;

        /// <summary>Держать ли блок адресов в hosts: DoH-обход или автопоиск рабочих IP.</summary>
        private bool DohHostsWanted { get { return _dohEnabled || _autoIp; } }

        private static readonly string[] DohHosts = new string[]
        {
            "youtube.com", "www.youtube.com", "m.youtube.com", "youtu.be", "i.ytimg.com", "yt3.ggpht.com",
            "googlevideo.com", "redirector.googlevideo.com",
            "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "cdn.discordapp.com",
            "gateway.discord.gg", "media.discordapp.net",
            "google.com", "www.google.com", "gstatic.com", "www.gstatic.com"
        };

        private string DohHostsPath { get { return Path.Combine(_baseDir, "doh-hosts.txt"); } }
        private string DohPinsPath { get { return Path.Combine(_baseDir, "doh-pins.txt"); } }

        /// <summary>Запасные адреса для доменов, у которых ответы DoH провайдер режет по IP.
        /// Формат строки: домен=адрес1,адрес2. Адреса попадают в кандидаты первыми,
        /// но применяются только те, что прошли TLS-пробу на 443.</summary>
        private Dictionary<string, List<string>> LoadDohPins()
        {
            Dictionary<string, List<string>> pins = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(DohPinsPath))
                {
                    StringBuilder t = new StringBuilder();
                    t.AppendLine("# Запасные адреса для hosts: домен=адрес1,адрес2");
                    t.AppendLine("# Нужны, когда провайдер режет по IP единственный адрес из DoH (SNI-трюки тут не помогают).");
                    t.AppendLine("# Каждый адрес проверяется TLS-пробой на 443 (сертификат и SNI домена) — мёртвые не применяются, так что список можно держать с запасом.");
                    t.AppendLine("media.discordapp.net=162.159.137.232,162.159.138.232,162.159.133.233");
                    for (int i = 1; i <= 8; i++)
                        t.AppendLine("images-ext-" + i + ".discordapp.net=162.159.137.232,162.159.138.232,162.159.133.233");
                    File.WriteAllText(DohPinsPath, t.ToString(), new UTF8Encoding(false));
                }
                foreach (string line in File.ReadAllLines(DohPinsPath, Encoding.UTF8))
                {
                    string s = line.Trim();
                    if (s.Length == 0 || s.StartsWith("#")) continue;
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string host = s.Substring(0, eq).Trim();
                    string[] ips = s.Substring(eq + 1).Split(new char[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (host.Length == 0 || ips.Length == 0) continue;
                    if (host.IndexOfAny(new char[] { ' ', '\t', '=' }) >= 0) continue;
                    List<string> good = new List<string>();
                    IPAddress parsed;
                    foreach (string ip in ips)
                        if (ip.Length <= 15 && IPAddress.TryParse(ip, out parsed)) good.Add(ip);
                    if (good.Count > 0) pins[host] = good;
                }
            }
            catch { }
            return pins;
        }
        private string DohServersPath { get { return Path.Combine(_baseDir, "doh-servers.txt"); } }

        /// <summary>Создаёт файлы настроек DoH при первом запуске и подхватывает их.</summary>
        private void EnsureDohFiles()
        {
            try
            {
                Directory.CreateDirectory(_baseDir);

                if (!File.Exists(DohHostsPath))
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("# Домены, которые резолвятся через DoH и попадают в hosts.");
                    sb.AppendLine("# Один домен в строке, # — комментарий. Изменения применяются кнопкой «Применить DNS сейчас».");
                    foreach (string h in _dohHosts) sb.AppendLine(h);
                    File.WriteAllText(DohHostsPath, sb.ToString(), new UTF8Encoding(false));
                }

                if (!File.Exists(DohServersPath))
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("# DoH-серверы в порядке попыток. {0} подставляет имя домена.");
                    foreach (string s in Doh.Servers) sb.AppendLine(s);
                    File.WriteAllText(DohServersPath, sb.ToString(), new UTF8Encoding(false));
                }

                List<string> hosts = new List<string>();
                foreach (string line in File.ReadAllLines(DohHostsPath, Encoding.UTF8))
                {
                    string v = line.Trim();
                    if (v.Length > 0 && !v.StartsWith("#")) hosts.Add(v);
                }
                _dohHosts = hosts.ToArray();

                List<string> servers = new List<string>();
                foreach (string line in File.ReadAllLines(DohServersPath, Encoding.UTF8))
                {
                    string v = line.Trim();
                    if (v.Length > 0 && !v.StartsWith("#") && v.IndexOf("{0}") >= 0) servers.Add(v);
                }
                if (servers.Count > 0) Doh.Servers = servers.ToArray();
            }
            catch (Exception ex)
            {
                Append("DoH: не удалось прочитать настройки — " + ex.Message, Theme.Warn);
            }
        }

        private const string DohBegin = "# >>> trickster-doh";
        private const string DohEnd = "# <<< trickster-doh";

        /// <summary>Вписать адреса из DoH в hosts (с меткой) или убрать их.</summary>
        private readonly object _dohGate = new object();
        private volatile bool _dohApplying;

        private void ApplyDohHosts(bool on)
        {
            // те же действия, но в фоне: резолв доменов может занять десятки секунд
            Task.Factory.StartNew(delegate
            {
                lock (_dohGate)
                {
                    if (_dohApplying) return;             // уже идёт — не правим hosts параллельно
                    _dohApplying = true;
                    try
                    {
                        // задача ждёт lock, пока идёт предыдущая, поэтому состояние берём на момент записи
                        ApplyDohHostsCore(DohHostsWanted);
                    }
                    finally { _dohApplying = false; }
                }
            });
        }

        private void ApplyDohHostsCore(bool on)
        {
            try
            {
                Doh.ClearCache();                          // иначе «Применить сейчас» отдаёт старые адреса
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                                           @"System32\drivers\etc\hosts");
                byte[] rawHosts = File.Exists(path) ? File.ReadAllBytes(path) : new byte[0];
                if (rawHosts.Length >= 2 && ((rawHosts[0] == 0xFF && rawHosts[1] == 0xFE) || (rawHosts[0] == 0xFE && rawHosts[1] == 0xFF)))
                {
                    SetDohState("DNS: hosts в UTF-16 — не правлю, пересохрани в ANSI/UTF-8.", Theme.Err);
                    Append("DNS: hosts в UTF-16 — не правлю.", Theme.Err);
                    return;
                }
                Encoding enc = Encoding.Default;                 // hosts обычно в ANSI
                if (rawHosts.Length >= 3 && rawHosts[0] == 0xEF && rawHosts[1] == 0xBB && rawHosts[2] == 0xBF)
                    enc = new UTF8Encoding(true);                // файл уже в UTF-8 с BOM
                else if (rawHosts.Length > 0 && IsValidUtf8(rawHosts))
                    enc = new UTF8Encoding(false);               // чистый ASCII/UTF-8 — не портим
                List<string> lines = new List<string>();
                if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path, enc));

                // запоминаем адреса из прошлых блоков: если проверка сегодня не удалась,
                // лучше оставить вчерашние живые, чем потерять пиннинг совсем
                Dictionary<string, List<string>> oldMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                {
                    bool inBlock = false;
                    foreach (string l in lines)
                    {
                        string s = l.Trim();
                        if (s == DohBegin) { inBlock = true; continue; }
                        if (s == DohEnd) { inBlock = false; continue; }
                        if (!inBlock || s.Length == 0 || s.StartsWith("#")) continue;
                        string[] parts = s.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 2) continue;
                        List<string> ips;
                        if (!oldMap.TryGetValue(parts[1], out ips)) { ips = new List<string>(); oldMap[parts[1]] = ips; }
                        if (!ips.Contains(parts[0])) ips.Add(parts[0]);
                    }
                }

                // убираем ВСЕ прошлые блоки; потерянный конец считаем «до конца файла»
                int b = lines.FindIndex(delegate(string l) { return l.Trim() == DohBegin; });
                while (b >= 0)
                {
                    int e = lines.FindIndex(b + 1, delegate(string l) { return l.Trim() == DohEnd; });
                    if (e < 0)
                    {
                        // чужой/битый блок: не удаляем хвост файла — иначе снесём записи пользователя
                        SetDohState("DNS: в hosts блок без закрывающего маркера — файл не трогаю.", Theme.Err);
                        Append("DNS: в hosts блок без закрывающего маркера — файл не трогаю. Поправь hosts вручную.", Theme.Err);
                        return;
                    }
                    lines.RemoveRange(b, e - b + 1);
                    b = lines.FindIndex(delegate(string l) { return l.Trim() == DohBegin; });
                }

                int added = 0, skipped = 0;
                List<string> dead = new List<string>();
                if (on)
                {
                    Dictionary<string, List<string>> pins = LoadDohPins();
                    // список хостов перечитываем с диска: его правят кнопкой «Настроить DoH»
                    List<string> hosts = new List<string>();
                    try
                    {
                        if (File.Exists(DohHostsPath))
                            foreach (string line in File.ReadAllLines(DohHostsPath, Encoding.UTF8))
                            {
                                string v = line.Trim();
                                if (v.Length == 0 || v.StartsWith("#")) continue;
                                bool haveIt = false;
                                foreach (string hh in hosts) if (string.Equals(hh, v, StringComparison.OrdinalIgnoreCase)) { haveIt = true; break; }
                                if (!haveIt) hosts.Add(v);
                            }
                    }
                    catch { }
                    if (hosts.Count == 0) hosts.AddRange(_dohHosts);
                    foreach (string ph in pins.Keys)
                    {
                        bool have = false;
                        foreach (string hh in hosts)
                            if (string.Equals(hh, ph, StringComparison.OrdinalIgnoreCase)) { have = true; break; }
                        if (!have) hosts.Add(ph);          // записи из пинов применяются даже без doh-hosts.txt
                    }

                    List<string> block = new List<string>();
                    block.Add(DohBegin);
                    block.Add("# добавлено Trickster " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") +
                              " — выключается тумблером на странице «Настройки»");

                    foreach (string h in hosts)
                    {
                        // домен уже описан в hosts вне нашего блока (в любой позиции строки) — не трогаем
                        bool used = false;
                        foreach (string l in lines)
                        {
                            string s = l.Trim();
                            if (s.Length == 0 || s.StartsWith("#")) continue;
                            string[] parts = s.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int pi = 1; pi < parts.Length; pi++)
                                if (string.Equals(parts[pi], h, StringComparison.OrdinalIgnoreCase)) { used = true; break; }
                            if (used) break;
                        }
                        if (used) { skipped++; continue; }

                        // дубликаты внутри самого файла доменов
                        bool dup = false;
                        foreach (string l in block)
                            if (l.EndsWith("  " + h, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                        if (dup) { skipped++; continue; }

                        // кандидаты: сначала запасные адреса из doh-pins.txt, потом ответы DoH
                        List<string> candidates = new List<string>();
                        List<string> pin;
                        if (pins.TryGetValue(h, out pin))
                            foreach (string ip in pin) if (!candidates.Contains(ip)) candidates.Add(ip);
                        string[] ips = null;
                        try { ips = Doh.Resolve(h); } catch { }
                        if (ips != null) foreach (string ip in ips) if (!candidates.Contains(ip)) candidates.Add(ip);
                        // системный резолвер тоже: DoH у этого провайдера нередко отдаёт мёртвый набор
                        try
                        {
                            foreach (IPAddress a in (TricksterEngine.ResolveHostDirect(h, 3000) ?? new IPAddress[0]))
                                if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !candidates.Contains(a.ToString()))
                                    candidates.Add(a.ToString());
                        }
                        catch { }
                        if (candidates.Count == 0) { skipped++; continue; }

                        // прибиваем только те адреса, которые реально отвечают:
                        // первый ответ DoH у этого провайдера бывает мёртвым (Discord CDN)
                        List<string> alive = Doh.AliveIps(candidates.ToArray(), 443, 900, 3, h);
                        if (alive.Count == 0)
                        {
                            // разовая неудача: оставляем прошлые адреса этого домена
                            List<string> prev;
                            if (oldMap.TryGetValue(h, out prev) && prev.Count > 0)
                            {
                                foreach (string ip in prev) { block.Add(ip + "  " + h); added++; }
                                continue;
                            }
                            dead.Add(h);
                            skipped++;
                            continue;
                        }
                        foreach (string ip in alive) block.Add(ip + "  " + h);
                        added += alive.Count;
                    }

                    block.Add(DohEnd);

                    // не затираем прошлые рабочие адреса, если сеть недоступна
                    if (added == 0)
                    {
                        Append("DNS: не удалось получить адреса — оставляю hosts как есть.", Theme.Warn);
                        return;
                    }
                    lines.AddRange(block);
                }

                // атомарная запись: сначала temp, затем замена с резервной копией
                string tmpPath = path + ".trickster.tmp";
                string bakPath = path + ".trickster.bak";
                File.WriteAllLines(tmpPath, lines.ToArray(), enc);
                try { if (File.Exists(bakPath)) File.Delete(bakPath); } catch { }
                try
                {
                    if (File.Exists(path)) File.Replace(tmpPath, path, bakPath);
                    else File.Move(tmpPath, path);
                }
                catch
                {
                    try { File.Copy(tmpPath, path, true); File.Delete(tmpPath); }
                    catch (Exception wex)
                    {
                        try { File.Delete(tmpPath); } catch { }
                        SetDohState("DNS: не удалось записать hosts — " + wex.Message, Theme.Err);
                        Append("DNS: не удалось записать hosts — " + wex.Message, Theme.Err);
                        return;
                    }
                }
                FlushDns();

                string msg = on
                    ? ("DNS: добавлено адресов " + added + (skipped > 0 ? ", пропущено " + skipped : ""))
                    : "DNS: правки hosts убраны";
                if (dead.Count > 0)
                    msg += " · без ответа: " + string.Join(", ", dead.ToArray());

                SetDohState(msg + "  ·  " + (on ? "hosts обновлён" : "чисто"), on ? Theme.Ok : Theme.Muted);
                Append(msg, on ? Theme.Ok : Theme.Dim);
            }
            catch (Exception ex)
            {
                SetDohState("DNS: " + ex.Message, Theme.Err);
                Append("DNS: ошибка — " + ex.Message, Theme.Err);
            }
        }

        // --------------------------------------------------- автопоиск рабочих IP

        /// <summary>Якоря, из которых берём общий пул живых Google-адресов:
        /// у провайдера DNS может отдавать для YouTube только заблокированный набор.</summary>
        private static readonly string[] AutoIpAnchors = new string[] { "www.google.com", "www.gstatic.com", "yt3.ggpht.com" };

        private static bool IsGoogleFamily(string h)
        {
            if (h == null) return false;
            string s = h.ToLowerInvariant();
            return s == "youtu.be"
                || s == "google.com" || s.EndsWith(".google.com")
                || s == "gstatic.com" || s.EndsWith(".gstatic.com")
                || s == "youtube.com" || s.EndsWith(".youtube.com")
                || s == "ytimg.com" || s.EndsWith(".ytimg.com")
                || s == "ggpht.com" || s.EndsWith(".ggpht.com")
                || s == "googlevideo.com" || s.EndsWith(".googlevideo.com");
        }

        private static bool SameIpList(List<string> a, List<string> b)
        {
            if (a == null || b == null) return false;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>Автопоиск рабочих адресов в фоне: резолвим домены, проверяем TLS-пробой
        /// и пишем живые в hosts. Для доменов Google пул добираем из якорей.</summary>
        /// <summary>Таймер автопоиска создаётся при первом включении — не только на старте приложения.</summary>
        private void StartAutoIpTimer()
        {
            if (_autoIpTimer == null)
            {
                _autoIpTimer = new System.Windows.Forms.Timer();
                _autoIpTimer.Interval = 15 * 60 * 1000;
                _autoIpTimer.Tick += delegate { if (_autoIp) AutoSearchIps(); };
            }
            _autoIpTimer.Start();
        }

        private void AutoSearchIps()
        {
            Task.Factory.StartNew(delegate
            {
                lock (_dohGate)
                {
                    if (_dohApplying) return;
                    _dohApplying = true;
                    try { AutoSearchIpsCore(); }
                    finally { _dohApplying = false; }
                }
            });
        }

        private void AutoSearchIpsCore()
        {
            try
            {
                if (!_autoIp && !DohHostsWanted) return;   // пока шёл фоновый запуск, оба режима выключили
                // при старте движок поднимается в этот же момент — даём ему встать,
                // иначе TLS-пробы до заблокированных адресов ловят RST и живых не находится
                for (int i = 0; i < 40 && _wantRunning && !TricksterEngine.Running; i++)
                    try { System.Threading.Thread.Sleep(250); } catch { }
                Doh.ClearCache();
                Dictionary<string, List<string>> pins = LoadDohPins();
                List<string> domains = new List<string>();
                try
                {
                    if (File.Exists(DohHostsPath))
                        foreach (string line in File.ReadAllLines(DohHostsPath, Encoding.UTF8))
                        {
                            string v = line.Trim();
                            if (v.Length == 0 || v.StartsWith("#")) continue;
                            bool have = false;
                            foreach (string d in domains) if (string.Equals(d, v, StringComparison.OrdinalIgnoreCase)) { have = true; break; }
                            if (!have) domains.Add(v);
                        }
                }
                catch { }
                if (domains.Count == 0) domains.AddRange(_dohHosts);
                foreach (string ph in pins.Keys)
                {
                    bool have = false;
                    foreach (string d in domains) if (string.Equals(d, ph, StringComparison.OrdinalIgnoreCase)) { have = true; break; }
                    if (!have) domains.Add(ph);
                }

                // общий пул живых Google-адресов из якорей
                List<string> pool = new List<string>();
                foreach (string a in AutoIpAnchors)
                {
                    List<string> ap;
                    if (pins.TryGetValue(a, out ap)) foreach (string ip in ap) if (!pool.Contains(ip)) pool.Add(ip);
                    try { string[] r = Doh.Resolve(a); if (r != null) foreach (string ip in r) if (!pool.Contains(ip)) pool.Add(ip); } catch { }
                    try
                    {
                        foreach (IPAddress ad in (TricksterEngine.ResolveHostDirect(a, 1500) ?? new IPAddress[0]))
                            if (ad.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !pool.Contains(ad.ToString())) pool.Add(ad.ToString());
                    }
                    catch { }
                }
                List<string> googleAlive = pool.Count > 0 ? Doh.AliveIps(pool.ToArray(), 443, 1200, 8, "www.google.com") : new List<string>();

                int changed = 0, total = 0;
                foreach (string h in domains)
                {
                    if (!_autoIp) break;                    // выключили автопоиск — не продолжаем писать пины
                    List<string> cand = new List<string>();
                    List<string> pin;
                    if (pins.TryGetValue(h, out pin)) foreach (string ip in pin) if (!cand.Contains(ip)) cand.Add(ip);
                    try { string[] r = Doh.Resolve(h); if (r != null) foreach (string ip in r) if (!cand.Contains(ip)) cand.Add(ip); } catch { }
                    try
                    {
                        foreach (IPAddress ad in (TricksterEngine.ResolveHostDirect(h, 1500) ?? new IPAddress[0]))
                            if (ad.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !cand.Contains(ad.ToString())) cand.Add(ad.ToString());
                    }
                    catch { }
                    if (IsGoogleFamily(h)) foreach (string ip in googleAlive) if (!cand.Contains(ip)) cand.Add(ip);
                    if (cand.Count == 0) continue;
                    List<string> alive = Doh.AliveIps(cand.ToArray(), 443, 1200, 4, h);
                    if (alive.Count == 0) continue;
                    total++;
                    if (!SameIpList(pin, alive)) { pins[h] = alive; changed++; }
                }
                if (changed > 0)
                {
                    if (_autoIp)
                    {
                        SaveDohPins(pins);
                        Append("DNS: автопоиск — рабочих адресов для " + total + " домен(ов), обновлено " + changed + ".", Theme.Dim);
                    }
                }
                // hosts правим, только если DNS-обход ещё нужен: выключенные тумблеры не должны вернуть блок
                if (DohHostsWanted) ApplyDohHostsCore(true);
            }
            catch (Exception ex)
            {
                SetDohState("DNS: автопоиск — " + ex.Message, Theme.Err);
                Append("DNS: автопоиск ошибка — " + ex.Message, Theme.Err);
            }
        }

        private void SetDohState(string text, Color color)
        {
            if (_lblDohState == null) return;
            MethodInvoker ui = delegate { if (_lblDohState != null) { _lblDohState.Text = text; _lblDohState.ForeColor = color; } };
            if (InvokeRequired) { try { BeginInvoke(ui); } catch { } } else ui();
        }
        private static bool IsValidUtf8(byte[] b)
        {
            try { new UTF8Encoding(false, true).GetString(b); return true; }
            catch { return false; }
        }

        private static void FlushDns()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("ipconfig", "/flushdns");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process pr = Process.Start(psi)) pr.WaitForExit(6000);
            }
            catch { }
        }
        private ToggleSwitch MakeSettingToggle(Panel p, string caption, int y)
        {
            Label l = new Label
            {
                AutoSize = false, Location = new Point(16,y+3),
                Size = new Size(Math.Max(160,p.ClientSize.Width-92),24),
                ForeColor = Theme.Text, Font = Theme.Body, BackColor = Color.Transparent,
                Text = caption, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
                Anchor = AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right
            };
            p.Controls.Add(l);
            ToggleSwitch t = new ToggleSwitch
            {
                Location = new Point(p.ClientSize.Width-60,y),
                BackColor = Color.Transparent, Anchor = AnchorStyles.Top|AnchorStyles.Right
            };
            p.Controls.Add(t);
            return t;
        }

    }
}

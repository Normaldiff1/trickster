using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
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
        // ================================================== мониторинг здоровья

        private System.Windows.Forms.Timer _healthTimer;
        private bool _dohEnabled;
        private bool _engineOwn;
        private TabButton _segZapret;
        private TabButton _segEngine;
        private Label _lblEngineAccept;
        private int _engineTtl = 15;
        private bool _rstSuppress;          // тумблер страницы «Трикстер»: подавлять входящий RST (по умолчанию выкл.)
        private bool _badsumFooling;        // тумблер страницы «Трикстер»: портить TCP-сумму у подделок (по умолчанию выкл.)
        private bool _md5Sig;               // тумблер страницы «Трикстер»: MD5-подпись в подделках (fooling=md5sig)
        private ToggleSwitch _tgShadow;     // тумблер «Фоновое обучение альтернатив»
        private bool _shadowLearn;          // настройка фонового обучения (по умолчанию выкл.)
        private ToggleSwitch _tgUdpUnknown; private ToggleSwitch _tgAllModes; private ToggleSwitch _tgSabotage; // тумблер «UDP неизвестных/игр»
        private bool _udpUnknown; private bool _allModes; private bool _sabotage;           // настройка UDP-десинка неизвестных протоколов (по умолчанию выкл.)
        private int _shadowRunning;         // защита от повторного входа фоновой пробы
        private int _shadowIndex;           // с какого хоста продолжать обход целей
        private ToggleSwitch _tgMd5Sig;
        private ToggleSwitch _tgRstSuppress;
        private AccentButton _btnRstTest;   // «Проверить…» рядом с тумблером подавления RST
        private System.Windows.Forms.Timer _noticeTimer;   // возврат строки состояния страницы «Трикстер»
        private ToggleSwitch _tgBadsum;


        private Label _lblEngineState;

        private bool _engineHardError;      // запуск движка провалился: ошибку в строке состояния не затираем
        private string _engineHardText;
        private RichTextBox _engineTtlBox;
        private Panel _chipsPanel;         // сетка карточек стратегий (страница «Стратегии»/«Подбор»)
        private DateTime _lastAutoTune = DateTime.MinValue;
        private int _autoTuneRunning;
        private int _autoTuneNextHost;      // с какого хоста начинать следующий проход автоподбора
        private bool _engineCalibrating;
        private System.Windows.Forms.Timer _engineWatch;
        private DateTime _lastEngineReport = DateTime.MinValue;
        private int _engineFailSeen;
        private bool _engineFailNotified;
        private int _engineDeadTicks;
        private int _engineRestartFails;      // сколько раз подряд перезапускали движок после неожиданной остановки
        private bool _engineRescueTried;      // одну попытку вернуть движок после провала winws делаем лишь раз
        private ToggleSwitch _tgDoh;
        private Label _lblDohState;
        private bool _healthEnabled;
        private int _healthEveryMin = 10;
        private DateTime _lastHealth = DateTime.MinValue;
        private bool _healthRunning;
        private Label _lblHealth;
        private Label _lblHealthHint;
        private ToolTip _healthTip;
        private ToggleSwitch _tgHealth;
        private readonly List<TabButton> _healthTabs = new List<TabButton>();

        private string ResultsPath { get { return Path.Combine(_baseDir, "results.txt"); } }
        private string RankingPath { get { return Path.Combine(_baseDir, "ranking.txt"); } }
        private string VerifiedPath { get { return Path.Combine(_baseDir, "verified.txt"); } }
        private string HistoryPath { get { return Path.Combine(_baseDir, "health-history.csv"); } }
        private string NetProfilesPath { get { return Path.Combine(_baseDir, "net-profiles.txt"); } }

        private readonly Dictionary<string, string> _netBindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _netApplied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private void LoadNetBindings()
        {
            try
            {
                if (!File.Exists(NetProfilesPath)) return;
                foreach (string line in File.ReadAllLines(NetProfilesPath, Encoding.UTF8))
                {
                    string v = line.Trim();
                    if (v.Length == 0 || v.StartsWith("#")) continue;
                    int sep = v.IndexOf('|');
                    if (sep <= 0) continue;
                    _netBindings[v.Substring(0, sep).Trim()] = v.Substring(sep + 1).Trim();
                }
            }
            catch { }
        }

        private void SaveNetBindings()
        {
            try
            {
                Directory.CreateDirectory(_baseDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# сеть|профиль  (сеть = wifi:<SSID> или gw:<шлюз>)");
                foreach (KeyValuePair<string, string> kv in _netBindings) sb.AppendLine(kv.Key + "|" + kv.Value);
                AtomicWrite(NetProfilesPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>Ключ текущей сети: SSID для Wi-Fi, иначе адрес шлюза.</summary>
        private static string _netKeyCache;
        private static DateTime _netKeyAt = DateTime.MinValue;

        private static string NetworkKey()
        {
            if (_netKeyCache != null && (DateTime.Now - _netKeyAt).TotalSeconds < 3) return _netKeyCache;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netsh", "wlan show interfaces");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.StandardOutputEncoding = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                using (Process pr = Process.Start(psi))
                {
                    string outp = pr.StandardOutput.ReadToEnd();
                    pr.WaitForExit(4000);
                    foreach (string line in outp.Split('\n'))
                    {
                        string s = line.Trim();
                        if (s.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) && s.IndexOf("BSSID", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            int c = s.IndexOf(':');
                            if (c > 0)
                            {
                                string ssid = s.Substring(c + 1).Trim();
                                if (ssid.Length > 0) { _netKeyAt = DateTime.Now; return _netKeyCache = "wifi:" + ssid; }
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (GatewayIPAddressInformation gw in ni.GetIPProperties().GatewayAddresses)
                    {
                        if (gw.Address == null) continue;
                        string a = gw.Address.ToString();
                        if (a != "0.0.0.0") { _netKeyAt = DateTime.Now; return _netKeyCache = "gw:" + a; }
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Применить профиль, привязанный к текущей сети (если есть).</summary>
        private Label _lblNetKey;

        private void UpdateNetKeyLabel()
        {
            if (_lblNetKey == null) return;
            string key = NetworkKey();
            if (key == null) { _lblNetKey.Text = "сеть: не определена"; return; }
            string bound;
            _lblNetKey.Text = _netBindings.TryGetValue(key, out bound)
                ? ("сеть: " + key + "  ·  привязан профиль «" + bound + "»")
                : ("сеть: " + key + "  ·  привязки нет");
            _lblNetKey.ForeColor = Theme.Muted;
        }

        private string ProfileNameAtCaret()
        {
            if (_profileList == null) return null;
            int idx = _profileList.GetCharIndexFromPosition(new Point(4, 4));
            int line = _profileList.GetLineFromCharIndex(_profileList.SelectionStart);
            if (line < 0 || line >= _profileNames.Count) line = 0;
            return _profileNames.Count == 0 ? null : _profileNames[line];
        }

        private void BindProfileToNetwork()
        {
            string key = NetworkKey();
            if (key == null) { Append("Не удалось определить сеть.", Theme.Err); return; }
            string profile = ProfileNameAtCaret();
            string typed = (_profileName.Value ?? "").Trim();
            if (typed.Length > 0 && _profileNames.Contains(typed)) profile = typed;
            if (profile == null) { Append("Сначала сохрани профиль, потом привязывай.", Theme.Warn); return; }
            _netBindings[key] = profile;
            _netApplied.Remove(key);
            SaveNetBindings();
            UpdateNetKeyLabel();
            Append("Сеть " + key + " привязана к профилю «" + profile + "» — при подключении он применится сам.", Theme.Ok);
        }

        private void UnbindNetwork()
        {
            string key = NetworkKey();
            if (key == null) return;
            if (_netBindings.Remove(key)) { _netApplied.Remove(key); SaveNetBindings(); Append("Привязка сети " + key + " убрана.", Theme.Warn); }
            else Append("Для сети " + key + " привязки не было.", Theme.Dim);
            UpdateNetKeyLabel();
        }

        private void ApplyNetworkProfile(bool silent)
        {
            string key = NetworkKey();
            if (key == null) return;
            string profile;
            if (!_netBindings.TryGetValue(key, out profile)) return;
            if (string.IsNullOrEmpty(profile)) return;

            string applied;
            if (_netApplied.TryGetValue(key, out applied) && applied == profile) return;

            if (!_profileNames.Contains(profile))
            {
                if (!silent) Append("Привязка сети " + key + ": профиль «" + profile + "» не найден", Theme.Warn);
                return;
            }

            _netApplied[key] = profile;
            Append("Сеть " + key + " → применяю профиль «" + profile + "»", Theme.Ok);
            ApplyProfile(profile);
        }

        private readonly List<int[]> _history = new List<int[]>();
        private Panel _healthPage;

        private void LoadHistory()
        {
            try
            {
                if (!File.Exists(HistoryPath)) return;
                string[] lines = File.ReadAllLines(HistoryPath);
                int from = Math.Max(0, lines.Length - 240);
                for (int i = from; i < lines.Length; i++)
                {
                    string s = lines[i].Trim();
                    if (s.Length == 0 || s.StartsWith("#")) continue;
                    string[] f = s.Split(',');
                    if (f.Length < 3) continue;
                    int dc, yt, go;
                    if (!int.TryParse(f[0], out dc) || !int.TryParse(f[1], out yt) || !int.TryParse(f[2], out go)) continue;
                    _history.Add(new int[] { dc, yt, go });
                }
            }
            catch { }
        }

        private void AppendHistory(int dc, int yt, int go)
        {
            _history.Add(new int[] { dc, yt, go });
            while (_history.Count > 240) _history.RemoveAt(0);
            RecordDashboardSample(dc, yt, go);
            try
            {
                if (!UiPreviewMode)
                {
                    Directory.CreateDirectory(_baseDir);
                    // Первые три колонки сохраняют прежний формат. Четвёртая добавляет
                    // точное время для периодов 24ч/7д/30д на новом дашборде.
                    string stamp = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture);
                    File.AppendAllText(HistoryPath, dc + "," + yt + "," + go + "," + stamp + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch { }
            if (_healthPage != null) { try { _healthPage.Invalidate(); } catch { } }
        }

        private void DrawHistory(Graphics g)
        {
            Rectangle r = new Rectangle(Pad, 588, W - SidebarW - Pad * 2, 52);
            Theme.Fill(g, r, 6, Theme.Panel);
            Theme.Stroke(g, r, 6, Theme.Border, 1f);
            TextRenderer.DrawText(g, "ИСТОРИЯ ЗАДЕРЖЕК (" + _history.Count + " проверок)", Theme.Micro,
                new Rectangle(r.X + 8, r.Y + 3, 240, 14), Theme.Dim, TextFormatFlags.Left);

            if (_history.Count < 2)
            {
                TextRenderer.DrawText(g, "пока нет данных — включи мониторинг выше", Theme.Small,
                    new Rectangle(r.X + 8, r.Y + 22, r.Width - 16, 18), Theme.Dim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }

            int plotLeft = r.X + 8, plotTop = r.Y + 20;
            int plotW = r.Width - 90, plotH = r.Height - 28;
            int maxV = 120;
            foreach (int[] s in _history) { if (s[0] > maxV) maxV = s[0]; if (s[1] > maxV) maxV = s[1]; }
            maxV = Math.Min(3000, ((maxV / 60) + 1) * 60);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen penDc = new Pen(Theme.Accent, 1.4f))
            using (Pen penYt = new Pen(Theme.Ok, 1.4f))
            {
                Point lastDc = Point.Empty, lastYt = Point.Empty;
                bool hasDc = false, hasYt = false;
                for (int i = 0; i < _history.Count; i++)
                {
                    int x = plotLeft + (int)((float)plotW * i / Math.Max(1, _history.Count - 1));
                    foreach (int which in new int[] { 0, 1 })
                    {
                        int v = _history[i][which];
                        if (v < 0)
                        {
                            if (which == 0) hasDc = false; else hasYt = false;
                            continue;
                        }
                        int y = plotTop + plotH - (int)((float)plotH * Math.Min(v, maxV) / maxV);
                        if (which == 0)
                        {
                            if (hasDc) g.DrawLine(penDc, lastDc, new Point(x, y));
                            lastDc = new Point(x, y); hasDc = true;
                        }
                        else
                        {
                            if (hasYt) g.DrawLine(penYt, lastYt, new Point(x, y));
                            lastYt = new Point(x, y); hasYt = true;
                        }
                    }
                }
            }
            g.SmoothingMode = SmoothingMode.Default;

            int lx = plotLeft + plotW + 10;
            TextRenderer.DrawText(g, "— dc", Theme.Micro, new Rectangle(lx, plotTop, 60, 14), Theme.Accent, TextFormatFlags.Left);
            TextRenderer.DrawText(g, "— yt", Theme.Micro, new Rectangle(lx, plotTop + 14, 60, 14), Theme.Ok, TextFormatFlags.Left);
            TextRenderer.DrawText(g, "до " + maxV + " мс", Theme.Micro, new Rectangle(lx, plotTop + 28, 70, 14), Theme.Dim, TextFormatFlags.Left);
        }

        private readonly HashSet<string> _verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private void LoadVerified()
        {
            try
            {
                if (!File.Exists(VerifiedPath)) return;
                foreach (string line in File.ReadAllLines(VerifiedPath, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.Length > 0 && !t.StartsWith("#")) _verified.Add(t);
                }
            }
            catch { }
        }

        private void SaveVerified()
        {
            try
            {
                Directory.CreateDirectory(_baseDir);
                AtomicWrite(VerifiedPath, string.Join(Environment.NewLine, new List<string>(_verified).ToArray()) + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        private void MarkVerified(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!_verified.Add(name)) return;
            SaveVerified();
            ApplyVerifiedNotes();
            RebuildStrategyChips();
            Append("Отмечено как проверенное на этом ПК: " + name, Theme.Ok);
        }

        private void UnmarkVerified(string name)
        {
            if (_verified.Remove(name)) SaveVerified();
        }

        /// <summary>Пометка «проверено на этом ПК» — только по фактическим замерам пользователя.</summary>
        private void ApplyVerifiedNotes()
        {
            foreach (Strategy s in _strategies)
            {
                if (s.Note == "своя") continue;
                s.Note = _verified.Contains(s.Name) ? "✓" : "";
            }
        }

        /// <summary>Сохранить замеры, чтобы они не пропадали после перезапуска.</summary>
        private void SaveResults()
        {
            try
            {
                Directory.CreateDirectory(_baseDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# имя|coldDc|warmDc|coldYt|warmYt|coldG|warmG|okDc|okYt|okG");
                foreach (KeyValuePair<string, BenchResult> kv in _customResults)
                {
                    bool exists = false;
                    foreach (Strategy st in _strategies) if (st.Name == kv.Key) { exists = true; break; }
                    if (!exists) continue;
                    BenchResult r = kv.Value;
                    sb.AppendLine(string.Join("|", new string[] {
                        kv.Key,
                        r.DcOk ? ((int)r.DcMs).ToString() : "-1",
                        r.DcWarm >= 9999 ? "-1" : ((int)r.DcWarm).ToString(),
                        r.YtOk ? ((int)r.YtMs).ToString() : "-1",
                        r.YtWarm >= 9999 ? "-1" : ((int)r.YtWarm).ToString(),
                        r.GoOk ? ((int)r.GoMs).ToString() : "-1",
                        r.GoWarm >= 9999 ? "-1" : ((int)r.GoWarm).ToString(),
                        r.DcOk ? "1" : "0", r.YtOk ? "1" : "0", r.GoOk ? "1" : "0"
                    }));
                }
                AtomicWrite(ResultsPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void LoadResults()
        {
            try
            {
                if (!File.Exists(ResultsPath)) return;
                foreach (string line in File.ReadAllLines(ResultsPath, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) continue;
                    string[] p = t.Split('|');
                    if (p.Length < 10) continue;
                    BenchResult r = new BenchResult();
                    r.Name = p[0];
                    int dc, dW, yt, yW, g, gW;
                    if (!int.TryParse(p[1], out dc) || !int.TryParse(p[2], out dW) || !int.TryParse(p[3], out yt)
                        || !int.TryParse(p[4], out yW) || !int.TryParse(p[5], out g) || !int.TryParse(p[6], out gW)) continue;
                    r.DcOk = p[7] == "1"; r.YtOk = p[8] == "1"; r.GoOk = p[9] == "1";
                    r.DcMs = dc > 0 ? dc : 10000;
                    r.YtMs = yt > 0 ? yt : 10000;
                    r.GoMs = g > 0 ? g : 10000;
                    r.DcWarm = dW > 0 ? dW : 10000;
                    r.YtWarm = yW > 0 ? yW : 10000;
                    r.GoWarm = gW > 0 ? gW : 10000;
                    _customResults[r.Name] = r;
                }
            }
            catch { }
        }

        private void SaveRanking(List<BenchResult> sorted)
        {
            try
            {
                List<string> lines = new List<string>();
                lines.Add("# имя|сумма трёх целей, мс");
                foreach (BenchResult r in sorted)
                {
                    if (!r.AllOk) continue;
                    lines.Add(r.Name + "|" + ((int)r.Score));
                }
                Directory.CreateDirectory(_baseDir);
                AtomicWrite(RankingPath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        private List<string> LoadRanking()
        {
            List<string> names = new List<string>();
            try
            {
                if (!File.Exists(RankingPath)) return names;
                foreach (string line in File.ReadAllLines(RankingPath, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) continue;
                    string name = t.Split('|')[0].Trim();
                    if (name.Length == 0) continue;
                    bool exists = false;
                    foreach (Strategy s in _strategies) if (s.Name == name) { exists = true; break; }
                    if (exists) names.Add(name);
                }
            }
            catch { }
            return names;
        }

        private void InitHealth()
        {
            _healthTimer = new System.Windows.Forms.Timer();
            _healthTimer.Interval = 60000;
            _healthTimer.Tick += delegate { HealthTick(); };
            _healthTimer.Start();

            // сторож своего движка: поднимает его после падения, если включён автоперезапуск
            _engineWatch = new System.Windows.Forms.Timer();
            _engineWatch.Interval = 4000;
            _engineWatch.Tick += delegate { EngineWatchTick(); };
            _engineWatch.Start();
        }

        /// <summary>Трикстер сообщил, что ни один приём не пробивает хост — откатываемся на zapret.</summary>
        private void EngineWatchTick()
        {
            if (!_engineOwn) { _engineFailSeen = 0; _engineDeadTicks = 0; return; }
            TricksterEngine.RefreshNetKey();            // каждый тик: смена Wi-Fi не должна ждать отчёта (ревью M1)
            if (!TricksterEngine.Running)
            {
                // «Поток» и виджеты должны честно показать остановку сразу, не ждя перезапуска
                UpdateEngineActivity();
                // Поток движка может умереть сам (ошибка WinDivert, закрытый хендл), и тогда
                // пользователь остаётся вообще без обхода. Поднимаем один раз, дальше — страховка.
                if (!_wantRunning) { _engineFailSeen = 0; _engineDeadTicks = 0; return; }
                if (++_engineDeadTicks < 3) return;          // 3 тика по 4 с = 12 с на самовосстановление
                _engineDeadTicks = 0;
                if (!_autoRestart)
                {
                    _wantRunning = false;
                    Append("Трикстер остановился, автоперезапуск выключен в настройках.", Theme.Err);
                    EngineFallback.Note("движок остановился (автоперезапуск выключен)");
                    StopStrategy(false);
                    return;
                }
                if (_engineRestartFails >= 3)
                {
                    // три раза не поднялся — не крутим бесконечный «старт — смерть»
                    _engineRestartFails = 0;
                        _wantRunning = false;                 // иначе таймер снова поднимал движок (ревью High 4)
                    Append("Трикстер не поднимается — останавливаю движок. Проверь права администратора и журнал.", Theme.Err);
                    EngineFallback.Note("движок трижды не поднялся");
                    StopStrategy(false);
                    return;
                }
                _engineRestartFails++;
                Append("Трикстер остановился неожиданно — перезапускаю движок (" + _engineRestartFails + "/3).", Theme.Warn);
                StartTricksterEngine();                     // внутри своя страховка: не выйдет — обход останется выключенным
                _engineFailSeen = 0;
                return;
            }
            _engineDeadTicks = 0;
            // «поднялся» считаем только после минуты работы: иначе цикл «старт — смерть через секунды»
            if (_engineRestartFails > 0 && (DateTime.Now - TricksterEngine.StartedAt).TotalSeconds > 60)
                _engineRestartFails = 0;
            if (_engineCalibrating) { _engineFailSeen = TricksterEngine.HardFailures; return; }

            // живые цифры: счётчик подделок на странице и в панели.
            // Пока висит короткое уведомление (например, от нового тумблера), строку состояния
            // не перезаписываем — иначе обещанные пять секунд превращаются в «мигание».
            if (!_engineCalibrating)
            {
                bool noticeActive = _noticeTimer != null && _noticeTimer.Enabled;
                if (_lblEngineState != null && !noticeActive)
                {
                    _lblEngineState.Text = FormatEngineState(TricksterEngine.StartedAt, TricksterEngine.FakeCount,
                        TricksterEngine.QuicFakeCount, TricksterEngine.VoiceFakeCount, TricksterEngine.RstActive ? 1 : 0,
                        _engineTtl, TricksterEngine.TargetCount);
                    _lblEngineState.ForeColor = Theme.Ok;
                }
            }
            UpdateEngineActivity();

            if (_engineOwn && TricksterEngine.Running && !_engineCalibrating &&
                (DateTime.Now - _lastAutoTune).TotalMinutes >= 10)
            {
                AutoTuneTricks();
            }

            if (_engineOwn && TricksterEngine.Running && !_engineCalibrating)
                ShadowLearnTick();          // фоновая проверка альтернатив: раз в 10 мин, один хост

            int f = TricksterEngine.HardFailures;

            // отчёт и история по сетям пишутся и на ходу: аварийное закрытие не должно их терять
            if ((DateTime.Now - _lastEngineReport).TotalSeconds >= 15)
            {
                _lastEngineReport = DateTime.Now;
                    TricksterEngine.RefreshNetKey();          // сеть сменилась — приёмы прежней сети не применяем
                TricksterEngine.WriteReport();
                TricksterEngine.DropExpiredOff();    // истёкшие «не трогать» снимаем с файла вне замка движка
            }

            if (f < _engineFailSeen) _engineFailNotified = false;   // счётчик сбросили — новая серия отказов
            if (f <= _engineFailSeen) return;
            _engineFailSeen = f;
            string host = string.IsNullOrEmpty(TricksterEngine.LastFailure) ? "хост" : TricksterEngine.LastFailure;
            Append("Трикстер: " + host + " не пробивается ни одним приёмом.", Theme.Warn);
            if (_engineFailNotified) return;       // три разных хоста: один упрямый CDN не повод всё валить
            if (f < 3) return;
            _engineFailNotified = true;
            // счёт специально узкий: растёт только первый сбой на fake (hfs→fake и ALT6→multi не копятся,
            // уход в «не трогать» — тоже), `_failures` обнуляется после автоподбора, а повторные сбои уже
            // виденных хостов не считаются. Три хоста должна набрать именно одна 10-минутная серия.
            // 2.29: откатываться некуда — просто фиксируем отказ движка в журнале
            EngineFallback.Note(host + ": приём не подошёл");
            Append("Трикстер не нашёл приём для " + host + ": этот узел остаётся без обработки.", Theme.Warn);
        }

        private void HealthTick()
        {
            if (!_healthEnabled || _healthRunning) return;
            if (!TricksterEngine.Running && (_winws == null || _winws.HasExited)) return;
            if (_benchRunning) return;
            if ((DateTime.Now - _lastHealth).TotalMinutes < _healthEveryMin) return;

            _lastHealth = DateTime.Now;
            _healthRunning = true;
            SetHealth("монитор: проверяю...", Theme.Warn);

            Task.Factory.StartNew(delegate
            {
                int dcMs = -1, ytMs = -1, goMs = -1;
                try
                {
                    dcMs = ProbeMs(BenchDc[0]);
                    ytMs = ProbeMs(BenchYt[0]);
                    goMs = ProbeMs(BenchGo[0]);
                }
                catch { }
                finally
                {
                    try { BeginInvoke((MethodInvoker)delegate { OnHealth(dcMs, ytMs, goMs); }); } catch { }
                }
            });
        }

        private void OnHealth(int dcMs, int ytMs, int goMs)
        {
            _healthRunning = false;
            bool dc = dcMs > 0;
            bool yt = ytMs > 0;
            bool go = goMs > 0;
            bool broken = !dc || !yt;
            string text = "монитор " + DateTime.Now.ToString("HH:mm") + " · dc " + (dc ? dcMs.ToString() : "нет") +
                          " · yt " + (yt ? ytMs.ToString() : "нет") + " · g " + (go ? goMs.ToString() : "нет") +
                          (dc || yt || go ? " мс" : "");
            SetHealth(text, broken ? Theme.Err : Theme.Ok);
            Append(text, broken ? Theme.Err : Theme.Dim);
            AppendHistory(dcMs, ytMs, goMs);

            if (!broken)
            {
                if (!_engineOwn && !_verified.Contains(_selectedName)) MarkVerified(_selectedName);
                return;
            }

            if (_tray != null)
            {
                _tray.ShowBalloonTip(4000, "Trickster", "Движок не отвечает. Проверь журнал и отчёт движка.", ToolTipIcon.Warning);
            }
        }

        private void SetHealth(string text, Color color)
        {
            if (_lblHealth == null) return;
            _lblHealth.Text = text;
            _lblHealth.ForeColor = color;
            if (_healthTip != null) _healthTip.SetToolTip(_lblHealth, text);
        }

        private void BuildHealthSection(Panel p)
        {
            _healthPage = p;
            Panel card = Ui.Card(p,Pad,384,704,256);
            Ui.Label(card,"ФОНОВЫЙ МОНИТОРИНГ",Theme.Micro,Theme.Dim,16,10,300,20);
            Ui.Label(card,"Опрос Discord и YouTube по расписанию; при обрыве Трикстер сам переключает приёмы.",Theme.Small,Theme.Muted,16,32,660,20);

            Label l1 = Ui.Label(card,"Следить за движком в фоне",Theme.Body,Theme.Text,16,68,270,24);
            _tgHealth = new ToggleSwitch { Location = new Point(266,68), BackColor = Color.Transparent };
            _tgHealth.ValueChanged += delegate
            {
                if (_suppress) return;
                _healthEnabled = _tgHealth.On; SaveSettings();
            };
            card.Controls.Add(_tgHealth);
            Ui.Label(card,"Период опроса",Theme.Small,Theme.Muted,16,150,250,20);
            int[] minutes = new int[] { 5,10,30 };
            for (int i=0;i<minutes.Length;i++)
            {
                int idx = i;
                TabButton tb = new TabButton(minutes[i]+" мин") { Location = new Point(16+i*88,180), Size = new Size(80,30), Selected = minutes[i] == _healthEveryMin };
                tb.Click += delegate
                {
                    _healthEveryMin = minutes[idx];
                    for (int j=0;j<_healthTabs.Count;j++) { _healthTabs[j].Selected = j == idx; _healthTabs[j].Invalidate(); }
                    SaveSettings();
                };
                _healthTabs.Add(tb); card.Controls.Add(tb);
            }

            _lblHealth = Ui.Label(card,"монитор не запускался",Theme.Head,Theme.Muted,350,68,320,28);
            _lblHealth.AutoEllipsis = true;
            _healthTip = new ToolTip();
            _lblHealthHint = Ui.Label(card,"история задержек — " + HistoryPath,Theme.Small,Theme.Dim,350,100,320,20);
            _lblHealthHint.AutoEllipsis = true;
            _healthTip.SetToolTip(_lblHealthHint, _lblHealthHint.Text);
            AccentButton openFlow = new AccentButton("Открыть «Поток»") { Location = new Point(350,130), Size = new Size(160,32) };
            openFlow.Click += delegate { ShowPage("home"); };
            card.Controls.Add(openFlow);
            card.Layout += delegate
            {
                int toggleX = Math.Max(240,card.ClientSize.Width/2-44);
                // тумблер живёт на toggleX, подпись заканчивается за 12 px до него
                _tgHealth.Left = toggleX;
                l1.Width = Math.Max(100, toggleX - 16 - 12);
                int right = card.ClientSize.Width/2+16;
                _lblHealth.Left = right; openFlow.Left = right; _lblHealthHint.Left = right;
                _lblHealth.Width = Math.Max(160,card.ClientSize.Width-right-16); _lblHealthHint.Width = _lblHealth.Width;
            };
            p.Layout += delegate { card.Width = Math.Max(320,p.ClientSize.Width-Pad*2); };
        }

        // ======================================================== профили

        private RichTextBox _profileList;
        private DarkInput _profileName;
        private Label _lblProfileState;
        private readonly List<string> _profileNames = new List<string>();

        private string ProfileFile { get { return Path.Combine(_baseDir, "profiles.txt"); } }
        private string ProfileDir { get { return Path.Combine(_baseDir, "profiles"); } }

        private static string SafeName(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in name)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            }
            string s = sb.ToString();
            return s.Length == 0 ? "profile" : s;
        }

        private void BuildProfilesPage()
        {
            Panel p = NewPage("profiles");
            Ui.Header(p,"Профили","Стратегия, фильтр и списки — под одним именем и с привязкой к сети.");
            Panel listCard = Ui.Card(p,Pad,88,412,520);
            Ui.Label(listCard,"СОХРАНЁННЫЕ ПРОФИЛИ",Theme.Micro,Theme.Dim,16,10,300,20);
            Ui.Label(listCard,"двойной клик или клик по строке — применить",Theme.Small,Theme.Muted,16,30,370,20);
            _profileList = new RichTextBox();
            _profileList.AccessibleName = "Сохранённые профили";
            _profileList.Location = new Point(16,56); _profileList.Size = new Size(364,242);
            _profileList.ReadOnly = true; _profileList.BorderStyle = BorderStyle.None;
            _profileList.BackColor = Theme.Field; _profileList.ForeColor = Theme.Text; _profileList.Font = Theme.Mono;
            _profileList.WordWrap = true; _profileList.ScrollBars = RichTextBoxScrollBars.None;
            _profileList.MouseDown += delegate(object s2, MouseEventArgs e2)
            {
                if (e2.Button != MouseButtons.Left) return;
                int ln = _profileList.GetLineFromCharIndex(_profileList.GetCharIndexFromPosition(e2.Location));
                if (ln >= 0 && ln < _profileNames.Count) ApplyProfile(_profileNames[ln]);
            };
            listCard.Controls.Add(_profileList);
            SlimScroll sc = new SlimScroll(_profileList) { Location = new Point(388,56), Size = new Size(6,242) };
            listCard.Controls.Add(sc);
            Label lblName = Ui.Label(listCard,"ИМЯ НОВОГО ПРОФИЛЯ",Theme.Micro,Theme.Dim,16,314,280,18);
            _profileName = new DarkInput("") { Location = new Point(16,338), Size = new Size(280,36), AccessibleName = "Имя нового профиля" };
            listCard.Controls.Add(_profileName);
            AccentButton save = new AccentButton("Сохранить текущие") { Primary = true, Location = new Point(16,390), Size = new Size(200,34) };
            save.Click += delegate { SaveProfileFromCurrent(); }; listCard.Controls.Add(save);
            AccentButton del = new AccentButton("Удалить") { Location = new Point(224,390), Size = new Size(140,34) };
            del.Click += delegate { DeleteProfile(); }; listCard.Controls.Add(del);
            _lblProfileState = Ui.Label(listCard,"Выбери профиль или сохрани текущую конфигурацию",Theme.Small,Theme.Muted,16,440,380,56);
            listCard.Layout += delegate
            {
                int width = Math.Max(180,listCard.ClientSize.Width-48);
                // список забирает прирост высоты карточки, нижний блок едет за ним
                int grow = Math.Max(0, listCard.ClientSize.Height - 520);
                _profileList.Width = width; sc.Left = width+24;
                _profileList.Height = 242 + grow; sc.Height = _profileList.Height;
                lblName.Top = 314 + grow;
                _profileName.Top = 338 + grow;
                save.Top = 390 + grow; del.Top = 390 + grow;
                _lblProfileState.Top = 440 + grow;
                _lblProfileState.Width = Math.Max(180,listCard.ClientSize.Width-32);
            };

            Panel netCard = Ui.Card(p,452,88,276,320);
            Ui.Label(netCard,"ЭТА СЕТЬ",Theme.Micro,Theme.Dim,16,12,220,20);
            _lblNetKey = Ui.Label(netCard,"сеть: определяется...",Theme.Small,Theme.Muted,16,44,244,64);
            AccentButton bindNet = new AccentButton("Привязать профиль к сети") { Location = new Point(16,126), Size = new Size(244,36) };
            bindNet.Click += delegate { BindProfileToNetwork(); }; netCard.Controls.Add(bindNet);
            AccentButton unbindNet = new AccentButton("Отвязать сеть") { Location = new Point(16,172), Size = new Size(244,34) };
            unbindNet.Click += delegate { UnbindNetwork(); }; netCard.Controls.Add(unbindNet);
            Ui.Label(netCard,"При следующем подключении Trickster предложит или применит связанный профиль.",Theme.Small,Theme.Dim,16,226,244,70);

            Panel infoCard = Ui.Card(p,452,424,276,184);
            Ui.Label(infoCard,"ЧТО СОХРАНЯЕТСЯ",Theme.Micro,Theme.Dim,16,12,230,20);
            Ui.Label(infoCard,"• выбранная стратегия и повторы\n• игровой фильтр и диапазоны\n• содержимое списков user\n\nСети и профили остаются на этом ПК.",Theme.Small,Theme.Muted,16,44,244,120);
            p.Layout += delegate
            {
                int content = Math.Max(600,p.ClientSize.Width-Pad*2);
                int left = Math.Max(380,(content-16)*3/5);
                listCard.Width = left;
                listCard.Height = Math.Max(400, p.ClientSize.Height - 88 - 24);
                netCard.Left = Pad+left+16; infoCard.Left = netCard.Left;
                netCard.Width = Math.Max(230,content-left-16); infoCard.Width = netCard.Width;
                foreach (Control c in new Control[]{bindNet,unbindNet}) c.Width = netCard.ClientSize.Width-32;
                _lblNetKey.Width = netCard.ClientSize.Width-32;
            };
        }
        private List<string> ReadProfiles()
        {
            List<string> lines = new List<string>();
            try
            {
                if (!File.Exists(ProfileFile)) return lines;
                foreach (string line in File.ReadAllLines(ProfileFile, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) continue;
                    if (t.Split('|').Length >= 6) lines.Add(t);
                }
            }
            catch { }
            return lines;
        }

        private void RefreshProfileList()
        {
            if (_profileList == null) return;
            _profileNames.Clear();
            StringBuilder sb = new StringBuilder();
            foreach (string line in ReadProfiles())
            {
                string[] parts = line.Split('|');
                _profileNames.Add(parts[0]);
                string mark = (parts[0] == _selectedName) ? "> " : "  ";
                sb.AppendLine(mark + parts[0].PadRight(18) + parts[1]);
            }
            _profileList.Text = _profileNames.Count == 0
                ? "пока нет профилей — впиши имя и нажми «Сохранить текущие»"
                : sb.ToString();
        }

        private void SetProfileState(string text, Color color)
        {
            if (_lblProfileState == null) return;
            _lblProfileState.Text = text;
            _lblProfileState.ForeColor = color;
        }

        private void SaveProfileFromCurrent()
        {
            string name = (_profileName.Value ?? "").Trim();
            if (!Regex.IsMatch(name, @"^[\p{L}0-9 _\-\.]{1,24}$"))
            {
                SetProfileState("имя: буквы, цифры, пробел, дефис, точка (до 24)", Theme.Err);
                return;
            }
            Strategy sel = Selected;
            if (sel == null) { SetProfileState("нет выбранной стратегии", Theme.Err); return; }

            string line = name + "|" + sel.Name + "|" + _repeatOverride + "|" + _gameMode + "|" + _gameTcp + "|" + _gameUdp;
            List<string> lines = ReadProfiles();
            bool replaced = false;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Split('|')[0] == name) { lines[i] = line; replaced = true; }
            }
            if (!replaced) lines.Add(line);

            try
            {
                Directory.CreateDirectory(_baseDir);
                AtomicWrite(ProfileFile, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine, new UTF8Encoding(false));

                string dir = Path.Combine(ProfileDir, SafeName(name));
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                if (Directory.Exists(UserDir))
                    foreach (string f in Directory.GetFiles(UserDir))
                        File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), true);

                RefreshProfileList();
                SetProfileState("профиль сохранён: " + name, Theme.Ok);
                Append("Профиль сохранён: " + name + " (" + sel.Name + ")", Theme.Ok);
            }
            catch (Exception ex)
            {
                SetProfileState("ошибка: " + ex.Message, Theme.Err);
            }
        }

        private void ApplyProfile(string name)
        {
            string[] parts = null;
            foreach (string line in ReadProfiles())
            {
                string[] p = line.Split('|');
                if (p[0] == name) { parts = p; break; }
            }
            if (parts == null) { SetProfileState("профиль не найден", Theme.Err); return; }

            SelectStrategy(parts[1], false);
            if (_selectedName != parts[1])
            {
                SetProfileState("в профиле нет стратегии «" + parts[1] + "»", Theme.Err);
                Append("Профиль «" + name + "»: стратегия «" + parts[1] + "» не найдена, применение отменено.", Theme.Err);
                return;
            }

            int repeat;
            _suppress = true;
            if (int.TryParse(parts[2], out repeat)) { _repeatOverride = Math.Max(0, Math.Min(20, repeat)); _slRepeat.Value = _repeatOverride; }
            _suppress = false;
            int mode;
            if (int.TryParse(parts[3], out mode)) _gameMode = Math.Max(0, Math.Min(3, mode));
            _gameTcp = parts[4];
            _gameUdp = parts[5];
            _inTcp.Value = _gameTcp;
            _inUdp.Value = _gameUdp;
            SetGameMode(_gameMode, false);

            try
            {
                string dir = Path.Combine(ProfileDir, SafeName(name));
                if (Directory.Exists(UserDir))
                    // правки списков не удаляем, а откладываем: применение профиля не должно их терять
            try
            {
                if (Directory.Exists(UserDir))
                {
                    string keep = UserDir + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    Directory.Move(UserDir, keep);
                }
                Directory.CreateDirectory(UserDir);
            }
            catch { }
                if (Directory.Exists(dir))
                    foreach (string f in Directory.GetFiles(dir))
                        File.Copy(f, Path.Combine(UserDir, Path.GetFileName(f)), true);
                ApplyUserLists();
            }
            catch { }

            SaveSettings();
            if (_wantRunning || (_winws != null && !_winws.HasExited)) StartStrategy(true);
            RefreshProfileList();
            SetProfileState("применён профиль: " + name + " (" + parts[1] + ")", Theme.Ok);
            Append("Профиль применён: " + name + " → " + parts[1], Theme.Ok);
        }

        private void DeleteProfile()
        {
            string name = (_profileName.Value ?? "").Trim();
            if (name.Length == 0 && _profileList != null)
            {
                int ln = _profileList.GetLineFromCharIndex(_profileList.SelectionStart);
                if (ln >= 0 && ln < _profileNames.Count) name = _profileNames[ln];
            }
            if (name.Length == 0) { SetProfileState("укажи имя или выбери строку", Theme.Warn); return; }

            List<string> keep = new List<string>();
            bool found = false;
            foreach (string line in ReadProfiles())
            {
                if (line.Split('|')[0] == name) { found = true; continue; }
                keep.Add(line);
            }
            if (!found) { SetProfileState("профиль не найден: " + name, Theme.Warn); return; }

            try
            {
                AtomicWrite(ProfileFile, string.Join(Environment.NewLine, keep.ToArray()) + Environment.NewLine, new UTF8Encoding(false));
                string dir = Path.Combine(ProfileDir, SafeName(name));
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                RefreshProfileList();
                SetProfileState("удалён профиль: " + name, Theme.Warn);
            }
            catch (Exception ex)
            {
                SetProfileState("ошибка: " + ex.Message, Theme.Err);
            }
        }

        // ==================================================== диагностика

        private RichTextBox _diagBox;
        private SlimScroll _diagScroll;
        private Label _diagHint;
        private Panel _diagResultCard;
        private Label _lblDiagState;
        private bool _diagRunning;
        private bool _probeRunning;
        private CancellationTokenSource _probeCts;
        private CancellationTokenSource _diagCts;
        private DiagResult _lastDiagYt;
        private DiagResult _lastDiagDc;
        private Label _lblLiveDiagState;
        private Label _lblLiveDiagSignals;
        private AccentButton _btnIpSniProbe;
        private System.Windows.Forms.Timer _liveDiagTimer;

        private sealed class DiagResult
        {
            public string Host = "";
            public string DnsSystem = "";
            public string DnsPublic = "";
            public string DnsDoh = "";
            public bool DnsMismatch;
            public bool TcpOk;
            public long TcpMs;
            public string TcpError;
            public bool TlsOk;
            public long TlsMs;
            public string TlsError;
            public string Verdict = "";
            public string Advice = "";
        }

        private void SetDiagState(string text, Color color)
        {
            if (_lblDiagState == null) return;
            _lblDiagState.Text = text;
            _lblDiagState.ForeColor = color;
        }

        /// <summary>Идёт ли сейчас обход: свой движок или унаследованный winws.</summary>
        private bool BypassActiveNow()
        {
            return (_engineOwn && TricksterEngine.Running) || (_winws != null && !_winws.HasExited);
        }

        /// <summary>Прокрутить окно диагностики в конец и перерисовать ползунок.</summary>
        private void ScrollDiagToEnd()
        {
            if (_diagScroll != null && !_diagScroll.IsDisposed) { _diagScroll.ScrollToEnd(); return; }
            if (_diagBox == null || _diagBox.IsDisposed) return;
            _diagBox.SelectionStart = _diagBox.TextLength;
            _diagBox.ScrollToCaret();
            _diagBox.Invalidate();
        }

        /// <summary>Подсказка поверх пустого окна результата.</summary>
        private void UpdateDiagHint()
        {
            if (_diagHint == null || _diagHint.IsDisposed) return;
            bool show = _diagBox != null && _diagBox.TextLength == 0;
            _diagHint.Visible = show;
            if (show) _diagHint.BringToFront();
        }

        /// <summary>Цвет строки состояния по вердикту пробы IP/SNI: зелёный — блокировки не видно, красный — похоже на блокировку.</summary>
        private static Color ProbeVerdictColor(string verdict)
        {
            if (string.IsNullOrEmpty(verdict)) return Theme.Warn;
            if (verdict.StartsWith("ограничений не видно", StringComparison.Ordinal)) return Theme.Ok;
            if (verdict.StartsWith("похоже на ограничение", StringComparison.Ordinal) ||
                verdict.StartsWith("TLS рвётся", StringComparison.Ordinal) ||
                verdict.StartsWith("TLS виснет", StringComparison.Ordinal)) return Theme.Err;
            return Theme.Warn;
        }

        /// <summary>Автоматический подбор по вердикту диагностики.</summary>
        private static string Ms2(int ms) { return ms > 0 ? ms + " мс" : "нет"; }

        private static int ProbeMs(string url)
        {
            bool ok;
            double v = MeasureOnce(url, 6000, out ok);
            return ok ? (int)v : -1;
        }

        /// <summary>A/B: замер с обходом и без, чтобы увидеть реальную пользу.</summary>
        private void RunABTest()
        {
            if (_abRunning) return;
            if (_checkBusy) return;
            _checkBusy = true;
            _abRunning = true;
            _abWasRunning = _wantRunning;
            if (_btnAB != null) _btnAB.Enabled = false;
            if (_btnTest != null) _btnTest.Enabled = false;
            Append("=== Сравнение: с движком и без ===", Theme.Warn);
            SetHealth("сравнение: замер с движком...", Theme.Warn);

            Task.Factory.StartNew(delegate
            {
                int dcOn = 0, ytOn = 0, gOn = 0, dcOff = 0, ytOff = 0, gOff = 0;
                try
                {
                    dcOn = ProbeMs(BenchDc[0]);
                    ytOn = ProbeMs(BenchYt[0]);
                    gOn = ProbeMs(BenchGo[0]);

                    try
                    {
                        Invoke((MethodInvoker)delegate
                        {
                            Append("Выключаю движок для второго замера...", Theme.Warn);
                            StopStrategy(true);
                            SetHealth("движок временно выключен тестом", Theme.Warn);
                        });
                        Thread.Sleep(1800);
                    }
                    catch { }

                    dcOff = ProbeMs(BenchDc[0]);
                    ytOff = ProbeMs(BenchYt[0]);
                    gOff = ProbeMs(BenchGo[0]);

                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            Append("С движком:  dc " + Ms2(dcOn) + ", yt " + Ms2(ytOn) + ", g " + Ms2(gOn), Theme.Text);
                            Append("Без движка: dc " + Ms2(dcOff) + ", yt " + Ms2(ytOff) + ", g " + Ms2(gOff), Theme.Text);

                            bool helps = (dcOn > 0 && dcOff < 0) || (ytOn > 0 && ytOff < 0) || (gOn > 0 && gOff < 0);
                            bool useless = dcOn < 0 && dcOff < 0 && ytOn < 0 && ytOff < 0;

                            if (helps)
                            {
                                Append("Итог: движок помогает — без него часть целей недоступна.", Theme.Ok);
                                SetHealth("итог: движок помогает", Theme.Ok);
                            }
                            else if (useless)
                            {
                                Append("Итог: недоступно и с движком, и без — проблема не в фильтрации (DNS, сеть или TCP).", Theme.Err);
                                SetHealth("итог: проблема не в фильтрации", Theme.Err);
                            }
                            else
                            {
                                Append("Итог: без движка тоже работает — на этих целях ограничений не видно.", Theme.Dim);
                                SetHealth("итог: движок не требуется", Theme.Dim);
                            }
                        });
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    try { BeginInvoke((MethodInvoker)delegate { Append("Сравнение прервано: " + ex.Message, Theme.Err); SetHealth("сравнение прервано", Theme.Err); }); } catch { }
                }
                finally
                {
                    // возвращаем обход в то состояние, в котором он был до теста, и в том же вызове снимаем флаги
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            try
                            {
                                if (_abWasRunning) StartStrategy(true);
                                else StopStrategy(true);
                            }
                            finally
                            {
                                _abRunning = false;
                                if (_btnAB != null) _btnAB.Enabled = true;
                                _checkBusy = false;
                                if (_btnTest != null) _btnTest.Enabled = true;
                            }
                        });
                    }
                    catch { }
                }
            });
        }

    private void BuildDiagnosePage()
        {
            Panel p = NewPage("diag");
            Ui.Header(p,"Диагностика","DNS/TCP/TLS-тест и пассивные сигналы — без догадок о причине недоступности.");
            AccentButton run = new AccentButton("Проверить доступность") { Primary = true, Location = new Point(Pad,88), Size = new Size(240,34) };
            run.Click += delegate { RunDiagnose(); }; p.Controls.Add(run);
        _btnIpSniProbe = new AccentButton("Проба IP / SNI…") { Location = new Point(Pad+252,88), Size = new Size(216,34) };
            _btnIpSniProbe.Click += delegate { ConfirmAndRunIpSniProbe(); }; p.Controls.Add(_btnIpSniProbe);
            _lblDiagState = Ui.Label(p,"не запускалась",Theme.Small,Theme.Muted,Pad,132,704,20);

            Panel live = Ui.Card(p,Pad,160,704,168);
            Ui.Label(live,"НАБЛЮДЕНИЯ В РЕАЛЬНОМ ВРЕМЕНИ",Theme.Micro,Theme.Dim,16,10,360,20);
            AccentButton pin = new AccentButton("Закрепить адрес…") { Location = new Point(520,4), Size = new Size(168,28), Anchor = AnchorStyles.Top|AnchorStyles.Right };
            pin.Click += delegate { ShowPinDialog(); };
            Hints.Attach(pin, "Закрепить рабочий адрес: проверить A-записи домена TLS-пробой на 443 и сохранить живые в doh-pins.txt");
            live.Controls.Add(pin);
            _lblLiveDiagState = Ui.Label(live,"движок не запущен — наблюдения появятся после запуска",Theme.Small,Theme.Muted,16,34,672,34);
            _lblLiveDiagSignals = Ui.Label(live,"",Theme.Small,Theme.Text,16,72,672,88);
            live.Layout += delegate
            {
                _lblLiveDiagState.Width = Math.Max(180,live.ClientSize.Width-32);
                _lblLiveDiagSignals.Width = _lblLiveDiagState.Width;
                int pad = (int)Math.Round(16 * Math.Max(1f, live.DeviceDpi / 96f));
                pin.Left = Math.Max(pad, live.ClientSize.Width - pin.Width - pad);
            };
            p.Controls.Add(live);
            _liveDiagTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _liveDiagTimer.Tick += delegate { UpdateLiveDiagnosis(); };
            FormClosed += delegate {
                if (_liveDiagTimer != null) { _liveDiagTimer.Stop(); _liveDiagTimer.Dispose(); _liveDiagTimer = null; }
                if (_probeCts != null) { try { _probeCts.Cancel(); } catch { } }
                if (_providerCts != null) { try { _providerCts.Cancel(); } catch { } }
                if (_diagCts != null) { try { _diagCts.Cancel(); } catch { } }
                if (_empCts != null) { try { _empCts.Cancel(); _empCts.Dispose(); } catch { } }
                if (_noticeTimer != null) { try { _noticeTimer.Stop(); _noticeTimer.Dispose(); _noticeTimer = null; } catch { } }
            };
            if (!UiPreviewMode) _liveDiagTimer.Start();
            UpdateLiveDiagnosis();

            _diagResultCard = Ui.Card(p,Pad,344,750-Pad*2,264);
            Panel resultCard = _diagResultCard;
            Ui.Label(resultCard,"РЕЗУЛЬТАТ ПРОВЕРКИ",Theme.Micro,Theme.Dim,16,10,340,20);
            _diagBox = new RichTextBox();
            _diagBox.AccessibleName = "Результат проверки";
            _diagBox.Location = new Point(16,40); _diagBox.Size = new Size(656,208);
            _diagBox.ReadOnly = true; _diagBox.BorderStyle = BorderStyle.None;
            // Поле того же цвета, что карточка: иначе под ним видна полоса-«подложка» и двойной край
            _diagBox.BackColor = Theme.Panel; _diagBox.ForeColor = Theme.Text; _diagBox.Font = Theme.Mono;
            _diagBox.WordWrap = true; _diagBox.ScrollBars = RichTextBoxScrollBars.None;
            _diagBox.TextChanged += delegate { UpdateDiagHint(); };
            resultCard.Controls.Add(_diagBox);
            _diagScroll = new SlimScroll(_diagBox) { Location = new Point(680,40), Size = new Size(6,208) };
            resultCard.Controls.Add(_diagScroll);
            _diagHint = Ui.Label(resultCard, "Здесь появится результат: нажми «Проверить доступность» или введи домен ниже",
                Theme.Small, Theme.Dim, 16, 40, 656, 208, ContentAlignment.MiddleCenter);
            _diagHint.BackColor = Theme.Panel;
            _diagHint.BringToFront();
            resultCard.Layout += delegate
            {
                // Поле тянется по карточке с равными отступами 16 px: иначе снизу остаётся полоса фона
                int width = Math.Max(180,resultCard.ClientSize.Width-32);
                _diagBox.Width = width-10;
                _diagBox.Height = Math.Max(60,resultCard.ClientSize.Height-56);
                _diagScroll.Left = _diagBox.Right+2; _diagScroll.Height = _diagBox.Height;
                _diagHint.Bounds = _diagBox.Bounds;
            };
            p.Layout += delegate
            {
                live.Width = Math.Max(320,p.ClientSize.Width-Pad*2); resultCard.Width = live.Width;
                _lblDiagState.Width = live.Width;
                // Высота карточки следует за страницей; отступы и высота нижних кнопок — в DPI-пикселях.
                float k = Math.Max(1f, p.DeviceDpi / 96f);
                int gap = (int)Math.Round(12 * k);
                int buttonH = (int)Math.Round(32 * k);
                int bottom = (int)Math.Round(12 * k);
                resultCard.Height = Math.Max((int)Math.Round(220 * k),
                    p.ClientSize.Height - resultCard.Top - gap - buttonH - bottom);
            };
            AddCustomDiagTools(p);
            AddProviderProbeButton(resultCard);
            p.PerformLayout();          // разложить нижний ряд сразу, не дожидаясь первого resize
        }
        private void UpdateLiveDiagnosis()
        {
            if (_lblLiveDiagState == null || _lblLiveDiagSignals == null) return;
            if (_currentPage != "diag") return;          // обновляем, только когда страница видна
            bool running = TricksterEngine.Running;
            if (!running)
            {
                _lblLiveDiagState.Text = "Движок выключен · пассивные сигналы недоступны";
                _lblLiveDiagState.ForeColor = Theme.Muted;
                _lblLiveDiagSignals.Text = "Запусти Трикстер, чтобы собирать наблюдения. Активная проверка запускается отдельно кнопкой выше.";
                return;
            }

            _lblLiveDiagState.Text = "Трикстер активен с " + TricksterEngine.StartedAt.ToString("HH:mm:ss") +
                " · RST-наблюдатель: " + (TricksterEngine.RstObserverOpen
                    ? (TricksterEngine.RstObserverAlive ? "открыт, поток жив" : "открыт, поток завершился")
                    : "не открылся") +
                " · наблюдатель ответов: " + (TricksterEngine.ResponseObserverOpen
                    ? (TricksterEngine.ResponseObserverAlive ? "открыт, поток жив" : "открыт, поток завершился")
                    : "не открылся");
            _lblLiveDiagState.ForeColor = TricksterEngine.RstObserverOpen && TricksterEngine.ResponseObserverOpen &&
                TricksterEngine.RstObserverAlive && TricksterEngine.ResponseObserverAlive
                ? Theme.Ok : Theme.Warn;
            _lblLiveDiagSignals.Text = "ClientHello · " + TricksterEngine.DiagClientHelloSeen.ToString("N0") +
                "\r\nпоздние повторы ≥700 мс · " + TricksterEngine.DiagClientHelloRetries.ToString("N0") +
                "\r\nвходящие TCP · " + TricksterEngine.DiagInboundTcpPayload.ToString("N0") +
                "\r\nэвристика «ответ встал» · " + TricksterEngine.DiagHttpStalls.ToString("N0");
        }

        /// <summary>
        /// Активная проба «IP или SNI». Это сетевой запрос к чужому адресу, поэтому:
        ///   1) спрашиваем владельца каждый раз (ничего не запускается само);
        ///   2) проба ничего не меняет — только измеряет;
        ///   3) результат показываем в окне диагностики; автоматических действий нет.
        /// </summary>
        private void ConfirmAndRunIpSniProbe()
        {
            if (_probeRunning) { SetDiagState("проба уже идёт", Theme.Warn); return; }
            if (_providerProbeRunning) { SetDiagState("сначала дождись пробы провайдера", Theme.Warn); return; }
            bool bypassActive = TricksterEngine.Running || (_winws != null && !_winws.HasExited);
            if (_diagRunning) { SetDiagState("сначала дождись обычной диагностики", Theme.Warn); return; }
            DialogResult answer = MessageBox.Show(this,
                "Сначала выполняется системный DNS-запрос для discord.com. Затем проба откроет до ЧЕТЫРЁХ соединений TCP/TLS на 443: одно контрольное к 1.1.1.1 " +
                "(SNI one.one.one.one) и до трёх — к IPv4-адресам discord.com с SNI discord.com.\n\n" +
                "Это активные сетевые запросы к чужим серверам — проба не меняет трафик.\n" +
                (bypassActive ? "Сейчас движок включён; он может повлиять на результат. Для чистого сравнения останови движок перед пробой.\n" : "") +
                "Проверка сертификатов включена. Настройки и списки не меняются. Продолжить?",  
                "Активная контрольная проба", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            _probeRunning = true;
            _btnIpSniProbe.Enabled = false;
            _probeCts = new CancellationTokenSource();
            CancellationToken probeToken = _probeCts.Token;
            SetDiagState("проба IP/SNI: проверяю…", Theme.Warn);
            Append("Проба IP/SNI: контроль 1.1.1.1 и до трёх IPv4-адресов discord.com (до четырёх соединений TCP/TLS на 443).", Theme.Dim);

            Task.Factory.StartNew(delegate
            {
                ProbeResult res = null;
                string failure = null;
                try
                {
                    string dnsError = null;
                    string[] ips = ResolveProbeIps("discord.com", probeToken, out dnsError);
                    if (dnsError != null)
                    {
                        failure = dnsError;
                    }
                    else
                    {
                        res = IpSniProbe.Run("discord.com", ips, probeToken);
                    }
                }
                catch (Exception ex) { failure = ex.Message; }

                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _probeRunning = false;
                        if (_btnIpSniProbe != null) _btnIpSniProbe.Enabled = true;
                        if (failure != null || res == null)
                        {
                            SetDiagState("проба не выполнена", Theme.Err);
                            Append("Проба IP/SNI не выполнена: " + (failure ?? "нет результата"), Theme.Err);
                            return;
                        }
                        PrintProbe(res);
                        SetDiagState("проба IP/SNI: " + res.Verdict, ProbeVerdictColor(res.Verdict));
                        Append("Проба IP/SNI: " + res.Verdict, Theme.Dim);
                    });
                }
                catch (InvalidOperationException)
                {
                }
            });
        }

        /// <summary>IPv4-адреса хоста с ограничением по времени; ошибка DNS не выдаётся за «нет адресов».</summary>
        private static string[] ResolveProbeIps(string host, CancellationToken ct, out string error)
        {
            error = null;
            Task<string[]> dns = Task.Factory.StartNew(delegate
            {
                List<string> list = new List<string>();
                foreach (IPAddress a in Dns.GetHostAddresses(host))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) list.Add(a.ToString());
                return list.ToArray();
            });
            // Task.Wait на сбойной задаче бросает AggregateException, а не возвращает false,
            // поэтому ждём шагами и отдельно разбираем и отмену, и сбой резолвера.
            Stopwatch dnsWatch = Stopwatch.StartNew();
            while (true)
            {
                if (ct.IsCancellationRequested) { error = "проба отменена"; return new string[0]; }
                long left = 4000 - dnsWatch.ElapsedMilliseconds;
                if (left <= 0)
                {
                    if (dns.IsCompleted) break;
                    ObserveDnsFailure(dns);
                    error = "системный DNS не ответил за 4 с";
                    return new string[0];
                }
                try
                {
                    if (dns.Wait((int)Math.Min(200, left))) break;
                }
                catch (AggregateException ex)
                {
                    Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                    error = "системный DNS не разрешил " + host + ": " + inner.Message;
                    return new string[0];
                }
            }
            try
            {
                string[] all = dns.Result;
                if (all.Length == 0)
                {
                    error = host + ": DNS не вернул ни одного IPv4-адреса (возможно, только IPv6)";
                    return new string[0];
                }
                return all;
            }
            catch (AggregateException ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                error = "системный DNS не разрешил " + host + ": " + inner.Message;
                return new string[0];
            }
        }

        /// <summary>Не бросаем задачу резолвера безнадзорно: её поздний сбой нужно наблюдать, иначе он всплывёт как unobserved.</summary>
        private static void ObserveDnsFailure(Task<string[]> dns)
        {
            dns.ContinueWith(delegate(Task<string[]> t)
            {
                AggregateException ignored = t.Exception;
                GC.KeepAlive(ignored);
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
               TaskScheduler.Default);
        }

        private void PrintProbe(ProbeResult r)
        {
            _diagBox.SelectionColor = Theme.Accent;
            _diagBox.AppendText("=== активная проба: " + r.Host + " ===\r\n");
            _diagBox.SelectionColor = Theme.Text;
            _diagBox.AppendText("контроль 1.1.1.1: TCP " +
                (r.ControlTcpOk ? "ok, " + r.ControlTcpMs + " мс" : "нет: " + r.ControlTcpError) +
                "; TLS " + (r.ControlTlsOk ? "ok" : "нет: " + r.ControlTlsError) + "\r\n");
            foreach (ProbeHop h in r.Hops)
            {
                _diagBox.AppendText("  " + h.Ip + ": TCP " + (h.TcpOk ? "ok, " + h.TcpMs + " мс" : "нет: " + h.TcpError) +
                    "; TLS " + (h.TlsOk ? "ok, " + h.TlsMs + " мс" : "нет: " + h.TlsError) + "\r\n");
            }
            _diagBox.SelectionColor = Theme.Warn;
            _diagBox.AppendText("вывод:        " + r.Verdict + "\r\n");
            _diagBox.SelectionColor = Theme.Muted;
            _diagBox.AppendText("детали:       " + r.Detail + "\r\n");
            _diagBox.AppendText("             один замер — это предположение, а не приговор; повтори для устойчивой картины\r\n");
            _diagBox.AppendText("\r\n");
            _diagBox.SelectionColor = _diagBox.ForeColor;
            ScrollDiagToEnd();
        }

        private void RunDiagnose()
        {
            if (_diagRunning) return;
            if (_probeRunning || _providerProbeRunning) { SetDiagState("сначала дождись активной пробы", Theme.Warn); return; }
            _diagRunning = true;
            _diagCts = new CancellationTokenSource();
            CancellationToken diagToken = _diagCts.Token;
            _diagBox.Clear();
            _lblDiagState.Text = "проверяю...";
            _lblDiagState.ForeColor = Theme.Warn;

            Task.Factory.StartNew(delegate
            {
                DiagResult yt = null;
                DiagResult dc = null;
                string failure = null;
                try
                {
                    if (diagToken.IsCancellationRequested) failure = "отменено";
                    else
                    {
                        bool bypassOn = BypassActiveNow();
                        yt = DiagnoseHost("www.youtube.com", bypassOn);
                        if (!diagToken.IsCancellationRequested)
                            dc = DiagnoseHost("discord.com", bypassOn);
                        else failure = "отменено";
                    }
                }
                catch (Exception ex) { failure = ex.Message; }

                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _diagRunning = false;
                        if (failure != null || yt == null || dc == null)
                        {
                            _lblDiagState.Text = "ошибка проверки";
                            _lblDiagState.ForeColor = Theme.Err;
                            Append("Диагностика не выполнена: " + (failure ?? "нет результата"), Theme.Err);
                            return;
                        }
                        _lastDiagYt = yt;
                        _lastDiagDc = dc;
                        PrintDiag(yt);
                        PrintDiag(dc);
                        Append("Диагностика: yt — " + yt.Verdict + "; discord — " + dc.Verdict, Theme.Dim);
                        _lblDiagState.Text = "готово";
                        _lblDiagState.ForeColor = Theme.Ok;
                    });
                }
                catch (InvalidOperationException)
                {
                }
            });
        }

        private void PrintDiag(DiagResult r)
        {
            Color accent = Theme.Accent;
            _diagBox.SelectionColor = accent;
            _diagBox.AppendText("=== " + r.Host + " ===\r\n");
            _diagBox.SelectionColor = Theme.Text;
            _diagBox.AppendText("DNS системы:  " + r.DnsSystem + "\r\n");
            _diagBox.AppendText("DNS 8.8.8.8:  " + (r.DnsPublic.Length > 0 ? r.DnsPublic : "нет ответа") + "\r\n");
            _diagBox.AppendText("DNS DoH:      " + (r.DnsDoh ?? "нет ответа") + "\r\n");
            if (r.DnsMismatch)
            {
                _diagBox.SelectionColor = Theme.Warn;
                _diagBox.AppendText("адреса не совпадают — DNS-ответы различаются\r\n");
                _diagBox.SelectionColor = Theme.Text;
            }
            _diagBox.AppendText("TCP 443:      " + (r.TcpOk ? "ok, " + r.TcpMs + " мс" : "нет: " + r.TcpError) + "\r\n");
            _diagBox.AppendText("TLS:          " + (r.TlsOk ? "ok, " + r.TlsMs + " мс" : "нет: " + r.TlsError) + "\r\n");
            bool bypassOn = BypassActiveNow();
            _diagBox.SelectionColor = (r.Verdict.StartsWith("ограничений не видно") || r.Verdict.StartsWith("не удалось проверить") || r.Verdict.StartsWith("TLS проходит"))
                ? Theme.Ok : Theme.Err;
            _diagBox.AppendText("вердикт:      " + r.Verdict + "\r\n");
            _diagBox.SelectionColor = Theme.Muted;
            _diagBox.AppendText("совет:        " + r.Advice + "\r\n");
            if (bypassOn)
            {
                _diagBox.SelectionColor = Theme.Warn;
                _diagBox.AppendText("примечание:   движок включён — картина искажена, для чистой проверки выключи его\r\n");
            }
            _diagBox.AppendText("\r\n");
            _diagBox.SelectionColor = _diagBox.ForeColor;
            ScrollDiagToEnd();
        }

        private static DiagResult DiagnoseHost(string host, bool bypassOn)
        {
            DiagResult r = new DiagResult();
            r.Host = host;

            List<string> system = new List<string>();
            try
            {
                foreach (IPAddress a in Dns.GetHostAddresses(host))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) system.Add(a.ToString());
            }
            catch { }
            r.DnsSystem = system.Count > 0 ? string.Join(", ", system.ToArray()) : "не разрешается";

            List<string> pub = DnsQueryA("8.8.8.8", host, 3000);
            r.DnsPublic = pub.Count > 0 ? string.Join(", ", pub.ToArray()) : "";

            string[] doh = null;
            try { doh = Doh.Resolve(host); } catch { }
            r.DnsDoh = (doh != null && doh.Length > 0) ? string.Join(", ", doh) : "нет ответа";

            if (pub.Count > 0 && system.Count > 0)
            {
                bool common = false;
                foreach (string a in system) if (pub.Contains(a)) { common = true; break; }
                r.DnsMismatch = !common;
            }
            // DoH — самый надёжный ориентир: UDP можно подменить
            if (doh != null && doh.Length > 0 && system.Count > 0)
            {
                bool common = false;
                foreach (string a in system) if (Array.IndexOf(doh, a) >= 0) { common = true; break; }
                if (!common) r.DnsMismatch = true;
            }

            if (system.Count == 0)
            {
                r.Verdict = "DNS не отдаёт адреса для " + host;
                r.Advice = "Проверь DNS-серверы: похоже, провайдер отвечает по-своему.";
                return r;
            }

            string ip = system[0];
            Stopwatch sw = Stopwatch.StartNew();
            System.Net.Sockets.TcpClient tcp = new System.Net.Sockets.TcpClient();
            try
            {
                System.Threading.Tasks.Task t = tcp.ConnectAsync(ip, 443);
                if (!t.Wait(6000)) throw new TimeoutException();
                sw.Stop();
                r.TcpOk = true;
                r.TcpMs = sw.ElapsedMilliseconds;
            }
            catch (Exception ex)
            {
                sw.Stop();
                r.TcpMs = sw.ElapsedMilliseconds;
                r.TcpError = Classify(ex, r.TcpMs);
                r.Verdict = r.TcpError.IndexOf("таймаут", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "TCP-соединение на 443 не устанавливается (тихий дроп)"
                    : "RST на этапе TCP";
                r.Advice = "Провайдер режет сам TCP: движок тут вряд ли поможет, проверь сеть или VPN.";
                try { tcp.Close(); } catch { }
                return r;
            }

            try
            {
                System.Net.Security.SslStream ssl = new System.Net.Security.SslStream(tcp.GetStream(), false);
                System.Security.Authentication.SslProtocols protos = System.Security.Authentication.SslProtocols.Tls12;
                try { protos = (System.Security.Authentication.SslProtocols)((int)protos | 12288); } catch { }   // + TLS 1.3, если ОС умеет
                Stopwatch sw2 = Stopwatch.StartNew();
                System.Threading.Tasks.Task t2 = ssl.AuthenticateAsClientAsync(host, null, protos, false);
                if (!t2.Wait(8000)) throw new TimeoutException();
                sw2.Stop();
                r.TlsOk = true;
                r.TlsMs = sw2.ElapsedMilliseconds;
                if (bypassOn)
                {
                    r.Verdict = "TLS проходит — но движок включён, это не чистая проверка";
                    r.Advice = "Выключи движок (Ctrl+Alt+Z или тумблер) и прогони снова: тогда увидишь реальную картину.";
                }
                else
                {
                    r.Verdict = "ограничений не видно";
                    r.Advice = "TLS проходит без движка — значит либо ограничений нет, либо режется не всё (например, только видео).";
                }
                try { ssl.Close(); } catch { }
            }
            catch (Exception ex)
            {
                r.TlsError = Classify(ex, 0);
                if (r.TlsError.IndexOf("RST", StringComparison.OrdinalIgnoreCase) >= 0
                    || r.TlsError.IndexOf("сброс", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.Verdict = "ограничение по SNI: соединение рвётся после ClientHello";
            r.Advice = "Помогают приёмы Трикстера с имитацией или фрагментацией ClientHello: fake+multisplit+seqovl, multisplit+seqovl, fake, hostfakesplit. Если движок включён — выключи и повтори, чтобы увидеть чистую картину.";
                }
                else if (IsCertProblem(ex))
                {
                    r.Verdict = "TLS ломается на сертификате — похоже на TLS-инспекцию";
                    r.Advice = "Проверь антивирус с «проверкой HTTPS», прокси или VPN-клиент.";
                }
                else if (IsUnsupportedProto(ex))
                {
                    r.Verdict = "не удалось проверить: клиент не согласовал протокол TLS";
                    r.Advice = "Это ограничение самой проверки, а не сети. Смотри «Пробу IP / SNI» — она работает через другой стек.";
                }
                else if (r.TlsError.IndexOf("таймаут", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.Verdict = "тихий дроп после ClientHello";
                r.Advice = "Трикстер подбирает приёмы сам: при тихом дропе помогают приёмы с имитацией и TTL (fake, fake+multisplit+seqovl, hostfakesplit) и QUIC-имитация. На странице «Движок» можно сбросить выученные приёмы.";
                }
                else
                {
                    r.Verdict = "TLS не проходит: " + r.TlsError;
                r.Advice = "Приёмы Трикстера подбираются автоматически: сбрось выученные приёмы на странице «Движок» и повтори диагностику; подробности — в журнале и отчёте движка.";
                }
            }
            try { tcp.Close(); } catch { }
            return r;
        }

        private static string Classify(Exception ex, long ms)
        {
            Exception e = ex;
            while (e != null)
            {
                if (e is TimeoutException) return "таймаут";
                System.Net.Sockets.SocketException se = e as System.Net.Sockets.SocketException;
                if (se != null)
                {
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionReset) return "сброс (RST)";
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.TimedOut) return "таймаут";
                    return se.SocketErrorCode.ToString();
                }
                e = e.InnerException;
            }
            Exception last = ex;
            while (last.InnerException != null) last = last.InnerException;
            string msg = last.Message ?? "";
            if (msg.Length > 46) msg = msg.Substring(0, 46);
            return last.GetType().Name + (msg.Length > 0 ? ": " + msg : "");
        }

        private static bool IsUnsupportedProto(Exception ex)
        {
            Exception e = ex;
            while (e != null)
            {
                string m = e.Message ?? "";
                if (m.IndexOf("не поддерживается", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (m.IndexOf("not supported", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (m.IndexOf("unsupported", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                e = e.InnerException;
            }
            return false;
        }

        private static bool IsCertProblem(Exception ex)
        {
            Exception e = ex;
            while (e != null)
            {
                string m = e.Message ?? "";
                if (m.IndexOf("RemoteCertificate", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (m.IndexOf("certificate", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (m.IndexOf("сертификат", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                e = e.InnerException;
            }
            return false;
        }

        /// <summary>Минимальный DNS A-запрос по UDP (для сравнения с системным DNS).</summary>
        private static List<string> DnsQueryA(string server, string host, int timeoutMs)
        {
            List<string> result = new List<string>();
            try
            {
                List<byte> pkt = new List<byte>();
                pkt.Add(0x1A); pkt.Add(0x2B);
                pkt.Add(0x01); pkt.Add(0x00);
                pkt.Add(0x00); pkt.Add(0x01);
                pkt.Add(0x00); pkt.Add(0x00);
                pkt.Add(0x00); pkt.Add(0x00);
                pkt.Add(0x00); pkt.Add(0x00);
                foreach (string part in host.Split('.'))
                {
                    pkt.Add((byte)part.Length);
                    pkt.AddRange(Encoding.ASCII.GetBytes(part));
                }
                pkt.Add(0x00);
                pkt.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });

                using (System.Net.Sockets.UdpClient udp = new System.Net.Sockets.UdpClient())
                {
                    udp.Client.ReceiveTimeout = timeoutMs;
                    udp.Connect(IPAddress.Parse(server), 53);
                    byte[] q = pkt.ToArray();
                    udp.Send(q, q.Length);
                    IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                    byte[] resp = udp.Receive(ref ep);

                    int idx = 12;
                    while (idx < resp.Length && resp[idx] != 0) idx += resp[idx] + 1;
                    idx += 5;
                    int answers = (resp[6] << 8) | resp[7];
                    for (int a = 0; a < answers && idx + 12 <= resp.Length; a++)
                    {
                        if ((resp[idx] & 0xC0) == 0xC0) idx += 2;
                        else { while (idx < resp.Length && resp[idx] != 0) idx += resp[idx] + 1; idx++; }
                        if (idx + 10 > resp.Length) break;
                        int type = (resp[idx] << 8) | resp[idx + 1];
                        int rdlen = (resp[idx + 8] << 8) | resp[idx + 9];
                        int rdata = idx + 10;
                        if (type == 1 && rdlen == 4 && rdata + 4 <= resp.Length)
                        {
                            result.Add(resp[rdata] + "." + resp[rdata + 1] + "." + resp[rdata + 2] + "." + resp[rdata + 3]);
                        }
                        idx = rdata + rdlen;
                    }
                }
            }
            catch { }
            return result;
        }

    }
}

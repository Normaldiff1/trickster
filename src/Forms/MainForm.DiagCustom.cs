using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private DarkInput _customDiagHost;
        private AccentButton _customDiagRun;

        private void AddCustomDiagTools(Panel p)
        {
            _customDiagHost = new DarkInput("") { Size = new Size(184,32), Placeholder = "example.com или URL", AccessibleName = "Свой хост для диагностики" };
            _customDiagRun = new AccentButton("Почему не открывается") { Size = new Size(178,32) };
            AccentButton copy = new AccentButton("Копировать статус") { Size = new Size(150,32) };
            AccentButton save = new AccentButton("Сохранить снимок") { Size = new Size(150,32) };
            _customDiagRun.Click += delegate { RunCustomDiagnose(); };
            _customDiagHost.Submitted += delegate { RunCustomDiagnose(); };
            copy.Click += delegate { CopyBriefStatus(); };
            save.Click += delegate { SaveSnapshot(); };
            ToolTip tip = new ToolTip();
            tip.SetToolTip(_customDiagHost, "Домен или URL, например example.com/page");
            p.Controls.Add(_customDiagHost);
            p.Controls.Add(_customDiagRun);
            p.Controls.Add(copy);
            p.Controls.Add(save);
            p.Layout += delegate
            {
                int width = Math.Max(640, p.ClientSize.Width-Pad*2);
                float k = Math.Max(1f, p.DeviceDpi / 96f);
                int gap = (int)Math.Round(8 * k);
                int rowH = (int)Math.Round(32 * k);
                int hostWidth = Math.Max(150, (width-3*gap)*28/100);
                int runWidth = Math.Max(170, (width-3*gap)*26/100);
                int copyWidth = Math.Max(135, (width-3*gap)*22/100);
                int saveWidth = Math.Max(135, width-3*gap-hostWidth-runWidth-copyWidth);
                int y = _diagResultCard.Bottom + (int)Math.Round(12 * k);
                _customDiagHost.SetBounds(Pad, y, hostWidth, rowH);
                _customDiagRun.SetBounds(_customDiagHost.Right+gap, y, runWidth, rowH);
                copy.SetBounds(_customDiagRun.Right+gap, y, copyWidth, rowH);
                save.SetBounds(copy.Right+gap, y, saveWidth, rowH);
            };
        }

        private void RunCustomDiagnose()
        {
            string host;
            if (!TryNormalizeDiagHost(_customDiagHost.Value, out host))
            {
                SetDiagState("введи домен или URL без пробелов", Theme.Err);
                _customDiagHost.FocusInput();
                return;
            }
            if (_probeRunning || _providerProbeRunning) { SetDiagState("сначала дождись активной пробы", Theme.Warn); return; }
            if (_diagRunning) { SetDiagState("диагностика уже идёт", Theme.Warn); return; }
            _customDiagHost.Value = host;
            _diagRunning = true;
            _customDiagRun.Enabled = false;
            _customDiagHost.Enabled = false;
            _diagBox.Clear();
            SetDiagState("проверяю " + host + "…", Theme.Warn);
            Append("Диагностика своего хоста: " + host, Theme.Warn);
            Task.Factory.StartNew(delegate
            {
                DiagResult result = null;
                string failure = null;
                try
                {
                    bool bypassOn = BypassActiveNow();
                    result = DiagnoseHost(host, bypassOn);
                }
                catch (Exception ex) { failure = ex.GetBaseException().Message; }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _diagRunning = false;
                        if (_customDiagRun != null) _customDiagRun.Enabled = true;
                        if (_customDiagHost != null) _customDiagHost.Enabled = true;
                        if (failure != null || result == null)
                        {
                            SetDiagState("проверка не выполнена", Theme.Err);
                            _diagBox.Text = "Хост: " + host + "\r\nОшибка: " + (failure ?? "нет результата");
                            ScrollDiagToEnd();
                            return;
                        }
                        PrintDiag(result);
                        SetDiagState("готово: " + host, result.TlsOk ? Theme.Ok : Theme.Warn);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private static bool TryNormalizeDiagHost(string raw, out string host)
        {
            host = "";
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string value = raw.Trim();
            Uri uri;
            string candidate = value.IndexOf("://", StringComparison.Ordinal) >= 0 ? value : "http://" + value;
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out uri)) return false;
            host = uri.Host.Trim().TrimEnd('.').ToLowerInvariant();
            if (host.Length == 0 || host.Length > 253 || Uri.CheckHostName(host) == UriHostNameType.Unknown) return false;
            return true;
        }

        internal static string FeatureSelfTest()
        {
            try
            {
                string host;
                if (!TryNormalizeDiagHost(" HTTPS://Example.COM:443/a/b?q=1 ", out host) || host != "example.com")
                    return "feature-ui: FAIL host normalization";
                if (TryNormalizeDiagHost("http://bad host/path", out host)) return "feature-ui: FAIL invalid host";
                if (TailLinesFromText("1\r\n2\r\n3\r\n", 2) != "2" + Environment.NewLine + "3" + Environment.NewLine)
                    return "feature-ui: FAIL tail";
                System.Collections.Generic.Dictionary<string,string> dates = new System.Collections.Generic.Dictionary<string,string>();
                AddTrickDate(dates, "host|youtube.com|4|2026-12-11 12:34:56");
                if (!dates.ContainsKey("host|youtube.com")) return "feature-ui: FAIL trick date parsing";
                string table = FormatTrickSnapshot(new string[] { "приём: youtube.com → hostfakesplit" }, dates);
                if (table.IndexOf("12-11 12:34", StringComparison.Ordinal) < 0) return "feature-ui: FAIL target table";
                string taskXml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions><Exec><Command>\"C:\\A&amp;B\\Trickster.exe\"</Command><Arguments>--quiet --start</Arguments></Exec></Actions></Task>";
                if (!AutostartXmlMatches(taskXml, @"C:\A&B\Trickster.exe")) return "feature-ui: FAIL autostart xml decode";
                if (AutostartXmlMatches(taskXml, @"C:\Other\Trickster.exe")) return "feature-ui: FAIL autostart xml exe";
                if (AutostartXmlMatches(taskXml.Replace("--quiet --start", "--start"), @"C:\A&B\Trickster.exe")) return "feature-ui: FAIL autostart xml args";
                if (!AutostartXmlMatches(taskXml.Replace("--quiet --start", "--QUIET --START"), @"C:\A&B\Trickster.exe")) return "feature-ui: FAIL autostart xml args case";
                string target = AutostartTargetPath();
                if (!target.EndsWith("\\Trickster\\app\\Trickster.exe", StringComparison.OrdinalIgnoreCase)
                    || !AutostartXmlMatches(taskXml.Replace(@"C:\A&amp;B\Trickster.exe", target.Replace("&", "&amp;")), target))
                    return "feature-ui: FAIL autostart target";
                string taskTarget = taskXml.Replace(@"C:\A&amp;B\Trickster.exe", target.Replace("&", "&amp;"));
                if (AutostartNeedsMigrate(null, @"C:\Other\Trickster.exe", target)) return "feature-ui: FAIL autostart migrate null";
                if (AutostartNeedsMigrate(taskXml.Replace("Trickster.exe", "Other.exe"), @"C:\Other\Trickster.exe", target)) return "feature-ui: FAIL autostart migrate foreign";
                if (!AutostartNeedsMigrate(taskXml, @"D:\New\Trickster.exe", target)) return "feature-ui: FAIL autostart migrate old task";
                if (!AutostartNeedsMigrate(taskXml, @"C:\A&B\Trickster.exe", target)) return "feature-ui: FAIL autostart migrate current old";
                if (AutostartNeedsMigrate(taskTarget, target, target)) return "feature-ui: FAIL autostart migrate target";
                if (!AutostartNeedsMigrate(taskTarget, @"D:\New\Trickster.exe", target)) return "feature-ui: FAIL autostart migrate new exe";
                string shaA = new string('a', 64), shaB = new string('b', 64);
                if (ShaFromBody("## SHA256\n" + shaA + "  Trickster.exe\n") != shaA.ToUpperInvariant()) return "feature-ui: FAIL sha single";
                if (ShaFromBody("SHA-256 Trickster.exe " + shaA + "\nSHA-256 " + shaB) != shaA.ToUpperInvariant()) return "feature-ui: FAIL sha named";
                if (ShaFromBody("SHA-256 " + shaA + "\nSHA-256 " + shaB) != null) return "feature-ui: FAIL sha ambiguous";
                if (ShaFromBody("SHA-256 " + shaA + "\nSHA-256 " + shaA) != shaA.ToUpperInvariant()) return "feature-ui: FAIL sha duplicate";
                if (!IsGoogleFamily("i.ytimg.com") || !IsGoogleFamily("googlevideo.com") || IsGoogleFamily("notgoogle.com") || IsGoogleFamily("youtube.com.evil.ru"))
                    return "feature-ui: FAIL google family";
                System.Collections.Generic.List<string> ipA = new System.Collections.Generic.List<string>(new string[] { "1.2.3.4", "5.6.7.8" });
                System.Collections.Generic.List<string> ipB = new System.Collections.Generic.List<string>(new string[] { "1.2.3.4", "5.6.7.8" });
                System.Collections.Generic.List<string> ipC = new System.Collections.Generic.List<string>(new string[] { "1.2.3.4" });
                if (!SameIpList(ipA, ipB) || SameIpList(ipA, ipC)) return "feature-ui: FAIL same ip list";
                if (Doh.TlsAlive("not-an-ip", 443, 50, "www.google.com")) return "feature-ui: FAIL tls probe invalid ip";
                if (Doh.AliveIps(new string[] { "not-an-ip" }, 443, 50, 3, "www.google.com").Count != 0) return "feature-ui: FAIL alive ips invalid ip";
                string hsErr;
                if (TricksterEngine.HotspotWifiValid("", "12345678", out hsErr) || TricksterEngine.HotspotWifiValid("My Hotspot", "1234567", out hsErr)
                    || TricksterEngine.HotspotWifiValid("My Hotspot", new string('x', 64), out hsErr) || TricksterEngine.HotspotWifiValid("My\nHotspot", "12345678", out hsErr)
                    || !TricksterEngine.HotspotWifiValid("1337CLOUD 0969", "12345678", out hsErr) || !TricksterEngine.HotspotWifiValid("Точка", "пароль123", out hsErr))
                    return "feature-ui: FAIL hotspot validation";
                System.Collections.Generic.Dictionary<string, string> hsOut = TricksterEngine.ParseHotspotOutput("state=On\r\nclients=2\r\nssid=1337CLOUD 0969\r\npass=a=b=c\r\nband=2\r\nerror=\r\n");
                if (hsOut["state"] != "On" || hsOut["clients"] != "2" || hsOut["ssid"] != "1337CLOUD 0969" || hsOut["pass"] != "a=b=c" || hsOut["band"] != "2")
                    return "feature-ui: FAIL hotspot output parse";
                if (TricksterEngine.ParseHotspotOutput("").Count != 0 || TricksterEngine.ParseHotspotOutput("  \r\nмусор\r\n").Count != 0)
                    return "feature-ui: FAIL hotspot output empty";
                if (TricksterEngine.HotspotParseState("On") != 1 || TricksterEngine.HotspotParseState("off") != 2 || TricksterEngine.HotspotParseState("InTransition") != 3
                    || TricksterEngine.HotspotParseState("") != 0 || TricksterEngine.HotspotParseState("garbage") != 0)
                    return "feature-ui: FAIL hotspot state parse";
                if (HotspotSpeedText(0) != "" || HotspotSpeedText(1023) != "" || HotspotSpeedText(1024) != "1 КБ/с"
                    || HotspotSpeedText(1048576) != "1,0 МБ/с" || HotspotSpeedText(1572864) != "1,5 МБ/с")
                    return "feature-ui: FAIL hotspot speed text";
                if (!ProbeTrickOk("HTTP/1.1 301 Moved Permanently\r\nLocation: https://www.youtube.com/\r\n\r\n", 1024))
                    return "feature-ui: FAIL probe redirect";
                if (ProbeTrickOk("HTTP/1.1 301 Moved Permanently\r\nContent-Length: 0\r\n\r\n", 1024))
                    return "feature-ui: FAIL probe redirect no location";
                if (ProbeTrickOk("HTTP/1.1 200 OK\r\n\r\n" + new string('x', 1023), 1024))
                    return "feature-ui: FAIL probe short body";
                if (!ProbeTrickOk("HTTP/1.1 200 OK\r\n\r\n" + new string('x', 1024), 1024))
                    return "feature-ui: FAIL probe body ok";
                if (ProbeTrickOk("", 1024) || ProbeTrickOk(null, 1024))
                    return "feature-ui: FAIL probe empty";
                if (!ProbeTrickOk("HTTP/1.1 302 Found\r\nlocation: https://www.youtube.com/\r\n\r\n", 1024)
                    || !ProbeTrickOk("HTTP/1.1 307 Temporary Redirect\r\nContent-Length: 0\r\nLocation: /watch\r\n\r\n", 1024))
                    return "feature-ui: FAIL probe redirect variants";
                if (ProbeTrickOk("HTTP/1.1 304 Not Modified\r\nLocation: https://www.youtube.com/\r\n\r\n", 1024)
                    || ProbeTrickOk("HTTP/1.1 399 Custom\r\nLocation: https://www.youtube.com/\r\n\r\n", 1024)
                    || ProbeTrickOk("HTTP/1.1 301 Moved Permanently\r\nLocation:   \r\n\r\n", 1024)
                    || ProbeTrickOk("HTTP/1.1 301 Moved Permanently\r\nX-Location: https://www.youtube.com/\r\n\r\n", 1024)
                    || ProbeTrickOk("HTTP/1.1 301 Moved Permanently\r\n\r\nLocation: https://www.youtube.com/", 1024))
                    return "feature-ui: FAIL probe redirect strict";
                if (string.Join(",", BuildAutoTuneCandidates(false, new int[] { 100, 102 })) != "3,0,1,4,5,6,100,102,2")
                    return "feature-ui: FAIL autotune candidates";
                if (string.Join(",", BuildAutoTuneCandidates(true, null)) != "0,4,3,1,5,6,2"
                    || string.Join(",", BuildAutoTuneCandidates(true, new int[0])) != "0,4,3,1,5,6,2")
                    return "feature-ui: FAIL autotune discord candidates";
                using (ToggleSwitch tgTest = new ToggleSwitch())
                {
                    if ((tgTest.AccessibilityObject.State & AccessibleStates.Checked) != 0) return "feature-ui: FAIL toggle accessible off";
                    tgTest.On = true;
                    if ((tgTest.AccessibilityObject.State & AccessibleStates.Checked) == 0 || tgTest.AccessibilityObject.DefaultAction.Length == 0)
                        return "feature-ui: FAIL toggle accessible on";
                    tgTest.AccessibilityObject.DoDefaultAction();
                    if (tgTest.On) return "feature-ui: FAIL toggle accessible action";
                    tgTest.On = true;
                    tgTest.Enabled = false;
                    if ((tgTest.AccessibilityObject.State & AccessibleStates.Unavailable) == 0) return "feature-ui: FAIL toggle accessible disabled";
                    tgTest.AccessibilityObject.DoDefaultAction();
                    if (!tgTest.On) return "feature-ui: FAIL toggle accessible action disabled";
                }
                using (AccentButton abTest = new AccentButton("Тест"))
                {
                    int abClicks = 0;
                    abTest.Click += delegate { abClicks++; };
                    if (abTest.AccessibilityObject.DefaultAction.Length == 0) return "feature-ui: FAIL button accessible action";
                    abTest.AccessibilityObject.DoDefaultAction();
                    if (abClicks != 1) return "feature-ui: FAIL button accessible click";
                    abTest.Enabled = false;
                    abTest.AccessibilityObject.DoDefaultAction();
                    if (abClicks != 1) return "feature-ui: FAIL button accessible disabled";
                    abTest.Enabled = true;
                    abTest.Text = "Другой";
                    if (abTest.AccessibleName != "Другой") return "feature-ui: FAIL button accessible name";
                    abTest.AccessibleName = "Особое имя";
                    abTest.Text = "Третий";
                    if (abTest.AccessibleName != "Особое имя") return "feature-ui: FAIL button accessible custom name";
                }
                using (AccentButton abExplicit = new AccentButton("Один"))
                {
                    // Имя, заданное снаружи и совпавшее с текущим текстом, всё равно считается явным.
                    abExplicit.AccessibleName = "Один";
                    abExplicit.Text = "Два";
                    if (abExplicit.AccessibleName != "Один") return "feature-ui: FAIL button explicit same name";
                    abExplicit.AccessibleName = null;
                    abExplicit.Text = "Три";
                    if (abExplicit.AccessibleName != "Три") return "feature-ui: FAIL button auto name after reset";
                }
                using (DarkInput diTest = new DarkInput("") { Placeholder = "example.com", AccessibleName = "Свой хост для диагностики" })
                {
                    TextBox inner = null;
                    foreach (Control cc in diTest.Controls) { inner = cc as TextBox; if (inner != null) break; }
                    if (inner == null || inner.AccessibleName != "Свой хост для диагностики" || inner.AccessibleDescription != "example.com") return "feature-ui: FAIL input accessible name";
                }
                using (SliderBar sbTest = new SliderBar { Caption = "Повторы имитаций движка", Min = 0, Max = 20, Step = 1, Suffix = "", ZeroText = "по умолчанию", Value = 0 })
                {
                    if (sbTest.AccessibleName != "Повторы имитаций движка") return "feature-ui: FAIL slider accessible name";
                    if (sbTest.AccessibilityObject.Role != AccessibleRole.Slider) return "feature-ui: FAIL slider accessible role";
                    if (sbTest.AccessibilityObject.Value != "по умолчанию") return "feature-ui: FAIL slider accessible zero";
                    sbTest.Value = 3;
                    if (sbTest.AccessibilityObject.Value != "3") return "feature-ui: FAIL slider accessible value";
                    SliderUiaProvider suia = new SliderUiaProvider(sbTest);
                    if (suia.GetPatternProvider(RangeValuePatternIdentifiers.Pattern.Id) != suia) return "feature-ui: FAIL slider uia pattern";
                    if (suia.GetPatternProvider(10000) != null) return "feature-ui: FAIL slider uia foreign pattern";
                    if (suia.GetPropertyValue(AutomationElementIdentifiers.ControlTypeProperty.Id) != ControlType.Slider) return "feature-ui: FAIL slider uia control type";
                    if (!object.Equals(suia.GetPropertyValue(AutomationElementIdentifiers.NameProperty.Id), "Повторы имитаций движка")) return "feature-ui: FAIL slider uia name";
                    if (!object.Equals(suia.GetPropertyValue(AutomationElementIdentifiers.IsRangeValuePatternAvailableProperty.Id), true)) return "feature-ui: FAIL slider uia available";
                    if (!object.Equals(suia.GetPropertyValue(AutomationElementIdentifiers.IsEnabledProperty.Id), true)) return "feature-ui: FAIL slider uia enabled";
                    IRangeValueProvider rv = suia;
                    if (rv.Minimum != 0 || rv.Maximum != 20 || rv.SmallChange != 1 || rv.LargeChange != 5 || rv.Value != 3 || rv.IsReadOnly) return "feature-ui: FAIL slider uia range";
                    rv.SetValue(7.4);
                    if (sbTest.Value != 7 || rv.Value != 7) return "feature-ui: FAIL slider uia set";
                    bool suiaThrew = false;
                    try { rv.SetValue(-1); } catch (ArgumentOutOfRangeException) { suiaThrew = true; }
                    if (!suiaThrew || sbTest.Value != 7) return "feature-ui: FAIL slider uia low";
                    suiaThrew = false;
                    try { rv.SetValue(double.NaN); } catch (ArgumentOutOfRangeException) { suiaThrew = true; }
                    if (!suiaThrew) return "feature-ui: FAIL slider uia nan";
                    sbTest.Enabled = false;
                    if (!rv.IsReadOnly) return "feature-ui: FAIL slider uia readonly";
                    bool suiaDisabled = false;
                    try { rv.SetValue(5); } catch (ElementNotEnabledException) { suiaDisabled = true; }
                    if (!suiaDisabled || sbTest.Value != 7) return "feature-ui: FAIL slider uia disabled";
                    sbTest.Enabled = true;
                    rv.SetValue(20);
                    if (sbTest.Value != 20 || rv.Value != 20) return "feature-ui: FAIL slider uia max";
                    rv.SetValue(0);
                    if (sbTest.Value != 0 || sbTest.AccessibilityObject.Value != "по умолчанию") return "feature-ui: FAIL slider uia zero";
                }
                using (SliderBar slRepeat = new SliderBar { Caption = "Повторы имитаций движка", Min = 0, Max = 20, Step = 1, Suffix = "", ZeroText = "по умолчанию" })
                {
                    // ползунок «Повторы имитаций движка» должен читать своё значение (раньше обработчик брал устаревший _repeatOverride)
                    int repeatOverride = 0;
                    slRepeat.ValueChanged += delegate { repeatOverride = RepeatFromSlider(slRepeat); };
                    slRepeat.Value = 5;
                    if (repeatOverride != 5) return "feature-ui: FAIL repeat slider read";
                    slRepeat.Value = 0;
                    if (repeatOverride != 0) return "feature-ui: FAIL repeat slider zero";
                }
                using (SliderBar slClamp = new SliderBar { Min = -50, Max = 50, Step = 1, Value = -3 })
                {
                    if (RepeatFromSlider(slClamp) != 0) return "feature-ui: FAIL repeat slider clamp low";
                    slClamp.Value = 25;
                    if (RepeatFromSlider(slClamp) != 20) return "feature-ui: FAIL repeat slider clamp high";
                }
                using (StrategyChip scTest = new StrategyChip(new Strategy { Name = "Тест" }))
                {
                    int scClicks = 0;
                    scTest.Click += delegate { scClicks++; };
                    scTest.Selected = true;
                    if ((scTest.AccessibilityObject.State & AccessibleStates.Checked) == 0) return "feature-ui: FAIL chip accessible checked";
                    scTest.AccessibilityObject.DoDefaultAction();
                    if (scClicks != 1) return "feature-ui: FAIL chip accessible click";
                }
                using (TabButton tbTest = new TabButton("Тест"))
                {
                    int tbClicks = 0;
                    tbTest.Click += delegate { tbClicks++; };
                    tbTest.Selected = true;
                    if ((tbTest.AccessibilityObject.State & AccessibleStates.Selected) == 0) return "feature-ui: FAIL tab accessible selected";
                    tbTest.AccessibilityObject.DoDefaultAction();
                    if (tbClicks != 1) return "feature-ui: FAIL tab accessible click";
                }
                using (FlowTile ftTest = new FlowTile("home", "Поток", "home", "Поток"))
                {
                    int ftClicks = 0;
                    ftTest.Click += delegate { ftClicks++; };
                    ftTest.Selected = true;
                    if ((ftTest.AccessibilityObject.State & AccessibleStates.Selected) == 0) return "feature-ui: FAIL tile accessible selected";
                    ftTest.AccessibilityObject.DoDefaultAction();
                    if (ftClicks != 1) return "feature-ui: FAIL tile accessible click";
                }
                using (LabCard lcTest = new LabCard("fake", "Подделка", "fake"))
                {
                    int lcClicks = 0;
                    lcTest.Click += delegate { lcClicks++; };
                    if (lcTest.AccessibleRole != AccessibleRole.ListItem) return "feature-ui: FAIL lab card role";
                    if ((lcTest.AccessibilityObject.State & AccessibleStates.Selected) != 0) return "feature-ui: FAIL lab card accessible off";
                    lcTest.Selected = true;
                    if ((lcTest.AccessibilityObject.State & AccessibleStates.Selected) == 0) return "feature-ui: FAIL lab card accessible selected";
                    lcTest.AccessibilityObject.DoDefaultAction();
                    if (lcClicks != 1) return "feature-ui: FAIL lab card accessible click";
                    lcTest.Count = 3;
                    if (lcTest.AccessibleName.IndexOf("3", StringComparison.Ordinal) < 0) return "feature-ui: FAIL lab card accessible count";
                }
                // «Поток»: формат чисел, разбор строк движка и релея.
                if (FlowFmt.Speed(0) != "" || FlowFmt.Speed(1023) != "" || FlowFmt.Speed(1024) != "1 КБ/с"
                    || FlowFmt.Speed(1048576) != "1,0 МБ/с" || FlowFmt.Speed(1572864) != "1,5 МБ/с" || FlowFmt.Speed(104857600) != "100,0 МБ/с")
                    return "feature-ui: FAIL flow speed text";
                if (FlowFmt.Latency(-1) != "—" || FlowFmt.Latency(0) != "0 мс" || FlowFmt.Latency(41.4) != "41 мс" || FlowFmt.Latency(1200) != "1200 мс")
                    return "feature-ui: FAIL flow latency text";
                if (FlowView.HistoryScaleMs(0) != 180 || FlowView.HistoryScaleMs(274) != 300 || FlowView.HistoryScaleMs(2939) != 2940 || FlowView.HistoryScaleMs(2940) != 3000 || FlowView.HistoryScaleMs(5000) != 3000 || FlowView.HistoryScaleMs(int.MaxValue) != 3000 || FlowView.HistoryScaleMs(-1) != 180)
                    return "feature-ui: FAIL flow history scale";
                if (FlowBoard.ShortTrick("fake+multisplit+seqovl") != "multisplit"
                    || FlowBoard.ShortTrick("fake+multisplit (seqovl)") != "multisplit"
                    || FlowBoard.ShortTrick("fake (www.google.com) + multisplit (seqovl)") != "multisplit"
                    || FlowBoard.ShortTrick("multisplit+seqovl (681)") != "multisplit"
                    || FlowBoard.ShortTrick("fake+multidisorder (1, midsld, badseq)") != "multidisorder"
                    || FlowBoard.ShortTrick("multidisorder (1, midsld)") != "multidisorder"
                    || FlowBoard.ShortTrick("fake+fakedsplit") != "fakedsplit"
                    || FlowBoard.ShortTrick("hostfakesplit (www.google.com)") != "hostfakesplit"
                    || FlowBoard.ShortTrick("hostfakesplit (склейка ClientHello)") != "hostfakesplit"
                    || FlowBoard.ShortTrick("fake (www.google.com)+multisplit (seqovl)") != "multisplit"
                    || FlowBoard.ShortTrick("fake (www.google.com)+multidisorder") != "multidisorder"
                    || FlowBoard.ShortTrick("fake") != "fake"
                    || FlowBoard.ShortTrick("split-pos 1, midsld, midsld+2") != "split-pos"
                    || FlowBoard.ShortTrick("своя #101") != "своя #101"
                    || FlowBoard.ShortTrick("приём не подтвердился, но часть сегментов ушла") != "частично"
                    || FlowBoard.ShortTrick("без приёма") != "без обхода"
                    || FlowBoard.ShortTrick("релей") != "релей"
                    || FlowBoard.ShortTrick("напрямую") != "напрямую"
                    || FlowBoard.ShortTrick("HTTP: Host в верхнем регистре") != "http")
                    return "feature-ui: FAIL flow trick short";
                DateTime now = new DateTime(2026, 12, 27, 1, 0, 0, DateTimeKind.Utc);
                FlowBoard board = new FlowBoard();
                board.Feed("Трикстер: youtubei.googleapis.com → fake", now);
                FlowLane yt = board.Find("youtubei.googleapis.com");
                if (yt == null || yt.Trick != "fake" || yt.Kind != 0 || yt.Relay) return "feature-ui: FAIL flow feed trick";
                if (yt.Family != "fake") return "feature-ui: FAIL flow lane family fake";
                board.Feed("Трикстер: youtubei.googleapis.com не пробилось fake → переключаюсь на fake+multisplit+seqovl (запомнил за хостом)", now.AddSeconds(1));
                if (yt.OldTrick != "fake" || yt.Trick != "multisplit" || yt.Kind != 1 || !yt.Hot(now.AddSeconds(2))) return "feature-ui: FAIL flow feed failover";
                if (yt.Family != "split") return "feature-ui: FAIL flow lane family failover";
                board.Feed("Трикстер: redirector.googlevideo.com — fake не помог дважды, хост без обхода (30 мин, потом проверю снова)", now);
                FlowLane rd = board.Find("redirector.googlevideo.com");
                if (rd == null || rd.Trick != "без обхода" || rd.Kind != 4) return "feature-ui: FAIL flow feed off";
                if (rd.Family != "direct") return "feature-ui: FAIL flow lane family off";
                board.UpdateRelayLive("rr3---sn-jvhnu5g-n8ml.googlevideo.com\t142.250.74.46\t4096\t41\nwww.google.com\t142.250.74.1\t2048\t12\n", now.AddSeconds(3));
                FlowLane rl = board.Find("rr3---sn-jvhnu5g-n8ml.googlevideo.com");
                if (rl == null || !rl.Relay || rl.Kind != 2 || rl.Trick != "релей" || rl.Ms < 40 || rl.Ms > 42) return "feature-ui: FAIL flow relay lane";
                if (rl.Family != "") return "feature-ui: FAIL flow lane family relay";
                board.Feed("Трикстер: www.google.com → fake", now.AddSeconds(4));
                FlowLane gg = board.Find("www.google.com");
                if (gg == null || !gg.Relay || gg.Kind != 2 || gg.Trick != "релей") return "feature-ui: FAIL flow relay keeps lane";
                board.UpdateRelayLive("", now.AddSeconds(5));
                if (board.Find("rr3---sn-jvhnu5g-n8ml.googlevideo.com") != null || board.Find("www.google.com") != null) return "feature-ui: FAIL flow relay gone";
                board.UpdateDirectLive("rr1---sn-test.googlevideo.com\t142.250.74.9\t8192\t1000\n", now.AddSeconds(6));
                FlowLane dl = board.Find("rr1---sn-test.googlevideo.com");
                if (dl == null || dl.Relay || dl.Trick != "напрямую" || dl.Kind != 4) return "feature-ui: FAIL flow direct lane";
                if (dl.Family != "") return "feature-ui: FAIL flow lane family direct";
                // «fakedsplit» у полосы — это и приём 6 (fake+fakedsplit), и «fakedsplit (tls mod)»;
                // семейство для клика берётся из исходного имени приёма, а не из короткой подписи.
                board.Feed("Трикстер: discord.com → fake+fakedsplit", now.AddSeconds(7));
                FlowLane dc = board.Find("discord.com");
                if (dc == null || dc.Trick != "fakedsplit" || dc.Family != "fakedsplit") return "feature-ui: FAIL flow lane family fakedsplit";
                board.Feed("Трикстер: telegram.org → fakedsplit (tls mod)", now.AddSeconds(8));
                FlowLane tg = board.Find("telegram.org");
                if (tg == null || tg.Trick != "fakedsplit" || tg.Family != "split") return "feature-ui: FAIL flow lane family tls mod";
                // Вытесняется самая давняя полоса (а не только что появившаяся): новые остаются, старые уходят.
                board.Feed("Трикстер: h0.example → fake", now.AddSeconds(9));
                board.Feed("Трикстер: h1.example → fake", now.AddSeconds(10));
                board.Feed("Трикстер: h2.example → fake", now.AddSeconds(11));
                board.Feed("Трикстер: h3.example → fake", now.AddSeconds(12));
                board.Feed("Трикстер: x.example → fake+fakedsplit", now.AddSeconds(13));
                board.Feed("Трикстер: h4.example → fake", now.AddSeconds(14));
                if (board.Find("redirector.googlevideo.com") != null || board.Find("x.example") == null || board.Lanes[0].Host != "h4.example") return "feature-ui: FAIL flow drop oldest";
                // свежий трафик поднимает полосу наверх
                board.UpdateDirectLive("x.example\t162.159.135.232\t4096\t1000\n", now.AddSeconds(20));
                FlowLane xb = board.Find("x.example");
                if (xb == null || xb.Trick != "fakedsplit" || xb.Family != "fakedsplit") return "feature-ui: FAIL flow lane family restored";
                if (board.Lanes[0].Host != "x.example") return "feature-ui: FAIL flow fresh traffic on top";
                // Равный SeenAt (пачка подключений в одном такте): жертва — нижняя строка, а не верхняя свежая.
                FlowBoard tie = new FlowBoard();
                DateTime tieNow = new DateTime(2026, 12, 27, 2, 0, 0, DateTimeKind.Utc);
                for (int ti = 0; ti < 10; ti++)
                {
                    tie.Feed("Трикстер: t" + ti + ".example → fake", tieNow);
                }
                tie.Feed("Трикстер: t10.example → fake", tieNow);
                if (tie.Find("t0.example") != null || tie.Find("t1.example") == null || tie.Find("t10.example") == null || tie.Lanes[0].Host != "t10.example") return "feature-ui: FAIL flow drop oldest tie";
                // Свежие байты раньше окна замера (0.35 с): полоса обновляется и поднимается наверх сразу,
                // а не после следующего такта (NIT DeepSeek 29.12.2026).
                FlowBoard fresh = new FlowBoard();
                DateTime freshNow = new DateTime(2026, 12, 27, 3, 0, 0, DateTimeKind.Utc);
                for (int fi = 0; fi < 10; fi++)
                {
                    fresh.UpdateDirectLive("f" + fi + ".example\t142.250.74.9\t4096\t1000\n", freshNow);
                }
                fresh.UpdateDirectLive("f0.example\t142.250.74.9\t8192\t1000\n", freshNow.AddMilliseconds(300));
                FlowLane f0 = fresh.Find("f0.example");
                if (f0 == null || f0.SeenAt != freshNow.AddMilliseconds(300) || fresh.Lanes[0].Host != "f0.example") return "feature-ui: FAIL flow fresh bytes first tick";
                fresh.UpdateDirectLive("f9.example\t142.250.74.9\t8192\t1000\n", freshNow.AddMilliseconds(300));
                fresh.UpdateDirectLive("f10.example\t142.250.74.9\t4096\t1000\n", freshNow.AddMilliseconds(300));
                if (fresh.Find("f1.example") != null || fresh.Find("f0.example") == null || fresh.Lanes[0].Host != "f10.example" || fresh.Lanes[2].Host != "f0.example") return "feature-ui: FAIL flow fresh bytes touch drop";
                // Полоса, ушедшая по простою (>90 с), возвращается по живому трафику с тем же приёмом и семейством.
                board.Feed("Трикстер: idle.example → fake", now.AddSeconds(21));
                board.Age(now.AddSeconds(120));
                if (board.Find("idle.example") != null) return "feature-ui: FAIL flow age removes lane";
                board.UpdateDirectLive("idle.example\t142.250.74.9\t8192\t1000\n", now.AddSeconds(121));
                FlowLane idle = board.Find("idle.example");
                if (idle == null || idle.Trick != "fake" || idle.Family != "fake") return "feature-ui: FAIL flow age keeps trick";
                // Голосовой «voice:new» несёт размер пакета — ключ дедупа без него, иначе голос съедает лимит строк.
			if (TricksterEngine.LogFirstKey("voice:new:50004:2", " голос: поток → 1.2.3.4:50004, первый вид 2, размер 640") != TricksterEngine.LogFirstKey("voice:new:50004:2", " голос: поток → 1.2.3.4:50004, первый вид 2, размер 1200")) return "feature-ui: FAIL voice log key";
			if (TricksterEngine.LogFirstKey("voice:in:2:50001", " голос: ВХОДЯЩИЙ RTP/RTCP на порт 50001 (120 б)") != TricksterEngine.LogFirstKey("voice:in:2:50001", " голос: ВХОДЯЩИЙ RTP/RTCP на порт 50001 (160 б)")) return "feature-ui: FAIL voice in log key";
			if (TricksterEngine.LogFirstKey("quic:ok", " поддельный QUIC Initial ушёл (1200 б)") != TricksterEngine.LogFirstKey("quic:ok", " поддельный QUIC Initial ушёл (1250 б)")) return "feature-ui: FAIL quic log key";
			if (TricksterEngine.LogFirstKey("rst:sup:youtu.be", " RST нашего потока к цели отброшен (идёт проверка)") == TricksterEngine.LogFirstKey("rst:sup:youtu.be", " RST нашего потока к цели отброшен (свежий приём, лимит не исчерпан)")) return "feature-ui: FAIL rst log key";
			if (TricksterEngine.LogFirstKey("udp-check.example.com", " → fake") == TricksterEngine.LogFirstKey("udp-check.example.com", " → hostfakesplit (www.google.com)")) return "feature-ui: FAIL udp host log key";
			if (TricksterEngine.LogFirstKey("rr3---sn-jvhnu5g-n8me.googlevideo.com", " → fake") == TricksterEngine.LogFirstKey("rr3---sn-jvhnu5g-n8me.googlevideo.com", " → hostfakesplit (www.google.com)")) return "feature-ui: FAIL host log key";
                FlowBoard demo = new FlowBoard();
                demo.SeedDemo(now);
                FlowLane dg = demo.Find("www.google.com");
                if (dg == null || dg.Family != "hfs") return "feature-ui: FAIL flow demo family";
                // «Поток» с клавиатуры и для средств автоматизации: полосы — дочерние элементы списка,
                // кнопка питания остаётся в дереве, действие «Открыть» ведёт в «Приёмы» тем же путём, что и клик мышью.
                FlowView fv = new FlowView();
                try
                {
                    if (!fv.TabStop || fv.AccessibleRole != AccessibleRole.List) return "feature-ui: FAIL flow tabstop";
                    fv.Size = new Size(908, 648);
                    fv.Board.SeedDemo(now);
                    AccessibleObject fa = fv.AccessibilityObject;
                    if (fa == null || fa.Role != AccessibleRole.List || fa.GetChildCount() != 8) return "feature-ui: FAIL flow a11y children";
                    string openedHost = null, openedFamily = null;
                    fv.LaneActivated += delegate(string h, string f) { openedHost = h; openedFamily = f; };
                    AccessibleObject ggChild = null, relayChild = null, lastLaneChild = null;
                    for (int i = 0; i < 7; i++)
                    {
                        AccessibleObject ch = fa.GetChild(i);
                        if (ch == null) return "feature-ui: FAIL flow a11y child null";
                        if (ch.Name == "www.google.com — hostfakesplit") ggChild = ch;
                        if (ch.Name == "rr3---sn-jvhnu5g-n8ml.googlevideo.com — релей") relayChild = ch;
                        if (i == 6) lastLaneChild = ch;
                    }
                    AccessibleObject powerChild = fa.GetChild(7);
                    if (ggChild == null || relayChild == null || lastLaneChild == null) return "feature-ui: FAIL flow a11y names";
                    // Кнопка питания — последний ребёнок списка, как и в дереве обычных контролов.
                    if (powerChild == null || powerChild.Role != AccessibleRole.PushButton
                        || powerChild.Name != "Включить или выключить движок" || powerChild.DefaultAction != "Нажать") return "feature-ui: FAIL flow a11y power child";
                    if (fa.GetChild(8) != null || fa.GetChild(-1) != null) return "feature-ui: FAIL flow a11y child range";
                    // Навигация по дереву: первый/последний ребёнок, соседи полос, крайние элементы.
                    AccessibleObject firstChild = fa.Navigate(AccessibleNavigation.FirstChild);
                    AccessibleObject lastChild = fa.Navigate(AccessibleNavigation.LastChild);
                    if (firstChild == null || lastChild == null || firstChild.Name != fa.GetChild(0).Name || lastChild.Role != AccessibleRole.PushButton) return "feature-ui: FAIL flow a11y navigate children";
                    AccessibleObject nextSibling = ggChild.Navigate(AccessibleNavigation.Next);
                    AccessibleObject prevSibling = ggChild.Navigate(AccessibleNavigation.Previous);
                    if (nextSibling == null || prevSibling == null || nextSibling.Name != fa.GetChild(5).Name || prevSibling.Name != fa.GetChild(3).Name) return "feature-ui: FAIL flow a11y navigate siblings";
                    AccessibleObject afterLast = lastLaneChild.Navigate(AccessibleNavigation.Next);
                    if (afterLast == null || afterLast.Role != AccessibleRole.PushButton) return "feature-ui: FAIL flow a11y navigate power";
                    AccessibleObject beforePower = powerChild.Navigate(AccessibleNavigation.Previous);
                    AccessibleObject upFromPower = powerChild.Navigate(AccessibleNavigation.Up);
                    if (beforePower == null || upFromPower == null || beforePower.Name != lastLaneChild.Name || upFromPower.Name != lastLaneChild.Name) return "feature-ui: FAIL flow a11y navigate power back";
                    if (fa.GetChild(0).Navigate(AccessibleNavigation.Previous) != null || fa.GetChild(0).Navigate(AccessibleNavigation.FirstChild) != null) return "feature-ui: FAIL flow a11y navigate ends";
                    // Геометрия полосы: не пустая и лежит в области списка.
                    Rectangle gb = ggChild.Bounds;
                    if (gb.Width <= 0 || gb.Height <= 0) return "feature-ui: FAIL flow a11y bounds";
                    if (gb.Width != fv.Width || gb.Height >= fv.Height || gb.Y < 60) return "feature-ui: FAIL flow a11y bounds rect";
                    if (ggChild.Role != AccessibleRole.ListItem || ggChild.DefaultAction != "Открыть" || ggChild.Help.IndexOf("Подмена имени") < 0) return "feature-ui: FAIL flow a11y action";
                    if (relayChild.DefaultAction != "" || relayChild.Help != "") return "feature-ui: FAIL flow a11y relay action";
                    relayChild.Select(AccessibleSelection.TakeSelection);
                    if (fv.SelectedHost.Length != 0) return "feature-ui: FAIL flow a11y relay select";
                    ggChild.DoDefaultAction();
                    if (openedHost != "www.google.com" || openedFamily != "hfs") return "feature-ui: FAIL flow a11y invoke";
                    openedHost = null; openedFamily = null;
                    // Выбор через IAccessible::accSelect и состояние Selected у выбранной полосы.
                    fa.GetChild(4).Select(AccessibleSelection.TakeSelection);
                    if (fv.SelectedHost != "www.google.com" || (fa.GetChild(4).State & AccessibleStates.Selected) == 0) return "feature-ui: FAIL flow a11y select";
                    // RemoveSelection снимает выбор только с выбранной полосы; на чужой ничего не меняет.
                    fa.GetChild(3).Select(AccessibleSelection.RemoveSelection);
                    if (fv.SelectedHost != "www.google.com") return "feature-ui: FAIL flow a11y foreign remove";
                    fa.GetChild(4).Select(AccessibleSelection.RemoveSelection);
                    if (fv.SelectedHost.Length != 0) return "feature-ui: FAIL flow a11y remove selection";
                    fa.GetChild(4).Select(AccessibleSelection.TakeSelection);
                    if (fv.SelectedHost != "www.google.com") return "feature-ui: FAIL flow a11y reselect";
                    // Клавиатурная навигация: вниз, заворот через некликабельные полосы, вверх, Enter.
                    fv.MoveSelection(1);
                    if (fv.SelectedHost != "discord.com") return "feature-ui: FAIL flow keyboard next";
                    fv.MoveSelection(1);
                    if (fv.SelectedHost != "youtubei.googleapis.com") return "feature-ui: FAIL flow keyboard wrap";
                    fv.MoveSelection(-1);
                    if (fv.SelectedHost != "discord.com") return "feature-ui: FAIL flow keyboard prev";
                    if (!fv.ActivateSelected() || openedHost != "discord.com" || openedFamily != "fake") return "feature-ui: FAIL flow keyboard enter";
                    openedHost = null; openedFamily = null;
                    // Полоса исчезла, пока клиент держал её AccessibleObject: выбор снимается, старый объект не падает.
                    fv.FocusLane("www.google.com");
                    if (fv.SelectedHost != "www.google.com") return "feature-ui: FAIL flow focus lane";
                    fv.Board.Lanes.RemoveAll(delegate(FlowLane l) { return l.Host == "www.google.com"; });
                    fv.RefreshNow(true);
                    if (fv.SelectedHost.Length != 0) return "feature-ui: FAIL flow stale selection";
                    if (ggChild.State != AccessibleStates.Unavailable || ggChild.DefaultAction != "" || ggChild.Bounds.Width != 0) return "feature-ui: FAIL flow stale child";
                    if (ggChild.Navigate(AccessibleNavigation.Next) != null) return "feature-ui: FAIL flow stale navigate";
                    ggChild.Select(AccessibleSelection.TakeSelection);
                    if (fv.SelectedHost.Length != 0) return "feature-ui: FAIL flow stale select";
                    fv.Board.SeedDemo(now);
                    if (fv.ActivateHost("rr3---sn-jvhnu5g-n8ml.googlevideo.com") || openedHost != null) return "feature-ui: FAIL flow a11y relay invoke";
                    if (!fv.ActivateHost("www.google.com") || openedHost != "www.google.com" || openedFamily != "hfs") return "feature-ui: FAIL flow activate host";
                }
                finally { fv.Dispose(); }
                if (FlowBoard.ShortTrick("http") != "http" || FlowBoard.ShortTrick(null) != "") return "feature-ui: FAIL flow empty trick";
                if (TrickShow.FamilyForTrick("hostfakesplit (середина хоста)") != "hfs"
                    || TrickShow.FamilyForTrick("fake+multisplit+seqovl") != "split"
                    || TrickShow.FamilyForTrick("fake (www.google.com) + multisplit (seqovl)") != "split"
                    || TrickShow.FamilyForTrick("multisplit+seqovl (681)") != "split"
                    || TrickShow.FamilyForTrick("fakedsplit (tls mod)") != "split"
                    || TrickShow.FamilyForTrick("split-pos 1, midsld, midsld+2") != "split"
                    || TrickShow.FamilyForTrick("fake+multidisorder (1, midsld, badseq)") != "disorder"
                    || TrickShow.FamilyForTrick("multidisorder (1, midsld)") != "disorder"
                    || TrickShow.FamilyForTrick("fake+fakedsplit") != "fakedsplit"
                    || TrickShow.FamilyForTrick("fake") != "fake"
                    || TrickShow.FamilyForTrick("без приёма") != "direct"
                    || TrickShow.FamilyForTrick("без обхода") != "direct"
                    || TrickShow.FamilyForTrick("hostfakesplit") != "hfs"
                    || TrickShow.FamilyForTrick("multisplit") != "split"
                    || TrickShow.FamilyForTrick("multidisorder") != "disorder"
                    || TrickShow.FamilyForTrick("релей") != ""
                    || TrickShow.FamilyForTrick("напрямую") != ""
                    || TrickShow.FamilyForTrick("своя #101") != "custom"
                    || TrickShow.FamilyForTrick("sabotage (эксперимент)") != ""
                    || TrickShow.FamilyForTrick(null) != "")
                    return "feature-ui: FAIL lab trick family";
                using (LabView lvTest = new LabView())
                {
                    lvTest.SelectKey("disorder");
                    if (lvTest.SelectedKey != "disorder") return "feature-ui: FAIL lab select key";
                    lvTest.SelectKey("нет такого");
                    if (lvTest.SelectedKey != "disorder") return "feature-ui: FAIL lab select unknown";
                }
                TrickShow tSplit = TrickShow.Find("split");
                TrickShow tDisorder = TrickShow.Find("disorder");
                TrickShow tFakeDs = TrickShow.Find("fakedsplit");
                if (TrickShow.All.Length != 7 || tSplit.Key != "split" || tSplit.Steps.Length != 2 || tSplit.Steps[0].Fake || tSplit.Steps[1].Fake
                    || tSplit.Steps[0].Bytes != 682 || tSplit.Steps[1].Bytes != 516
                    || tDisorder.Steps.Length != 3 || tDisorder.Steps[0].Fake || tDisorder.Steps[1].Fake || tDisorder.Steps[2].Fake
                    || tFakeDs.Steps.Length != 6 || !tFakeDs.Steps[0].Fake || tFakeDs.Steps[3].Bytes != 516 || !tFakeDs.Steps[5].Fake
                    || TrickShow.Find("fake").Steps[0].Fake != true || TrickShow.Find("fake").Steps[1].Fake != false)
                    return "feature-ui: FAIL lab shows";
                for (int ti = 0; ti < TrickShow.All.Length; ti++)
                {
                    TrickShow ts = TrickShow.All[ti];
                    if (ts.Summary.IndexOf("TTL 3", StringComparison.Ordinal) >= 0 || ts.Summary.IndexOf("коротк", StringComparison.OrdinalIgnoreCase) >= 0) return "feature-ui: FAIL lab ttl text";
                    for (int bi = 0; bi < ts.Bullets.Length; bi++)
                        if (ts.Bullets[bi].IndexOf("TTL 3", StringComparison.Ordinal) >= 0 || ts.Bullets[bi].IndexOf("коротк", StringComparison.OrdinalIgnoreCase) >= 0) return "feature-ui: FAIL lab ttl text";
                    if (!LabView.DetailFits(ts, 634)) return "feature-ui: FAIL lab detail fits " + ts.Key;
                }
                Dictionary<string, List<string>> learned = new Dictionary<string, List<string>>();
                LabStats.Collect(new string[] { "приём: www.youtube.com → hostfakesplit", "приём: www.youtube.com → hostfakesplit", "подсеть: 1.2.3.0/24 → fake", "сеть+хост: 10.0.0.0/24 → m.youtube.com = hostfakesplit", "сеть+хост: 10.0.0.0/24 → s.youtube.com = fake+multidisorder", "приём: x.example → sabotage (эксперимент)", "мусор" }, learned);
                List<string> lh;
                if (!learned.TryGetValue("hfs", out lh) || lh.Count != 2 || lh[0] != "www.youtube.com" || lh[1] != "m.youtube.com") return "feature-ui: FAIL lab stats hfs";
                if (!learned.TryGetValue("disorder", out lh) || lh.Count != 1 || lh[0] != "s.youtube.com") return "feature-ui: FAIL lab stats disorder";
                if (!learned.TryGetValue("fake", out lh) || lh.Count != 1 || lh[0] != "подсеть 1.2.3.0/24") return "feature-ui: FAIL lab stats subnet";
                if (learned.ContainsKey("") || learned.ContainsKey("custom")) return "feature-ui: FAIL lab stats filter";
                LabStats.Collect(null, learned);
                if (learned.Count != 0) return "feature-ui: FAIL lab stats null";
                return "feature-ui: OK (host normalization, log tail, target table, sha, autostart, google family, ip list, tls probe, hotspot, flow, lab, a11y buttons)";
            }
            catch (Exception ex) { return "feature-ui: FAIL " + ex.Message; }
        }
    }
}

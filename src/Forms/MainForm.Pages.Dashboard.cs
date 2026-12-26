// ── Главная: живой дашборд без обращений к сети ─────────────────────────────
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private readonly List<HealthSample> _dashboardSamples = new List<HealthSample>();
        private readonly List<DashboardEvent> _dashboardEvents = new List<DashboardEvent>();
        private readonly MetricCard[] _metricCards = new MetricCard[8];
        private readonly TabButton[] _dashboardPeriods = new TabButton[4];
        private Label _lblDashboardState;
        private Label _lblDashboardDetail;
        private Label _lblDashboardStrategy;
        private Label _lblDashboardUpdated;
        private AccentButton _btnDashboardToggle;
        private LatencyChart _dashboardChart;
        private EventFeed _dashboardEventsView;
        private Timer _dashboardTimer;
        private int _dashboardPeriod = 3;
        private DateTime _dashboardNextFileRead = DateTime.MinValue;
        private string _dashboardHistoryError;

        private void BuildDashboardPage()
        {
            Panel p = NewPage("home");
            Ui.Header(p,"Обзор","Состояние движка и качество доступа — в одном окне.");

            Panel hero = Ui.Card(new Point(Pad,88),new Size(704,72));
            Label heroIcon = Ui.Label("",Theme.Accent,Theme.Display,new Point(16,13),new Size(30,30));
            heroIcon.Text = "T"; heroIcon.TextAlign = ContentAlignment.MiddleCenter;
            heroIcon.Paint += delegate(object s,PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                // квадрат и буква — по фактическому размеру контрола (WinForms масштабирует его под DPI)
                Control self = (Control)s;
                int side = Math.Max(1, Math.Min(self.Width, self.Height)) - 1;
                var box = new Rectangle(0, 0, side, side);
                Theme.Fill(e.Graphics,box,9,Theme.AccentSoft);
                Theme.Stroke(e.Graphics,box,9,Theme.BorderFocus,1f);
                using (var font = new Font("Segoe UI Semibold",13f))
                {
                    Theme.DrawGlyphCentered(e.Graphics, "T", font, Theme.Accent, box);
                }
            };
            heroIcon.Text = "";
            hero.Controls.Add(heroIcon);
            _lblDashboardState = Ui.Label("Проверяю состояние…",Theme.Text,new Font("Segoe UI Semibold",14f),new Point(56,9),new Size(330,28));
            hero.Controls.Add(_lblDashboardState);
            _lblDashboardDetail = Ui.Label("Данные движка и монитора обновляются автоматически",Theme.Muted,Theme.Small,new Point(57,39),new Size(390,20));
            hero.Controls.Add(_lblDashboardDetail);
            _lblDashboardStrategy = Ui.Label("Стратегия: —",Theme.Dim,Theme.Small,new Point(412,12),new Size(130,20));
            _lblDashboardStrategy.Anchor = AnchorStyles.Top|AnchorStyles.Right;
            hero.Controls.Add(_lblDashboardStrategy);
            _btnDashboardToggle = new AccentButton("Запустить") { Primary = true, Size = new Size(128,34), Location = new Point(hero.Width-144,20), Anchor = AnchorStyles.Top|AnchorStyles.Right };
            _btnDashboardToggle.Click += delegate { ToggleByUser(); };
            hero.Controls.Add(_btnDashboardToggle);
            p.Controls.Add(hero);

            var metrics = new TableLayoutPanel
            {
                // отступ сетки −4: поля карточек 4 px по кругу дают ровные 8 px между ними и край в край с hero
                Location = new Point(Pad-4,164), Size = new Size(712,176),
                ColumnCount = 4, RowCount = 2, BackColor = Color.Transparent,
                Margin = Padding.Empty, Padding = Padding.Empty
            };
            for (int i=0;i<4;i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25f));
            metrics.RowStyles.Add(new RowStyle(SizeType.Percent,50f));
            metrics.RowStyles.Add(new RowStyle(SizeType.Percent,50f));
            string[] names = new[] { "Движок", "TTL", "TCP-имитации", "QUIC-имитации", "Хосты", "IP-цели", "Отказы", "Доступность" };
            string[] icons = new[] { "engine", "settings", "strategies", "check", "lists", "diag", "warn", "home" };
            for (int i=0;i<8;i++)
            {
                _metricCards[i] = new MetricCard(names[i],icons[i]) { Dock = DockStyle.Fill, Margin = new Padding(4,4,4,4) };
                metrics.Controls.Add(_metricCards[i],i%4,i/4);
            }
            p.Controls.Add(metrics);

            var lower = new TableLayoutPanel
            {
                Location = new Point(Pad,352), Size = new Size(704,288),
                ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent,
                Margin = Padding.Empty, Padding = Padding.Empty
            };
            lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,56f));
            lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,44f));
            lower.RowStyles.Add(new RowStyle(SizeType.Percent,100f));

            Panel chartCard = Ui.Card(Point.Empty,Size.Empty); chartCard.Dock = DockStyle.Fill; chartCard.Margin = new Padding(0,0,8,0);
            Label chartTitle = Ui.Label("Задержки",Theme.Text,Theme.Head,new Point(14,10),new Size(100,26));
            chartCard.Controls.Add(chartTitle);
            var periods = new FlowLayoutPanel { Location = new Point(166,8), Size = new Size(270,28), WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent, Margin = Padding.Empty };
            string[] periodNames = new[] { "24 ч", "7 д", "30 д", "Всё" };
            for (int i=0;i<4;i++)
            {
                int period = i;
                _dashboardPeriods[i] = new TabButton(periodNames[i]) { Size = new Size(i == 3 ? 54 : 62,26), Margin = new Padding(2,0,2,0), Selected = i == _dashboardPeriod };
                _dashboardPeriods[i].Click += delegate { _dashboardPeriod = period; UpdateDashboardChart(); };
                periods.Controls.Add(_dashboardPeriods[i]);
            }
            chartCard.Controls.Add(periods);
            TabButton resetChart = new TabButton("Сбросить") { Size = new Size(84,26) };
            resetChart.Click += delegate
            {
                if (MessageBox.Show(this, "Очистить историю замеров? График начнётся заново.", "Trickster",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                try
                {
                    if (File.Exists(HistoryPath)) File.Delete(HistoryPath);
                    _dashboardSamples.Clear(); _dashboardNextFileRead = DateTime.MinValue;
                    UpdateDashboardChart(); RefreshDashboardLive();
                }
                catch (Exception ex) { MessageBox.Show(this, "Не удалось очистить историю замеров: " + ex.Message, "Trickster", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            chartCard.Controls.Add(resetChart);
            _dashboardChart = new LatencyChart { Location = new Point(8,40), Size = new Size(426,240) };
            chartCard.Controls.Add(_dashboardChart);
            chartCard.Layout += delegate
            {
                periods.Location = new Point(Math.Max(108,chartCard.ClientSize.Width-periods.Width-12),8);
                _dashboardChart.SetBounds(8,40,Math.Max(40,chartCard.ClientSize.Width-16),Math.Max(40,chartCard.ClientSize.Height-76));
                resetChart.Location = new Point(Math.Max(8,chartCard.ClientSize.Width-92),Math.Max(40,chartCard.ClientSize.Height-32));
            };
            lower.Controls.Add(chartCard,0,0);

            Panel eventsCard = Ui.Card(Point.Empty,Size.Empty); eventsCard.Dock = DockStyle.Fill; eventsCard.Margin = Padding.Empty;
            eventsCard.Controls.Add(Ui.Label("Последние события",Theme.Text,Theme.Head,new Point(14,10),new Size(190,26)));
            _lblDashboardUpdated = Ui.Label("локальный журнал",Theme.Dim,Theme.Micro,new Point(14,34),new Size(190,18));
            eventsCard.Controls.Add(_lblDashboardUpdated);
            _dashboardEventsView = new EventFeed { Location = new Point(14,58), Size = new Size(220,216) };
            eventsCard.Controls.Add(_dashboardEventsView);
            eventsCard.Layout += delegate
            {
                _dashboardEventsView.SetBounds(14,58,Math.Max(40,eventsCard.ClientSize.Width-28),Math.Max(40,eventsCard.ClientSize.Height-72));
            };
            lower.Controls.Add(eventsCard,1,0);
            p.Controls.Add(lower);
            p.Layout += delegate
            {
                float u = DeviceDpi / 96f;
                int contentWidth = Math.Max(320,p.ClientSize.Width-Pad*2);
                hero.Width = contentWidth;
                metrics.Width = contentWidth + 8;
                // при 125/150 % карточке нужно больше высоты, иначе крупное значение
                // не помещается между заголовком и подписью и рисуется поверх них
                metrics.Height = Math.Max(176,(int)Math.Ceiling(2*(84*u)+8));
                lower.Top = metrics.Top + metrics.Height + Math.Max(6,(int)(8*u));
                lower.Width = contentWidth;
                lower.Height = Math.Max(200,p.ClientSize.Height-lower.Top-Pad);
            };

            LoadDashboardFiles();
            RefreshDashboardLive();
            UpdateDashboardChart();
            UpdateDashboardEvents();

            _dashboardTimer = new Timer { Interval = 1000 };
            _dashboardTimer.Tick += delegate
            {
                if (IsDisposed || Disposing) return;
                if (_currentPage != "home") return;      // скрытый обзор не тикает и не читает историю
                RefreshDashboardLive();
                if (DateTime.Now >= _dashboardNextFileRead) { LoadDashboardFiles(); UpdateDashboardChart(); UpdateDashboardEvents(); }
            };
            _dashboardTimer.Start();
        }

        private bool DashboardEngineRunning()
        {
            try
            {
                if (_engineOwn) return TricksterEngine.Running;
                return _winws != null && !_winws.HasExited;
            }
            catch { return false; }
        }

        private void RefreshDashboardLive()
        {
            if (_lblDashboardState == null) return;
            bool running = DashboardEngineRunning();
            bool health = _tgHealth != null && _tgHealth.On;
            Color stateColor = running ? Theme.Ok : Theme.Muted;
            _lblDashboardState.Text = running ? "Движок активен" : "Движок остановлен";
            _lblDashboardState.ForeColor = stateColor;
            _lblDashboardDetail.Text = running
                ? "Трикстер обрабатывает трафик · счётчики с момента запуска"
                : "Запусти движок здесь: он сам подберёт приём";
            if (_lblDashboardStrategy != null) _lblDashboardStrategy.Text = health ? "монитор · " + _healthEveryMin + " мин" : "монитор выключен";
            if (_btnDashboardToggle != null)
            {
                _btnDashboardToggle.Text = running ? "Остановить" : "Запустить";
                _btnDashboardToggle.Primary = !running;
            }
            string uptime = "не запущен";
            if (running)
            {
                if (_engineOwn && TricksterEngine.StartedAt != DateTime.MinValue)
                {
                    TimeSpan span = DateTime.Now - TricksterEngine.StartedAt;
                    uptime = span.TotalHours >= 1 ? ((int)span.TotalHours + " ч " + span.Minutes + " мин") : (Math.Max(1,span.Minutes) + " мин");
                }
                else uptime = "активен";
            }
            int ttl = TricksterEngine.DefaultTtl;
            if (!_engineOwn || !running) ttl = _engineTtl;
            _metricCards[0].Set(running ? "Работает" : "Остановлен", running ? "Трикстер · " + uptime : "движок не запущен", stateColor);
            _metricCards[1].Set(ttl > 0 ? ttl.ToString(CultureInfo.InvariantCulture) : "TS",ttl > 0 ? "фиксированный TTL" : "автоматический TS",ttl > 0 ? Theme.Info : Theme.Text);
            _metricCards[2].Set(TricksterEngine.FakeCount.ToString("N0",CultureInfo.CurrentCulture),running ? "имитаций TCP за сеанс" : "сеанс не идёт",running ? Theme.Text : Theme.Muted);
            _metricCards[3].Set(TricksterEngine.QuicFakeCount.ToString("N0",CultureInfo.CurrentCulture),"UDP 443 · за сеанс",Theme.Text);
            _metricCards[4].Set(TricksterEngine.TargetCount.ToString(CultureInfo.InvariantCulture),"доменов в списке движка",Theme.Text);
            _metricCards[5].Set(TricksterEngine.PrefetchedTargetIps.ToString(CultureInfo.InvariantCulture),"подготовлено адресов",Theme.Text);
            int failures = TricksterEngine.HardFailures;
            _metricCards[6].Set(failures.ToString(CultureInfo.InvariantCulture),failures > 0 ? TricksterEngine.LastFailure : "тяжёлых отказов нет",failures > 0 ? Theme.Danger : Theme.Text);

            HealthSample latest = _dashboardSamples.Count == 0 ? null : _dashboardSamples[_dashboardSamples.Count-1];
            if (!health)
                _metricCards[7].Set("—","мониторинг выключен",Theme.Muted);
            else if (latest == null)
                _metricCards[7].Set("—",health ? "жду первый замер" : "мониторинг выключен",Theme.Muted);
            else if (latest.At != DateTime.MinValue && DateTime.Now - latest.At > TimeSpan.FromMinutes(Math.Max(5, _healthEveryMin * 2 + 1)))
            {
                int okStale = (latest.Dc > 0 ? 1 : 0)+(latest.Yt > 0 ? 1 : 0)+(latest.Go > 0 ? 1 : 0);
                TimeSpan age = DateTime.Now - latest.At;
                string ago = age.TotalHours >= 1 ? ((int)age.TotalHours + " ч назад") : (Math.Max(1,(int)age.TotalMinutes) + " мин назад");
                _metricCards[7].Set(okStale + "/3","замер устарел · " + ago,Theme.Warn);
            }
            else
            {
                int ok = (latest.Dc > 0 ? 1 : 0)+(latest.Yt > 0 ? 1 : 0)+(latest.Go > 0 ? 1 : 0);
                _metricCards[7].Set(ok + "/3",ok == 3 ? "все цели отвечают" : (ok == 0 ? "нет ответа у всех целей" : "есть недоступные цели"),ok == 3 ? Theme.Ok : (ok == 0 ? Theme.Danger : Theme.Warn));
            }
        }

        private void LoadDashboardFiles()
        {
            _dashboardNextFileRead = DateTime.Now.AddSeconds(30);
            ReadDashboardHistory();
            if (_dashboardEvents.Count == 0) ReadDashboardEvents();
        }

        private void ReadDashboardHistory()
        {
            _dashboardHistoryError = null;
            try
            {
                if (!File.Exists(HistoryPath)) { _dashboardSamples.Clear(); return; }
                var retained = new Queue<string>(50000);
                using (var reader = new StreamReader(HistoryPath))
                {
                    while (!reader.EndOfStream)
                    {
                        string line = reader.ReadLine();
                        if (retained.Count == 50000) retained.Dequeue();
                        retained.Enqueue(line);
                    }
                }
                var parsed = new List<HealthSample>();
                foreach (string line in retained)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] f = line.Split(',');
                    if (f.Length < 3) continue;
                    int dc,yt,go;
                    if (!int.TryParse(f[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out dc) ||
                        !int.TryParse(f[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out yt) ||
                        !int.TryParse(f[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out go)) continue;
                    DateTime at = DateTime.MinValue;
                    if (f.Length >= 4) DateTime.TryParse(f[3],CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out at);
                    parsed.Add(new HealthSample(at,dc,yt,go));
                }
                _dashboardSamples.Clear(); _dashboardSamples.AddRange(parsed);
            }
            catch (Exception ex) { _dashboardHistoryError = ex.Message; }
        }

        private void RecordDashboardSample(int dc,int yt,int go)
        {
            if (_dashboardSamples == null) return;
            _dashboardSamples.Add(new HealthSample(DateTime.Now,dc,yt,go));
            if (_dashboardSamples.Count > 50000) _dashboardSamples.RemoveRange(0,_dashboardSamples.Count-50000);
            if (_currentPage == "home") { RefreshDashboardLive(); UpdateDashboardChart(); }
        }

        private void UpdateDashboardChart()
        {
            if (_dashboardChart == null) return;
            for (int i=0;i<_dashboardPeriods.Length;i++) if (_dashboardPeriods[i] != null) _dashboardPeriods[i].Selected = i == _dashboardPeriod;
            if (_dashboardHistoryError != null) { _dashboardChart.SetError("Не удалось прочитать историю"); return; }
            DateTime cutoff = DateTime.Now;
            if (_dashboardPeriod == 0) cutoff = cutoff.AddHours(-24);
            else if (_dashboardPeriod == 1) cutoff = cutoff.AddDays(-7);
            else if (_dashboardPeriod == 2) cutoff = cutoff.AddDays(-30);
            var selected = new List<HealthSample>();
            bool legacy = false;
            foreach (HealthSample sample in _dashboardSamples)
            {
                if (_dashboardPeriod < 3 && (sample.At == DateTime.MinValue || sample.At < cutoff)) continue;
                if (sample.At == DateTime.MinValue) legacy = true;
                selected.Add(sample);
            }
            if (selected.Count > 720)
            {
                // Корзины по времени: в каждой — худшее значение серии и отметка отказа,
                // чтобы пик или сбой не потерялись при прореживании.
                int bucket = (int)Math.Ceiling(selected.Count / 720.0);
                var reduced = new List<HealthSample>(720);
                for (int i=0;i<selected.Count;i+=bucket)
                {
                    int dc = -1, yt = -1, go = -1;
                    DateTime at = selected[i].At;
                    bool any = false;
                    for (int j=i;j<selected.Count && j<i+bucket;j++)
                    {
                        HealthSample s = selected[j];
                        if (s.At != DateTime.MinValue) at = s.At;
                        if (any) { dc = Worst(dc,s.Dc); yt = Worst(yt,s.Yt); go = Worst(go,s.Go); }
                        else { dc = s.Dc; yt = s.Yt; go = s.Go; any = true; }
                    }
                    reduced.Add(new HealthSample(at,dc,yt,go));
                }
                selected = reduced;
            }
            string note = legacy ? "часть истории без даты" : (selected.Count > 0 ? selected.Count + " точек" : "");
            _dashboardChart.SetData(selected,note);
        }

        /// <summary>Худшее значение в корзине: отказ (−1) важнее любого числа, из чисел — максимум.</summary>
        private static int Worst(int a, int b)
        {
            if (a < 0 || b < 0) return -1;
            return a > b ? a : b;
        }

        private void ReadDashboardEvents()
        {
            if (UiPreviewMode) return; // превью не читает живой журнал пользователя
            try
            {
                string path = Path.Combine(_baseDir,"trickster.log");
                if (!File.Exists(path)) return;
                var lines = new Queue<string>(120);
                using (var reader = new StreamReader(path))
                    while (!reader.EndOfStream)
                    {
                        string line = reader.ReadLine();
                        if (lines.Count == 120) lines.Dequeue();
                        lines.Enqueue(line);
                    }
                var parsed = new List<DashboardEvent>();
                foreach (string line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string text = line.Trim();
                    DateTime at = DateTime.MinValue;
                    DateTime time;
                    if (text.Length > 21 && DateTime.TryParseExact(text.Substring(0,19),"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out time))
                    {
                        at = time;
                        text = text.Substring(19).Trim();
                    }
                    else if (text.Length > 10 && text[0] == '[')
                    {
                        int end = text.IndexOf(']');
                        if (end > 1)
                        {
                            string stamp = text.Substring(1,end-1);
                            if (DateTime.TryParseExact(stamp,"HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out time))
                                at = DateTime.Today.Add(time.TimeOfDay);
                            else if (DateTime.TryParseExact(stamp,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out time))
                                at = time;
                            text = text.Substring(end+1).Trim();
                        }
                    }
                    if (text.StartsWith("──",StringComparison.Ordinal)) continue;
                    string lower = text.ToLowerInvariant();
                    Color color = lower.Contains("ошиб") || lower.Contains("отказ") || lower.Contains("не удалось") ? Theme.Danger
                        : lower.Contains("запущен") || lower.Contains("готов") || lower.Contains("работает") ? Theme.Accent : Theme.Muted;
                    parsed.Add(new DashboardEvent(at,text,color));
                }
                _dashboardEvents.Clear();
                for (int i=parsed.Count-1;i>=0 && _dashboardEvents.Count<100;i--) _dashboardEvents.Add(parsed[i]);
            }
            catch { }
        }

        private void UpdateDashboardEvents()
        {
            if (_dashboardEventsView != null) _dashboardEventsView.SetItems(_dashboardEvents);
            if (_lblDashboardUpdated != null) _lblDashboardUpdated.Text = _dashboardEvents.Count > 0 ? "обновлено " + DateTime.Now.ToString("HH:mm") : "локальный журнал";
        }

        private void RecordDashboardEvent(string text, Color color)
        {
            if (_dashboardEvents == null || string.IsNullOrWhiteSpace(text)) return;
            if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { RecordDashboardEvent(text,color); }); } catch { } return; }
            _dashboardEvents.Insert(0,new DashboardEvent(DateTime.Now,text.Trim(),color));
            if (_dashboardEvents.Count > 100) _dashboardEvents.RemoveRange(100,_dashboardEvents.Count-100);
            if (_currentPage == "home") UpdateDashboardEvents();
        }
    }
}

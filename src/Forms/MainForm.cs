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
    internal sealed partial class MainForm : Form, System.Windows.Forms.IMessageFilter
    {
        private const int W = 980;
        private const int H = 660;
        private const int SidebarW = 224;
        private const int Pad = 24;

        // Только для внешнего harness скриншотов: конструктор строит UI, но не запускает
        // мониторинг, обновления, движок и очистку процессов при закрытии.
        internal static bool UiPreviewMode = false;

        private readonly bool _quiet;
        private readonly bool _startNow;
        private readonly string _preset;

        private readonly List<Strategy> _strategies = new List<Strategy>();
        private readonly List<NavItem> _nav = new List<NavItem>();
        private readonly List<StrategyChip> _chips = new List<StrategyChip>();
        private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();

        private Panel _host;
        private ToggleSwitch _tgBypass;
        private ToggleSwitch _tgAutostart;
        private ToggleSwitch _tgTray;
        private ToggleSwitch _tgRestart;
        private SliderBar _slRepeat;
        private AccentButton _btnTest;
        private AccentButton _btnAB;
        private bool _abRunning;
        private bool _abWasRunning;
        private readonly InfoRow[] _rows = new InfoRow[5];
        private Label _lblSummary;
        private Label _lblStatus;
        private Label _lblSideState;
        private RichTextBox _log;
        private NotifyIcon _tray;
        private ToolStripMenuItem _miToggle;

        private Process _winws;
        private bool _wantRunning;
        private bool _reallyExit;
        private bool _ready;
        private bool _settingsLoaded;   // ApplySettings закончил чтение реестра — только с этого момента можно писать
        private bool _settingsReadOk;     // ApplySettings прочитал реестр без исключений — иначе SaveSettings пишет дефолты поверх кривого значения
        private bool _suppress;
        private bool _autoRestart = true;
        private int _restartAttempts;
        private bool _restarting;
        private string _currentPage = "home";
        private bool _drag;
        private Point _dragStartScreen;
        private Point _dragStartLoc;

        // списки
        private readonly List<TabButton> _listTabs = new List<TabButton>();
        private RichTextBox _editor;
        private SlimScroll _editorScroll;
        private Label _lblListInfo;
        private Label _lblListWarn;
        private string _listFile = "list-general.txt";

        // обновления
        private string _packVersion = "0.0.0";
        private Label _lblVersion;
        private Label _lblUpdateState;

        private AccentButton _btnAppUpdate;
        private bool _updatingApp;
        /// <summary>идёт загрузка exe обновления: второй клик не должен запускать параллельную.</summary>
        private bool _downloadInFlight;

        private string _dismissedVersion;

        // горячая клавиша
        private Label _lblHotkey;
        private bool _hotkeyOk;

        // акцент
        private readonly List<Swatch> _swatches = new List<Swatch>();
        private Swatch _customSwatch;
        private DarkInput _accentInput;
        private int _accentIndex;
        private string _accentHex = "";              // свой цвет в виде 22D3EE; пусто — стандартный

        // игровой фильтр
        private int _gameMode;                       // 0 выкл, 1 tcp+udp, 2 tcp, 3 udp
        private string _gameTcp = "1024-65535";
        private string _gameUdp = "1024-65535";
        private readonly List<TabButton> _gameTabs = new List<TabButton>();
        private DarkInput _inTcp;
        private DarkInput _inUdp;
        private Label _lblGameEffective;
        private Label _lblGameWarn;
        private AccentButton _btnScan;
        private Label _lblScanState;
        private readonly List<Control> _gameRows = new List<Control>();

        // подбор стратегии
        private readonly List<BenchResult> _benchResults = new List<BenchResult>();
        private readonly List<TabButton> _benchTabs = new List<TabButton>();
        private RichTextBox _benchLog;
        private Label _lblBenchProgress;
        private Label _lblBenchBest;
        private AccentButton _btnBenchStart;
        private AccentButton _btnBenchStop;
        private AccentButton _btnBenchApply;
        private bool _benchRunning;
        private volatile bool _benchCancel;
        private bool _benchAll;
        private string _benchBestName;
        private string _benchOriginal;

        // свои стратегии
    private const string OwnerPresetName = "Трикстер: универсальный";
    private string _selectedName = OwnerPresetName;
        private RichTextBox _customList;
        private RichTextBox _customArgs;
        private DarkInput _customName;
        private Label _lblCustomState;
        private readonly List<string> _customNames = new List<string>();
        private readonly Dictionary<string, BenchResult> _customResults = new Dictionary<string, BenchResult>();

        private readonly string _baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Trickster");

        private static readonly string[] TestTargets = new string[]
        {
            "https://discord.com/api/v10/gateway",
            "https://gateway.discord.gg",
            "https://www.youtube.com",
            "https://youtu.be",
            "https://www.google.com"
        };

        // с 2.29 zapret в поставку не входит: каталог данных называется core,
        // в нём только наши списки целей и шаблоны TLS (bin\tls_clienthello_*.bin).
        private string PayloadDir { get { return Path.Combine(_baseDir, "core"); } }
        private string BinDir { get { return Path.Combine(PayloadDir, "bin"); } }
        private string ListsDir { get { return Path.Combine(PayloadDir, "lists"); } }
        private string PristineDir { get { return Path.Combine(PayloadDir, "lists.pristine"); } }
        private string BatDir { get { return Path.Combine(PayloadDir, "bat"); } }
        private string UserDir { get { return Path.Combine(_baseDir, "user"); } }
        private string WinwsPath { get { return Path.Combine(BinDir, "winws.exe"); } }
        private string MarkerPath { get { return Path.Combine(_baseDir, "payload.version"); } }
        private string PackVersionPath { get { return Path.Combine(_baseDir, "pack.version"); } }
        private string TaskName { get { return "Trickster"; } }

        public MainForm(bool quiet, bool startNow, string preset)
        {
            _quiet = quiet;
            _startNow = startNow;
            _preset = preset;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(W, H);
            // Не масштабируем вручную: при AutoScaleMode.Dpi WinForms увеличит минимум сам
            MinimumSize = new Size(980, 640);
            DoubleBuffered = true;
            BackColor = Theme.Shell;
            Font = Theme.Body;
            Text = "Trickster";

            LoadStrategies();
            BuildChrome();
            BuildSidebar();
            BuildPages();
            ApplySettings();
            ShowPage("home");
            AttachHints();
            if (!UiPreviewMode) { InitHealth(); InitListsAutoUpdate(); }

            _ready = true;
            OnResize(EventArgs.Empty);
            Load += OnLoaded;

            MouseDown += OnDragDown;
            MouseMove += OnDragMove;
            MouseUp += OnDragUp;
            Resize += OnFormResize;
            HandleCreated += delegate { EnableRoundedCorners(); };
            FormClosing += OnFormClosing;
            Application.AddMessageFilter(this);
        }

        private const int WM_ENTERSIZEMOVE = 0x0231;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const int WM_GETMINMAXINFO = 0x0024;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCCALCSIZE = 0x0083;

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            StripCaption();
            if (!UiPreviewMode && _hotspotTimer != null)
            {
                if (Visible)
                {
                    // вернулись из трея на странице «Точка доступа» — снова следим за состоянием
                    if (_currentPage == "hotspot")
                    {
                        StartHotspotTimer();
                        QueryHotspotWifi();
                    }
                }
                else
                {
                    _hotspotTimer.Stop();
                }
            }
        }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Скругление окна на Windows 11 силами DWM: не рвёт отрисовку при растягивании.</summary>
        private void EnableRoundedCorners()
        {
            try
            {
                int round = 2; // DWMWCP_ROUND
                int ncOff = 2; // DWMNCRP_DISABLED: DWM не рисует рамку и заголовок поверх клиента
                DwmSetWindowAttribute(Handle, 2 /* DWMWA_NCRENDERING_POLICY */, ref ncOff, sizeof(int));
                DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int));
                // Рамку и заголовок красим в цвет панели: иначе DWM рисует белую полосу сверху
                int shell = (Theme.Shell.B << 16) | (Theme.Shell.G << 8) | Theme.Shell.R;
                DwmSetWindowAttribute(Handle, 35 /* DWMWA_CAPTION_COLOR */, ref shell, sizeof(int));
                int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE: рамку не рисуем вовсе
                DwmSetWindowAttribute(Handle, 34 /* DWMWA_BORDER_COLOR */, ref noBorder, sizeof(int));
            }
            catch { }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                // Дети рисуются в общий буфер: без чёрных квадратов при сворачивании и разворачивании
                // WS_EX_COMPOSITED не включаем: с ним растягивание подвисает
                // WS_THICKFRAME не включаем: DWM рисует вокруг окна родную рамку,
                // и при смене активности она накрывает кнопки «свернуть/закрыть».
                // Растягивание делаем сами через WM_NCHITTEST (HTLEFT/HTRIGHT/...).
                // Заголовок рисуем сами: родная полоса заголовка не нужна
                cp.Style &= ~0x00C00000; // убрать WS_CAPTION
                // WS_MAXIMIZEBOX WinForms оставляет даже при FormBorderStyle.None (MaximizeBox его не снимает):
                // с ним DWM рисует светлую полосу заголовка в эскизах Alt+Tab и поверх клиента
                cp.Style &= ~0x00010000;
                return cp;
            }
        }

        // ------------------------------------------------------------ подсказки

        private void AttachHints()
        {
            Dictionary<string, string> map = new Dictionary<string, string>();

            map["Начать подбор"] = "Перебрать стратегии и замерить Discord, YouTube и Google. Быстрый набор — 8 стратегий, примерно минута.";
            map["Остановить"] = "Прервать перебор. Уже полученные результаты останутся в списке.";
            map["Поставить лучшую"] = "Применить стратегию с минимальной суммой по трём целям.";
            map["Быстрый набор (8)"] = "Восемь встроенных стратегий, которые чаще всего работают. Быстрый прогон.";
            map["Все стратегии"] = "Все встроенные и свои стратегии. Полный перебор идёт несколько минут.";

            map["Применить"] = "Применить свою стратегию: движок перезапустится. То же самое делает клик по строке списка.";
            map["Удалить"] = "Удалить стратегию из списка и из файла custom-strategies.txt.";
            map["Тест выбранной"] = "Прогнать одну стратегию: применить её и замерить Discord, YouTube и Google (холодный и тёплый замер). Около 20 секунд.";
            map["Проверить все свои"] = "Прогнать все свои стратегии подряд. На каждую 5–20 секунд, движок перезапускается каждый раз.";
            map["Для Discord"] = "Варианты для Discord: перебирает --dpi-desync-repeats (сколько раз повторять fake-пакет) и --dpi-desync-split-pos. Именно эти параметры сильнее всего влияют на Discord.";
            map["Для YouTube"] = "Варианты для YouTube и Google: перебирает --dpi-desync-split-seqovl (с каким перекрытием склеивать ClientHello). Это то, что отзывается на YouTube и Google.";
            map["Маскировка"] = "Fooling: чем маскировать fake-пакет — ts (метка времени TCP), md5sig (подпись), badseq (неверный seq), hopbyhop (IPv6-опция) или без него. md5sig часто ломает соединение.";
            map["TTL 1-8"] = "Генератор по --dpi-desync-ttl: fake уходит с малым TTL и умирает в пути — DPI его видит, сервер нет. Перебирает TTL 1…8 во всех профилях.";
            map["Удалить проигравшие"] = "Оставить варианты в пределах 2% от лучшего по сумме трёх целей, остальные удалить. Нужен хотя бы один успешный тест.";
            map["Сохранить стратегию"] = "Добавить новый набор аргументов или обновить существующий с тем же именем.";

            map["Сохранить и применить"] = "Записать список в папку user и применить: движок перезапустится.";
            map["Сбросить к исходному"] = "Вернуть файл списка к версии из пакета и удалить свои правки.";
            map["Открыть папку"] = "Открыть папку со списками в Проводнике.";
            map["Проверить…"] = "Проверить один домен прямо сейчас: TLS до цели и запись в список обхода.";
            map["Параметры подделки…"] = "Дополнительные параметры поддельного пакета: сумма, MD5-подпись, UDP.";
            map["Подстройка TTL"] = "Перебрать TTL по ядру хостов и выбрать окно, в котором подделка доходит до DPI.";
            map["Список хостов"] = "Открыть список доменов, которые ведёт движок.";
            map["Сбросить приёмы"] = "Забыть выученные приёмы: движок подберёт их заново.";
            map["Тест RST"] = "Проверить, подавляются ли RST-пакеты провайдера на этом подключении.";

            map["Проверить сейчас"] = "Пять запросов к Discord, YouTube и Google — показывает, проходит ли TLS-хендшейк вообще.";
            map["Определить тип блокировки"] = "Смотрит DNS, TCP и TLS до www.youtube.com и discord.com и говорит, что именно режет провайдер: RST по SNI, тихий дроп, MITM или подмена DNS.";
            map["Сохранить текущие"] = "Сохранить связку «стратегия + повторы + игровой фильтр + папка user со списками» под введённым именем.";
            map["Применить"] = "Применить свою стратегию: движок перезапустится. То же самое делает клик по строке списка.";
            map["Найти запущенную игру"] = "Ищет известные игры среди процессов и читает их реальные порты через iphlpapi.";
            map["Применить и перезапустить"] = "Записать диапазоны портов и перезапустить движок с игровым фильтром.";
            map["Сбросить 1024-65535"] = "Вернуть диапазоны по умолчанию.";

            AttachHintsRecursive(this, map);

            Hints.Attach(_tgBypass, "Включить или выключить обход. Глобальная горячая клавиша Ctrl+Alt+Z.");
            Hints.Attach(_tgAutostart, "Создать задачу в Планировщике: запуск при входе сразу с правами администратора.");
            Hints.Attach(_tgTray, "Если включено, крестик сворачивает окно в трей, а обход продолжает работать.");
            Hints.Attach(_tgRestart, "Если движок неожиданно остановится, программа попробует запустить его снова.");
            Hints.Attach(_slRepeat, "Сколько раз движок повторяет поддельный пакет. 0 — значение по умолчанию (2).");
            Hints.Attach(_inTcp, "Диапазон портов: 1024-65535, одиночный порт или список 1024-1934,1936-65535.");
            Hints.Attach(_inUdp, "Диапазон портов: 1024-65535, одиночный порт или список 1024-1934,1936-65535.");
            Hints.Attach(_customName, "Имя своей стратегии: латиница, цифры, точка, дефис. До 28 символов.");
            Hints.Attach(_customArgs, "Полная командная строка запуска обхода.");
            Hints.Attach(_customList, "Клик по строке сразу применяет стратегию. Маркер > показывает, какая активна.");
            Hints.Attach(_tgHealth, "Фоновая проверка Discord и YouTube каждые N минут. Ничего не грузит, кроме трёх коротких запросов.");
            Hints.Attach(_tgDoh, "Обходить DNS-блокировки: свои hosts и DoH-серверы для доменов из списка.");
            Hints.Attach(_tgAutoIp, "Искать живые IP для доменов из doh-hosts.txt и обновлять hosts своим блоком.");
            Hints.Attach(_profileList, "Клик по строке применяет профиль: стратегия, повторы, игровой фильтр и твои списки.");
            Hints.Attach(_profileName, "Имя профиля: буквы, цифры, пробел, дефис, точка.");
            Hints.Attach(_benchLog, "Холодный замер — новое соединение (примерно 3 RTT). Тёплый — повторный запрос на уже открытом (примерно 1 RTT): его и чувствует браузер.");
        }

        private static void AttachHintsRecursive(Control root, Dictionary<string, string> map)
        {
            foreach (Control c in root.Controls)
            {
                string caption = null;
                if (c is AccentButton || c is TabButton) caption = c.Text;
                if (caption != null && map.ContainsKey(caption)) Hints.Attach(c, map[caption]);
                AttachHintsRecursive(c, map);
            }
        }

        // ------------------------------------------------------------- каркас

        private void BuildChrome()
        {
            _tray = new NotifyIcon();
            try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { _tray.Icon = SystemIcons.Application; }
            if (_tray.Icon == null) _tray.Icon = SystemIcons.Application;
            Icon = _tray.Icon;
            _tray.Text = "Trickster";
            _tray.Visible = false;

            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem miShow = new ToolStripMenuItem("Показать окно");
            miShow.Click += delegate { RestoreFromTray(); };
            _miToggle = new ToolStripMenuItem("Запустить");
            _miToggle.Click += delegate { ToggleByUser(); };
            ToolStripMenuItem miExit = new ToolStripMenuItem("Выход");
            miExit.Click += delegate { ExitApp(); };
            menu.Items.Add(miShow);
            menu.Items.Add(_miToggle);
            menu.Items.Add(new ToolStripSeparator());
            AddFeatureTrayItems(menu);
            menu.Items.Add(miExit);
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { RestoreFromTray(); };
        }

        private void BuildSidebar()
        {
            int y = 100;
            GroupLabel g1 = new GroupLabel("РАБОЧЕЕ ПРОСТРАНСТВО") { Location = new Point(16, 76), Width = SidebarW - 32 };
            Controls.Add(g1);

            string[][] items = new string[][]
            {
                new string[] { "home", "Обзор", "home" },
                new string[] { "lists", "Списки", "lists" },
                new string[] { "check", "Проверка", "check" },
                new string[] { "help", "Инструкция", "help" }
            };
            foreach (string[] it in items)
            {
                NavItem n = new NavItem(it[0], it[1], it[2]) { Location = new Point(12, y), Width = SidebarW - 24, Height = 30 };
                n.Click += delegate { ShowPage(n.PageKey); };
                _nav.Add(n); Controls.Add(n); y += 32;
            }

            GroupLabel g2 = new GroupLabel("СИСТЕМА") { Location = new Point(16, y + 10), Width = SidebarW - 32 };
            Controls.Add(g2); y += 34;
            string[][] items2 = new string[][]
            {
                new string[] { "engine", "Трикстер", "engine" },
                new string[] { "hotspot", "Точка доступа", "hotspot" },
                new string[] { "diag", "Диагностика", "diag" },
                new string[] { "log", "Журнал", "log" },
                new string[] { "settings", "Настройки", "settings" },
                new string[] { "about", "О программе", "about" }
            };
            foreach (string[] it in items2)
            {
                NavItem n = new NavItem(it[0], it[1], it[2]) { Location = new Point(12, y), Width = SidebarW - 24, Height = 30 };
                n.Click += delegate { ShowPage(n.PageKey); };
                _nav.Add(n); Controls.Add(n); y += 32;
            }

            Panel sideFooter = new Panel
            {
                Location = new Point(16, H - 98), Size = new Size(SidebarW - 32, 1),
                BackColor = Theme.BorderSoft, TabStop = false, Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            Controls.Add(sideFooter);

            Panel statusCard = Ui.Card(new Point(12, H - 86), new Size(SidebarW - 24, 48));
            statusCard.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            _lblSideState = new Label
            {
                AutoSize = false, Location = new Point(12, 6), Size = new Size(SidebarW - 48, 36),
                ForeColor = Theme.Muted, Font = Theme.Small, BackColor = Theme.Panel, Text = "Трикстер · остановлен\nобход выключен"
            };
            statusCard.Controls.Add(_lblSideState);
            Controls.Add(statusCard);

            _lblVersion = new Label
            {
                AutoSize = false, Location = new Point(20, H - 30), Size = new Size(SidebarW - 40, 18),
                ForeColor = Theme.Dim, Font = Theme.Micro, BackColor = Theme.Sidebar, Text = "Trickster",
                // Только влево и вниз: с Right-якорем подпись растягивалась на всю ширину
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            Controls.Add(_lblVersion);

            _host = new Panel
            {
                // Отступ 6 px по краям: у самой кромки окна должен быть не дочерний контрол,
                // а сама форма — иначе Windows не начинает растягивание за правый/нижний край
                Location = new Point(SidebarW, 6), Size = new Size(W - SidebarW - 6, H - 12),
                BackColor = Theme.Bg, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(_host); AttachDrag(_host);

            WinButton btnMin = new WinButton("–", false) { Location = new Point(W - 88, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            Controls.Add(btnMin);
            WinButton btnMax = new WinButton("▢", false) { Location = new Point(W - 130, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnMax.Click += delegate { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; };
            Controls.Add(btnMax);
            WinButton btnClose = new WinButton("✕", true) { Location = new Point(W - 46, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);
            btnMin.BringToFront(); btnMax.BringToFront(); btnClose.BringToFront();
        }

        /// <summary>Единый вид карточки статуса в сайдбаре: одна и та же фраза из любого места.</summary>
        private void SetSidebarState(bool running, string detail)
        {
            if (_lblSideState == null) return;
            _lblSideState.Text = (running ? "Трикстер · работает\n" : "Трикстер · остановлен\n") + detail;
            _lblSideState.ForeColor = running ? Theme.Ok : Theme.Muted;
        }

        private Panel NewPage(string key)
        {
            Panel p = new LogicalPanel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Theme.Bg;
            p.Visible = false;
            _host.Controls.Add(p);
            _pages[key] = p;
            return p;
        }

        private void ShowPage(string key)
        {
            _currentPage = key;
            foreach (KeyValuePair<string, Panel> kv in _pages) kv.Value.Visible = (kv.Key == key);
            foreach (NavItem n in _nav) { n.Selected = (n.PageKey == key); n.Invalidate(); }
            if (key == "settings") RefreshAutostartLabel();
            if (key == "profiles") UpdateNetKeyLabel();
            if (key == "custom" && _customArgs != null && _customArgs.Text.Trim().Length == 0) PrefillCustomFromSelected();
            if (key == "home") { RefreshDashboardLive(); UpdateDashboardChart(); UpdateDashboardEvents(); }
            if (key == "hotspot") ShowHotspotPage(); else HideHotspotPage();
        }

        /// <summary>Режим --preview: показать страницу без перехода по клику.</summary>
        internal void PreviewShowPage(string key)
        {
            ShowPage(key);
        }

        private void BuildPages()
        {
            BuildDashboardPage();
            BuildListsPage();
            BuildCheckPage();
            BuildHelpPage();
            BuildLogPage();
            BuildEnginePage();
            BuildHotspotPage();
            BuildDiagnosePage();
            BuildSettingsPage();
            BuildAboutPage();
            // страницы уже наполнены: вешаем перетаскивание за шапку на всё поддерево (иначе обработчики некому ставить)
            foreach (Panel page in _pages.Values) AttachDragDeep(page);
        }

        // ---------------------------------------------------------- страница 4

        private void BuildSettingsPage()
        {
            Panel p = NewPage("settings");
            Ui.Header(p,"Настройки","Системное поведение, параметры обхода и внешний вид.");
        AccentButton quick = new AccentButton("Быстрая настройка") { Size = new Size(180,32), Location = new Point(554,48) };
        quick.Click += delegate
        {
            DialogResult r = MessageBox.Show(this,
                "Применить пресет «Трикстер: универсальный»: TTL 15, все приёмы, голос и автопоиск рабочих IP включены, DoH-обход выключен. Твои файлы doh-hosts.txt и doh-servers.txt и ручные записи hosts не изменятся; автопоиск IP дополнит hosts своим блоком и обновит doh-pins.txt.\n\nПродолжить?",
                "Быстрая настройка", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (r == DialogResult.OK) ApplyQuickSetup();
            };
            p.Controls.Add(quick);
            quick.BringToFront();

            // Карточки ужаты так, чтобы при минимальной высоте 640 нижняя «DNS И ДОСТУП» целиком помещалась (низ 600).
            Panel system = Ui.Card(p,Pad,88,704,144);
            Ui.Label(system,"WINDOWS И ФОН",Theme.Micro,Theme.Dim,16,10,300,20);
            _tgAutostart = MakeSettingToggle(system,"Автозапуск при входе в Windows",38);
            _tgAutostart.ValueChanged += delegate { if (_suppress) return; ApplyAutostart(_tgAutostart.On); };
            _tgTray = MakeSettingToggle(system,"Сворачивать в трей по крестику",74);
            _tgTray.ValueChanged += delegate { SaveSettings(); };
            _tgRestart = MakeSettingToggle(system,"Автоперезапуск движка при падении",110);
            _tgRestart.ValueChanged += delegate { _autoRestart = _tgRestart.On; SaveSettings(); };

            Panel tuning = Ui.Card(p,Pad,240,704,92);
            Ui.Label(tuning,"ТОНКАЯ НАСТРОЙКА",Theme.Micro,Theme.Dim,16,8,300,20);
            _slRepeat = new SliderBar
            {
                Caption = "Повторы подделок движка", Suffix = "", ZeroText = "по умолчанию",
                Min = 0, Max = 20, Step = 1, Location = new Point(16,28), Size = new Size(672,60)
            };
            _slRepeat.ValueChanged += delegate
            {
                TricksterEngine.FakeRepeats = _repeatOverride > 0 ? _repeatOverride : 2;
                SaveSettings();
            };
            tuning.Controls.Add(_slRepeat);

            Panel appearance = Ui.Card(p,Pad,340,704,104);
            Ui.Label(appearance,"АКЦЕНТНЫЙ ЦВЕТ",Theme.Micro,Theme.Dim,16,8,160,20);
            Ui.Label(appearance,"6 стандартных или свой HEX",Theme.Micro,Theme.Dim,190,8,420,20);
            for (int i=0;i<Palette.Length;i++)
            {
                int idx = i;
                Swatch sw = new Swatch(Palette[i]) { Location = new Point(16+i*42,30) };
                sw.Click += delegate { ApplyAccent(idx); };
                _swatches.Add(sw); appearance.Controls.Add(sw);
            }
            _customSwatch = new Swatch(ParseHex(_accentHex, Theme.Dim)) { Location = new Point(16+Palette.Length*42,30) };
            _customSwatch.Custom = true;
            _customSwatch.Click += delegate { ApplyAccent(Palette.Length); };
            _swatches.Add(_customSwatch); appearance.Controls.Add(_customSwatch);

            _accentInput = new DarkInput(_accentHex) { Location = new Point(16,64), Size = new Size(120,30), Placeholder = "22D3EE" };
            _accentInput.Submitted += delegate { ApplyCustomAccent(); };
            appearance.Controls.Add(_accentInput);
            AccentButton accentApply = new AccentButton("Применить") { Location = new Point(146,64), Size = new Size(120,30) };
            accentApply.Click += delegate { ApplyCustomAccent(); };
            appearance.Controls.Add(accentApply);
            Ui.Label(appearance,"свой: 6 знаков без «#», например 22D3EE",Theme.Micro,Theme.Dim,280,68,400,20);

            Panel dns = Ui.Card(p,Pad,452,704,148);
            Ui.Label(dns,"DNS И ДОСТУП",Theme.Micro,Theme.Dim,16,8,300,20);
            _tgDoh = MakeSettingToggle(dns,"Обходить DNS-блокировки (DoH + hosts)",26);
            _tgDoh.ValueChanged += delegate
            {
                if (_suppress) return;
                _dohEnabled = _tgDoh.On; SaveSettings(); ApplyDohHosts(DohHostsWanted);
            };
            _tgAutoIp = MakeSettingToggle(dns,"Автопоиск рабочих IP (TLS-проба, hosts)",52);
            _tgAutoIp.ValueChanged += delegate
            {
                if (_suppress) return;
                _autoIp = _tgAutoIp.On; SaveSettings();
                if (_autoIp) { StartAutoIpTimer(); AutoSearchIps(); }
                else ApplyDohHosts(_dohEnabled);
            };
            AccentButton dohNow = new AccentButton("Применить DNS сейчас") { Size = new Size(200,30), Location = new Point(16,78) };
            dohNow.Click += delegate
            {
                if (_autoIp) { StartAutoIpTimer(); AutoSearchIps(); }
                else ApplyDohHosts(_dohEnabled);
            };
            AccentButton dohEdit = new AccentButton("Настроить DoH") { Size = new Size(160,30), Location = new Point(224,78) };
            dohEdit.Click += delegate
            {
                try { Process.Start("notepad.exe","\""+DohHostsPath+"\""); }
                catch (Exception ex) { Append("Не удалось открыть файл доменов: "+ex.Message,Theme.Err); }
            };
            dns.Controls.Add(dohNow); dns.Controls.Add(dohEdit);
            _lblDohState = Ui.Label(dns,"Домены и серверы: doh-hosts.txt и doh-servers.txt.\n«Настроить DoH» открывает список доменов в Блокноте.",Theme.Small,Theme.Muted,16,110,660,34);
            _lblDohState.AutoEllipsis = true;

            p.Layout += delegate
            {
                int width = Math.Max(320,p.ClientSize.Width-Pad*2);
                system.Width = width; tuning.Width = width; appearance.Width = width; dns.Width = width;
                _slRepeat.Width = Math.Max(220,tuning.ClientSize.Width-32);
                _lblDohState.Width = Math.Max(240,dns.ClientSize.Width-32);
            quick.Location = new Point(Math.Max(16,p.ClientSize.Width-Pad-quick.Width),48);
            };
        }

        // ------------------------------------------------------- акцентный цвет

        private static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(88, 214, 141),    // зелёный — исторический основной
            Color.FromArgb(94, 170, 242),    // лазурный
            Color.FromArgb(170, 136, 250),   // фиолетовый
            Color.FromArgb(240, 180, 92),    // янтарный
            Color.FromArgb(240, 118, 152),   // розовый
            Color.FromArgb(72, 208, 214)     // циан
        };

        /// <summary>Порядок акцентов: сначала шесть стандартных, затем «свой» (Palette.Length).</summary>
        private void ApplyAccent(int index)
        {
            if (index < 0 || index > Palette.Length) index = 0;
            _accentIndex = index;

            Color baseColor;
            if (index >= Palette.Length)
            {
                baseColor = ParseHex(_accentHex, Palette[0]);
                if (_customSwatch != null) _customSwatch.Tint = baseColor;
            }
            else
            {
                baseColor = Palette[index];
                if (_customSwatch != null) _customSwatch.Tint = ParseHex(_accentHex, Theme.Dim);
            }

            Theme.SetAccent(baseColor);
            if (_shellBitmap != null) { _shellBitmap.Dispose(); _shellBitmap = null; }   // кэш фона под старый акцент
            for (int i = 0; i < _swatches.Count; i++)
            {
                _swatches[i].Selected = (i == index);
                _swatches[i].Invalidate();
            }
            if (_accentInput != null)
            {
                _accentInput.Invalid = false;
                if (!_accentInput.Focused) _accentInput.Value = _accentHex ?? "";
            }
            InvalidateAll(this);
            if (_ready) SaveSettings();
        }

        private void ApplyCustomAccent()
        {
            string raw = (_accentInput == null ? _accentHex : _accentInput.Value) ?? "";
            Color c;
            string hex;
            if (!TryParseHex(raw, out c, out hex))
            {
                if (_accentInput != null) { _accentInput.Invalid = true; _accentInput.Invalidate(); }
                Append("Акцент: не понял цвет «" + raw.Trim() + "» — нужен HEX из 6 знаков, например 22D3EE.", Theme.Warn);
                return;
            }
            _accentHex = hex;
            if (_accentInput != null) { _accentInput.Invalid = false; _accentInput.Invalidate(); }
            ApplyAccent(Palette.Length);
            Append("Акцент: свой цвет #" + hex, Theme.Ok);
        }

        /// <summary>Разбор «22D3EE», «#22D3EE» и «0x22D3EE»; всё остальное — ошибка.</summary>
        private static bool TryParseHex(string raw, out Color color, out string hex)
        {
            color = Color.Empty;
            hex = "";
            if (raw == null) return false;
            string s = raw.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            else if (s.StartsWith("0x") || s.StartsWith("0X")) s = s.Substring(2);
            if (s.Length != 6) return false;
            for (int i = 0; i < 6; i++)
            {
                char ch = s[i];
                bool hexDigit = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
                if (!hexDigit) return false;
            }
            int r = Convert.ToInt32(s.Substring(0, 2), 16);
            int g = Convert.ToInt32(s.Substring(2, 2), 16);
            int b = Convert.ToInt32(s.Substring(4, 2), 16);
            color = Color.FromArgb(r, g, b);
            hex = s.ToUpperInvariant();
            return true;
        }

        private static Color ParseHex(string raw, Color fallback)
        {
            Color c;
            string hex;
            return TryParseHex(raw, out c, out hex) ? c : fallback;
        }

        private static void InvalidateAll(Control root)
        {
            root.Invalidate();
            foreach (Control c in root.Controls) InvalidateAll(c);
        }

        // -------------------------------------------------------------- рисование

        private void OnFormResize(object sender, EventArgs e)
        {
            // Скругление окна делает DWM (см. EnableRoundedCorners): Region рвал отрисовку при растягивании
            Invalidate();
        }

        /// <summary>Фон окна заливаем сами: иначе при восстановлении из свёрнутого мелькают чёрные области.</summary>
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Bg);
        }
        private Bitmap _shellBitmap;
        protected override void OnPaint(PaintEventArgs e)
        {
            if (DeviceDpi <= 96) { PaintShell(e.Graphics); return; }
            // Старые подписи через TextRenderer не подчиняются ScaleTransform. Поэтому
            // фоновая разметка рисуется в логических 980×660 и масштабируется целиком.
            // Битмап кэшируем: раньше new Bitmap(W, H) создавался на каждую перерисовку.
            if (_shellBitmap == null || _shellBitmap.Width != W || _shellBitmap.Height != H)
            {
                if (_shellBitmap != null) _shellBitmap.Dispose();
                _shellBitmap = new Bitmap(W, H);
                _shellBitmap.SetResolution(96f, 96f);
                using (Graphics logical = Graphics.FromImage(_shellBitmap)) PaintShell(logical);
            }
            e.Graphics.DrawImage(_shellBitmap, new Rectangle(0, 0, Width, Height));
        }

        private void PaintShell(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Фон каркаса — по фактическому размеру окна, иначе при растягивании остаются полосы
            int cw = ClientSize.Width, ch = ClientSize.Height;
            using (SolidBrush b = new SolidBrush(Theme.Shell)) g.FillRectangle(b, new Rectangle(0, 0, cw, ch));
            using (SolidBrush b = new SolidBrush(Theme.Sidebar)) g.FillRectangle(b, new Rectangle(0, 0, SidebarW, ch));
            Theme.Fill(g, new Rectangle(SidebarW - 1, 0, 1, ch), 0, Theme.BorderSoft);

            Theme.Fill(g, new Rectangle(18, 22, 32, 32), 10, Theme.Accent);
            Theme.DrawGlyphCentered(g, "T", Theme.Head, Theme.OnAccent, new Rectangle(18, 22, 32, 32));
            TextRenderer.DrawText(g, "TRICKSTER", Theme.Head, new Rectangle(60, 22, 150, 22), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "СЕТЕВАЯ ПАНЕЛЬ  ·  v" + Program.AppVersion,
                Theme.Micro, new Rectangle(60, 42, 150, 16), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        // ------------------------------------------------------------ перетаскивание

        /// <summary>Тянем окно за шапку любой панели (верхние 64 px).</summary>
        private void AttachDrag(Control c)
        {
            c.MouseDown += OnDragDown;
            c.MouseMove += OnDragMove;
            c.MouseUp += OnDragUp;
        }

        /// <summary>Тянуть окно можно за шапку и за подписи в ней: вешаем обработчики на всё поддерево страницы.</summary>
        private void AttachDragDeep(Control c)
        {
            // интерактивные элементы не трогаем: иначе нажатие с протяжкой в шапке (например «Быстрая настройка»)
            // двигает окно, а на отпускании ещё и срабатывает клик
            if (!(c is ButtonBase) && !(c is AccentButton) && !(c is WinButton) && !(c is Swatch) &&
                !(c is ToggleSwitch) && !(c is TabButton) && !(c is NavItem) && !(c is DarkInput) && !(c is TextBoxBase))
                AttachDrag(c);
            foreach (Control child in c.Controls) AttachDragDeep(child);
        }

        private void OnDragDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Control c = sender as Control;
            int y = e.Y;
            if (c != null && c != this)
            {
                // переводим в координаты формы, чтобы работал один порог
                y = c.PointToScreen(e.Location).Y - Top;
            }
            if (y > 64) return;
            _drag = true;
            _dragStartScreen = Cursor.Position;
            _dragStartLoc = Location;
        }

        private void OnDragMove(object sender, MouseEventArgs e)
        {
            if (!_drag) return;
            Point now = Cursor.Position;
            Location = new Point(_dragStartLoc.X + (now.X - _dragStartScreen.X),
                                 _dragStartLoc.Y + (now.Y - _dragStartScreen.Y));
        }

        private void OnDragUp(object sender, MouseEventArgs e)
        {
            _drag = false;
        }

        // ---------------------------------------------------------------- страт



        private void LoadStrategies()
        {
            // 2.29: списка стратегий zapret больше нет — «Трикстер» работает своими приёмами.
            _strategies.Clear();
        }

        /// <summary>Пересобрать плитки стратегий (после обновления пакета).</summary>
        private void RebuildStrategyChips()
        {
            Panel p;
            if (!_pages.TryGetValue("strategies", out p)) return;
        string keep = Selected != null ? Selected.Name : OwnerPresetName;

            foreach (StrategyChip c in _chips) { p.Controls.Remove(c); c.Dispose(); }
            _chips.Clear();

            LoadStrategies();
            ApplyVerifiedNotes();

            foreach (Strategy st in _strategies)
            {
                StrategyChip chip = new StrategyChip(st);
                chip.Click += OnChipClick;
                chip.MouseUp += delegate(object s4, MouseEventArgs e4)
                {
                    if (e4.Button != MouseButtons.Right) return;
                    StrategyChip c4 = s4 as StrategyChip;
                    if (c4 == null || c4.Data == null) return;
                    if (c4.Data.Note != "своя")
                    {
                        SetCustomState("«" + c4.Data.Name + "» встроенная — удалять нельзя", Theme.Warn);
                        return;
                    }
                    DeleteCustomByName(c4.Data.Name);
                };
                _chips.Add(chip);
                _chipsPanel.Controls.Add(chip);
            }
            LayoutChips();
            SelectStrategy(keep, false);
            if (Selected == null && _strategies.Count > 0) SelectStrategy(_strategies[0].Name, false);
        }

        private int _repeatOverride;
        private string _lastStrategy;

        private string BuildArgs(Strategy st)
        {
            string a = st.Args.Replace("{BIN}", BinDir).Replace("{LISTS}", ListsDir)
                              .Replace("{GameTCP}", GameTcpValue).Replace("{GameUDP}", GameUdpValue);
            if (_repeatOverride > 0)
            {
                a = Regex.Replace(a, @"--dpi-desync-repeats=\d+", "--dpi-desync-repeats=" + _repeatOverride);
            }
            return a;
        }

        // ---------------------------------------------------------------- старт

        private void OnLoaded(object sender, EventArgs e)
        {
            if (UiPreviewMode)
            {
                UpdateVersionLabel();
                RefreshDashboardLive();
                // представительные скриншоты: вкладка и список загружены, как в живом окне (файлы не пишутся)
                try { LoadListIntoEditor(); RefreshListsAutoLabel(); } catch { }
                return;
            }
                Append("Trickster — свой движок «Трикстер», без внешних утилит.", Theme.Dim);
            try
            {
                EnsurePayload();
            }
            catch (Exception ex)
            {
                Append("Не удалось подготовить рабочие файлы: " + ex.Message, Theme.Err);
                if (_tgBypass != null) _tgBypass.Enabled = false;
                _engineHardError = true;
                _engineHardText = "нет рабочих файлов: " + ex.Message;
                return;
            }

            RebuildStrategyChips();
            LoadListIntoEditor();
            LoadVerified();
            LoadHistory();
            LoadNetBindings();
            LoadResults();
            try
            {
                NetworkChange.NetworkAddressChanged += delegate
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            ApplyNetworkProfile(true);
                            // своя логика не зависит от маршрута: перекалибровка не требуется
                        });
                    }
                    catch { }
                };
            }
            catch { }
            RebuildStrategyChips();
            RefreshCustomList();
            RefreshProfileList();
        RegisterHotkey();
        UpdateVersionLabel();
        SaveSettings();
        MigrateAutostart();

            bool wizardStarted = false;
            string wizardMark = Path.Combine(_baseDir, "wizard.done");
            if (!File.Exists(wizardMark))
            {
                try { File.WriteAllText(wizardMark, DateTime.Now.ToString("s")); } catch { }
                if (!_quiet)
                {
                    MessageBox.Show(
                        "Похоже, это первый запуск.\n\nОбход работает через встроенный движок «Трикстер»: он сам подбирает приём под каждый сайт.\nСписок целей можно поправить на странице «Списки».",
                        "Trickster — первый запуск", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }

            if (_startNow && !wizardStarted) BeginInvoke((MethodInvoker)delegate { StartStrategy(true); });
            else if (_quiet) Append("Тихий режим: ожидание команды.", Theme.Dim);
            if (_quiet)
            {
                // при входе в Windows панель задач ещё поднимается — иконка в трее может потеряться,
                // поэтому через 10 секунд переустанавливаем её принудительно
                System.Windows.Forms.Timer trayRetry = new System.Windows.Forms.Timer();
                trayRetry.Interval = 10000;
                trayRetry.Tick += delegate
                {
                    trayRetry.Stop();
                    trayRetry.Dispose();
                    try
                    {
                        if (_tray != null)
                        {
                            _tray.Visible = false;
                            _tray.Visible = true;
                            Append("Трей: иконка переустановлена после входа в Windows.", Theme.Dim);
                        }
                    }
                    catch { }
                };
                trayRetry.Start();
            }
            EnsureDohFiles();
            BeginInvoke((MethodInvoker)delegate { ApplyNetworkProfile(true); });
            if (_autoIp)
            {
                StartAutoIpTimer();
                BeginInvoke((MethodInvoker)delegate { AutoSearchIps(); });
            }
            else if (_dohEnabled) BeginInvoke((MethodInvoker)delegate { ApplyDohHosts(true); });
            // чистка закрепов: провайдер режет отдельные адреса, мёртвые копятся — убираем в фоне
            Task.Factory.StartNew(delegate
            {
                try { System.Threading.Thread.Sleep(15000); } catch { }
                if (!DohHostsWanted) return;                   // оба DNS-режима выключены — закрепы не трогаем
                if (_engineOwn && !TricksterEngine.Running) return;   // движок ещё не поднялся: пробы врут, не чистим
                string report = PruneDeadPins(true);
                Append("DNS: " + report, Theme.Dim);
            });
            if (_engineOwn)
            {
                LoadEngineTtl();
                _wantRunning = true;   // запуск при старте: если движок не поднялся, сторож повторит до 3 раз
                BeginInvoke((MethodInvoker)delegate
                {
                    StartTricksterEngine();   // TTL не нужен: работает fooling=ts
                });
            }
            CleanupOldExe();
            BeginInvoke((MethodInvoker)delegate { CheckAppUpdate(true); });
        }

        private void EnsurePayload()
        {
            string want = Program.PayloadVersion;
            string have = File.Exists(MarkerPath) ? File.ReadAllText(MarkerPath).Trim() : "";
            bool ok = have == want
                      && Directory.Exists(ListsDir)
                      && Directory.Exists(BinDir)
                      && File.Exists(Path.Combine(BinDir, "WinDivert.dll"))
                      && File.Exists(Path.Combine(BinDir, "WinDivert64.sys"))
                      && File.Exists(Path.Combine(ListsDir, "list-general.txt"));

            if (!ok)
            {
                if (Directory.Exists(PayloadDir)) { try { Directory.Delete(PayloadDir, true); } catch { } }
                Directory.CreateDirectory(PayloadDir);

                Append("Распаковка списков целей в " + PayloadDir + " ...", Theme.Accent);
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("Targets"))
                {
                    if (s == null) throw new InvalidOperationException("встроенный архив целей не найден");
                    using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
                    {
                        int n = 0;
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith("/")) continue;
                            string target = Path.Combine(PayloadDir, entry.FullName.Replace('/', '\\'));
                            string dir = Path.GetDirectoryName(target);
                            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            using (Stream src = entry.Open())
                            using (FileStream dst = File.Create(target))
                            {
                                src.CopyTo(dst);
                            }
                            n++;
                        }
                        Append("Распаковано файлов: " + n, Theme.Accent);
                    }
                }

                EnsureRequiredLists();
                string embeddedVer = Path.Combine(PayloadDir, "pack.version");
                string ver = File.Exists(embeddedVer) ? File.ReadAllText(embeddedVer).Trim() : "2.29-core";
                try { File.Delete(embeddedVer); } catch { }
                if (ver.Length == 0) ver = "2.29-core";
                File.WriteAllText(PackVersionPath, ver);
                File.WriteAllText(MarkerPath, want);
                RebuildPristine();
            }
            else Append("Рабочие файлы на месте: " + PayloadDir, Theme.Dim);

            EnsureRequiredLists();
            _packVersion = File.Exists(PackVersionPath) ? File.ReadAllText(PackVersionPath).Trim() : "2.29-core";
            if (_packVersion.Length == 0) _packVersion = "2.29-core";
            UpdateVersionLabel();
            ApplyUserLists();
        }

        private void UpdateVersionLabel()
        {
                if (_lblVersion != null) _lblVersion.Text = "Trickster v" + Program.AppVersion;
            Panel p;
            if (_pages.TryGetValue("about", out p)) p.Invalidate();
            if (_shellBitmap != null) { _shellBitmap.Dispose(); _shellBitmap = null; }   // версия в шапке запечена в кэш фона
            Invalidate();
        }

        // ------------------------------------------------------------- списки

        private static readonly string[] RequiredUserLists = new string[]
        {
            "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt"
        };

        /// <summary>В релизном архиве нет *-user.txt — winws без них падает, создаём пустые.</summary>
        private void EnsureRequiredLists()
        {
            try
            {
                if (!Directory.Exists(ListsDir)) return;
                int created = 0;
                foreach (string f in RequiredUserLists)
                {
                    string path = Path.Combine(ListsDir, f);
                    if (!File.Exists(path))
                    {
                        File.WriteAllText(path, "", new UTF8Encoding(false));
                        created++;
                    }
                }
                if (created > 0) Append("Созданы пустые пользовательские списки: " + created + " шт.", Theme.Dim);
            }
            catch (Exception ex)
            {
                Append("Не удалось создать пользовательские списки: " + ex.Message, Theme.Err);
            }
        }

        private void RebuildPristine()
        {
            try
            {
                if (Directory.Exists(PristineDir)) Directory.Delete(PristineDir, true);
                Directory.CreateDirectory(PristineDir);
                if (Directory.Exists(ListsDir))
                {
                    foreach (string f in Directory.GetFiles(ListsDir))
                        File.Copy(f, Path.Combine(PristineDir, Path.GetFileName(f)), true);
                }
            }
            catch (Exception ex)
            {
                Append("Эталонные списки: " + ex.Message, Theme.Err);
            }
        }

        private void ApplyUserLists()
        {
            try
            {
                if (!Directory.Exists(UserDir)) Directory.CreateDirectory(UserDir);
                if (!Directory.Exists(PristineDir)) RebuildPristine();
                if (!Directory.Exists(ListsDir)) return;

                int applied = 0;
                // Только пользовательские файлы: полная копия старого списка из UserDir
                // перекрывала свежие списки поставки (из-за этого в целях жил discord.media).
                foreach (string f in Directory.GetFiles(UserDir, "*-user.txt"))
                {
                    File.Copy(f, Path.Combine(ListsDir, Path.GetFileName(f)), true);
                    applied++;
                }
                if (applied > 0) Append("Применены твои правки списков: " + applied + " файл(ов).", Theme.Ok);
            }
            catch (Exception ex)
            {
                Append("Списки: " + ex.Message, Theme.Err);
            }
        }

        // ------------------------------------------------------- горячая клавиша

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string lpString);

        private static readonly int TaskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");

        private const int HotkeyId = 0x5A17;

        private void RegisterHotkey()
        {
            const uint MOD_ALT = 0x0001;
            const uint MOD_CONTROL = 0x0002;
            try { _hotkeyOk = RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT, (uint)Keys.Z); }
            catch { _hotkeyOk = false; }

            if (_lblHotkey != null)
            {
                if (_hotkeyOk)
                {
                    _lblHotkey.Text = "Горячая клавиша: Ctrl+Alt+Z — включить/выключить обход";
                    _lblHotkey.ForeColor = Theme.Muted;
                }
                else
                {
                    _lblHotkey.Text = "Горячая клавиша недоступна: Ctrl+Alt+Z занят другой программой";
                    _lblHotkey.ForeColor = Theme.Warn;
                }
            }
        }

        private bool _wasActive;

        protected override void WndProc(ref Message m)
        {
            // После Alt+Tab Windows заново считает нерабочую область и рисует родную
            // полосу заголовка поверх клиента: пересчитываем рамку и перерисовываем.
            // Только при переходе в активное состояние: на деактивацию (клик мимо окна,
            // показ подсказки) перерисовывать нечего — раньше это давало мерцание.
            if (m.Msg == WM_NCACTIVATE || m.Msg == WM_ACTIVATE)
            {
                bool active = m.Msg == WM_NCACTIVATE
                    ? m.WParam != IntPtr.Zero
                    : ((int)m.WParam & 0xFFFF) != 0;
                base.WndProc(ref m);
                if (active && !_wasActive) RefreshChrome();
                if (!active) Hints.Hide();             // подсказка не висит поверх чужого окна
                _wasActive = active;
                return;
            }
            if (TaskbarCreatedMsg != 0 && m.Msg == TaskbarCreatedMsg && _tray != null)
            {
                try { _tray.Visible = false; _tray.Visible = true; }
                catch { }
                return;
            }
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId)
            {
                if (_ready) ToggleByUser();
                return;
            }
            if (m.Msg == WM_ENTERSIZEMOVE)
            {
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == WM_EXITSIZEMOVE)
            {
                OnFormResize(this, EventArgs.Empty);
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == WM_GETMINMAXINFO)
            {
                base.WndProc(ref m);
                MINMAXINFO info = (MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                Rectangle work = Screen.FromControl(this).WorkingArea;
                info.ptMaxTrackSize = new POINT { X = work.Width, Y = work.Height };
                System.Runtime.InteropServices.Marshal.StructureToPtr(info, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                // Клиент на всё окно и в обычном виде, и в развёрнутом: иначе DWM рисует
                // родную полосу заголовка и светлую рамку по краям
                // Развёрнутое окно Windows предлагает в размере рабочей области — подгоняем клиент
                // ровно под неё; в обычном виде клиент = всё окно. Смотрим сам предлагаемый
                // прямоугольник, а не WindowState: при восстановлении из развёрнутого WinForms
                // ещё показывает старое состояние Maximized (WM_SIZE приходит позже), и окно
                // оставалось с клиентом во весь экран — визуал ломался.
                NCCALCSIZE_PARAMS nc = (NCCALCSIZE_PARAMS)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(NCCALCSIZE_PARAMS));
                Rectangle proposed = Rectangle.FromLTRB(nc.rgrc0.Left, nc.rgrc0.Top, nc.rgrc0.Right, nc.rgrc0.Bottom);
                Rectangle work = Screen.FromRectangle(proposed).WorkingArea;
                // допуск 32 px: развёрнутое окно Windows предлагает рабочую область (или чуть больше
                // из-за невидимой рамки); обычное окно, растянутое далеко за края экрана, не трогаем
                if (proposed.Left <= work.Left && proposed.Top <= work.Top &&
                    proposed.Right >= work.Right && proposed.Bottom >= work.Bottom &&
                    proposed.Left >= work.Left - 32 && proposed.Top >= work.Top - 32 &&
                    proposed.Right <= work.Right + 32 && proposed.Bottom <= work.Bottom + 32)
                {
                    nc.rgrc0.Left = work.Left; nc.rgrc0.Top = work.Top;
                    nc.rgrc0.Right = work.Right; nc.rgrc0.Bottom = work.Bottom;
                    System.Runtime.InteropServices.Marshal.StructureToPtr(nc, m.LParam, false);
                }
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if ((int)m.Result == HTCLIENT)
                {
                    long lp = (long)m.LParam.ToInt64();
                    // Координаты могут быть отрицательными (монитор слева/сверху): читаем как short
                    Point pt = PointToClient(new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF))));
                    int edge = 6;
                    bool left = pt.X <= edge, right = pt.X >= ClientSize.Width - edge;
                    bool top = pt.Y <= edge, bottom = pt.Y >= ClientSize.Height - edge;
                    if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                    else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                    else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                    else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                    else if (left) m.Result = (IntPtr)HTLEFT;
                    else if (right) m.Result = (IntPtr)HTRIGHT;
                    else if (top) m.Result = (IntPtr)HTTOP;
                    else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                    else if (pt.Y < 48) m.Result = (IntPtr)HTCAPTION;
                }
                return;
            }
            base.WndProc(ref m);
        }

        private const int WM_NCACTIVATE = 0x0086;
        private const int WM_ACTIVATE = 0x0006;

        /// <summary>
        /// Пересчитать нерабочую область и перерисовать окно: после Alt+Tab Windows
        /// заново показывает родную полосу заголовка поверх клиента.
        /// </summary>
        private void RefreshChrome()
        {
            if (Handle == IntPtr.Zero) return;
            try
            {
                int style = GetWindowLong(Handle, -16);
                int clean = style & ~0x00C00000;
                if (clean != style) SetWindowLong(Handle, -16, clean);
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0020 | 0x0001 | 0x0002 | 0x0004);
                Invalidate(true);
            }
            catch { }
        }
}
}

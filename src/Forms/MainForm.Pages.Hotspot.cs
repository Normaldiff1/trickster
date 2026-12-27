using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        // --------------------------------------------------- страница «Точка доступа»

        private DarkInput _hotspotSsidInput;
        private DarkInput _hotspotPassInput;
        private readonly TabButton[] _hotspotBandTabs = new TabButton[3];
		private AccentButton _btnHotspotApply;
		private Label _lblHotspotApply;
		private ToggleSwitch _tgHotspotPower;
		private Label _lblHotspotState;
		private Label _lblHotspotDetail;
		private Label _lblHotspotLink;
		private ToggleSwitch _tgHotspotCutQuic;
		private bool _hotspotCutQuic = true;
		private bool _hotspotUserOff;
		private long _hotspotSpeedBytes;
		private long _hotspotSpeedTicks;
		private long _hotspotSpeedBps;
        private Panel _hotspotRelayCard;
        private System.Windows.Forms.Timer _hotspotTimer;
        private bool _hotspotQueryBusy;
        private bool _hotspotFilling;
        private bool _hotspotDirty;
        private bool _hotspotPowerBusy;
        private bool _hotspotApplyBusy;
        private int _hotspotWifiState;      // 0 нет данных, 1 On, 2 Off, 3 InTransition
        private int _hotspotWifiClients;
        private int _hotspotWifiBand;
        private long _hotspotWifiLink;
        private string _hotspotWifiSsid = "";
        private string _hotspotWifiPass = "";
        private string _hotspotWifiError;
        private int _hotspotBand;           // выбранный в UI диапазон: 0 Авто, 1 2,4 ГГц, 2 5 ГГц
        private int _hotspotQueryGen;       // поколение опроса: устаревший ответ не затирает результат «Применить»

        private static readonly string[] HotspotBandNames = new string[] { "Авто", "2,4 ГГц", "5 ГГц" };

        private void BuildHotspotPage()
        {
            Panel p = NewPage("hotspot");
            Ui.Header(p, "Точка доступа", "Интернет на телефоне через Trickster: обработка трафика и параметры Wi-Fi точки доступа.");

            // --- состояние точки доступа
            Panel hero = Ui.Card(p, Pad, 84, 704, 72);
            Panel heroIcon = new Panel { Location = new Point(16, 14), Size = new Size(30, 30), BackColor = Color.Transparent };
            heroIcon.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Theme.Fill(e.Graphics, new Rectangle(0, 0, 29, 29), 9, Theme.AccentSoft);
                Theme.Stroke(e.Graphics, new Rectangle(0, 0, 29, 29), 9, Theme.BorderFocus, 1f);
                Theme.DrawIcon(e.Graphics, "hotspot", new Rectangle(5, 5, 19, 19), Theme.Accent);
            };
            hero.Controls.Add(heroIcon);
            _lblHotspotState = Ui.Label(hero, "Точка доступа: нет данных", Theme.Head, Theme.Muted, 56, 9, 330, 28);
            _lblHotspotState.AutoEllipsis = true;
			_lblHotspotDetail = Ui.Label(hero, "", Theme.Small, Theme.Muted, 57, 39, 390, 20);
			_lblHotspotDetail.AutoEllipsis = true;
			_tgHotspotPower = new ToggleSwitch { Size = new Size(44, 24), AccessibleName = "Точка доступа включена" };
			_tgHotspotPower.ValueChanged += delegate
			{
				if (_suppress) return;
				ToggleHotspotPower(_tgHotspotPower.On);
			};
			Hints.Attach(_tgHotspotPower, "Включить или выключить точку доступа Windows (Мобильный хот-спот).");
			hero.Controls.Add(_tgHotspotPower);
			Label hotspotPowerCap = Ui.Label(hero, "Точка доступа", Theme.Small, Theme.Text, 0, 24, 120, 24);
			hotspotPowerCap.TextAlign = ContentAlignment.MiddleRight;
			hero.Controls.Add(hotspotPowerCap);
			hero.Layout += delegate
			{
				_tgHotspotPower.Location = new Point(hero.ClientSize.Width - _tgHotspotPower.Width - 16, 24);
				hotspotPowerCap.Location = new Point(_tgHotspotPower.Left - hotspotPowerCap.Width - 8, 24);
				int right = hotspotPowerCap.Left - 8;
				_lblHotspotState.Width = Math.Max(120, right - _lblHotspotState.Left);
				_lblHotspotDetail.Width = Math.Max(120, right - _lblHotspotDetail.Left);
			};

            // --- имя, пароль, диапазон (хранит Windows, не реестр)
            Panel wifi = Ui.Card(p, Pad, 168, 704, 184);
            Ui.Label(wifi, "WI-FI ТОЧКА ДОСТУПА", Theme.Micro, Theme.Dim, 16, 10, 300, 20);
            _lblHotspotLink = Ui.Label(wifi, "", Theme.Small, Theme.Dim, 388, 10, 300, 20);
            _lblHotspotLink.TextAlign = ContentAlignment.MiddleRight;
            Ui.Label(wifi, "ИМЯ ТОЧКИ (SSID)", Theme.Micro, Theme.Dim, 16, 34, 280, 16);
            _hotspotSsidInput = new DarkInput("") { Location = new Point(16, 52), Size = new Size(284, 32), Placeholder = "имя сети", AccessibleName = "Имя точки доступа (SSID)" };
            _hotspotSsidInput.ValueChanged += delegate { if (!_hotspotFilling) _hotspotDirty = true; };
            _hotspotSsidInput.Submitted += delegate { ApplyHotspotWifi(); };
            wifi.Controls.Add(_hotspotSsidInput);
            Ui.Label(wifi, "ПАРОЛЬ (8–63 СИМВОЛА)", Theme.Micro, Theme.Dim, 316, 34, 224, 16);
            _hotspotPassInput = new DarkInput("") { Location = new Point(316, 52), Size = new Size(224, 32), Placeholder = "не короче 8 символов", AccessibleName = "Пароль точки доступа" };
            _hotspotPassInput.ValueChanged += delegate { if (!_hotspotFilling) _hotspotDirty = true; };
            _hotspotPassInput.Submitted += delegate { ApplyHotspotWifi(); };
            wifi.Controls.Add(_hotspotPassInput);
            _btnHotspotApply = new AccentButton("Применить") { Primary = true, Size = new Size(140, 32), Location = new Point(548, 52) };
            _btnHotspotApply.Click += delegate { ApplyHotspotWifi(); };
            Hints.Attach(_btnHotspotApply, "Применить имя, пароль и диапазон к точке доступа Windows. Точка перезапустится — телефон нужно переподключить.");
            wifi.Controls.Add(_btnHotspotApply);
            Ui.Label(wifi, "ДИАПАЗОН WI-FI", Theme.Micro, Theme.Dim, 16, 98, 200, 16);
            for (int i = 0; i < 3; i++)
            {
                int band = i;
                TabButton tab = new TabButton(HotspotBandNames[i]) { Location = new Point(16 + i * 94, 116), Size = new Size(86, 28) };
                tab.Click += delegate
                {
                    if (_hotspotBand == band) return;
                    _hotspotBand = band;
                    _hotspotDirty = true;
                    UpdateHotspotBandTabs();
                };
                _hotspotBandTabs[i] = tab;
                wifi.Controls.Add(tab);
            }
            Label hotspotBandHint = Ui.Label(wifi, "Смена диапазона перезапустит точку доступа.", Theme.Small, Theme.Dim, 306, 120, 380, 20);
            _lblHotspotApply = Ui.Label(wifi, "", Theme.Small, Theme.Muted, 16, 152, 672, 20);
            _lblHotspotApply.AutoEllipsis = true;
            wifi.Layout += delegate
            {
                _btnHotspotApply.Left = wifi.ClientSize.Width - _btnHotspotApply.Width - 16;
                _lblHotspotLink.Left = wifi.ClientSize.Width - _lblHotspotLink.Width - 16;
                _lblHotspotApply.Width = Math.Max(200, wifi.ClientSize.Width - 32);
                hotspotBandHint.Width = Math.Max(120, wifi.ClientSize.Width - hotspotBandHint.Left - 16);
            };

            // --- обход для точки доступа
            Panel relay = Ui.Card(p, Pad, 364, 704, 184);
            _hotspotRelayCard = relay;
            Ui.Label(relay, "ДЛЯ ТОЧКИ ДОСТУПА", Theme.Micro, Theme.Dim, 16, 10, 300, 20);
            _tgHotspot = new ToggleSwitch { Size = new Size(44, 24), AccessibleName = "Обрабатывать трафик точки доступа" };
            _tgHotspot.ValueChanged += delegate
            {
                if (_suppress) return;
                _hotspotForward = _tgHotspot.On;
                SaveSettings();
                TricksterEngine.SetHotspotForward(_hotspotForward);
                UpdateEngineActivity();
                UpdateHotspotStatus();
            };
            Hints.Attach(_tgHotspot, "Обрабатывать трафик телефона с точки доступа: цели из списков идут через релей Trickster, остальное — напрямую.");
            relay.Controls.Add(_tgHotspot);
            Ui.Label(relay, "Обрабатывать трафик точки доступа", Theme.Small, Theme.Text, 16, 38, 560, 20);
            Ui.Label(relay, "Сайты из списков идут через релей Trickster, остальное — напрямую. Включение поднимает точку доступа Windows.", Theme.Micro, Theme.Dim, 16, 58, 640, 18);
            _tgHotspotCutQuic = new ToggleSwitch { On = _hotspotCutQuic, Size = new Size(44, 24), AccessibleName = "Резать QUIC с телефона" };
            _tgHotspotCutQuic.ValueChanged += delegate
            {
                if (_suppress) return;
                _hotspotCutQuic = _tgHotspotCutQuic.On;
                TricksterEngine.HotspotCutQuicEnabled = _hotspotCutQuic;
                SaveSettings();
                UpdateHotspotStatus();
            };
            Hints.Attach(_tgHotspotCutQuic, "Отсекать UDP/443 от телефона к целям, чтобы YouTube шёл по TCP через движок. Выключай, только если QUIC у провайдера работает.");
            relay.Controls.Add(_tgHotspotCutQuic);
            Ui.Label(relay, "Резать QUIC с телефона (UDP 443)", Theme.Small, Theme.Text, 16, 88, 560, 20);
            Ui.Label(relay, "YouTube пойдёт по TCP через движок. Выключай, только если QUIC у провайдера работает.", Theme.Micro, Theme.Dim, 16, 108, 640, 18);
            _lblHotspot = Ui.Label(relay, "", Theme.Small, Theme.Muted, 16, 132, 672, 40);
            relay.Layout += delegate
            {
                _tgHotspot.Location = new Point(relay.ClientSize.Width - _tgHotspot.Width - 16, 36);
                _tgHotspotCutQuic.Location = new Point(relay.ClientSize.Width - _tgHotspotCutQuic.Width - 16, 86);
                _lblHotspot.Width = Math.Max(200, relay.ClientSize.Width - 32);
            };

            p.Layout += delegate
            {
                int width = Math.Max(320, p.Width - Pad * 2);
                hero.Width = width; wifi.Width = width; relay.Width = width;
                FitHotspotRelayHeight();
            };
            RefreshHotspotPage();
        }

        private bool HotspotEngineOn()
        {
            return _engineOwn ? TricksterEngine.Running : (_winws != null && !_winws.HasExited);
        }

        private void UpdateHotspotBandTabs()
        {
            for (int i = 0; i < _hotspotBandTabs.Length; i++)
            {
                if (_hotspotBandTabs[i] == null) continue;
                _hotspotBandTabs[i].Selected = (i == _hotspotBand);
            }
        }

        private void SetHotspotApplyText(string text, Color color)
        {
            if (_lblHotspotApply == null) return;
            _lblHotspotApply.Text = text ?? "";
            _lblHotspotApply.ForeColor = color;
        }

        private void ShowHotspotPage()
        {
            if (UiPreviewMode)
            {
                // предпросмотр и снятие вёрстки: WinRT не трогаем, показываем пример
                _hotspotWifiState = 1; _hotspotWifiClients = 1; _hotspotWifiBand = 0;
                _hotspotWifiLink = 865;
                _hotspotWifiSsid = "Trickster Demo"; _hotspotWifiPass = "trickster-demo"; _hotspotWifiError = null;
                _hotspotDirty = false;
                SetHotspotApplyText("Параметры точки доступа хранит Windows.", Theme.Dim);
                RefreshHotspotPage();
                return;
            }
            RefreshHotspotPage();
            StartHotspotTimer();
            QueryHotspotWifi();
        }

        private void HideHotspotPage()
        {
            if (_hotspotTimer != null) _hotspotTimer.Stop();
        }

        private void StartHotspotTimer()
        {
            if (_hotspotTimer == null)
            {
                _hotspotTimer = new System.Windows.Forms.Timer();
                _hotspotTimer.Interval = 2500;
                _hotspotTimer.Tick += delegate { QueryHotspotWifi(); };
            }
            _hotspotTimer.Start();
        }

        private void QueryHotspotWifi()
        {
            // опрос не идёт, пока применяются параметры или переключается питание, и когда страницы не видно
            if (UiPreviewMode || _hotspotQueryBusy || _hotspotApplyBusy || _hotspotPowerBusy) return;
            if (_currentPage != "hotspot" || !Visible) return;
            _hotspotQueryBusy = true;
            int gen = ++_hotspotQueryGen;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string ssid = "", pass = "", error = null;
                int band = 0, state = 0, clients = 0;
                long link = 0;
                bool ok = false;
                try { ok = TricksterEngine.HotspotWifiQuery(out ssid, out pass, out band, out state, out clients, out error); }
                catch { ok = false; error = "опрос не удался"; }
                // перечисление сетевых адаптеров — в фоне, только когда телефон реально подключён
                if (ok && state == 1 && clients > 0)
                {
                    try { link = TricksterEngine.HotspotLinkSpeedMbps(); }
                    catch { link = 0; }
                }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke((Action)delegate
                        {
                            _hotspotQueryBusy = false;
                            if (_currentPage != "hotspot" || !Visible) return;
                            if (gen != _hotspotQueryGen)
                            {
                                // пока шёл старый опрос, параметры применили заново — спрашиваем свежие
                                QueryHotspotWifi();
                                return;
                            }
                            if (ok) ApplyHotspotQueryResult(ssid, pass, band, state, clients, link, null);
                            else
                            {
                                _hotspotWifiError = error;
                                _hotspotWifiState = 0;
                                _hotspotWifiLink = 0;
                                UpdateHotspotWifiUi();
                                UpdateHotspotStatus();
                            }
                        });
                    }
                }
                catch { }
            });
        }

        private void ApplyHotspotQueryResult(string ssid, string pass, int band, int state, int clients, long link, string error)
        {
            _hotspotWifiError = error;
            if (error != null)
            {
                _hotspotWifiState = 0;
                _hotspotWifiLink = 0;
                UpdateHotspotWifiUi();
                UpdateHotspotStatus();
                return;
            }
            _hotspotWifiSsid = ssid ?? "";
            _hotspotWifiPass = pass ?? "";
            _hotspotWifiBand = (band >= 0 && band <= 2) ? band : 0;
            _hotspotWifiState = state;
            _hotspotWifiClients = clients;
            _hotspotWifiLink = state == 1 && clients > 0 ? link : 0;
            if (state == 1 && TricksterEngine.HotspotUserOff)
            {
                // точку включили в обход тумблера (например, в параметрах Windows) — снимаем запрет, обход снова работает
                TricksterEngine.SetHotspotUserOff(false);
                _hotspotUserOff = false;
                SaveSettings();
            }
            if (!_hotspotDirty && !_hotspotApplyBusy)
            {
                _hotspotBand = _hotspotWifiBand;
                _hotspotFilling = true;
                try { _hotspotSsidInput.Value = _hotspotWifiSsid; _hotspotPassInput.Value = _hotspotWifiPass; }
                finally { _hotspotFilling = false; }
                UpdateHotspotBandTabs();
            }
            UpdateHotspotWifiUi();
            UpdateHotspotStatus();
        }

        private void RefreshHotspotPage()
        {
            if (_hotspotSsidInput == null) return;
            if (!_hotspotDirty)
            {
                _hotspotBand = _hotspotWifiBand;
                _hotspotFilling = true;
                try { _hotspotSsidInput.Value = _hotspotWifiSsid; _hotspotPassInput.Value = _hotspotWifiPass; }
                finally { _hotspotFilling = false; }
            }
            UpdateHotspotBandTabs();
            _suppress = true;
            try
            {
                if (_tgHotspot != null) _tgHotspot.On = _hotspotForward;
                if (_tgHotspotCutQuic != null) _tgHotspotCutQuic.On = _hotspotCutQuic;
            }
            finally { _suppress = false; }
            UpdateHotspotWifiUi();
            UpdateHotspotStatus();
        }

        private void UpdateHotspotWifiUi()
        {
            if (_lblHotspotState == null) return;
            string stateText; Color stateColor;
            if (_hotspotWifiError != null && _hotspotWifiState == 0)
            {
                stateText = "Точка доступа: " + _hotspotWifiError;
                stateColor = Theme.Muted;
            }
            else if (_hotspotWifiState == 1)
            {
                stateText = "Точка доступа включена" + (_hotspotWifiClients > 0 ? " · клиентов: " + _hotspotWifiClients : " · клиентов нет");
                stateColor = Theme.Ok;
            }
            else if (_hotspotWifiState == 2) { stateText = "Точка доступа выключена"; stateColor = Theme.Muted; }
            else if (_hotspotWifiState == 3) { stateText = "Точка доступа переключается…"; stateColor = Theme.Warn; }
            else { stateText = "Точка доступа: нет данных"; stateColor = Theme.Muted; }
            _lblHotspotState.Text = stateText;
            _lblHotspotState.ForeColor = stateColor;
            if (_lblHotspotLink != null)
            {
                long link = _hotspotWifiLink;
                string linkText = "";
                Color linkColor = Theme.Dim;
                if (_hotspotWifiState == 1)
                {
                    if (_hotspotWifiClients > 0) linkText = link > 0 ? "Связь с телефоном: " + link + " Мбит/с" : "Связь с телефоном: есть";
                    else linkText = "Телефон не подключён";
                    if (link > 0 && link < 150) linkColor = Theme.Warn;
                }
                if (_lblHotspotLink.Text != linkText) _lblHotspotLink.Text = linkText;
                _lblHotspotLink.ForeColor = linkColor;
            }
			if (_tgHotspotPower != null)
			{
				// пока идёт переключение, тумблер остаётся в положении, которое выбрал пользователь
				if (!_hotspotPowerBusy)
				{
					bool prev = _suppress;
					_suppress = true;
					try { _tgHotspotPower.On = _hotspotWifiState == 1; }
					finally { _suppress = prev; }
				}
				_tgHotspotPower.Enabled = !_hotspotPowerBusy && !_hotspotApplyBusy;
			}
        }

        /// <summary>Общая блокировка кнопок и полей, пока идёт обращение к WinRT (применение или питание).</summary>
        private void UpdateHotspotBusyUi()
        {
			bool any = _hotspotApplyBusy || _hotspotPowerBusy;
			if (_btnHotspotApply != null) _btnHotspotApply.Enabled = !any;
			if (_tgHotspotPower != null) _tgHotspotPower.Enabled = !any;
            if (_hotspotSsidInput != null) _hotspotSsidInput.Enabled = !_hotspotApplyBusy;
            if (_hotspotPassInput != null) _hotspotPassInput.Enabled = !_hotspotApplyBusy;
            for (int i = 0; i < _hotspotBandTabs.Length; i++)
            {
                if (_hotspotBandTabs[i] != null) _hotspotBandTabs[i].Enabled = !_hotspotApplyBusy;
            }
        }

        private void UpdateHotspotStatus()
        {
            if (_hotspotUserOff != TricksterEngine.HotspotUserOff)
            {
                // сторож релея снял запрет сам (точку включили в обход тумблера) — подтягиваем поле и сохраняем
                _hotspotUserOff = TricksterEngine.HotspotUserOff;
                SaveSettings();
            }
            if (_lblHotspot != null)
            {
                _lblHotspot.Text = TricksterEngine.HotspotForwardText();
                _lblHotspot.ForeColor = _hotspotForward && TricksterEngine.HotspotForwardError != null ? Theme.Warn : Theme.Muted;
                FitHotspotRelayHeight();
            }
			if (_lblHotspotDetail == null) return;
			UpdateHotspotSpeedSample();
			string detail;
			Color color = Theme.Muted;
			bool engineOn = HotspotEngineOn();
			if (!_hotspotForward) detail = "обработка трафика точки доступа выключена";
			else if (!engineOn) detail = "движок не запущен — обработка включится после запуска";
			else if (!TricksterEngine.HotspotForwardActive) { detail = "обработка применится после перезапуска движка"; color = Theme.Warn; }
			else if (TricksterEngine.HotspotUserOff) detail = "точка доступа выключена тумблером — релей не запускается";
			else if (TricksterEngine.HotspotForwardError != null) { detail = "ошибка: " + TricksterEngine.HotspotForwardError; color = Theme.Warn; }
			else if (TricksterEngine.HotspotRelayActive)
			{
				detail = "релей активен · TCP " + TricksterEngine.HotspotRelayAccepted + " · DNS " + TricksterEngine.HotspotRelayDns;
				string speed = HotspotSpeedText(_hotspotSpeedBps);
				if (speed.Length > 0) detail += " · " + speed;
			}
			else detail = "релей поднимается…";
			if (_lblHotspotDetail.Text != detail) _lblHotspotDetail.Text = detail;
			_lblHotspotDetail.ForeColor = color;
		}

		private void UpdateHotspotSpeedSample()
		{
			long bytes = TricksterEngine.HotspotRelayBytesToClient;
			long ticks = DateTime.UtcNow.Ticks;
			if (_hotspotSpeedTicks == 0 || bytes < _hotspotSpeedBytes)
			{
				_hotspotSpeedBytes = bytes;
				_hotspotSpeedTicks = ticks;
				_hotspotSpeedBps = 0;
				return;
			}
			double sec = (ticks - _hotspotSpeedTicks) / (double)TimeSpan.TicksPerSecond;
			if (sec < 0.5) return;
			_hotspotSpeedBps = (long)((bytes - _hotspotSpeedBytes) / sec);
			_hotspotSpeedBytes = bytes;
			_hotspotSpeedTicks = ticks;
		}

		/// <summary>Скорость для строки состояния: байт/с → «560 КБ/с» или «1,2 МБ/с» (пусто — слишком мало).</summary>
		internal static string HotspotSpeedText(long bps)
		{
			if (bps < 1024) return "";
			long kb = bps / 1024;
			if (kb < 1024) return kb + " КБ/с";
			return (kb / 1024) + "," + ((kb % 1024) * 10 / 1024) + " МБ/с";
		}

        /// <summary>Высота строки состояния обхода по фактическому переносу; карточка растёт на ту же дельту.</summary>
        private void FitHotspotRelayHeight()
        {
            if (_lblHotspot == null || _hotspotRelayCard == null) return;
            int width = _lblHotspot.Width > 0 ? _lblHotspot.Width : 672;
            int need = TextRenderer.MeasureText(_lblHotspot.Text ?? "", Theme.Small, new Size(width, 0), TextFormatFlags.WordBreak).Height + 6;
            if (need < 40) need = 40;
            if (need == _lblHotspot.Height) return;
            int d = need - _lblHotspot.Height;
            _lblHotspot.Height = need;
            _hotspotRelayCard.Height += d;
        }

        private void ApplyHotspotWifi()
        {
            if (_hotspotApplyBusy || _hotspotPowerBusy || _hotspotSsidInput == null) return;
            string ssid = _hotspotSsidInput.Value ?? "";
            string pass = _hotspotPassInput.Value ?? "";
            string err;
            _hotspotSsidInput.Invalid = false; _hotspotPassInput.Invalid = false;
            _hotspotSsidInput.Invalidate(); _hotspotPassInput.Invalidate();
            if (!TricksterEngine.HotspotWifiValid(ssid, pass, out err))
            {
                SetHotspotApplyText(err, Theme.Warn);
                bool nameProblem = err != null && (err.StartsWith("Укажи имя", StringComparison.Ordinal) ||
                    err.StartsWith("Имя точки", StringComparison.Ordinal) || err.StartsWith("В имени", StringComparison.Ordinal));
                DarkInput bad = nameProblem ? _hotspotSsidInput : _hotspotPassInput;
                bad.Invalid = true;
                bad.Invalidate();
                return;
            }
            _hotspotApplyBusy = true;
            _hotspotQueryGen++;
            _btnHotspotApply.Text = "Применяю…";
            UpdateHotspotBusyUi();
            SetHotspotApplyText("Применяю: точка доступа перезапустится…", Theme.Muted);
            int band = _hotspotBand;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                bool ok = false;
                try { ok = TricksterEngine.HotspotWifiApply(ssid, pass, band, out error); }
                catch { error = "не удалось вызвать Windows"; }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke((Action)delegate
                        {
                            _hotspotApplyBusy = false;
                            _btnHotspotApply.Text = "Применить";
                            UpdateHotspotBusyUi();
                            UpdateHotspotWifiUi();
                            if (ok)
                            {
                                _hotspotDirty = false;
                                _hotspotWifiSsid = ssid; _hotspotWifiPass = pass; _hotspotWifiBand = band;
                                _hotspotWifiError = null;
                                _hotspotWifiLink = 0;
                                SetHotspotApplyText("Применено: точка доступа перезапущена — переподключи телефон к сети «" + ssid + "».", Theme.Ok);
                                QueryHotspotWifi();
                            }
                            else
                            {
                                SetHotspotApplyText("Не удалось: " + (error ?? "неизвестная ошибка"), Theme.Warn);
                            }
                        });
                    }
                }
                catch { }
            });
        }

		private void ToggleHotspotPower(bool want)
		{
			if (_hotspotPowerBusy || _hotspotApplyBusy || _tgHotspotPower == null) return;
			_hotspotPowerBusy = true;
			_hotspotQueryGen++;
			UpdateHotspotBusyUi();
			UpdateHotspotWifiUi();
			SetHotspotApplyText(want ? "Включаю точку доступа…" : "Выключаю точку доступа…", Theme.Muted);
			ThreadPool.QueueUserWorkItem(delegate
			{
				string error = null;
				bool ok = false;
				bool offApplied = false;
				try
				{
					// на всё время переключения: сторож релея не должен снять запрет «выключено тумблером»
					// по ещё не пропавшему адресу точки, пока StopHotspotRelay гасит релей
					TricksterEngine.HotspotPowerSwitching = true;
					if (!want)
					{
						// сначала запрещаем сторожу поднимать точку обратно и гасим релей, потом выключаем саму точку
						TricksterEngine.SetHotspotUserOff(true);
						offApplied = true;
					}
					else
					{
						TricksterEngine.SetHotspotUserOff(false);
					}
					ok = TricksterEngine.HotspotWifiPower(want, out error);
				}
				catch { error = "не удалось вызвать Windows"; }
				finally { TricksterEngine.HotspotPowerSwitching = false; }
				try
				{
					if (IsHandleCreated && !IsDisposed)
					{
						BeginInvoke((Action)delegate
						{
							_hotspotPowerBusy = false;
							// не получилось выключить — снимаем запрет, чтобы обход сам поднял точку обратно
							if (!want && (!ok || !offApplied)) TricksterEngine.SetHotspotUserOff(false);
							if (ok)
							{
								// не ждём следующего опроса: тумблер и заголовок сразу показывают новое состояние
								_hotspotWifiState = want ? 1 : 2;
								_hotspotWifiClients = 0;
								_hotspotWifiLink = 0;
								_hotspotWifiError = null;
							}
							_hotspotUserOff = TricksterEngine.HotspotUserOff;
							UpdateHotspotBusyUi();
							if (!ok) SetHotspotApplyText("Не удалось: " + (error ?? "неизвестная ошибка"), Theme.Warn);
							else SetHotspotApplyText(want ? "Точка доступа включена." : "Точка доступа выключена.", Theme.Ok);
							SaveSettings();
							UpdateHotspotWifiUi();
							UpdateHotspotStatus();
							QueryHotspotWifi();
						});
                    }
                }
                catch { }
            });
        }
    }
}

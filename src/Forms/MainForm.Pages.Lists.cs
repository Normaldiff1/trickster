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
        // ---------------------------------------------------- страница «Списки»

        private void BuildListsPage()
        {
            Panel p = NewPage("lists");
            Ui.Header(p,"Списки","Домены для обработки: по одному в строке, # — комментарий.");
            int tabW = 170, gap = 8;
            for (int i=0;i<ListFiles.Length;i++)
            {
                string name = ListFiles[i];
                TabButton tb = new TabButton(name) { Location = new Point(Pad+i*(tabW+gap),88), Size = new Size(tabW,32) };
                tb.Click += delegate { _listFile = name; LoadListIntoEditor(); };
                _listTabs.Add(tb); p.Controls.Add(tb);
            }

            Panel editorCard = Ui.Card(p,Pad,136,750-Pad*2,392);
            Ui.Label(editorCard,"РЕДАКТОР СПИСКА",Theme.Micro,Theme.Dim,16,10,300,20);
            _editor = new RichTextBox();
            _editor.AccessibleName = "Текст списка";
            _editor.Location = new Point(16,40);
            _editor.Size = new Size(656,332);
            _editor.BorderStyle = BorderStyle.None;
            _editor.BackColor = Theme.Field; _editor.ForeColor = Theme.Text; _editor.Font = Theme.Mono;
            _editor.WordWrap = true; _editor.ScrollBars = RichTextBoxScrollBars.None;
            _editor.TextChanged += delegate { UpdateListInfo(); };
            editorCard.Controls.Add(_editor);
            _editorScroll = new SlimScroll(_editor) { Location = new Point(680,40), Size = new Size(6,332) };
            editorCard.Controls.Add(_editorScroll);
            editorCard.Layout += delegate
            {
                int width = Math.Max(180,editorCard.ClientSize.Width-48);
                _editor.Width = width; _editorScroll.Left = width+24;
                _editor.Height = Math.Max(120,editorCard.ClientSize.Height-60); _editorScroll.Height = _editor.Height;
            };

            _lblListInfo = Ui.Label(p,"",Theme.Small,Theme.Muted,Pad,536,380,20);
            _lblListInfo.AutoEllipsis = true;
            _lblListWarn = Ui.Label(p,"",Theme.Micro,Theme.Dim,Pad+396,536,308,20);
            _lblListWarn.TextAlign = ContentAlignment.MiddleRight;
            _lblListWarn.AutoEllipsis = true;
            AccentButton save = new AccentButton("Сохранить и применить") { Primary = true, Location = new Point(Pad,568), Size = new Size(200,34) };
            save.Click += delegate { SaveCurrentList(); }; p.Controls.Add(save);
            AccentButton reset = new AccentButton("Сбросить к исходному") { Location = new Point(Pad+208,568), Size = new Size(180,34) };
            reset.Click += delegate { ResetCurrentList(); }; p.Controls.Add(reset);
            AccentButton open = new AccentButton("Открыть папку") { Location = new Point(Pad+396,568), Size = new Size(140,34) };
            open.Click += delegate { OpenFolder(ListsDir); }; p.Controls.Add(open);
            AccentButton listsUpd = new AccentButton("Обновить списки") { Location = new Point(Pad+544,568), Size = new Size(160,34) };
            listsUpd.Click += delegate { UpdateListsFromFlowseal(true); }; p.Controls.Add(listsUpd);
            _lblListsAuto = Ui.Label(p,"",Theme.Small,Theme.Dim,Pad,614,704,20);
            _lblListsAuto.AutoEllipsis = true;
            p.Layout += delegate
            {
                int pageW = p.ClientSize.Width, pageH = p.ClientSize.Height;
                editorCard.Width = Math.Max(320,pageW-Pad*2);
                // нижний ряд закреплён за нижним краем страницы: редактор растёт до него и не перекрывает кнопки
                int infoTop = pageH-112;
                int buttonsTop = pageH-80;
                int autoTop = pageH-34;
                _lblListInfo.Top = infoTop; _lblListWarn.Top = infoTop;
                save.Top = buttonsTop; reset.Top = buttonsTop; open.Top = buttonsTop; listsUpd.Top = buttonsTop;
                _lblListsAuto.Top = autoTop;
                editorCard.Height = Math.Max(240,infoTop-8-editorCard.Top);
                _lblListWarn.Left = Math.Max(Pad+220,pageW-Pad-308);
            };
        }
        private static readonly string[] ListFiles = new string[]
        {
            "list-general.txt", "list-general-user.txt", "list-exclude.txt", "list-exclude-user.txt"
        };

        private void LoadListIntoEditor()
        {
            foreach (TabButton tb in _listTabs) { tb.Selected = (tb.Text == _listFile); tb.Invalidate(); }
            string path = Path.Combine(ListsDir, _listFile);
            try
            {
                _editor.Text = File.Exists(path) ? File.ReadAllText(path) : "";
            }
            catch (Exception ex)
            {
                _editor.Text = "";
                Append("Не удалось прочитать " + _listFile + ": " + ex.Message, Theme.Err);
            }
            _editor.SelectionStart = 0;
            _editor.Modified = false;
            _editorScroll.Invalidate();
            UpdateListInfo();
        }

        private int CountEntries()
        {
            int n = 0;
            foreach (string line in _editor.Lines)
            {
                string t = line.Trim();
                if (t.Length == 0 || t.StartsWith("#")) continue;
                n++;
            }
            return n;
        }

        private void UpdateListInfo()
        {
            string path = Path.Combine(ListsDir, _listFile);
            bool hasOverride = File.Exists(Path.Combine(UserDir, _listFile));
            _lblListInfo.Text = _listFile + "  ·  записей: " + CountEntries() +
                                (hasOverride ? "  ·  есть твои правки" : "");
            _lblListWarn.Text = _wantRunning ? "после сохранения движок перезапустится" : "";
        }

        private void SaveCurrentList()
        {
            try
            {
                string text = _editor.Text.Replace("\r\n", "\n");
                lock (ListWriteGate)   // фоновая закачка списков не должна записать upstream поверх этой правки
                {
                    Directory.CreateDirectory(UserDir);
                    string userPath = Path.Combine(UserDir, _listFile);
                    AtomicWrite(userPath, text, new UTF8Encoding(false));
                    string live = Path.Combine(ListsDir, _listFile);
                    if (Directory.Exists(ListsDir)) AtomicWrite(live, text, new UTF8Encoding(false));
                }

                Append("Список " + _listFile + " сохранён: " + CountEntries() + " записей.", Theme.Ok);
                UpdateListInfo();

                if (_wantRunning || TricksterEngine.Running)
                {
                    Append("Перезапуск движка, чтобы применить список.", Theme.Warn);
                    RestartForNewTargets();
                }
            }
            catch (Exception ex)
            {
                Append("Не удалось сохранить " + _listFile + ": " + ex.Message, Theme.Err);
            }
        }

        private void ResetCurrentList()
        {
            try
            {
                lock (ListWriteGate)
                {
                    string userPath = Path.Combine(UserDir, _listFile);
                    if (File.Exists(userPath)) File.Delete(userPath);
                    string pristine = Path.Combine(PristineDir, _listFile);
                    string live = Path.Combine(ListsDir, _listFile);
                    if (File.Exists(pristine)) File.Copy(pristine, live, true);
                }

                Append("Список " + _listFile + " сброшен к исходному из пакета.", Theme.Warn);
                LoadListIntoEditor();
                if (_wantRunning || TricksterEngine.Running) RestartForNewTargets();
            }
            catch (Exception ex)
            {
                Append("Не удалось сбросить " + _listFile + ": " + ex.Message, Theme.Err);
            }
        }

        // ---------------------------------------------------------- страница 2

        // ------------------------------------------------ страница «Игровой фильтр»

        private static readonly string[] GameModes = new string[]
        {
            "Выключен", "TCP + UDP", "Только TCP", "Только UDP"
        };

        private Panel _gameScanCard;
        private Label _lblScanHint;

        private void BuildGamePage()
        {
            Panel p = NewPage("game");
            Ui.Header(p,"Игровой фильтр","Найди игру или задай порты вручную — режим применяется к правилам обработки.");
            _gameScanCard = Ui.Card(p,Pad,88,704,136);
            Ui.Label(_gameScanCard,"АВТОПОДБОР ПОД ИГРУ",Theme.Dim,Theme.Micro,new Point(16,8),new Size(320,18));
            _btnScan = new AccentButton("Найти запущенную игру") { Primary = true, Location = new Point(16,32), Size = new Size(230,32) };
            _btnScan.Click += delegate { ScanGames(); }; _gameScanCard.Controls.Add(_btnScan);
            _lblScanState = Ui.Label("нажми, чтобы найти игру и подставить её порты",Theme.Muted,Theme.Small,new Point(260,32),new Size(428,32));
            _gameScanCard.Controls.Add(_lblScanState);
            _lblScanHint = Ui.Label(_gameScanCard,"Сканируются только имена процессов и их порты; список не изменяется до нажатия «Подставить».",Theme.Dim,Theme.Small,new Point(16,70),new Size(672,20));

            Panel modes = Ui.Card(p,Pad,240,W - SidebarW - Pad * 2,216);
            Ui.Label(modes,"РЕЖИМ И ДИАПАЗОНЫ ПОРТОВ",Theme.Dim,Theme.Micro,new Point(16,8),new Size(400,18));
            for (int i = 0; i < GameModes.Length; i++)
            {
                int idx = i;
                TabButton tb = new TabButton(GameModes[i]) { Location = new Point(16+i*(167+8),32), Size = new Size(167,28) };
                tb.Click += delegate { SetGameMode(idx, true); }; _gameTabs.Add(tb); modes.Controls.Add(tb);
            }
            Ui.Label(modes,"TCP",Theme.Muted,Theme.Body,new Point(16,78),new Size(44,34));
            _inTcp = new DarkInput(_gameTcp) { Location = new Point(48,78), Size = new Size(W - SidebarW - Pad * 2 - 48,34), AccessibleName = "TCP-порты" };
            _inTcp.ValueChanged += delegate { _inTcp.Invalid = false; RefreshGameLabels(); }; modes.Controls.Add(_inTcp);
            Ui.Label(modes,"UDP",Theme.Muted,Theme.Body,new Point(16,118),new Size(44,34));
            _inUdp = new DarkInput(_gameUdp) { Location = new Point(48,118), Size = new Size(W - SidebarW - Pad * 2 - 48,34), AccessibleName = "UDP-порты" };
            _inUdp.ValueChanged += delegate { _inUdp.Invalid = false; RefreshGameLabels(); }; modes.Controls.Add(_inUdp);
            _lblGameEffective = Ui.Label("",Theme.Muted,Theme.Small,new Point(16,160),new Size(672,20)); modes.Controls.Add(_lblGameEffective);
            _lblGameWarn = Ui.Label("",Theme.Dim,Theme.Small,new Point(16,184),new Size(672,24)); modes.Controls.Add(_lblGameWarn);

            AccentButton apply = new AccentButton("Применить и перезапустить") { Primary = true, Location = new Point(Pad,464), Size = new Size(245,34) };
            apply.Click += delegate { ApplyGameSettings(); }; p.Controls.Add(apply);
            AccentButton defaults = new AccentButton("Сбросить 1024-65535") { Location = new Point(Pad+257,464), Size = new Size(215,34) };
            defaults.Click += delegate { _inTcp.Value = "1024-65535"; _inUdp.Value = "1024-65535"; ApplyGameSettings(); }; p.Controls.Add(defaults);
            Panel info = Ui.Card(p,Pad,512,W - SidebarW - Pad * 2,116);
            Ui.Label(info,"КАК ЭТО РАБОТАЕТ",Theme.Dim,Theme.Micro,new Point(16,8),new Size(250,18));
            Ui.Label(info,"Порты из диапазонов попадают в правила движка (любой протокол).",Theme.Muted,Theme.Small,new Point(16,30),new Size(672,18));
            Ui.Label(info,"«Выключен» — вместо диапазона подставляется порт-заглушка 12, игровые правила не активны.",Theme.Muted,Theme.Small,new Point(16,52),new Size(672,18));
            Ui.Label(info,"Широкий диапазон = больше нагрузки. Под конкретную игру лучше узкий набор портов.",Theme.Dim,Theme.Small,new Point(16,74),new Size(672,18));

            modes.Layout += delegate
            {
                int iw = modes.ClientSize.Width-32;
                _inTcp.SetBounds(48,78,Math.Max(120,iw-32),34); _inUdp.SetBounds(48,118,Math.Max(120,iw-32),34);
                _lblGameEffective.Width = iw; _lblGameWarn.Width = iw;
            };
            _gameScanCard.Layout += delegate { _lblScanState.SetBounds(260,32,Math.Max(120,_gameScanCard.ClientSize.Width-276),32); };
            p.Layout += delegate { int cw = p.ClientSize.Width-Pad*2; _gameScanCard.Width = cw; modes.Width = cw; info.Width = cw; };
        }
        // ------------------------------------------------------- детект игры

        private void ClearGameRows()
        {
            Panel page;
            if (!_pages.TryGetValue("game", out page)) return;
            Control host = _gameScanCard != null ? (Control)_gameScanCard : (Control)page;
            foreach (Control c in _gameRows) { host.Controls.Remove(c); c.Dispose(); }
            _gameRows.Clear();
            if (_lblScanHint != null) _lblScanHint.Visible = true;
        }
        private void ScanGames()
        {
            ClearGameRows();
            _lblScanState.Text = "ищу запущенные игры...";
            _lblScanState.ForeColor = Theme.Warn;

            List<GameDef> defs = new List<GameDef>();
            List<Process> procs = new List<Process>();
            try
            {
                int selfId = Process.GetCurrentProcess().Id;
                foreach (Process pr in Process.GetProcesses())
                {
                    try
                    {
                        if (pr.Id == selfId) continue;
                        GameDef d = GameDb.Match(pr.ProcessName);
                        if (d == null) continue;
                        if (defs.Contains(d)) continue;
                        defs.Add(d);
                        procs.Add(pr);
                    }
                    catch { }
                }
            }
            catch { }

            if (defs.Count == 0)
            {
                _lblScanState.Text = "игр не найдено — запусти игру и нажми снова";
                _lblScanState.ForeColor = Theme.Muted;
                Append("Детект игр: ничего не найдено.", Theme.Dim);
                return;
            }

            List<int> pids = new List<int>();
            foreach (Process pr in procs) pids.Add(pr.Id);
            SortedSet<int> observed = NetPorts.ForPids(pids);
            bool wide0;
            string observedAll = NetPorts.ToRangeText(observed, out wide0);

            Panel page = _gameScanCard != null ? _gameScanCard : _pages["game"];
            if (_lblScanHint != null) _lblScanHint.Visible = false;
            int row = 0;
            for (int i = 0; i < defs.Count && row < 3; i++)
            {
                GameDef d = defs[i];
                int y = 64 + row * 22;

                Label lbl = new Label();
                lbl.AutoSize = false;
                lbl.Location = new Point(16, y);
                lbl.Size = new Size(420, 20);
                lbl.ForeColor = Theme.Text;
                lbl.Font = Theme.Small;
                lbl.BackColor = Color.Transparent;
                lbl.Text = d.Title + "  ·  " + procs[i].ProcessName + ".exe  ·  " + d.ProtoText + " " + d.Ports;
                page.Controls.Add(lbl);
                _gameRows.Add(lbl);

                GameDef captured = d;
                string observedText = observedAll;

                AccentButton use = new AccentButton(string.IsNullOrEmpty(observedText) ? "Подставить" : "Подставить " + observedText);
                // ширина по тексту (например «Подставить 1024-65535, 27015»), иначе подпись обрезается многоточием
                int bw = Math.Min(260, Math.Max(150, TextRenderer.MeasureText(use.Text, use.Font).Width + 24));
                use.Size = new Size(bw, 22);
                use.Location = new Point(page.ClientSize.Width - bw - 16, y - 2);
                use.Click += delegate { ApplyDetected(captured, observedText); };
                page.Controls.Add(use);
                _gameRows.Add(use);

                row++;
            }


            _lblScanState.Text = defs.Count > 3
                ? ("найдено: " + defs.Count + " — показаны первые 3, жми «Подставить»")
                : ("найдено: " + defs.Count + " — жми «Подставить»");
            _lblScanState.ForeColor = Theme.Ok;

            List<string> titles = new List<string>();
            foreach (GameDef d in defs) titles.Add(d.Title);
            Append("Детект игр: " + string.Join(", ", titles.ToArray()), Theme.Ok);
            if (observedAll.Length > 0) Append("Замеченные порты этих процессов: " + observedAll, Theme.Dim);
        }

        private void ApplyDetected(GameDef d, string observedPorts)
        {
            string ports = string.IsNullOrEmpty(observedPorts) ? d.Ports : observedPorts;

            if (d.Mode == 1) { _inTcp.Value = ports; _inUdp.Value = ports; }
            else if (d.Mode == 2) { _inTcp.Value = ports; }
            else { _inUdp.Value = ports; }

            SetGameMode(d.Mode, false);
            _lblGameWarn.Text = d.Tip;
            _lblGameWarn.ForeColor = Theme.Dim;
            Append(d.Title + ": " + d.Tip, Theme.Dim);
            Append("Подставлены порты " + ports + ", режим «" + GameModes[d.Mode] + "».", Theme.Ok);
            ApplyGameSettings();
        }

        private bool UsesTcpPorts { get { return _gameMode == 1 || _gameMode == 2; } }
        private bool UsesUdpPorts { get { return _gameMode == 1 || _gameMode == 3; } }
        private string GameTcpValue { get { return UsesTcpPorts ? _gameTcp : "12"; } }
        private string GameUdpValue { get { return UsesUdpPorts ? _gameUdp : "12"; } }

        private string GameStatusText()
        {
            if (_gameMode == 0) return "выключен";
            string parts = "";
            if (UsesTcpPorts) parts += "TCP " + _gameTcp;
            if (UsesUdpPorts) parts += (parts.Length > 0 ? " + " : "") + "UDP " + _gameUdp;
            return "включён: " + parts;
        }

        private void SetGameMode(int mode, bool restart)
        {
            _gameMode = mode;
            for (int i = 0; i < _gameTabs.Count; i++)
            {
                _gameTabs[i].Selected = (i == mode);
                _gameTabs[i].Invalidate();
            }
            RefreshGameLabels();
            if (_ready) SaveSettings();
            if (restart && _wantRunning)
            {
                Append("Игровой фильтр: " + GameModes[mode] + " — перезапуск движка.", Theme.Warn);
                RestartForNewTargets();
            }
        }

        private void RefreshGameLabels()
        {
            if (_lblGameEffective == null) return;
            _lblGameEffective.Text = "В правила движка подставляется:  TCP " + GameTcpValue + "   ·   UDP " + GameUdpValue;
            Panel strat;
            if (_pages.TryGetValue("strategies", out strat)) strat.Invalidate();
            Panel game;
            if (_pages.TryGetValue("game", out game)) game.Invalidate();
        }

        private void ApplyGameSettings()
        {
            List<string> errors = new List<string>();
            string tcp = _inTcp.Value;
            string udp = _inUdp.Value;
            _inTcp.Invalid = false;
            _inUdp.Invalid = false;

            if (UsesTcpPorts)
            {
                string err;
                if (!ValidatePorts(tcp, out err)) { _inTcp.Invalid = true; errors.Add("TCP: " + err); }
            }
            if (UsesUdpPorts)
            {
                string err;
                if (!ValidatePorts(udp, out err)) { _inUdp.Invalid = true; errors.Add("UDP: " + err); }
            }

            if (errors.Count > 0)
            {
                _lblGameWarn.Text = string.Join("  ·  ", errors.ToArray());
                _lblGameWarn.ForeColor = Theme.Err;
                _inTcp.Invalidate();
                _inUdp.Invalidate();
                Append("Игровой фильтр не применён: " + _lblGameWarn.Text, Theme.Err);
                return;
            }

            _gameTcp = tcp;
            _gameUdp = udp;
            _lblGameWarn.Text = "Применено: " + GameStatusText();
            _lblGameWarn.ForeColor = Theme.Ok;
            RefreshGameLabels();
            SaveSettings();
            Append("Игровой фильтр: " + GameStatusText(), Theme.Ok);
            if (_wantRunning)
            {
                Append("Перезапуск движка с новым игровым фильтром.", Theme.Warn);
                RestartForNewTargets();
            }
        }

        private static bool ValidatePorts(string text, out string error)
        {
            error = null;
            string v = (text ?? "").Replace(" ", "");
            if (v.Length == 0) { error = "пустое значение"; return false; }
            foreach (string item in v.Split(','))
            {
                if (item.Length == 0) { error = "пустой элемент списка"; return false; }
                if (!Regex.IsMatch(item, @"^[1-9][0-9]*(-[1-9][0-9]*)?$"))
                {
                    error = "неверный формат «" + item + "»";
                    return false;
                }
                string[] parts = item.Split('-');
                int a = int.Parse(parts[0]);
                int b = parts.Length > 1 ? int.Parse(parts[1]) : a;
                if (a > 65535 || b > 65535) { error = "порт больше 65535"; return false; }
                if (a > b) { error = "начало больше конца: " + item; return false; }
            }
            return true;
        }

        private void BuildCheckPage()
        {
            Panel p = NewPage("check");
            Ui.Header(p,"Проверка","TLS-проверки до реальных целей и фоновый контроль доступа.");

            _btnTest = new AccentButton("Проверить сейчас") { Primary = true, Location = new Point(Pad,88), Size = new Size(168,34) };
            _btnTest.Click += delegate { RunDpiTest(); };
            p.Controls.Add(_btnTest);
            _btnAB = new AccentButton("Сравнить с движком и без") { Location = new Point(Pad+176,88), Size = new Size(240,34) };
            _btnAB.Click += delegate { RunABTest(); };
            p.Controls.Add(_btnAB);
            Hints.Attach(_btnAB, "A/B-тест временно выключит движок на несколько секунд и вернёт как было.");
            Ui.Label(p,"Проверить сейчас не меняет движок",Theme.Small,Theme.Dim,Pad+432,94,272,22).TextAlign = ContentAlignment.MiddleRight;

            Panel targets = Ui.Card(p,Pad,136,704,232);
            Ui.Label(targets,"ЦЕЛИ ПРОВЕРКИ",Theme.Micro,Theme.Dim,14,10,260,20);
            string[] names = new string[] { "discord.com/api/v10/gateway", "gateway.discord.gg", "www.youtube.com", "youtu.be", "www.google.com" };
            for (int i=0;i<_rows.Length;i++)
            {
                _rows[i] = new InfoRow(names[i]) { Location = new Point(14,42+i*30), Size = new Size(676,28), Pill = true };
                _rows[i].Set("не проверялось",Theme.Dim);
                targets.Controls.Add(_rows[i]);
            }
            _lblSummary = Ui.Label(targets,"Результаты появятся после проверки",Theme.Small,Theme.Muted,14,198,676,24);
            targets.Layout += delegate
            {
                foreach (InfoRow row in _rows) if (row != null) row.Width = Math.Max(180,targets.ClientSize.Width-28);
                _lblSummary.Width = Math.Max(180,targets.ClientSize.Width-28);
            };
            p.Layout += delegate { targets.Width = Math.Max(320,p.ClientSize.Width-Pad*2); };
            BuildHealthSection(p);
        }

    }
}

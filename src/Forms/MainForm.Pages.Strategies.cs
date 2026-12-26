using System;
using System.Drawing;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private void BuildStrategiesPage()
        {
            Panel p = NewPage("strategies");
            Ui.Header(p,"Стратегии","Выбери готовый вариант — изменение применяется сразу.");

            Panel statusCard = Ui.Card(p,Pad,88,704,64);
            Label title = Ui.Label(statusCard,"Быстрый запуск",Theme.Head,Theme.Text,16,8,250,24);
            title.AccessibleName = "Быстрый запуск движка";
            _lblStatus = Ui.Label(statusCard,"Состояние проверяется…",Theme.Small,Theme.Muted,16,32,510,20);
            _tgBypass = new ToggleSwitch { Location = new Point(statusCard.Width-62,16), BackColor = Color.Transparent };
            _tgBypass.ValueChanged += delegate { if (_suppress) return; ToggleByUser(); };
            statusCard.Controls.Add(_tgBypass);
            statusCard.Layout += delegate
            {
                _tgBypass.Location = new Point(statusCard.ClientSize.Width-_tgBypass.Width-16,16);
                _lblStatus.Width = Math.Max(120,_tgBypass.Left-_lblStatus.Left-12);
            };

            Ui.Label(p,"ГОТОВЫЕ СТРАТЕГИИ",Theme.Micro,Theme.Dim,Pad,164,260,18);
            Label live = Ui.Label(p,"один клик · перезапуск без лишних шагов",Theme.Micro,Theme.Dim,Pad+280,164,424,18);
            live.TextAlign = ContentAlignment.MiddleRight;

            _chipsPanel = new Panel
            {
                Location = new Point(Pad,188), Size = new Size(704,336),
                BackColor = Color.Transparent, AutoScroll = false, TabStop = false
            };
            p.Controls.Add(_chipsPanel);

            for (int i=0;i<_strategies.Count;i++)
            {
                StrategyChip chip = new StrategyChip(_strategies[i]);
                chip.Click += OnChipClick;
                chip.MouseUp += delegate(object sender,MouseEventArgs e)
                {
                    if (e.Button != MouseButtons.Right) return;
                    StrategyChip item = sender as StrategyChip;
                    if (item == null || item.Data == null) return;
                    if (item.Data.Note != "своя") { SetCustomState("встроенную стратегию удалить нельзя",Theme.Warn); return; }
                    DeleteCustomByName(item.Data.Name);
                };
                _chips.Add(chip); _chipsPanel.Controls.Add(chip);
            }

            Panel engineCard = Ui.Card(p,Pad,532,704,56);
            Ui.Label(engineCard,"Движок",Theme.Small,Theme.Muted,14,8,100,18);
            Ui.Label(engineCard,"zapret — проверенные .bat · Трикстер — гибкие приёмы",Theme.Micro,Theme.Dim,14,29,390,17);
            _segZapret = new TabButton("zapret") { Size = new Size(104,32), Selected = !_engineOwn, Accent = !_engineOwn };
            _segZapret.Click += delegate { SetEngineMode(false); };
            _segEngine = new TabButton("Трикстер") { Size = new Size(112,32), Selected = _engineOwn, Accent = _engineOwn };
            _segEngine.Click += delegate { SetEngineMode(true); };
            engineCard.Controls.Add(_segZapret); engineCard.Controls.Add(_segEngine);
            engineCard.Layout += delegate
            {
                _segEngine.Location = new Point(engineCard.ClientSize.Width-_segEngine.Width-12,12);
                _segZapret.Location = new Point(_segEngine.Left-_segZapret.Width-4,12);
            };

            p.Paint += delegate(object sender,PaintEventArgs e)
            {
                int width = p.ClientSize.Width-Pad*2;
                Theme.Fill(e.Graphics,new Rectangle(Pad,604,width,1),0,Theme.BorderSoft);
                Theme.DrawText(e.Graphics,"Игровой фильтр: "+GameStatusText(),Theme.Small,Theme.Dim,
                    new Rectangle(Pad,612,width,20),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            };
            p.Layout += delegate
            {
                int width = Math.Max(320,p.ClientSize.Width-Pad*2);
                statusCard.Width = width; engineCard.Width = width; _chipsPanel.Width = width;
                live.Left = Math.Max(Pad+260,p.ClientSize.Width-Pad-live.Width);
                LayoutChips();
            };
            LayoutChips();
        }

        private void LayoutChips()
        {
            if (_chipsPanel == null) return;
            int cols = 3, gap = 8, chipH = 48, step = chipH+gap;
            int rows = Math.Max(1,(_chips.Count+cols-1)/cols);
            int innerH = Math.Max(0,_chipsPanel.ClientSize.Height-16);
            bool scroll = rows*step-gap > innerH;
            int avail = _chipsPanel.ClientSize.Width-(scroll ? 18 : 0);
            if (avail < 240) avail = 240;
            int cw = Math.Max(120,(avail-16-gap*(cols-1))/cols);
            _chipsPanel.AutoScroll = scroll;
            _chipsPanel.AutoScrollMinSize = scroll ? new Size(0,rows*step+16) : Size.Empty;
            for (int i=0;i<_chips.Count;i++)
            {
                int row = i/cols, col = i%cols;
                _chips[i].SetBounds(8+col*(cw+gap),8+row*step,cw,chipH);
            }
        }

        private void OnChipClick(object sender, EventArgs e)
        {
            StrategyChip chip = sender as StrategyChip;
            if (chip == null) return;
            SelectStrategy(chip.Data.Name,true);
        }

        private void SelectStrategy(string name, bool restartIfRunning)
        {
            Strategy target = null;
            foreach (Strategy s in _strategies) if (s.Name == name) { target = s; break; }
            if (target == null) return;
            _selectedName = name;
            if (_customArgs != null && _customArgs.Text.Trim().Length == 0) PrefillCustomFromSelected();
            foreach (StrategyChip c in _chips) { c.Selected = c.Data.Name == name; c.Invalidate(); }
            RefreshCustomList();
            if (_ready) SaveSettings();
            Append("Выбрана стратегия: "+name,Theme.Warn);
            if (restartIfRunning && (_wantRunning || (_winws != null && !_winws.HasExited)))
            {
                Append("Перезапуск на "+name+" ...",Theme.Warn);
                StartStrategy(false);
            }
        }

        private Strategy Selected
        {
            get
            {
                foreach (Strategy s in _strategies) if (s.Name == _selectedName) return s;
                foreach (StrategyChip c in _chips) if (c.Selected) return c.Data;
                return _strategies.Count > 0 ? _strategies[0] : null;
            }
        }
    }
}

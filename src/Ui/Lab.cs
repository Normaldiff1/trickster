// ── «Приёмы»: наглядная лаборатория приёмов движка ───────────────────────────
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Trickster
{
    // Один сегмент ClientHello на «проводе»: настоящий кусок или подделка с подменённой опцией TCP Timestamp.
    internal sealed class TrickStep
    {
        internal bool Fake;
        internal string Text = "";
        internal int Bytes = 100;
        internal float SegStart = -1f;
        internal float SegEnd = -1f;

        internal TrickStep(bool fake, string text, int bytes, float segStart, float segEnd)
        {
            Fake = fake;
            Text = text;
            Bytes = bytes;
            SegStart = segStart;
            SegEnd = segEnd;
        }
    }

    // Описание семейства приёмов: что уходит в сеть, как это выглядит, какие имена у приёмов движка.
    internal sealed class TrickShow
    {
        internal string Key = "";
        internal string Title = "";
        internal string Chip = "";
        internal string Summary = "";
        internal string[] Bullets = new string[0];
        internal TrickStep[] Steps = new TrickStep[0];

        internal static readonly TrickShow[] All = BuildAll();

        private static TrickStep Real(string text, int bytes, float a, float b)
        {
            return new TrickStep(false, text, bytes, a, b);
        }

        private static TrickStep Fake(string text, int bytes)
        {
            return new TrickStep(true, text, bytes, -1f, -1f);
        }

        private static TrickShow[] BuildAll()
        {
            List<TrickShow> list = new List<TrickShow>();

            TrickShow hfs = new TrickShow();
            hfs.Key = "hfs";
            hfs.Title = "Подмена имени";
            hfs.Chip = "hostfakesplit";
            hfs.Summary = "ClientHello режется по границе имени хоста. Между настоящими кусками дважды уходит подделка с чужим именем www.google.com и подменённой опцией TCP Timestamp.";
            hfs.Bullets = new string[] {
                "Первый кусок — начало ClientHello до имени хоста.",
                "Подделка несёт имя www.google.com, тот же seq, что у настоящего куска с именем хоста, и тот же TTL, что у пакета; опция TCP Timestamp испорчена (TSval −600 000).",
                "Настоящее имя хоста и остаток идут следом; подделка повторяется дважды."
            };
            hfs.Steps = new TrickStep[] {
                Real("до хоста", 190, 0f, 0.33f),
                Fake("подделка", 110),
                Real("имя хоста", 110, 0.33f, 0.55f),
                Fake("подделка", 110),
                Real("остаток", 280, 0.55f, 1f)
            };
            list.Add(hfs);

            TrickShow fake = new TrickShow();
            fake.Key = "fake";
            fake.Title = "Подделка";
            fake.Chip = "fake";
            fake.Summary = "Первым уходит поддельный ClientHello из шаблона движка: тот же seq, но с испорченной опцией TCP Timestamp. Следом отправляется настоящий ClientHello.";
            fake.Bullets = new string[] {
                "TTL подделки берётся из настроек движка (по умолчанию 15; 0 — не менять TTL), а не задан жёстко.",
                "Опция TCP Timestamp испорчена: TSval уменьшается на 600 000 (в настройках движка её можно заменить на «TSval = максимум»).",
                "Если включены «Портить TCP-сумму» или MD5-подпись, подделка получает их. Настоящий ClientHello уходит следом без изменений."
            };
            fake.Steps = new TrickStep[] {
                Fake("подделка", 517),
                Real("ClientHello", 517, 0f, 1f)
            };
            list.Add(fake);

            TrickShow split = new TrickShow();
            split.Key = "split";
            split.Title = "Разрез с перекрытием";
            split.Chip = "multisplit+seqovl";
            split.Summary = "ClientHello делится на две части: первая — шаблон и первый байт ClientHello с seq, сдвинутым на длину шаблона назад, вторая — остаток ClientHello со второго байта.";
            split.Bullets = new string[] {
                "Первый сегмент: шаблон ClientHello целиком и 1-й байт настоящего пакета; seq сдвинут назад на длину шаблона.",
                "Второй сегмент: ClientHello со второго байта — настоящие байты идут подряд, без повторов и разрывов.",
                "У варианта fake+multisplit+seqovl перед ними уходит 8 подделок: тот же TTL, испорченная опция TCP Timestamp."
            };
            split.Steps = new TrickStep[] {
                Real("шаблон + 1 Б", 682, 0f, 0.02f),
                Real("остаток", 516, 0.02f, 1f)
            };
            list.Add(split);

            TrickShow disorder = new TrickShow();
            disorder.Key = "disorder";
            disorder.Title = "Обратный порядок";
            disorder.Chip = "multidisorder";
            disorder.Summary = "Части ClientHello уходят в обратном порядке: сначала хвост с середины имени хоста, затем середина, и в конце — первый байт.";
            disorder.Bullets = new string[] {
                "multidisorder отправляет три настоящих куска и не шлёт подделок.",
                "У вариантов с подделками (fake+multidisorder, длинный сплит, fake (www.google.com) + multidisorder) перед ними уходит 2 подделки: тот же TTL, испорченная опция TCP Timestamp, seq сдвинут на −10 000 и −20 000.",
                "У длинного сплита граница сдвинута дальше имени хоста."
            };
            disorder.Steps = new TrickStep[] {
                Real("хвост", 280, 0.44f, 1f),
                Real("середина", 270, 0.02f, 0.44f),
                Real("1 Б", 1, 0f, 0.02f)
            };
            list.Add(disorder);

            TrickShow fakedsplit = new TrickShow();
            fakedsplit.Key = "fakedsplit";
            fakedsplit.Title = "Фейк-разрез";
            fakedsplit.Chip = "fake+fakedsplit";
            fakedsplit.Summary = "Первый байт ClientHello отделяется от остатка. Между настоящими кусками и после них уходят подделки из шаблона ClientHello с испорченной опцией TCP Timestamp.";
            fakedsplit.Bullets = new string[] {
                "Настоящие куски: 1-й байт, затем остаток ClientHello (516 Б).",
                "Подделки — срезы шаблона: 1-й байт и 516 Б; тот же TTL, что у пакета, испорченная опция TCP Timestamp.",
                "Всего четыре подделки: 1 Б, 1 Б, 516 Б и 516 Б."
            };
            fakedsplit.Steps = new TrickStep[] {
                Fake("подделка", 1),
                Real("1 Б", 1, 0f, 0.02f),
                Fake("подделка", 1),
                Fake("подделка", 516),
                Real("остаток", 516, 0.02f, 1f),
                Fake("подделка", 516)
            };
            list.Add(fakedsplit);

            TrickShow direct = new TrickShow();
            direct.Key = "direct";
            direct.Title = "Без приёма";
            direct.Chip = "без приёма";
            direct.Summary = "ClientHello уходит одним сегментом, как есть: движок не меняет пакет.";
            direct.Bullets = new string[] {
                "Так хост работает, если ни один приём не помог."
            };
            direct.Steps = new TrickStep[] {
                Real("ClientHello", 517, 0f, 1f)
            };
            list.Add(direct);

            TrickShow custom = new TrickShow();
            custom.Key = "custom";
            custom.Title = "Своя стратегия";
            custom.Chip = "своя #N";
            custom.Summary = "Своя стратегия режет ClientHello в заданных местах — с перекрытием, обратным порядком и подделками, если они заданы.";
            custom.Bullets = new string[] {
                "Места разрезов, перекрытие (ovl), порядок и подделки берутся из описания стратегии."
            };
            custom.Steps = new TrickStep[] {
                Real("часть 1", 180, 0f, 0.3f),
                Real("часть 2", 180, 0.3f, 0.6f),
                Real("часть 3", 160, 0.6f, 1f)
            };
            list.Add(custom);

            return list.ToArray();
        }

        internal static TrickShow Find(string key)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
            return All[0];
        }

        // Имя приёма движка (TrickName) → семейство карточек лаборатории ("" — не показываем).
        internal static string FamilyForTrick(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string s = name.Trim();
            if (s.StartsWith("hostfakesplit", StringComparison.Ordinal)) return "hfs";
            if (s.StartsWith("fake+fakedsplit", StringComparison.Ordinal)) return "fakedsplit";
            if (s.IndexOf("multidisorder", StringComparison.Ordinal) >= 0) return "disorder";
            if (s.IndexOf("multisplit", StringComparison.Ordinal) >= 0) return "split";
            if (s.StartsWith("fakedsplit", StringComparison.Ordinal)) return "split";
            if (s.StartsWith("split-pos", StringComparison.Ordinal)) return "split";
            if (s == "fake") return "fake";
            if (s == "без приёма") return "direct";
            if (s == "без обхода") return "direct";
            if (s.StartsWith("своя #", StringComparison.Ordinal)) return "custom";
            return "";
        }
    }

    // Разбор снимка выученных приёмов TricksterEngine.TrickSnapshot(): семейство → хосты.
    internal static class LabStats
    {
        internal static void Collect(string[] snapshot, Dictionary<string, List<string>> hosts)
        {
            hosts.Clear();
            if (snapshot == null) return;
            for (int i = 0; i < snapshot.Length; i++)
            {
                string s = snapshot[i];
                if (s == null) continue;
                string host = null;
                string trick = null;
                if (s.StartsWith("приём: ", StringComparison.Ordinal))
                {
                    int arrow = s.IndexOf(" → ", 7, StringComparison.Ordinal);
                    if (arrow <= 7) continue;
                    host = s.Substring(7, arrow - 7).Trim();
                    trick = s.Substring(arrow + 3).Trim();
                }
                else if (s.StartsWith("подсеть: ", StringComparison.Ordinal))
                {
                    int arrow = s.IndexOf(" → ", 9, StringComparison.Ordinal);
                    if (arrow <= 9) continue;
                    host = "подсеть " + s.Substring(9, arrow - 9).Trim();
                    trick = s.Substring(arrow + 3).Trim();
                }
                else if (s.StartsWith("сеть+хост: ", StringComparison.Ordinal))
                {
                    int arrow = s.IndexOf(" → ", 11, StringComparison.Ordinal);
                    int eq = s.LastIndexOf(" = ", StringComparison.Ordinal);
                    if (arrow <= 11 || eq <= arrow + 3) continue;
                    host = s.Substring(arrow + 3, eq - arrow - 3).Trim();
                    trick = s.Substring(eq + 3).Trim();
                }
                else continue;
                if (host.Length == 0 || trick.Length == 0) continue;
                string fam = TrickShow.FamilyForTrick(trick);
                if (fam.Length == 0) continue;
                List<string> list;
                if (!hosts.TryGetValue(fam, out list)) { list = new List<string>(); hosts[fam] = list; }
                if (!list.Contains(host)) list.Add(host);
            }
        }
    }

    // Карточка семейства в левой колонке (дочерний контрол — попадает в обход LayoutAudit).
    internal sealed class LabCard : Control
    {
        internal string Key = "";
        internal string Title = "";
        internal string Sub = "";
        private bool _selected;
        private bool _hover;
        private int _count = -1;

        // Список слева — один Tab-стоп у LabView; выбранный пункт помечается для экранного диктора.
        internal bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            }
        }

        internal int Count
        {
            get { return _count; }
            set
            {
                if (_count == value) return;
                _count = value;
                AccessibleName = Title + (_count > 0 ? ", изучено хостов: " + _count : "");
                AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
                Invalidate();
            }
        }

        private static readonly Font FTitle = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        private static readonly Font FSub = new Font("Consolas", 7.5f);
        private static readonly Font FBadge = new Font("Consolas", 7.5f, FontStyle.Bold);

        internal LabCard(string key, string title, string sub)
        {
            Key = key;
            Title = title;
            Sub = sub;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
            TabStop = false;
            AccessibleRole = AccessibleRole.ListItem;
            AccessibleName = title;
            AccessibleDescription = sub;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ClickAccessibleObject(this, "Выбрать", delegate { OnClick(EventArgs.Empty); },
                delegate { return _selected ? AccessibleStates.Selected : AccessibleStates.None; });
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Width, h = Height;
            Rectangle r = new Rectangle(0, 0, w - 1, h - 1);
            if (Selected)
            {
                Theme.Fill(g, r, 12, Color.FromArgb(30, 24, 16));
                Theme.Stroke(g, Theme.Alpha(Theme.Accent, 150), r, 12, 1.2f);
                using (SolidBrush bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 14, 2, h - 29);
            }
            else if (_hover)
            {
                Theme.Fill(g, r, 12, Color.FromArgb(18, 23, 29));
            }
            Theme.DrawText(g, Title, FTitle, Selected ? Theme.Text : Color.FromArgb(205, 213, 223),
                new Rectangle(16, 12, w - 32, 22),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, Sub, FSub, Selected ? Theme.Accent : Color.FromArgb(98, 110, 124),
                new Rectangle(16, 38, w - 32, 16),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (_count > 0)
            {
                string t = _count.ToString();
                int tw = TextRenderer.MeasureText(t, FBadge).Width;
                Rectangle br = new Rectangle(w - 16 - (tw + 14), 14, tw + 14, 18);
                Theme.Fill(g, br, 9, Theme.Alpha(Theme.Accent, 34));
                Theme.DrawText(g, t, FBadge, Theme.Accent, br,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    // Страница «Приёмы»: карточки слева, сцена с анимацией сегментов и разбор справа.
    internal sealed class LabView : Control
    {
        private static readonly Color SubColor = Color.FromArgb(92, 104, 118);
        private static readonly Color TrackColor = Color.FromArgb(24, 32, 42);
        private static readonly Color HeaderLine = Color.FromArgb(20, 26, 33);
        private static readonly Color StatLabelHi = Color.FromArgb(107, 119, 133);
        private static readonly Color FakeColor = Color.FromArgb(255, 122, 133);
        private static readonly Color TextDim = Color.FromArgb(190, 200, 212);
        private static readonly Color BulletColor = Color.FromArgb(196, 205, 216);
        private static readonly Color NoteColor = Color.FromArgb(100, 112, 126);
        private static readonly Color CardFill = Color.FromArgb(14, 18, 23);
        private static readonly Color CardLine = Color.FromArgb(24, 31, 40);

        private static readonly Font FTitle = new Font("Segoe UI Semibold", 12f, FontStyle.Bold);
        private static readonly Font FStat = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold);
        private static readonly Font FCap = new Font("Segoe UI", 7.5f);
        private static readonly Font FBlock = new Font("Segoe UI Semibold", 8.25f, FontStyle.Bold);
        private static readonly Font FSmall = new Font("Consolas", 8.25f);
        private static readonly Font FDetailTitle = new Font("Segoe UI Semibold", 15f, FontStyle.Bold);
        private static readonly Font FDetailChip = new Font("Consolas", 8.25f, FontStyle.Bold);
        private static readonly Font FBody = new Font("Segoe UI", 9.5f);
        private static readonly Font FBullet = new Font("Segoe UI", 9f);

        private readonly List<LabCard> _cards = new List<LabCard>();
        private readonly Timer _timer = new Timer();
        private readonly Dictionary<string, List<string>> _learned = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private int _selected;
        private bool _paused;
        private DateTime _animStart = DateTime.UtcNow;
        private DateTime _pausedAt = DateTime.UtcNow;
        private DateTime _lastSnap = DateTime.MinValue;
        private Bitmap _frame;
        private bool _previewMode;

        internal LabView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Приёмы";
            TrickShow[] all = TrickShow.All;
            for (int i = 0; i < all.Length; i++)
            {
                TrickShow s = all[i];
                LabCard c = new LabCard(s.Key, s.Title, s.Chip);
                c.Selected = (i == 0);
                int idx = i;
                c.Click += delegate { Focus(); Select(idx); };
                _cards.Add(c);
                Controls.Add(c);
            }
            PlaceCards();
            _timer.Interval = 40;
            _timer.Tick += delegate { OnTick(); };
        }

        internal void Select(int index)
        {
            if (_cards.Count == 0) return;
            if (index < 0) index = _cards.Count - 1;
            if (index >= _cards.Count) index = 0;
            _selected = index;
            for (int i = 0; i < _cards.Count; i++)
            {
                bool sel = (i == _selected);
                if (_cards[i].Selected != sel) { _cards[i].Selected = sel; _cards[i].Invalidate(); }
            }
            _animStart = DateTime.UtcNow;
            _paused = false;
            Invalidate();
        }

        /// <summary>Выбирает карточку по ключу семейства (hfs, fake, split, …).</summary>
        internal void SelectKey(string key)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                if (_cards[i].Key == key) { Select(i); return; }
            }
        }

        internal string SelectedKey
        {
            get { return (_selected >= 0 && _selected < _cards.Count) ? _cards[_selected].Key : ""; }
        }

        internal void StartLive()
        {
            if (!Visible) return;
            if (MainForm.UiPreviewMode) _previewMode = true;
            if (_previewMode) SeedDemo(); else RefreshLearned();
            _lastSnap = DateTime.UtcNow;
            if (!_timer.Enabled) _timer.Start();
            _animStart = DateTime.UtcNow;
            _paused = false;
        }

        internal void StopLive()
        {
            if (_timer.Enabled) _timer.Stop();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) StartLive(); else StopLive();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlaceCards();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            PlaceCards();
        }

        private void PlaceCards()
        {
            float u = DeviceDpi / 96f;
            if (u < 1f) u = 1f;
            for (int i = 0; i < _cards.Count; i++)
            {
                _cards[i].Location = new Point((int)Math.Round(22 * u), (int)Math.Round((60 + i * 78) * u));
                _cards[i].Size = new Size((int)Math.Round(214 * u), (int)Math.Round(70 * u));
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & (Keys.Control | Keys.Alt)) != 0) return base.IsInputKey(keyData);
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.Modifiers & (Keys.Control | Keys.Alt)) != 0) return;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) { Select(_selected - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) { Select(_selected + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Space) { TogglePause(); e.Handled = true; }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        private void TogglePause()
        {
            if (_paused)
            {
                _animStart += DateTime.UtcNow - _pausedAt;
                _paused = false;
            }
            else
            {
                _paused = true;
                _pausedAt = DateTime.UtcNow;
            }
            Invalidate();
        }

        private void OnTick()
        {
            if (!Visible) return;
            DateTime now = DateTime.UtcNow;
            if (!_previewMode && (now - _lastSnap).TotalMilliseconds >= 2000.0)
            {
                _lastSnap = now;
                RefreshLearned();
            }
            if (!_paused) Invalidate();
        }

        private void RefreshLearned()
        {
            if (MainForm.UiPreviewMode) { SeedDemo(); return; }
            string[] snap = null;
            try { snap = TricksterEngine.TrickSnapshot(true); } catch { }
            LabStats.Collect(snap, _learned);
            UpdateCounts();
        }

        private void UpdateCounts()
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                List<string> list;
                int n = _learned.TryGetValue(_cards[i].Key, out list) && list != null ? list.Count : 0;
                _cards[i].Count = n;
            }
        }

        private void SeedDemo()
        {
            _learned.Clear();
            _learned["hfs"] = new List<string>(new string[] { "www.youtube.com", "m.youtube.com", "yt3.ggpht.com" });
            _learned["fake"] = new List<string>(new string[] { "youtu.be" });
            _learned["split"] = new List<string>(new string[] { "youtube.com", "www.youtube.com" });
            _learned["disorder"] = new List<string>(new string[] { "s.youtube.com", "rr3---sn-jvhnu5g-n8ml.googlevideo.com" });
            _learned["fakedsplit"] = new List<string>(new string[] { "discord.com" });
            _learned["direct"] = new List<string>(new string[] { "www.google.com" });
            _learned["custom"] = new List<string>(new string[] { "i.ytimg.com" });
            UpdateCounts();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                if (_frame != null) { _frame.Dispose(); _frame = null; }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float u = DeviceDpi / 96f;
            if (u <= 1.01f)
            {
                PaintLab(e.Graphics, Width, Height, DateTime.UtcNow);
                return;
            }
            int lw = (int)Math.Round(Width / u);
            int lh = (int)Math.Round(Height / u);
            if (lw < 10 || lh < 10) return;
            if (_frame == null || _frame.Width != lw || _frame.Height != lh)
            {
                if (_frame != null) _frame.Dispose();
                _frame = new Bitmap(lw, lh);
                _frame.SetResolution(96f, 96f);
            }
            using (Graphics lg = Graphics.FromImage(_frame))
            {
                lg.Clear(Theme.Bg);
                PaintLab(lg, lw, lh, DateTime.UtcNow);
            }
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(_frame, new Rectangle(0, 0, Width, Height));
        }

        private static void Txt(Graphics g, string text, Font font, Color color, int x, int y, int w, int h, TextFormatFlags flags)
        {
            Theme.DrawText(g, text, font, color, new Rectangle(x, y, w, h), flags);
        }

        private static int MeasureH(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, new Size(width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        }

        // Помещается ли разбор карточки (summary + пункты) в detail-область при заданной ширине карточки.
        internal static bool DetailFits(TrickShow show, int cardWidth)
        {
            int iw = cardWidth - 36;
            if (show == null || iw < 100) return false;
            int total = MeasureH(show.Summary, FBody, iw) + 10;
            for (int i = 0; i < show.Bullets.Length; i++) total += MeasureH(show.Bullets[i], FBullet, iw - 16) + 4;
            return total <= 270 - 46 - 48 - 8;
        }

        private static int BlockWidth(string text, int bytes)
        {
            int tw = TextRenderer.MeasureText(text, FBlock).Width;
            int bw = Math.Max(tw + 18, 34 + (int)(bytes * 0.42f));
            if (bw > 150) bw = 150;
            if (bw < 52) bw = 52;
            return bw;
        }

        private void PaintLab(Graphics g, int w, int h, DateTime now)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, 0, 0, w, h);
            PaintHeader(g, w, 56);
            int colX = 252;
            int colW = w - 22 - colX;
            if (colW < 100) return;
            TrickShow show = TrickShow.All[_selected];
            PaintStage(g, new Rectangle(colX, 60, colW, 280), show, _paused ? _pausedAt : now);
            PaintDetail(g, new Rectangle(colX, 352, colW, 270), show);
            Txt(g, "Схема приёма — справочная; хосты — из выученных приёмов движка. Карточки слева или ← →, пробел — пауза.", FCap, NoteColor, colX, 626, colW, 16,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        private void PaintHeader(Graphics g, int w, int headerH)
        {
            Txt(g, "Приёмы", FTitle, Theme.Text, 22, 0, 120, headerH, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            int tw = TextRenderer.MeasureText("Приёмы", FTitle).Width;
            int lx = 22 + tw + 8;
            using (SolidBrush dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, lx, headerH / 2f - 3f, 6f, 6f);
            Txt(g, "ЛАБОРАТОРИЯ ПРИЁМОВ", FStat, Theme.Accent, lx + 12, 0, 240, headerH, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            string hint = _paused ? "ПАУЗА · ПРОБЕЛ — ПРОДОЛЖИТЬ" : "← → ВЫБРАТЬ · ПРОБЕЛ — ПАУЗА";
            Txt(g, hint, FStat, StatLabelHi, w - 136 - 300, 0, 300, headerH, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            using (Pen p = new Pen(HeaderLine, 1f)) g.DrawLine(p, 0, headerH - 1, w, headerH - 1);
        }

        private void PaintStage(Graphics g, Rectangle card, TrickShow show, DateTime now)
        {
            Theme.Fill(g, card, 12, CardFill);
            Theme.Stroke(g, CardLine, card, 12, 1f);
            int ix = card.X + 18;
            int iw = card.Width - 36;
            int right = ix + iw;
            int n = show.Steps.Length;
            if (n == 0) return;
            const double StepDur = 1.05;
            const double GapDur = 0.25;
            const double HoldDur = 2.0;
            double cycle = n * (StepDur + GapDur) + HoldDur;
            double t = (now - _animStart).TotalSeconds;
            if (t < 0.0) t = 0.0;
            t = t % cycle;
            int active = -1;
            double local = 0.0;
            bool holding = false;
            if (t >= n * (StepDur + GapDur)) holding = true;
            else
            {
                active = (int)(t / (StepDur + GapDur));
                if (active >= n) active = n - 1;
                local = t - active * (StepDur + GapDur);
            }
            double p = (active >= 0 && local < StepDur) ? local / StepDur : 1.0;
            int y = card.Y;

            Txt(g, "ЧТО УХОДИТ В СЕТЬ", FStat, StatLabelHi, ix, y + 12, 260, 16, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            string counter = holding ? "ЦИКЛ ЗАВЕРШЁН" : "ШАГ " + (active + 1) + " ИЗ " + n;
            if (_paused) counter = "ПАУЗА · " + counter;
            Txt(g, counter, FStat, _paused ? Theme.Accent : StatLabelHi, right - 260, y + 12, 260, 16, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            Txt(g, "ClientHello · 517 байт", FCap, StatLabelHi, ix, y + 30, 260, 14, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            // Полоса ClientHello: шапка, случайные байты, сессия, имя хоста (SNI), остаток.
            Rectangle bar = new Rectangle(ix, y + 48, iw, 22);
            float[] segA = new float[] { 0f, 0.035f, 0.16f, 0.33f, 0.55f, 1f };
            Color[] segC = new Color[] { Color.FromArgb(30, 38, 48), Color.FromArgb(38, 48, 60), Color.FromArgb(32, 40, 52), Color.FromArgb(64, 52, 34), Color.FromArgb(30, 38, 48) };
            using (GraphicsPath clip = Theme.Round(bar, 8))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                for (int i = 0; i < 5; i++)
                {
                    int sx = bar.X + (int)Math.Round(segA[i] * bar.Width);
                    int ex = bar.X + (int)Math.Round(segA[i + 1] * bar.Width);
                    using (SolidBrush sb = new SolidBrush(segC[i])) g.FillRectangle(sb, sx, bar.Y, Math.Max(1, ex - sx), bar.Height);
                }
                if (active >= 0 && !holding)
                {
                    TrickStep step = show.Steps[active];
                    if (step.Fake)
                    {
                        using (SolidBrush hb = new SolidBrush(Theme.Alpha(FakeColor, 42))) g.FillRectangle(hb, bar.X, bar.Y, bar.Width, bar.Height);
                    }
                    else if (step.SegStart >= 0f && step.SegEnd > step.SegStart)
                    {
                        int hx = bar.X + (int)Math.Round(step.SegStart * bar.Width);
                        int hw = Math.Max(3, (int)Math.Round((step.SegEnd - step.SegStart) * bar.Width));
                        using (SolidBrush hb = new SolidBrush(Theme.Alpha(Theme.Accent, 92))) g.FillRectangle(hb, hx, bar.Y, hw, bar.Height);
                    }
                }
                for (int i = 1; i < 5; i++)
                {
                    int lx = bar.X + (int)Math.Round(segA[i] * bar.Width);
                    using (Pen lp = new Pen(Color.FromArgb(16, 21, 28), 1f)) g.DrawLine(lp, lx, bar.Y, lx, bar.Y + bar.Height);
                }
                g.Restore(st);
            }
            Rectangle sniRect = new Rectangle(bar.X + (int)Math.Round(0.33f * bar.Width), bar.Y, (int)Math.Round(0.22f * bar.Width), bar.Height);
            Txt(g, "имя хоста", FCap, Theme.Accent, sniRect.X, sniRect.Y, sniRect.Width, sniRect.Height, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            // Провод: вы → сервер, посередине пунктир «фильтра».
            int wy = y + 158;
            int wx0 = ix + 10;
            int wx1 = right - 10;
            int gate = ix + iw / 2;
            Txt(g, "ВЫ", FStat, StatLabelHi, wx0, y + 88, 80, 16, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Txt(g, "ФИЛЬТР", FStat, StatLabelHi, gate - 40, y + 88, 80, 16, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Txt(g, "СЕРВЕР", FStat, StatLabelHi, wx1 - 80, y + 88, 80, 16, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            using (Pen wp = new Pen(TrackColor, 1f)) g.DrawLine(wp, wx0, wy, wx1, wy);
            using (Pen dp = new Pen(Color.FromArgb(40, 51, 64), 1f))
            {
                dp.DashPattern = new float[] { 3f, 4f };
                g.DrawLine(dp, gate, y + 110, gate, y + 208);
            }

            if (active >= 0 && local < StepDur)
            {
                TrickStep step = show.Steps[active];
                int bw = BlockWidth(step.Text, step.Bytes);
                double q = step.Fake ? p / 0.55 : p / 0.86;
                if (q > 1.0) q = 1.0;
                int startX = wx0;
                int endX = step.Fake ? (gate - bw / 2) : (wx1 - bw);
                if (endX < startX) endX = startX;
                int bx = startX + (int)Math.Round((endX - startX) * q);
                double fadeStart = step.Fake ? 0.45 : 0.86;
                double fadeEnd = step.Fake ? 0.60 : 1.0;
                double alphaD = 1.0;
                if (p > fadeStart) alphaD = 1.0 - (p - fadeStart) / (fadeEnd - fadeStart);
                if (alphaD < 0.0) alphaD = 0.0;
                int alpha = (int)Math.Round(255.0 * alphaD);
                if (alpha > 0) DrawPacket(g, bx, wy, bw, step, alpha, gate);
            }

            // Чипы шагов.
            int chipY = y + 230;
            int cx = ix;
            for (int i = 0; i < n; i++)
            {
                TrickStep s = show.Steps[i];
                string full = (i + 1) + " " + (s.Fake ? "фейк" : s.Text);
                int tw = TextRenderer.MeasureText(full, FCap).Width;
                int cw = tw + 24;
                if (cx + cw > right) break;
                Rectangle cr = new Rectangle(cx, chipY, cw, 24);
                bool isActive = (i == active && !holding);
                bool isDone = holding || i < active;
                if (isActive)
                {
                    Theme.Fill(g, cr, 12, Theme.Accent);
                    Txt(g, full, FCap, Theme.OnAccent, cx + 10, chipY, tw + 4, 24, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }
                else
                {
                    Theme.Fill(g, cr, 12, Color.FromArgb(20, 26, 34));
                    Theme.Stroke(g, Color.FromArgb(30, 39, 49), cr, 12, 1f);
                    Txt(g, full, FCap, isDone ? Color.FromArgb(150, 162, 176) : Color.FromArgb(105, 117, 131), cx + 10, chipY, tw + 4, 24,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }
                cx += cw + 6;
            }
        }

        private static void DrawPacket(Graphics g, int x, int cy, int bw, TrickStep step, int alpha, int gate)
        {
            int y = cy - 16;
            if (step.Fake)
            {
                using (LinearGradientBrush tb = new LinearGradientBrush(new Rectangle(x - 64, y, 64, 32),
                    Color.FromArgb(0, FakeColor), Color.FromArgb(Math.Min(alpha, 255) * 45 / 255, FakeColor), LinearGradientMode.Horizontal))
                    g.FillRectangle(tb, x - 64, y, 64, 32);
                Rectangle r = new Rectangle(x, y, bw, 32);
                Theme.Fill(g, r, 8, Color.FromArgb(Math.Min(alpha, 255) * 26 / 255, FakeColor));
                using (Pen pen = new Pen(Color.FromArgb(alpha, FakeColor), 1.4f))
                {
                    pen.DashPattern = new float[] { 3f, 2f };
                    using (GraphicsPath path = Theme.Round(r, 8)) g.DrawPath(pen, path);
                }
                Txt(g, step.Text, FBlock, Color.FromArgb(alpha, 255, 170, 178), x, y, bw, 32,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                Txt(g, "TS подменена", FStat, Color.FromArgb(alpha, FakeColor), x - 20, y - 18, bw + 40, 14,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.SingleLine);
            }
            else
            {
                using (LinearGradientBrush tb = new LinearGradientBrush(new Rectangle(x - 70, y, 70, 32),
                    Color.FromArgb(0, Theme.Accent), Color.FromArgb(Math.Min(alpha, 255) * 70 / 255, Theme.Accent), LinearGradientMode.Horizontal))
                    g.FillRectangle(tb, x - 70, y, 70, 32);
                int center = x + bw / 2;
                int dist = Math.Abs(center - gate);
                if (dist < 22)
                {
                    int ra = (int)(130 * (1.0 - dist / 22.0)) * alpha / 255;
                    using (Pen rp = new Pen(Color.FromArgb(ra, Theme.Accent), 1.4f)) g.DrawEllipse(rp, gate - 14, cy - 14, 28, 28);
                }
                Rectangle r = new Rectangle(x, y, bw, 32);
                Theme.Fill(g, r, 8, Color.FromArgb(alpha, Theme.AccentHi));
                Txt(g, step.Text, FBlock, Color.FromArgb(alpha, Theme.OnAccent), x, y, bw, 32,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }

        private void PaintDetail(Graphics g, Rectangle card, TrickShow show)
        {
            Theme.Fill(g, card, 12, CardFill);
            Theme.Stroke(g, CardLine, card, 12, 1f);
            int ix = card.X + 18;
            int iw = card.Width - 36;
            int right = ix + iw;
            int y = card.Y;

            Txt(g, show.Title, FDetailTitle, Theme.Text, ix, y + 14, iw, 28, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            int tw = TextRenderer.MeasureText(show.Title, FDetailTitle).Width;
            int chipW = 14 + 6 + TextRenderer.MeasureText(show.Chip, FDetailChip).Width + 12;
            if (ix + tw + 12 + chipW <= right)
            {
                Rectangle chip = new Rectangle(ix + tw + 12, y + 17, chipW, 22);
                Theme.Fill(g, chip, 11, Theme.Alpha(Theme.Accent, 30));
                Theme.Stroke(g, Theme.Alpha(Theme.Accent, 80), chip, 11, 1f);
                using (SolidBrush dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, chip.X + 8, chip.Y + 8.5f, 5f, 5f);
                Txt(g, show.Chip, FDetailChip, Theme.Accent, chip.X + 19, chip.Y, chipW - 20, 22, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            int sumH = MeasureH(show.Summary, FBody, iw);
            Txt(g, show.Summary, FBody, TextDim, ix, y + 48, iw, sumH + 2, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            int by = y + 48 + sumH + 10;
            for (int i = 0; i < show.Bullets.Length; i++)
            {
                int bh = MeasureH(show.Bullets[i], FBullet, iw - 16);
                using (SolidBrush dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, ix + 2, by + 6, 4, 4);
                Txt(g, show.Bullets[i], FBullet, BulletColor, ix + 16, by, iw - 16, bh + 2, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
                by += bh + 4;
            }

            int ly = card.Y + card.Height - 46;
            using (Pen p = new Pen(CardLine, 1f)) g.DrawLine(p, ix, ly, right, ly);
            Txt(g, "ИЗУЧЕНО В ЖИВОМ ТРАФИКЕ", FStat, StatLabelHi, ix, ly + 10, 190, 16, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            List<string> hosts = null;
            if (_learned.TryGetValue(show.Key, out hosts) && hosts != null && hosts.Count > 0)
            {
                string line = JoinHosts(hosts, 4);
                Txt(g, line, FSmall, Theme.Text, ix + 200, ly + 10, iw - 200, 16, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            else
            {
                Txt(g, "пока не встречались", FCap, NoteColor, ix + 200, ly + 10, iw - 200, 16, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }

        private static string JoinHosts(List<string> hosts, int max)
        {
            string s = "";
            int take = Math.Min(max, hosts.Count);
            for (int i = 0; i < take; i++)
            {
                if (i > 0) s += " · ";
                s += hosts[i];
            }
            if (hosts.Count > take) s += " · ещё " + (hosts.Count - take);
            return s;
        }
    }
}

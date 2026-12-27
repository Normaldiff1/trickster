// ── Trickster · контролы дизайн-системы (GDI+, без сторонних библиотек) ───────
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Forms;

namespace Trickster
{
    // Старые страницы рисуют подписи через TextRenderer в логических координатах.
    // На 125/150% рисуем только этот Paint в offscreen 96 DPI и масштабируем целиком.
    // Обычные дочерние контролы при этом масштабирует сам WinForms.
    internal class LogicalPanel : Panel
    {
        internal bool LogicalPaint = true;

        internal LogicalPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!LogicalPaint || DeviceDpi <= 96 || Width <= 0 || Height <= 0)
            {
                base.OnPaint(e);
                return;
            }
            int w = Math.Max(1, (int)Math.Round(Width * 96f / DeviceDpi));
            int h = Math.Max(1, (int)Math.Round(Height * 96f / DeviceDpi));
            using (var bitmap = new Bitmap(w, h))
            {
                bitmap.SetResolution(96f, 96f);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(BackColor);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    using (var args = new PaintEventArgs(g, new Rectangle(0, 0, w, h)))
                        base.OnPaint(args);
                }
                e.Graphics.SmoothingMode = SmoothingMode.HighQuality;
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(bitmap, new Rectangle(0, 0, Width, Height));
            }
        }
    }

    internal sealed class ToggleSwitch : Control
    {
        private bool _on;
        private bool _enabled = true;
        public event EventHandler ValueChanged;

        public new bool Enabled
        {
            get { return _enabled; }
            set
            {
                if (_enabled == value) return;
                _enabled = value; Cursor = value ? Cursors.Hand : Cursors.Default; Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            }
        }

        public bool On
        {
            get { return _on; }
            set
            {
                if (_on == value) return;
                _on = value; Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable |
                ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(40, 22); Cursor = Cursors.Hand; BackColor = Color.Transparent; TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); if (_enabled) On = !On; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { On = !On; e.Handled = true; }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // Экранный диктор и UIA должны видеть реальное состояние тумблера, а не всегда «выключен».
        protected override AccessibleObject CreateAccessibilityInstance() { return new ToggleAccessibleObject(this); }

        private sealed class ToggleAccessibleObject : ControlAccessibleObject
        {
            private readonly ToggleSwitch _owner;
            public ToggleAccessibleObject(ToggleSwitch owner) : base(owner) { _owner = owner; }
            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates st = base.State;
                    if (_owner._on) st |= AccessibleStates.Checked;
                    if (!_owner._enabled) st |= AccessibleStates.Unavailable;
                    return st;
                }
            }
            public override string DefaultAction { get { return "Переключить"; } }
            public override void DoDefaultAction() { if (_owner._enabled) _owner.On = !_owner.On; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = Math.Min(Width / 40f, Height / 22f);
            g.ScaleTransform(u, u);
            var r = new Rectangle(0, 0, 39, 21);
            Color bg = !_enabled ? Theme.PanelHi : (_on ? Theme.Accent : Theme.Border);
            Theme.Fill(g, new SolidBrush(bg), r, 11);
            if (!_on && _enabled) Theme.Stroke(g, Theme.Mix(Theme.Border, Theme.Muted, 0.35f), r, 11, 1f);
            int x = _on ? 21 : 3;
            using (var b = new SolidBrush(!_enabled ? Theme.Dim : (_on ? Theme.Field : Theme.Text)))
                g.FillEllipse(b, x, 3, 16, 16);
            if (Focused) Theme.Stroke(g, Theme.Text, new Rectangle(-2,-2,43,25), 13, 1f);
            g.ResetTransform();
        }
    }

    // Общий доступный объект для самодельных кнопок: экранный диктор и UIA-клиент
    // нажимают их так же, как Enter/Space, а не только мышью.
    internal sealed class ClickAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly Control _owner;
        private readonly Action _click;
        private readonly string _action;
        private readonly Func<AccessibleStates> _state;

        public ClickAccessibleObject(Control owner, string action, Action click)
            : this(owner, action, click, null) { }

        public ClickAccessibleObject(Control owner, string action, Action click, Func<AccessibleStates> state)
            : base(owner)
        {
            _owner = owner; _action = action; _click = click; _state = state;
        }

        public override string DefaultAction { get { return _action; } }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates st = base.State;
                if (_state != null) st |= _state();
                return st;
            }
        }

        public override void DoDefaultAction()
        {
            if (_owner != null && _owner.Enabled && _click != null) _click();
        }
    }

    internal sealed class SliderBar : Control
    {
        private float _value = 0.7f;
        private bool _drag;
        private SliderUiaProvider _uia;
        private const int WmGetObject = 0x003D;
        private static readonly IntPtr UiaRootObjectId = new IntPtr(-25);
        public event EventHandler ValueChanged;
        public float Min { get; set; }
        public float Max { get; set; }
        public float Step { get; set; }
        private string _caption = "";
        public string Caption
        {
            get { return _caption; }
            set
            {
                string s = value ?? "";
                if (_caption == s) return;
                _caption = s;
                AccessibleName = s;
                AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            }
        }
        public string Suffix;
        public string ZeroText;      // что показать вместо нуля (например, «по умолчанию»)

        public float Value
        {
            get { return _value; }
            set
            {
                float v = Math.Max(Min, Math.Min(Max, value));
                if (Step > 0) v = Min + (float)Math.Round((v-Min)/Step)*Step;
                if (Math.Abs(_value-v) < 0.0001f) return;
                float old = _value;
                _value = v; Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                if (_uia != null && AutomationInteropProvider.ClientsAreListening)
                {
                    try
                    {
                        AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(_uia,
                            new AutomationPropertyChangedEventArgs(RangeValuePatternIdentifiers.ValueProperty, (double)old, (double)_value));
                    }
                    catch { }
                }
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public SliderBar()
        {
            Min = 0; Max = 1; Step = 0.01f; Caption = ""; Suffix = "%";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(360, 52); Font = Theme.Body; TabStop = true; BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.Slider;
        }

        internal string ValueText()
        {
            return _value == 0 && !string.IsNullOrEmpty(ZeroText) ? ZeroText
                : (Suffix == "%" ? Math.Round(_value*100) + "%" : _value.ToString("0.##") + Suffix);
        }

        // Ползунок сам рисует значение, поэтому для средств автоматизации его надо назвать и отдать значение строкой.
        private sealed class SliderAccessibleObject : Control.ControlAccessibleObject
        {
            private readonly SliderBar _bar;
            public SliderAccessibleObject(SliderBar bar) : base(bar) { _bar = bar; }
            public override string Value { get { return _bar.ValueText(); } }
            public override AccessibleRole Role { get { return AccessibleRole.Slider; } }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SliderAccessibleObject(this);
        }

        // UIA-клиент (экранный диктор, автоматизация) спрашивает у окна ползунка провайдера
        // через WM_GETOBJECT с UiaRootObjectId. MSAA-объект выше отдаёт только строку значения.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmGetObject && m.LParam == UiaRootObjectId)
            {
                if (_uia == null) _uia = new SliderUiaProvider(this);
                m.Result = AutomationInteropProvider.ReturnRawElementProvider(Handle, m.WParam, m.LParam, _uia);
                return;
            }
            base.WndProc(ref m);
        }

        internal float SmallChangeValue { get { return Step > 0 ? Step : 0.01f; } }

        internal float LargeChangeValue
        {
            get
            {
                float small = SmallChangeValue, large = small * 5f, span = Max - Min;
                if (large > span) large = span;
                return large > 0 ? large : small;
            }
        }

        private void SetFromX(int x)
        {
            int pad = Math.Max(8, (int)(8*DeviceDpi/96f));
            float t = Math.Max(0, Math.Min(1, (x-pad)/(float)Math.Max(1, Width-pad*2)));
            Value = Min + t*(Max-Min);
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); _drag = true; SetFromX(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_drag) SetFromX(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value -= SmallChangeValue; e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value += SmallChangeValue; e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { Value -= LargeChangeValue; e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Value += LargeChangeValue; e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { Value = Min; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Value = Max; e.Handled = true; }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            int u = Math.Max(1, (int)Math.Round(DeviceDpi/96f));
            int pad = 8*u, trackH = 4*u;
            float t = Max > Min ? (_value-Min)/(Max-Min) : 0;
            int cy = Height - 14*u;
            Theme.DrawText(g, Caption, Font, Theme.Text, new Rectangle(0,0,Math.Max(1,Width/2-8),24*u), TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            string val = ValueText();
            Theme.DrawText(g, val, Theme.Head, Theme.Accent, new Rectangle(Width/2,0,Width/2,24*u), TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
            var track = new Rectangle(pad,cy-trackH/2,Math.Max(1,Width-pad*2),trackH);
            Theme.Fill(g, new SolidBrush(Theme.Border), track, trackH/2);
            var active = new Rectangle(pad,cy-trackH/2,Math.Max(trackH,(int)(track.Width*t)),trackH);
            Theme.Fill(g, new SolidBrush(Theme.Accent), active, trackH/2);
            int x = pad+(int)(track.Width*t);
            g.FillEllipse(new SolidBrush(Theme.Accent), x-6*u,cy-6*u,12*u,12*u);
            if (Focused) g.DrawEllipse(new Pen(Theme.Text,1.2f),x-8*u,cy-8*u,16*u,16*u);
        }
    }

    // UIA-провайдер ползунка: отдаёт RangeValuePattern (числовой диапазон, шаг и запись значения).
    // Без него средствам чтения с экрана был доступен только MSAA-слайдер со строкой «по умолчанию».
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class SliderUiaProvider : IRawElementProviderSimple, IRangeValueProvider
    {
        private readonly SliderBar _bar;
        private IRawElementProviderSimple _host;
        private static readonly int Pid = Process.GetCurrentProcess().Id;

        internal SliderUiaProvider(SliderBar bar) { _bar = bar; }

        public ProviderOptions ProviderOptions { get { return ProviderOptions.ServerSideProvider; } }

        public IRawElementProviderSimple HostRawElementProvider
        {
            get
            {
                if (_host == null && _bar.IsHandleCreated) _host = AutomationInteropProvider.HostProviderFromHandle(_bar.Handle);
                return _host;
            }
        }

        public object GetPatternProvider(int patternId)
        {
            return patternId == RangeValuePatternIdentifiers.Pattern.Id ? this : null;
        }

        public object GetPropertyValue(int propertyId)
        {
            if (propertyId == AutomationElementIdentifiers.NameProperty.Id)
                return string.IsNullOrEmpty(_bar.AccessibleName) ? _bar.Caption : _bar.AccessibleName;
            if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id) return ControlType.Slider;
            if (propertyId == AutomationElementIdentifiers.LocalizedControlTypeProperty.Id) return "ползунок";
            if (propertyId == AutomationElementIdentifiers.IsControlElementProperty.Id) return true;
            if (propertyId == AutomationElementIdentifiers.IsContentElementProperty.Id) return true;
            if (propertyId == AutomationElementIdentifiers.IsEnabledProperty.Id) return _bar.Enabled;
            if (propertyId == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id) return _bar.TabStop && _bar.Enabled;
            if (propertyId == AutomationElementIdentifiers.HasKeyboardFocusProperty.Id) return _bar.Focused;
            if (propertyId == AutomationElementIdentifiers.IsOffscreenProperty.Id)
                return !_bar.IsHandleCreated || !_bar.Visible || _bar.Width <= 0 || _bar.Height <= 0;
            if (propertyId == AutomationElementIdentifiers.IsRangeValuePatternAvailableProperty.Id) return true;
            if (propertyId == AutomationElementIdentifiers.AutomationIdProperty.Id)
                return !string.IsNullOrEmpty(_bar.Name) ? _bar.Name : (_bar.IsHandleCreated ? _bar.Handle.ToInt64().ToString() : "");
            if (propertyId == AutomationElementIdentifiers.HelpTextProperty.Id) return _bar.AccessibleDescription ?? "";
            if (propertyId == AutomationElementIdentifiers.ClassNameProperty.Id) return "SliderBar";
            if (propertyId == AutomationElementIdentifiers.FrameworkIdProperty.Id) return "WinForms";
            if (propertyId == AutomationElementIdentifiers.ProcessIdProperty.Id) return Pid;
            if (propertyId == AutomationElementIdentifiers.NativeWindowHandleProperty.Id)
                return _bar.IsHandleCreated ? unchecked((int)_bar.Handle.ToInt64()) : 0;
            if (propertyId == AutomationElementIdentifiers.OrientationProperty.Id) return OrientationType.Horizontal;
            if (propertyId == AutomationElementIdentifiers.BoundingRectangleProperty.Id)
            {
                if (!_bar.IsHandleCreated) return System.Windows.Rect.Empty;
                Rectangle r = _bar.RectangleToScreen(_bar.ClientRectangle);
                return new System.Windows.Rect(r.X, r.Y, r.Width, r.Height);
            }
            return null;
        }

        public double Value { get { return _bar.Value; } }
        public bool IsReadOnly { get { return !_bar.Enabled; } }
        public double Maximum { get { return _bar.Max; } }
        public double Minimum { get { return _bar.Min; } }
        public double LargeChange { get { return _bar.LargeChangeValue; } }
        public double SmallChange { get { return _bar.SmallChangeValue; } }

        public void SetValue(double value)
        {
            if (!_bar.Enabled) throw new ElementNotEnabledException();
            if (double.IsNaN(value) || value < _bar.Min || value > _bar.Max) throw new ArgumentOutOfRangeException("value");
            _bar.Value = (float)value;
        }
    }

    internal sealed class AccentButton : Control
    {
        private bool _hover, _down;
        private bool _primary;
        private string _textBefore = "";
        private bool _customName;
        // Явно заданное имя не затирается сменой текста, даже если совпадало с прежним текстом.
        public new string AccessibleName
        {
            get { return base.AccessibleName; }
            set { base.AccessibleName = value; _customName = !string.IsNullOrEmpty(value); }
        }
        public bool Primary
        {
            get { return _primary; }
            set { if (_primary != value) { _primary = value; Invalidate(); } }
        }
        public bool Quiet = false;
        public bool Danger = false;

        public AccentButton(string text)
        {
            Text = text; _textBefore = text; _primary = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(140, 34); Font = Theme.Body; Cursor = Cursors.Hand;
            BackColor = Color.Transparent; TabStop = true;
            AccessibleRole = AccessibleRole.PushButton; base.AccessibleName = text;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ClickAccessibleObject(this, "Нажать", delegate { OnClick(EventArgs.Empty); });
        }

        protected override void OnTextChanged(EventArgs e)
        {
            string old = _textBefore;
            _textBefore = Text;
            base.OnTextChanged(e);
            // Явно заданное имя не затираем; иначе имя следует за текстом кнопки.
            if (!_customName && (string.IsNullOrEmpty(AccessibleName) || AccessibleName == old))
            {
                base.AccessibleName = Text;
                AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Focus(); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) { OnClick(EventArgs.Empty); e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
            Color fg = Primary ? Theme.OnAccent : (Danger ? Theme.Danger : (Quiet ? Theme.Muted : Theme.Text));
            if (!Enabled)
            {
                Theme.Fill(g, new SolidBrush(Theme.Panel), r, 8);
                Theme.Stroke(g, Theme.BorderSoft, r, 8, 1f); fg = Theme.Dim;
            }
            else if (Primary)
            {
                Color fill = _down ? Theme.Mix(Theme.Accent,Color.Black,0.18f) : (_hover ? Theme.Mix(Theme.Accent,Color.White,0.12f) : Theme.Accent);
                Theme.Fill(g, new SolidBrush(fill), r, 8);
            }
            else
            {
                Color fill = Quiet ? Color.Transparent : (_down ? Theme.Field : (_hover ? (Danger ? Theme.Mix(Theme.Danger,Theme.Panel,0.86f) : Theme.PanelHi) : Theme.Panel));
                if (!Quiet) { Theme.Fill(g, new SolidBrush(fill), r, 8); Theme.Stroke(g, _hover ? (Danger ? Theme.Mix(Theme.Border,Theme.Danger,0.55f) : Theme.Mix(Theme.Border,Theme.Accent,0.35f)) : Theme.Border, r, 8, 1f); }
                else if (_hover) Theme.Fill(g, new SolidBrush(Theme.PanelHi), r, 8);
            }
            Theme.DrawText(g, Text, Font, fg, new Rectangle(8,0,Math.Max(1,Width-16),Height), TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if (Focused) Theme.Stroke(g, Primary ? Theme.Text : Theme.Accent, new Rectangle(2,2,Math.Max(1,Width-5),Math.Max(1,Height-5)), 7, 1.3f);
        }
    }

    internal sealed class StrategyChip : Control
    {
        public Strategy Data;
        private bool _selected;
        public bool Selected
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
        private bool _hover;

        public StrategyChip(Strategy st)
        {
            Data = st;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(216, 76); Font = Theme.Body; Cursor = Cursors.Hand;
            BackColor = Color.Transparent; TabStop = true;
            AccessibleRole = AccessibleRole.RadioButton; AccessibleName = st.Name;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ClickAccessibleObject(this, "Выбрать", delegate { OnClick(EventArgs.Empty); },
                delegate { return Selected ? AccessibleStates.Checked : AccessibleStates.None; });
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            int u = Math.Max(1, (int)Math.Round(DeviceDpi/96f));
            var r = new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
            Color fill = Selected ? Theme.Mix(Theme.AccentSoft,Theme.Panel,0.32f) : (_hover ? Theme.PanelHi : Theme.Panel);
            Theme.Card(g,r,fill,Selected ? Theme.Alpha(Theme.Accent,160) : (_hover ? Theme.Mix(Theme.Border,Theme.Accent,0.2f) : Theme.BorderSoft));
            if (Selected)
                using (var b = new SolidBrush(Theme.Accent)) Theme.Fill(g,b,new Rectangle(0,12*u,3*u,Math.Max(16*u,Height-24*u)),2);
            bool compact = Height < 60*u;
            int mark = (compact ? 16 : 22)*u;
            var circle = new Rectangle(12*u,Math.Max(8*u,(Height-mark)/2),mark,mark);
            using (var pen = new Pen(Selected ? Theme.Accent : Theme.Border,1.4f)) g.DrawEllipse(pen,circle);
            if (Selected)
            {
                g.FillEllipse(new SolidBrush(Theme.Accent),circle);
                using (var pen = new Pen(Theme.Field,1.5f*u)) g.DrawLines(pen,new[]{
                    new Point(circle.X+mark/4,circle.Y+mark/2),
                    new Point(circle.X+mark/2-1*u,circle.Y+mark*3/4),
                    new Point(circle.X+mark*3/4,circle.Y+mark/4)});
            }
            int tx = circle.Right + 10*u;
            int titleY = (compact ? 2 : 8)*u;
            int noteY = (compact ? 24 : 31)*u;
            Theme.DrawText(g,Data.Name,compact ? Theme.Body : Theme.Head,Theme.Text,
                new Rectangle(tx,titleY,Math.Max(8,Width-tx-10*u),22*u),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            Theme.DrawText(g,string.IsNullOrEmpty(Data.Note) ? "Стратегия из набора" : Data.Note,compact ? Theme.Micro : Theme.Small,Selected ? Theme.Muted : Theme.Dim,
                new Rectangle(tx,noteY,Math.Max(8,Width-tx-10*u),Math.Max(16*u,Height-noteY-4*u)),TextFormatFlags.Left|TextFormatFlags.Top|TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis);
            if (Focused) Theme.Stroke(g,Theme.Text,new Rectangle(3,3,Math.Max(1,Width-7),Math.Max(1,Height-7)),10,1.2f);
        }
    }

    internal sealed class InfoRow : Control
    {
        public string Value;
        public Color ValueColor;
        public bool Pill;
        public Color PillBg;

        public InfoRow(string label)
        {
            Text = label; Value = "—"; ValueColor = Theme.Text; PillBg = Theme.PanelHi;
            SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            Size = new Size(400,30); Font = Theme.Body; BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.StaticText;
        }

        public void Set(string value, Color color) { Value = value; ValueColor = color; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; int u = Math.Max(1,(int)Math.Round(DeviceDpi/96f));
            Theme.DrawText(g,Text,Theme.Body,Theme.Muted,new Rectangle(0,0,Width/2,Height),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            var tr = new Rectangle(Width/2,0,Width/2,Height);
            if (Pill)
            {
                var size = TextRenderer.MeasureText(Value ?? "—",Theme.Small);
                int pw = Math.Min(Width/2,size.Width+16*u), ph = Math.Min(Height-2*u,22*u);
                var pr = new Rectangle(Width-pw,(Height-ph)/2,pw,ph);
                Theme.Pill(g,pr,PillBg);
                Theme.DrawText(g,Value,Theme.Small,ValueColor,pr,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
            else Theme.DrawText(g,Value,Theme.Head,ValueColor,tr,TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class WinButton : Control
    {
        public string Glyph;
        public bool Danger;
        private bool _hover;

        public WinButton(string glyph, bool danger)
        {
            Glyph = glyph; Danger = danger; Size = new Size(42,32); Font = new Font("Segoe UI",9f);
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; TabStop = false;
            AccessibleRole = AccessibleRole.PushButton; AccessibleName = danger ? "Закрыть" : "Свернуть";
        }
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ClickAccessibleObject(this, "Нажать", delegate { OnClick(EventArgs.Empty); });
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (_hover) Theme.Fill(e.Graphics,new Rectangle(0,0,Width,Height),6,Danger ? Theme.Danger : Theme.PanelHi);
            Theme.DrawText(e.Graphics,Glyph,Font,_hover && Danger ? Color.White : Theme.Muted,ClientRectangle,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class DarkInput : Control
    {
        private readonly TextBox _box;
        private readonly Label _cue;
        public bool Invalid;
        private string _placeholder;
        public event EventHandler ValueChanged;
        public event EventHandler Submitted;      // Enter в поле — «применить»

        public DarkInput(string value)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            BackColor = Theme.Field;
            _box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Text, Font = Theme.Body, Text = value ?? "" };
            _cue = new Label
            {
                AutoSize = false, BackColor = Theme.Field, ForeColor = Theme.Dim, Font = Theme.Body,
                UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.IBeam
            };
            _cue.Click += delegate { _box.Focus(); };
            Size = new Size(220,32);
            _box.TextChanged += delegate { UpdateCue(); if (ValueChanged != null) ValueChanged(this,EventArgs.Empty); };
            _box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                if (Submitted != null) Submitted(this,EventArgs.Empty);
            };
            _box.GotFocus += delegate { UpdateCue(); Invalidate(); };
            _box.LostFocus += delegate { UpdateCue(); Invalidate(); };
            _box.HandleCreated += delegate { ApplyCue(); };
            Controls.Add(_box); Controls.Add(_cue); LayoutBox(); _cue.BringToFront();
            AccessibleRole = AccessibleRole.Text;
        }

        public string Value { get { return _box.Text; } set { _box.Text = value ?? ""; } }
        /// <summary>Имя поля нужно внутреннему редактору: фокус и ввод получает он, а не контейнер.</summary>
        public new string AccessibleName
        {
            get { return base.AccessibleName; }
            set
            {
                base.AccessibleName = value;
                if (_box != null) _box.AccessibleName = value;
            }
        }
        /// <summary>Серая подсказка внутри пустого поля (EM_SETCUEBANNER).</summary>
        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                if (_box != null) _box.AccessibleDescription = _placeholder;
                ApplyCue();
            }
        }
        private void ApplyCue()
        {
            // своя подсказка поверх поля: EM_SETCUEBANNER не рисуется в PrintWindow и не виден на скриншотах
            UpdateCue();
        }
        private void UpdateCue()
        {
            if (_cue == null) return;
            _cue.Text = _placeholder ?? "";
            _cue.Visible = !string.IsNullOrEmpty(_placeholder) && _box.Text.Length == 0 && !_box.Focused;
        }
        public void FocusInput() { _box.Focus(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _box.Focus(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutBox(); }
        private void LayoutBox()
        {
            int pad = Math.Max(8,(int)(10*DeviceDpi/96f));
            _box.Location = new Point(pad,Math.Max(2,(Height-_box.Height)/2));
            _box.Width = Math.Max(20,Width-pad*2);
            if (_cue != null) _cue.Bounds = _box.Bounds;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // фон за закруглением — цвет карточки, иначе по углам видно тёмный квадрат
            Color corner = Parent != null ? Parent.BackColor : Theme.Field;
            // Родитель бывает прозрачным (карточка): тогда берём её заливку
            if (corner == Color.Transparent) corner = Theme.Panel;
            e.Graphics.Clear(corner);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
            Theme.Fill(e.Graphics,r,8,Theme.Field);
            Theme.Stroke(e.Graphics,Invalid ? Theme.Danger : (_box.Focused ? Theme.Accent : Theme.Border),r,8,_box.Focused || Invalid ? 1.5f : 1f);
        }
    }

    internal sealed class TabButton : Control
    {
        private bool _selected;
        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); } }
        }
        public bool Accent;
        private bool _hover;

        public TabButton(string text)
        {
            Text = text; Size = new Size(76,30); Font = Theme.Small; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable|ControlStyles.SupportsTransparentBackColor,true);
            BackColor = Color.Transparent; TabStop = true; AccessibleRole = AccessibleRole.PageTab;
        }
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ClickAccessibleObject(this, "Открыть", delegate { OnClick(EventArgs.Empty); },
                delegate { return Selected ? AccessibleStates.Selected : AccessibleStates.None; });
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
            if (Selected) { Theme.Fill(g,new SolidBrush(Accent ? Theme.AccentSoft : Theme.PanelHi),r,7); Theme.Stroke(g,Accent ? Theme.Alpha(Theme.Accent,100) : Theme.Border,r,7,1f); }
            else if (_hover) Theme.Fill(g,new SolidBrush(Theme.Panel),r,7);
            Theme.DrawText(g,Text,Selected ? Theme.Head : Font,Selected ? Theme.Text : (_hover ? Theme.Text : Theme.Muted),ClientRectangle,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if (Focused) Theme.Stroke(g,Theme.Text,new Rectangle(2,2,Math.Max(1,Width-5),Math.Max(1,Height-5)),6,1f);
        }
    }

    internal sealed class SlimScroll : Control, IMessageFilter
    {
        private readonly RichTextBox _box;
        // Колесо в WinForms получает только контрол с фокусом — поэтому ловим его фильтром
        private static readonly System.Collections.Generic.List<SlimScroll> All = new System.Collections.Generic.List<SlimScroll>();
        private static bool _wheelFilterOn;
        private bool _drag;
        private int _dragY;
        public SlimScroll(RichTextBox box)
        {
            _box = box; Width = 5; DoubleBuffered = true; Cursor = Cursors.Hand;
            All.Add(this);
            Disposed += delegate { All.Remove(this); };
            if (!_wheelFilterOn) { _wheelFilterOn = true; Application.AddMessageFilter(this); }
            SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.OptimizedDoubleBuffer,true);
            BackColor = Color.Transparent;
            _box.TextChanged += delegate { Invalidate(); };
            _box.Resize += delegate { Invalidate(); };
            _box.MouseWheel += delegate(object s, MouseEventArgs e)
            {
                // без ScrollBars колесо само не крутит: прокручиваем вручную на 3 строки за щелчок
                SendScroll((e.Delta > 0 ? -1 : 1) * _box.Font.Height * 3);
            };
            _box.VScroll += delegate { Invalidate(); };
        }
        /// <summary>Крутит список под курсором, даже если фокус в другом поле.</summary>
        public bool PreFilterMessage(ref Message m) { return WheelFilter(ref m); }

        private static bool WheelFilter(ref Message m)
        {
            if (m.Msg != 0x020A) return false; // WM_MOUSEWHEEL
            long lp = (long)m.LParam.ToInt64();
            Point screen = new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF)));
            int delta = unchecked((short)((long)m.WParam.ToInt64() >> 16));
            foreach (SlimScroll s in All)
            {
                if (s._box == null || s._box.IsDisposed || !s._box.IsHandleCreated) continue;
                if (!s.Visible || !s._box.Visible) continue;   // скрытая страница не должна ловить колесо
                Point p = s._box.PointToClient(screen);
                if (p.X < 0 || p.Y < 0 || p.X >= s._box.ClientSize.Width || p.Y >= s._box.ClientSize.Height) continue;
                s.SendScroll((delta > 0 ? -1 : 1) * s._box.Font.Height * 3);
                return true;
            }
            return false;
        }
        private void Metrics(out int thumbH, out int thumbY)
        {
            int lines = Math.Max(1,_box.GetLineFromCharIndex(int.MaxValue)+1);
            int visible = Math.Max(1,_box.ClientSize.Height/Math.Max(1,_box.Font.Height));
            thumbH = lines <= visible ? Height : Math.Max(24,(int)(Height*(visible/(float)lines)));
            int first = _box.GetLineFromCharIndex(_box.GetCharIndexFromPosition(new Point(0,0)));
            int range = Math.Max(1,lines-visible);
            thumbY = lines <= visible ? 0 : (int)((Height-thumbH)*Math.Min(1,first/(float)range));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            int h,y; Metrics(out h,out y); if (h >= Height) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(_drag ? Theme.Accent : Theme.Border)) Theme.Fill(e.Graphics,b,new Rectangle(1,y,Math.Max(2,Width-2),h),2);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); int h,y; Metrics(out h,out y);
            if (e.Y >= y && e.Y <= y+h) { _drag = true; _dragY = e.Y-y; Capture = true; }
            else { int delta = _box.Font.Height*3*(e.Y<y ? -1 : 1); SendScroll(delta); }
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (!_drag) return;
            int h,y; Metrics(out h,out y); float t = (e.Y-_dragY)/(float)Math.Max(1,Height-h);
            int lines = Math.Max(1,_box.GetLineFromCharIndex(int.MaxValue)+1);
            int visible = Math.Max(1,_box.ClientSize.Height/Math.Max(1,_box.Font.Height));
            int target = (int)(t*Math.Max(0,lines-visible));
            int first = _box.GetLineFromCharIndex(_box.GetCharIndexFromPosition(new Point(0,0)));
            SendScroll((target-first)*_box.Font.Height);
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; Capture = false; Invalidate(); }
        private void SendScroll(int delta)
        {
            const int WM_VSCROLL = 0x115; int lines = delta/Math.Max(1,_box.Font.Height);
            int cmd = lines < 0 ? 0 : 1; for (int i=0;i<Math.Abs(lines);i++) SendMessage(_box.Handle,WM_VSCROLL,(IntPtr)cmd,IntPtr.Zero);
            Invalidate();
        }
        /// <summary>Прокрутить бокс в конец и перерисовать ползунок (программный ScrollToCaret его не двигает).</summary>
        public void ScrollToEnd()
        {
            if (_box == null || _box.IsDisposed) return;
            _box.SelectionStart = _box.TextLength;
            _box.ScrollToCaret();
            Invalidate();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd,int msg,IntPtr wParam,IntPtr lParam);
    }

    internal static class Ui
    {
        internal static Label Label(Control parent, string text, Font font, Color color,
            int x, int y, int width, int height, ContentAlignment align)
        {
            var label = new Label { Text = text ?? "", Font = font, ForeColor = color,
                BackColor = Color.Transparent, Location = new Point(x,y), Size = new Size(width,height),
                TextAlign = align, AutoSize = false, UseMnemonic = false };
            parent.Controls.Add(label); return label;
        }

        internal static Label Label(Control parent, string text, Font font, Color color,
            int x, int y, int width, int height)
        {
            return Label(parent,text,font,color,x,y,width,height,ContentAlignment.MiddleLeft);
        }

        internal static Panel Card(Control parent, int x, int y, int width, int height)
        {
            return Card(parent,x,y,width,height,Theme.Panel);
        }

        internal static Panel Card(Control parent, int x, int y, int width, int height, Color fill)
        {
            var card = new Panel { Location = new Point(x,y), Size = new Size(width,height), BackColor = Color.Transparent };
            card.Paint += delegate(object s,PaintEventArgs e) {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                // Прозрачная панель без родительской заливки оставляла чёрные клинья в скруглениях
                Color cardBack = (card.Parent != null && card.Parent.BackColor != Color.Transparent) ? card.Parent.BackColor : Theme.Bg;
                e.Graphics.Clear(cardBack);
                Theme.Card(e.Graphics,new Rectangle(0,0,Math.Max(1,card.Width-1),Math.Max(1,card.Height-1)),fill,Theme.BorderSoft);
            };
            if (parent != null) parent.Controls.Add(card); return card;
        }

        internal static Panel Card(Point location, Size size) { return Card(null, location.X, location.Y, size.Width, size.Height); }

        internal static Label Label(string text, Color color, Font font, Point location, Size size)
        {
            return new Label { Text = text, ForeColor = color, Font = font, Location = location, Size = size, BackColor = Color.Transparent, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        }

        internal static Label Label(Control parent, string text, Color color, Font font, Point location, Size size)
        {
            Label label = Label(text,color,font,location,size);
            parent.Controls.Add(label);
            return label;
        }

    internal static void Header(Control page, string title, string subtitle)
    {
        Label t = Label(page,title,Theme.Title,Theme.Text,24,16,680,38);
        t.Width = TextRenderer.MeasureText(title, Theme.Title).Width + 8;
        Label s = Label(page,subtitle,Theme.Small,Theme.Muted,24,56,688,22);
        // одна строка с многоточием: иначе длинный подзаголовок переносился и наезжал на первую карточку
        s.AutoEllipsis = true;
    }
    }
}

// ── Визуальные компоненты главной: метрики, история и события ────────────────
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed class HealthSample
    {
        internal DateTime At;
        internal int Dc;
        internal int Yt;
        internal int Go;
        internal HealthSample(DateTime at, int dc, int yt, int go) { At = at; Dc = dc; Yt = yt; Go = go; }
        internal int Value(int index) { return index == 0 ? Dc : (index == 1 ? Yt : Go); }
    }

    internal sealed class DashboardEvent
    {
        internal DateTime At;
        internal string Text;
        internal Color Color;
        internal DashboardEvent(DateTime at, string text, Color color) { At = at; Text = text; Color = color; }
    }

    internal sealed class MetricCard : Control
    {
        private string _title = "";
        private string _value = "—";
        private string _detail = "";
        private string _icon = "home";
        private Color _tone = Theme.Accent;

        internal MetricCard(string title, string icon)
        {
            _title = title; _icon = icon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = new Size(164,104);
            AccessibleRole = AccessibleRole.StaticText; AccessibleName = title;
        }

        internal void Set(string value, string detail, Color tone)
        {
            if (_value == value && _detail == detail && _tone == tone) return;
            _value = value ?? "—"; _detail = detail ?? ""; _tone = tone;
            AccessibleDescription = _title + ": " + _value + ". " + _detail;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;

            // Всё считается по фактическим размерам текста: при масштабе 125/150 % шрифты
            // растут, а карточка остаётся той же высоты — прежняя раскладка рисовала значение
            // поверх заголовка и подписи (владелец прислал кропы с наложением).
            var r = new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
            Theme.Card(g,r,Theme.Panel,Theme.BorderSoft);

            int pad = Math.Max(8,(int)(12*scale));
            int icon = Math.Max(14,(int)(15*scale));
            var iconBg = new Rectangle(Width-pad-icon,pad,icon,icon);
            Theme.DrawIcon(g,_icon,iconBg,Theme.Alpha(_tone,190));

            string title = _title.ToUpperInvariant();
            Size titleSize = TextRenderer.MeasureText(title, Theme.Micro);
            int titleH = Math.Max(12,titleSize.Height);
            Size detailSize = TextRenderer.MeasureText(_detail, Theme.Small);
            int detailH = Math.Max(12,detailSize.Height);

            Font valueFont = _value.Length > 7 ? Theme.ValueSm : Theme.Value;
            Size valueSize = TextRenderer.MeasureText(_value, valueFont);
            Size smallSize = TextRenderer.MeasureText(_value, Theme.ValueSm);
            int valueTop = pad + titleH + 2;
            bool showDetail = _detail.Length > 0;
            int detailTop = showDetail ? Height - pad - detailH : Height - pad;
            int valueAvail = detailTop - valueTop - 2;
            // Если значение не помещается вместе с подписью — сначала уступает подпись
            // (она вторична), затем уменьшается шрифт значения. Рисовать текст вне своего
            // прямоугольника нельзя: при 125/150 % это и давало наложение строк.
            if (valueAvail < smallSize.Height && showDetail)
            {
                showDetail = false;
                detailTop = Height - pad;
                valueAvail = detailTop - valueTop;
            }
            if (valueSize.Height > valueAvail && valueFont != Theme.ValueSm)
            {
                valueFont = Theme.ValueSm;
                valueSize = smallSize;
            }
            if (valueSize.Height > valueAvail)
            {
                valueFont = Theme.Small;
                valueSize = TextRenderer.MeasureText(_value, valueFont);
            }
            if (valueAvail < 1) valueAvail = Math.Max(1, Height - valueTop - pad);
            if (showDetail) valueAvail = Math.Min(valueAvail, Math.Max(1, detailTop - valueTop - 2));
            else valueAvail = Math.Min(valueAvail, Math.Max(1, Height - pad - valueTop));

            Theme.DrawText(g,title,Theme.Micro,Theme.Dim,
                new Rectangle(pad, pad-1, Math.Max(16,Width-pad*2-icon-4), titleH),
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            Theme.DrawText(g,_value,valueFont,_tone,
                new Rectangle(pad, valueTop, Math.Max(16,Width-pad*2), Math.Max(1, valueAvail)),
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if (showDetail)
                Theme.DrawText(g,_detail,Theme.Small,Theme.Muted,
                    new Rectangle(pad, Height-pad-detailH, Math.Max(16,Width-pad*2), detailH),
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class LatencyChart : Control
    {
        private readonly List<HealthSample> _samples = new List<HealthSample>();
        private string _empty = "Нет измерений за выбранный период";
        private string _footnote = "";
        private bool _error;
        private int _hoverIndex = -1;
        private static readonly string[] SeriesNames = new string[] { "Discord", "YouTube", "Google" };

        internal LatencyChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = new Size(680,236);
            AccessibleRole = AccessibleRole.Chart; AccessibleName = "График задержек Discord, YouTube и Google";
        }

        private static Color SeriesColor(int index)
        {
            return index == 0 ? Theme.Accent : (index == 1 ? Theme.Info : Theme.Warn);
        }

        internal void SetData(IEnumerable<HealthSample> samples, string footnote)
        {
            _samples.Clear(); if (samples != null) _samples.AddRange(samples);
            _footnote = footnote ?? ""; _error = false;
            _empty = "Нет измерений за выбранный период";
            _hoverIndex = -1;
            Invalidate();
        }

        internal void SetError(string text)
        {
            _samples.Clear(); _empty = text; _error = true; _footnote = "Проверь доступ к health-history.csv"; _hoverIndex = -1; Invalidate();
        }

        private Rectangle PlotRect()
        {
            float u = DeviceDpi / 96f;
            int left = Math.Max(36, (int)(42 * u)), right = Math.Max(12, (int)(16 * u));
            int top = Math.Max(30, (int)(36 * u)), bottom = Math.Max(28, (int)(32 * u));
            return new Rectangle(left, top, Math.Max(10, Width - left - right), Math.Max(10, Height - top - bottom));
        }

        private int IndexAt(int px)
        {
            if (_samples.Count == 0) return -1;
            Rectangle plot = PlotRect();
            if (px < plot.X - 8 || px > plot.Right + 8) return -1;
            float t = (px - plot.X) / (float)Math.Max(1, plot.Width);
            t = Math.Max(0f, Math.Min(1f, t));
            return (int)Math.Round(t * (_samples.Count - 1));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.X);
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
        }

        // Шаг сетки из ряда 1 / 2 / 2.5 / 5 × 10^n: подписи оси — круглые числа, а не 575/1150/1725.
        private static int NiceMax(int value, int ticks)
        {
            if (ticks < 1) ticks = 1;
            double raw = value / (double)ticks;
            double mag = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1e-6, raw))));
            double norm = raw / mag;
            double nice = norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 2.5 ? 2.5 : norm <= 5 ? 5 : 10;
            int step = (int)Math.Ceiling(nice * mag);
            if (step < 1) step = 1;
            return step * ticks;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = DeviceDpi/96f;
            Rectangle plot = PlotRect();
            int left = plot.Left, top = plot.Top;
            DrawLegend(g,u);
            if (_samples.Count == 0)
            {
                Color tone = _error ? Theme.Danger : Theme.Dim;
                Theme.DrawIcon(g,"check",new Rectangle(Width/2-Math.Max(8,(int)(8*u)),Math.Max(top,Height/2-Math.Max(36,(int)(40*u))),Math.Max(16,(int)(16*u)),Math.Max(16,(int)(16*u))),tone);
                Theme.DrawText(g,_empty,Theme.Body,tone,new Rectangle(left,Height/2-Math.Max(8,(int)(12*u)),Math.Max(20,plot.Width),Math.Max(22,(int)(24*u))),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                Theme.DrawText(g,_error ? _footnote : "Включи мониторинг на странице «Проверка» — новые точки появятся после проверки.",Theme.Small,Theme.Dim,
                    new Rectangle(left,Height/2+Math.Max(12,(int)(14*u)),Math.Max(20,plot.Width),Math.Max(32,(int)(36*u))),TextFormatFlags.HorizontalCenter|TextFormatFlags.Top|TextFormatFlags.WordBreak);
                return;
            }

            // Число подписей оси подбирается по высоте графика: при низкой карточке
            // пять подписей налезали друг на друга (жалоба владельца на «ЗАДЕРЖКИ»).
            int labelH = Math.Max(14,(int)(16*u));
            int ticks = Math.Min(5, Math.Max(1, plot.Height / (labelH + 4)));

            // Шкала по устойчивому p95, а не по единственному выбросу: иначе рабочие
            // 200–400 мс сжимались в нижние 15 % высоты. Всё, что выше шкалы, рисуется
            // у верхней границы треугольником, а пик попадает в сноску под графиком.
            var positive = new List<int>();
            int maxAll = 0;
            foreach (HealthSample s in _samples)
                for (int i = 0; i < 3; i++)
                {
                    int v = s.Value(i);
                    if (v < 0) continue;
                    positive.Add(v);
                    if (v > maxAll) maxAll = v;
                }
            int axisMax = 250;
            if (positive.Count > 0)
            {
                positive.Sort();
                int p95 = positive[Math.Min(positive.Count - 1, Math.Max(0, (int)Math.Ceiling(positive.Count * 0.95) - 1))];
                axisMax = NiceMax(Math.Max(200, (int)Math.Ceiling(p95 * 1.15)), ticks);
            }
            int step = Math.Max(1, axisMax / ticks);

            using (var gridPen = new Pen(Theme.BorderSoft,1f))
            using (var axisFont = new Font("Segoe UI",7.5f))
            {
                for (int i=0;i<=ticks;i++)
                {
                    int y = plot.Y+(int)(plot.Height*(float)i/ticks);
                    g.DrawLine(gridPen,plot.X,y,plot.Right,y);
                    string label = ((ticks - i) * step).ToString(CultureInfo.InvariantCulture);
                    Theme.DrawText(g,label,axisFont,Theme.Dim,new Rectangle(0,y-Math.Max(7,(int)(8*u)),Math.Max(30,left-6),labelH),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
                }
            }

            for (int series=0;series<3;series++)
            {
                using (var pen = new Pen(SeriesColor(series),Math.Max(1.35f,1.55f*u))
                { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var brush = new SolidBrush(SeriesColor(series)))
                {
                    bool hasPrev = false; PointF prev = PointF.Empty;
                    for (int i=0;i<_samples.Count;i++)
                    {
                        HealthSample sample = _samples[i];
                        float x = plot.X + plot.Width*(i/(float)Math.Max(1,_samples.Count-1));
                        int value = sample.Value(series);
                        if (value < 0) { hasPrev = false; continue; }
                        bool above = value > axisMax;
                        float y = plot.Bottom - plot.Height*(Math.Min(value,axisMax)/(float)axisMax);
                        var point = new PointF(x,y);
                        if (hasPrev) g.DrawLine(pen,prev,point);
                        else if (!hasPrev) g.FillEllipse(brush,x-2*u,y-2*u,4*u,4*u);
                        if (above) g.FillPolygon(brush, new[] { new PointF(x, plot.Top + 1), new PointF(x - 3.4f*u, plot.Top + 6.5f*u), new PointF(x + 3.4f*u, plot.Top + 6.5f*u) });
                        prev = point; hasPrev = true;
                    }
                }
            }
            // Отказ любой из трёх целей — красная точка у нижней кромки графика.
            using (var failBrush = new SolidBrush(Theme.Danger))
            {
                float r = Math.Max(1.8f, 2f * u);
                for (int i = 0; i < _samples.Count; i++)
                {
                    HealthSample sample = _samples[i];
                    if (sample.Dc >= 0 && sample.Yt >= 0 && sample.Go >= 0) continue;
                    float x = plot.X + plot.Width * (i / (float)Math.Max(1, _samples.Count - 1));
                    g.FillEllipse(failBrush, x - r, plot.Bottom - r * 2.2f, r * 2, r * 2);
                }
            }

            string first = TimeLabel(_samples[0].At);
            string last = TimeLabel(_samples[_samples.Count-1].At);
            int axisY = plot.Bottom+Math.Max(5,(int)(6*u));
            int axisH = Math.Max(14,(int)(16*u));
            int axisMaxW = Math.Max(24, plot.Width/3);
            Size firstSize = TextRenderer.MeasureText(first, Theme.Micro);
            Size lastSize = TextRenderer.MeasureText(last, Theme.Micro);
            int firstW = Math.Min(Math.Max(24, firstSize.Width+4), axisMaxW);
            int lastW = Math.Min(Math.Max(24, lastSize.Width+4), axisMaxW);
            var firstRect = new Rectangle(plot.X, axisY, firstW, axisH);
            var lastRect = new Rectangle(plot.Right - lastW, axisY, lastW, axisH);
            var noteRect = Rectangle.Empty;
            if (!string.IsNullOrEmpty(_footnote))
            {
                // Подпись по центру уступает датам: между краями дат должно остаться место,
                // иначе три текста рисуются друг поверх друга (это тоже было в кадре владельца).
                int noteX = plot.X + firstW + 8;
                int noteRight = plot.Right - lastW - 8;
                int noteWidth = noteRight - noteX;
                if (noteWidth >= Math.Max(60,(int)(80*u)))
                {
                    Size noteSize = TextRenderer.MeasureText(_footnote, Theme.Micro);
                    int noteW = Math.Min(noteSize.Width + 6, noteWidth);
                    noteRect = new Rectangle(noteX + (noteWidth - noteW) / 2, axisY, noteW, axisH);
                }
            }
            // Промежуточные деления времени: только если не пересекаются с подписями и сноской.
            int middleTicks = plot.Width >= (int)(250 * u) && _samples.Count >= 8 ? 2 : 0;
            for (int t = 1; t <= middleTicks; t++)
            {
                int idx = (int)Math.Round(_samples.Count * t / (double)(middleTicks + 1));
                if (idx < 1 || idx >= _samples.Count) continue;
                string text = MiddleLabel(_samples[idx].At);
                if (text.Length == 0) continue;
                Size size = TextRenderer.MeasureText(text, Theme.Micro);
                float x = plot.X + plot.Width * (idx / (float)Math.Max(1, _samples.Count - 1));
                var rect = new Rectangle((int)Math.Round(x - size.Width / 2f) - 2, axisY, size.Width + 4, axisH);
                if (rect.X < plot.X || rect.Right > plot.Right) continue;
                if (rect.IntersectsWith(Rectangle.Inflate(firstRect, 6, 0)) || rect.IntersectsWith(Rectangle.Inflate(lastRect, 6, 0))) continue;
                if (noteRect != Rectangle.Empty && rect.IntersectsWith(Rectangle.Inflate(noteRect, 10, 0))) continue;
                Theme.DrawText(g, text, Theme.Micro, Theme.Dim, rect, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            Theme.DrawText(g,first,Theme.Micro,Theme.Dim,firstRect,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            Theme.DrawText(g,last,Theme.Micro,Theme.Dim,lastRect,TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if (noteRect != Rectangle.Empty)
                Theme.DrawText(g,_footnote,Theme.Micro,Theme.Dim,noteRect,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);

            DrawHover(g, plot, axisMax, u);
        }

        private void DrawHover(Graphics g, Rectangle plot, int axisMax, float u)
        {
            if (_hoverIndex < 0 || _hoverIndex >= _samples.Count) return;
            HealthSample hs = _samples[_hoverIndex];
            float x = plot.X + plot.Width * (_hoverIndex / (float)Math.Max(1, _samples.Count - 1));
            using (var pen = new Pen(Theme.Alpha(Theme.Text, 70), 1f)) g.DrawLine(pen, x, plot.Top, x, plot.Bottom);
            for (int i = 0; i < 3; i++)
            {
                int v = hs.Value(i);
                if (v < 0) continue;
                float y = plot.Bottom - plot.Height * (Math.Min(v, axisMax) / (float)axisMax);
                using (var b = new SolidBrush(Theme.Panel)) g.FillEllipse(b, x - 4.5f * u, y - 4.5f * u, 9f * u, 9f * u);
                using (var b = new SolidBrush(SeriesColor(i))) g.FillEllipse(b, x - 3f * u, y - 3f * u, 6f * u, 6f * u);
            }
            string head = hs.At == DateTime.MinValue ? "" : (hs.At.Date == DateTime.Today ? hs.At.ToString("HH:mm") : hs.At.ToString("dd.MM HH:mm"));
            string[] lines = new string[3];
            int boxText = 0, lineH = 0;
            for (int i = 0; i < 3; i++)
            {
                int v = hs.Value(i);
                lines[i] = SeriesNames[i] + "  " + (v < 0 ? "нет ответа" : v + " мс");
                Size sz = TextRenderer.MeasureText(lines[i], Theme.Small);
                if (sz.Width > boxText) boxText = sz.Width;
                if (sz.Height > lineH) lineH = sz.Height;
            }
            Size headSize = head.Length > 0 ? TextRenderer.MeasureText(head, Theme.Micro) : Size.Empty;
            int count = head.Length > 0 ? 4 : 3;
            int padX = Math.Max(6, (int)(8 * u)), padY = Math.Max(4, (int)(5 * u));
            int boxW = Math.Max(boxText, headSize.Width) + padX * 2;
            int boxH = padY * 2 + lineH * count;
            int bx = (int)Math.Round(x) + (int)(10 * u);
            if (bx + boxW > Width - 2) bx = (int)Math.Round(x) - (int)(10 * u) - boxW;
            if (bx < 2) bx = 2;
            int by = plot.Top + (int)(2 * u);
            var box = new Rectangle(bx, by, boxW, boxH);
            using (var bg = new SolidBrush(Theme.Alpha(Theme.PanelHi, 246))) Theme.Fill(g, bg, box, 6);
            Theme.Stroke(g, Theme.Border, box, 6, 1f);
            int ty = by + padY;
            if (head.Length > 0)
            {
                Theme.DrawText(g, head, Theme.Micro, Theme.Dim, new Rectangle(bx + padX, ty, boxW - padX * 2, lineH), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                ty += lineH;
            }
            for (int i = 0; i < 3; i++)
            {
                Color c = hs.Value(i) < 0 ? Theme.Danger : SeriesColor(i);
                Theme.DrawText(g, lines[i], Theme.Small, c, new Rectangle(bx + padX, ty, boxW - padX * 2, lineH), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                ty += lineH;
            }
        }

        private void DrawLegend(Graphics g, float u)
        {
            int x = Math.Max(10,(int)(13*u));
            int y = Math.Max(4,(int)(5*u));
            int rowH = Math.Max(16,(int)(18*u));
            int right = Width - Math.Max(8,(int)(12*u));
            // «мс» всегда справа; легенда и «нет ответа» уступают ему место, а не наоборот.
            Size unitSize = TextRenderer.MeasureText("мс", Theme.Micro);
            int unitW = unitSize.Width + 4;
            Theme.DrawText(g,"мс",Theme.Micro,Theme.Dim,new Rectangle(right-unitW,y,unitW,rowH),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
            int limit = right - unitW - (int)(8*u);
            for (int i=0;i<3;i++)
            {
                Size size = TextRenderer.MeasureText(SeriesNames[i], Theme.Small);
                int blockW = (int)(18*u) + size.Width;
                if (x + blockW > limit) break;
                using (var pen = new Pen(SeriesColor(i),Math.Max(1.5f,2*u))) g.DrawLine(pen,x,y+7*u,x+12*u,y+7*u);
                Theme.DrawText(g,SeriesNames[i],Theme.Small,Theme.Muted,new Rectangle(x+(int)(18*u),y,size.Width+4,rowH),TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
                x += blockW + (int)(12*u);
            }
            Size failSize = TextRenderer.MeasureText("нет ответа", Theme.Micro);
            int failW = (int)(10*u) + failSize.Width;
            if (x + failW <= limit)
            {
                using (var b = new SolidBrush(Theme.Danger)) g.FillEllipse(b, x + 1*u, y + rowH/2f - 2.5f*u, 5*u, 5*u);
                Theme.DrawText(g,"нет ответа",Theme.Micro,Theme.Dim,new Rectangle(x+(int)(10*u),y,failSize.Width+4,rowH),TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
            }
        }

        private static string TimeLabel(DateTime at)
        {
            if (at == DateTime.MinValue) return "старые записи";
            DateTime local = at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
            return local.Date == DateTime.Today ? local.ToString("HH:mm") : local.ToString("dd.MM HH:mm");
        }

        private static string MiddleLabel(DateTime at)
        {
            if (at == DateTime.MinValue) return "";
            DateTime local = at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
            return local.Date == DateTime.Today ? local.ToString("HH:mm") : local.ToString("dd.MM");
        }
    }

    internal sealed class EventFeed : Control
    {
        private readonly List<DashboardEvent> _items = new List<DashboardEvent>();
        internal EventFeed()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor,true);
            BackColor = Color.Transparent; Size = new Size(680,150);
            AccessibleRole = AccessibleRole.List; AccessibleName = "Последние события";
        }
        internal void SetItems(IEnumerable<DashboardEvent> items)
        {
            _items.Clear(); if (items != null) _items.AddRange(items); Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; float u = DeviceDpi/96f;
            if (_items.Count == 0)
            {
                Theme.DrawText(g,"Событий пока нет",Theme.Body,Theme.Muted,new Rectangle(0,0,Width,Math.Max(30,(int)(34*u))),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                Theme.DrawText(g,"Здесь появятся запуск, смена стратегии и результаты проверок.",Theme.Small,Theme.Dim,new Rectangle(16,Math.Max(30,(int)(34*u)),Math.Max(20,Width-32),Math.Max(32,(int)(36*u))),TextFormatFlags.HorizontalCenter|TextFormatFlags.Top|TextFormatFlags.WordBreak);
                return;
            }
            int rows = Math.Min(5,_items.Count);
            int gap = Math.Max(2,(int)(3*u));
            int timeW = Math.Max(38,(int)(40*u));
            int dotX = timeW + Math.Max(6,(int)(8*u));
            int textLeft = dotX + Math.Max(10,(int)(12*u));
            int textWidth = Math.Max(20, Width - textLeft);
            int lineH = TextRenderer.MeasureText("Ая", Theme.Small).Height;
            int maxRowText = lineH * 2;
            int y = 0;
            for (int i=0;i<rows;i++)
            {
                DashboardEvent item = _items[i];
                Size wrapped = TextRenderer.MeasureText(item.Text, Theme.Small, new Size(textWidth, Math.Max(200,Height)), TextFormatFlags.WordBreak);
                int rowH = Math.Max(Math.Max(22,(int)(24*u)), Math.Min(wrapped.Height, maxRowText) + 4);
                if (i > 0 && y + rowH > Height) break;
                if (i > 0) using (var pen = new Pen(Theme.BorderSoft,1)) g.DrawLine(pen,0,y-gap/2,Width,y-gap/2);
                string stamp = item.At == DateTime.MinValue ? "—" : (item.At.Date == DateTime.Today ? item.At.ToString("HH:mm") : item.At.ToString("dd.MM"));
                Theme.DrawText(g,stamp,Theme.Mono,Theme.Dim,new Rectangle(0,y,timeW,rowH),TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
                using (var brush = new SolidBrush(item.Color)) g.FillEllipse(brush,dotX,y+rowH/2-Math.Max(2,(int)(3*u)),Math.Max(5,(int)(6*u)),Math.Max(5,(int)(6*u)));
                // Многострочное событие центрировать нельзя: строка вылезала за свою
                // полосу и наезжала на соседнюю (наложения на снимке владельца).
                bool multi = wrapped.Height > lineH + 2;
                TextFormatFlags flags = TextFormatFlags.Left|TextFormatFlags.EndEllipsis;
                flags |= multi ? TextFormatFlags.Top : TextFormatFlags.VerticalCenter;
                flags |= TextFormatFlags.WordBreak;
                Theme.DrawText(g,item.Text,Theme.Small,Theme.Text,new Rectangle(textLeft,y,textWidth,rowH),flags);
                y += rowH + gap;
            }
        }
    }
}

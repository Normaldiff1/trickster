// ── Trickster · дизайн-система ───────────────────────────────────────────────
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Trickster
{
    internal static class Theme
    {
        internal static Color AccentHi = Color.FromArgb(255, 196, 107);
        internal static Color OnAccent = Color.FromArgb(26, 18, 6);
        internal static Color BorderFocus { get { return Accent; } }

        // Тёмная тема «Поток»: графит #0A0C0F, янтарный акцент #FFB454, холодные статусы.
        internal static Color Shell      = Color.FromArgb(10, 12, 15);
        internal static Color Bg         = Color.FromArgb(10, 12, 15);
        internal static Color Sidebar    = Color.FromArgb(12, 15, 19);
        internal static Color Panel      = Color.FromArgb(15, 19, 24);
        internal static Color PanelHi    = Color.FromArgb(22, 28, 35);
        internal static Color Field      = Color.FromArgb(11, 14, 18);
        internal static Color Border     = Color.FromArgb(34, 44, 55);
        internal static Color BorderSoft = Color.FromArgb(23, 29, 37);
        internal static Color Text       = Color.FromArgb(230, 234, 240);
        internal static Color Muted      = Color.FromArgb(155, 165, 178);
        internal static Color Dim        = Color.FromArgb(124, 136, 150);   // ≥5:1 на Panel и PanelHi — мелкий текст читается
        internal static Color Accent     = Color.FromArgb(255, 180, 84);
        internal static Color AccentSoft = Color.FromArgb(42, 34, 25);
        internal static Color Info       = Color.FromArgb(107, 214, 242);
        internal static Color Warn       = Color.FromArgb(255, 180, 84);
        internal static Color Danger     = Color.FromArgb(255, 122, 122);
        internal static readonly Color Mint = Color.FromArgb(111, 227, 161);
        internal static readonly Color Cyan = Color.FromArgb(107, 214, 242);
        internal static readonly Color Lavender = Color.FromArgb(185, 166, 255);
        internal static readonly Color Rose = Color.FromArgb(255, 122, 133);
        internal static readonly Color Gold = Color.FromArgb(240, 200, 110);
        // Старые имена остаются точками совместимости для страниц и обработчиков.
        // «Всё хорошо» — всегда мятный, даже если пользователь сменил акцент на розовый.
        internal static Color Ok { get { return Color.FromArgb(111, 227, 161); } }
        internal static Color Err { get { return Danger; } }

        internal static readonly Font Display = new Font("Segoe UI Semibold", 23f, FontStyle.Bold);
        internal static readonly Font Title   = new Font("Segoe UI Semibold", 20f, FontStyle.Bold);
        internal static readonly Font Value   = new Font("Segoe UI Semibold", 18f, FontStyle.Bold);
        internal static readonly Font ValueSm = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold);
        internal static readonly Font Head    = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
        internal static readonly Font Body    = new Font("Segoe UI", 9.5f);
        internal static readonly Font Small   = new Font("Segoe UI", 9f);
        internal static readonly Font Micro   = new Font("Segoe UI", 8.25f);
        internal static readonly Font Mono    = new Font("Consolas", 9f);

        internal static Color Mix(Color a, Color b, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount),
                (int)(a.B + (b.B - a.B) * amount));
        }

        internal static Color Alpha(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);
        }

        /// <summary>
        /// Ставит акцентный цвет и все производные от него: светлый вариант для наведения,
        /// мягкий фон для чипов и цвет текста на заливке. Вызывается страницей настроек;
        /// оттенки не хранятся отдельно, поэтому палитра не может «разъехаться».
        /// </summary>
        internal static void SetAccent(Color baseColor)
        {
            Accent = baseColor;
            AccentHi = Mix(baseColor, Color.White, 0.22f);
            AccentSoft = Mix(baseColor, Bg, 0.84f);
            int lum = (baseColor.R * 299 + baseColor.G * 587 + baseColor.B * 114) / 1000;
            OnAccent = lum > 150 ? Color.FromArgb(26, 18, 6) : Color.FromArgb(250, 252, 251);
        }

        internal static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            if (rad <= 0 || r.Width <= 1 || r.Height <= 1) { p.AddRectangle(r); return p; }
            int d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        internal static void Fill(Graphics g, Brush b, Rectangle r, int rad)
        {
            using (var p = Round(r, rad)) g.FillPath(b, p);
        }

        internal static void Fill(Graphics g, Rectangle r, int rad, Color color)
        {
            using (var b = new SolidBrush(color)) Fill(g, b, r, rad);
        }

        internal static void Stroke(Graphics g, Color c, Rectangle r, int rad, float width)
        {
            using (var p = Round(r, rad))
            using (var pen = new Pen(c, width)) g.DrawPath(pen, p);
        }

        internal static void Stroke(Graphics g, Rectangle r, int rad, Color color, float width)
        {
            Stroke(g, color, r, rad, width);
        }

        internal static void Card(Graphics g, Rectangle r, Color fill, Color border)
        {
            Fill(g, r, 12, fill);
            Stroke(g, border, r, 12, 1f);
        }

        internal static void Card(Graphics g, Rectangle r, int radius, Color fill)
        {
            Fill(g, r, radius, fill);
            Stroke(g, Border, r, radius, 1f);
        }

        internal static void Pill(Graphics g, Rectangle r, Color fill)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(fill)) Fill(g, b, r, r.Height / 2);
        }

        internal static void DrawText(Graphics g, string text, Font font, Color color,
            Rectangle bounds, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text ?? "", font, bounds, color,
                flags | TextFormatFlags.NoPrefix);
        }

        /// <summary>Строка по центру прямоугольника по видимым границам глифов, а не по
        /// advance/line-box: иначе «T» в логотипе уезжает влево-вниз (GDI добавляет padding,
        /// а у заглавной буквы нет нижнего выноса).</summary>
        internal static void DrawGlyphCentered(Graphics g, string text, Font font, Color color, Rectangle box)
        {
            if (string.IsNullOrEmpty(text) || font == null) return;
            using (var path = new GraphicsPath())
            using (StringFormat sf = StringFormat.GenericTypographic)
            {
                float em = font.SizeInPoints * g.DpiY / 72f;
                path.AddString(text, font.FontFamily, (int)font.Style, em, new PointF(0f, 0f), sf);
                RectangleF b = path.GetBounds();
                if (b.Width <= 0f || b.Height <= 0f) return;
                using (var m = new Matrix())
                {
                    m.Translate(box.X + (box.Width - b.Width) / 2f - b.X, box.Y + (box.Height - b.Height) / 2f - b.Y);
                    path.Transform(m);
                    SmoothingMode old = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
                    g.SmoothingMode = old;
                }
            }
        }

        // Маленькие векторные иконки: одинаковый оптический размер, без внешних шрифтов.
        internal static void DrawIcon(Graphics g, string key, Rectangle bounds, Color color)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = Math.Max(0.75f, bounds.Width / 16f);
            int x = bounds.X, y = bounds.Y;
            using (var pen = new Pen(color, Math.Max(1.15f, 1.25f * u))
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch ((key ?? "").ToLowerInvariant())
                {
                    case "home":
                        g.DrawLines(pen, new[] { new PointF(x+1*u,y+8*u), new PointF(x+8*u,y+2*u), new PointF(x+15*u,y+8*u) });
                        g.DrawLines(pen, new[] { new PointF(x+3*u,y+7*u), new PointF(x+3*u,y+15*u), new PointF(x+13*u,y+15*u), new PointF(x+13*u,y+7*u) });
                        g.DrawLine(pen, x+7*u, y+15*u, x+7*u, y+10*u); g.DrawLine(pen, x+7*u, y+10*u, x+10*u, y+10*u); g.DrawLine(pen, x+10*u, y+10*u, x+10*u, y+15*u);
                        break;
                    case "flow":
                        g.DrawLine(pen, x + 2 * u, y + 8 * u, x + 12 * u, y + 8 * u);
                        g.DrawEllipse(pen, x + 13 * u, y + 6.6f * u, 2.8f * u, 2.8f * u);
                        g.DrawLine(pen, x + 4 * u, y + 16 * u, x + 14 * u, y + 16 * u);
                        g.DrawEllipse(pen, x + 1.2f * u, y + 14.6f * u, 2.8f * u, 2.8f * u);
                        break;
                    case "lab":
                        // колба: горлышко, стенки и пузырёк
                        g.DrawLine(pen, x + 6 * u, y + 2 * u, x + 10 * u, y + 2 * u);
                        g.DrawLines(pen, new[] { new PointF(x+6.5f*u, y+2*u), new PointF(x+6.5f*u, y+6*u), new PointF(x+2.5f*u, y+13*u),
                            new PointF(x+3.6f*u, y+14.5f*u), new PointF(x+12.4f*u, y+14.5f*u), new PointF(x+13.5f*u, y+13*u),
                            new PointF(x+9.5f*u, y+6*u), new PointF(x+9.5f*u, y+2*u) });
                        g.DrawEllipse(pen, x+6.4f*u, y+9.6f*u, 1.6f*u, 1.6f*u);
                        g.DrawEllipse(pen, x+8.8f*u, y+11.2f*u, 1.1f*u, 1.1f*u);
                        break;
                    case "strategies":
                        g.DrawLines(pen, new[] { new PointF(x+1*u,y+6*u), new PointF(x+8*u,y+2*u), new PointF(x+15*u,y+6*u), new PointF(x+8*u,y+10*u), new PointF(x+1*u,y+6*u) });
                        g.DrawLines(pen, new[] { new PointF(x+2*u,y+10*u), new PointF(x+8*u,y+14*u), new PointF(x+14*u,y+10*u) });
                        break;
                    case "bench":
                        g.DrawArc(pen, x+2*u, y+3*u, 12*u, 12*u, 150, 240);
                        g.DrawLine(pen, x+8*u, y+10*u, x+12*u, y+5*u);
                        g.DrawLine(pen, x+4*u, y+15*u, x+12*u, y+15*u);
                        break;
                    case "custom":
                    case "settings":
                        for (int i = 0; i < 3; i++) {
                            float yy = y + (4 + i * 4) * u;
                            g.DrawLine(pen, x+2*u, yy, x+14*u, yy);
                            float xx = x + (i == 0 ? 5 : i == 1 ? 11 : 7) * u;
                            g.DrawEllipse(pen, xx-1.3f*u, yy-1.3f*u, 2.6f*u, 2.6f*u);
                        }
                        break;
                    case "lists":
                    case "log":
                        for (int i = 0; i < 3; i++) {
                            float yy = y + (4 + i * 4) * u;
                            g.DrawEllipse(pen, x+1.5f*u, yy-0.8f*u, 1.6f*u, 1.6f*u);
                            g.DrawLine(pen, x+5*u, yy, x+14*u, yy);
                        }
                        break;
                    case "game":
                        for (int yy = 0; yy < 2; yy++) for (int xx = 0; xx < 2; xx++)
                            g.DrawRectangle(pen, x+(2+xx*7)*u, y+(2+yy*7)*u, 5*u, 5*u);
                        break;
                    case "check":
                        g.DrawLines(pen, new[] { new PointF(x+1*u,y+9*u), new PointF(x+5*u,y+9*u), new PointF(x+7*u,y+4*u), new PointF(x+10*u,y+13*u), new PointF(x+12*u,y+9*u), new PointF(x+15*u,y+9*u) });
                        break;
                    case "profiles":
                        g.DrawEllipse(pen, x+5*u, y+1*u, 6*u, 6*u);
                        g.DrawArc(pen, x+2*u, y+8*u, 12*u, 10*u, 180, 180);
                        break;
                    case "engine":
                        g.DrawRectangle(pen, x+3*u, y+3*u, 10*u, 10*u);
                        g.DrawRectangle(pen, x+6*u, y+6*u, 4*u, 4*u);
                        g.DrawLine(pen, x+5*u,y+1*u,x+5*u,y+3*u); g.DrawLine(pen,x+11*u,y+1*u,x+11*u,y+3*u);
                        g.DrawLine(pen, x+5*u,y+13*u,x+5*u,y+15*u); g.DrawLine(pen,x+11*u,y+13*u,x+11*u,y+15*u);
                        g.DrawLine(pen, x+1*u,y+5*u,x+3*u,y+5*u); g.DrawLine(pen,x+1*u,y+11*u,x+3*u,y+11*u);
                        g.DrawLine(pen, x+13*u,y+5*u,x+15*u,y+5*u); g.DrawLine(pen,x+13*u,y+11*u,x+15*u,y+11*u);
                        break;
                    case "diag":
                        g.DrawEllipse(pen, x+1*u, y+1*u, 10*u, 10*u);
                        g.DrawLine(pen, x+9*u, y+10*u, x+15*u, y+15*u);
                        g.DrawLine(pen, x+4*u, y+6*u, x+8*u, y+6*u); g.DrawLine(pen, x+6*u,y+4*u,x+6*u,y+8*u);
                        break;
                    case "help":
                        g.DrawEllipse(pen, x+1*u, y+1*u, 14*u, 14*u);
                        g.DrawLine(pen, x+5.5f*u, y+6*u, x+8*u, y+4.5f*u);
                        g.DrawLine(pen, x+8*u, y+4.5f*u, x+10.5f*u, y+6*u);
                        g.DrawLine(pen, x+10.5f*u, y+6*u, x+8*u, y+9*u);
                        g.DrawLine(pen, x+8*u, y+9*u, x+8*u, y+10.5f*u);
                        g.DrawEllipse(pen, x+7.3f*u, y+12*u, 1.4f*u, 1.4f*u);
                        break;
                    case "about":
                        g.DrawEllipse(pen, x+1*u, y+1*u, 14*u, 14*u);
                        g.DrawLine(pen, x+8*u, y+7*u, x+8*u, y+12*u);
                        g.DrawEllipse(pen, x+7.3f*u, y+4*u, 1.4f*u, 1.4f*u);
                        break;
                    case "warn":
                        g.DrawLines(pen, new[] { new PointF(x+8*u, y+2.2f*u), new PointF(x+14.6f*u, y+13.6f*u), new PointF(x+1.4f*u, y+13.6f*u), new PointF(x+8*u, y+2.2f*u) });
                        g.DrawLine(pen, x+8*u, y+6.4f*u, x+8*u, y+9.6f*u);
                        g.DrawEllipse(pen, x+7.3f*u, y+11.1f*u, 1.4f*u, 1.4f*u);
                        break;
                    case "shield":
                        g.DrawLines(pen, new[] { new PointF(x+8*u, y+1.4f*u), new PointF(x+13.4f*u, y+3.4f*u), new PointF(x+13.4f*u, y+7.6f*u),
                            new PointF(x+12.2f*u, y+10.8f*u), new PointF(x+8*u, y+14.4f*u), new PointF(x+3.8f*u, y+10.8f*u), new PointF(x+2.6f*u, y+7.6f*u),
                            new PointF(x+2.6f*u, y+3.4f*u), new PointF(x+8*u, y+1.4f*u) });
                        g.DrawLines(pen, new[] { new PointF(x+5.6f*u, y+7.9f*u), new PointF(x+7.4f*u, y+9.7f*u), new PointF(x+10.6f*u, y+6.2f*u) });
                        break;
                    case "hotspot":
                        // Wi-Fi как в Windows: три жирные дуги и залитая точка
                        using (var wifiPen = new Pen(color, Math.Max(1.4f, 1.6f * u))
                        { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.DrawArc(wifiPen, x + 0.65f * u, y + 3.15f * u, 14.7f * u, 14.7f * u, 216, 108);
                            g.DrawArc(wifiPen, x + 3.45f * u, y + 5.95f * u, 9.1f * u, 9.1f * u, 208, 124);
                            g.DrawArc(wifiPen, x + 6.05f * u, y + 8.55f * u, 3.9f * u, 3.9f * u, 204, 132);
                        }
                        using (var wifiDot = new SolidBrush(color))
                            g.FillEllipse(wifiDot, x + 6.7f * u, y + 10.85f * u, 2.6f * u, 2.6f * u);
                        break;
                    case "clock":
                        g.DrawEllipse(pen, x+1.5f*u, y+1.5f*u, 13f*u, 13f*u);
                        g.DrawLine(pen, x+8f*u, y+4.6f*u, x+8f*u, y+8.2f*u);
                        g.DrawLine(pen, x+8f*u, y+8.2f*u, x+10.8f*u, y+9.8f*u);
                        break;
                    default:
                        g.DrawEllipse(pen, x+3*u, y+3*u, 10*u, 10*u);
                        break;
                }
            }
            g.SmoothingMode = old;
        }
    }
}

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

    // ---------------------------------------------------------------- форма

    /// <summary>Подсказка при наведении в стиле программы.</summary>
    internal sealed class HintForm : Form
    {
        private string _text = "";

        public HintForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // TopMost не ставим: SetWindowPos(HWND_TOPMOST) будит окно и главная форма
            // получает WM_NCACTIVATE(0)/WM_ACTIVATE(0) → RefreshChrome → Invalidate(true) → мерцание.
            // Поверх владельца подсказку держит Owner (см. ShowPending).
            BackColor = Theme.PanelHi;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public void ShowHint(string text, Point screenPoint, int maxWidth)
        {
            _text = text ?? "";
            Size raw = TextRenderer.MeasureText(_text, Theme.Small,
                new Size(maxWidth - 20, 2000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            ClientSize = new Size(Math.Max(120, raw.Width + 20), raw.Height + 16);

            Rectangle wa = Screen.FromPoint(screenPoint).WorkingArea;
            int x = screenPoint.X + 16;
            int y = screenPoint.Y + 20;
            if (x + Width > wa.Right - 8) x = screenPoint.X - Width - 12;
            if (y + Height > wa.Bottom - 8) y = screenPoint.Y - Height - 12;
            if (x < wa.Left + 8) x = wa.Left + 8;
            if (y < wa.Top + 8) y = wa.Top + 8;
            Location = new Point(x, y);

            Invalidate();
            Show();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.Fill(g, new Rectangle(0, 0, Width, Height), 9, Theme.PanelHi);
            Theme.Stroke(g, new Rectangle(0, 0, Width - 1, Height - 1), 9, Theme.Border, 1f);
            TextRenderer.DrawText(g, _text, Theme.Small, new Rectangle(10, 8, Width - 20, Height - 16), Theme.Text,
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        }
    }

    /// <summary>Общий менеджер подсказок: показывается через 450 мс после наведения.</summary>
    internal static class Hints
    {
        private static HintForm _form;
        private static Control _owner;
        private static string _pending;
        private static readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();

        static Hints()
        {
            _timer.Interval = 450;
            _timer.Tick += delegate
            {
                _timer.Stop();
                ShowPending();
            };
        }

        public static void Attach(Control c, string text)
        {
            if (c == null || string.IsNullOrEmpty(text)) return;
            if (string.IsNullOrEmpty(c.AccessibleDescription)) c.AccessibleDescription = text;

            c.MouseEnter += delegate
            {
                _owner = c;
                _pending = text;
                _timer.Stop();
                _timer.Start();
            };
            c.MouseLeave += delegate
            {
                _timer.Stop();
                Hide();
            };
            c.MouseDown += delegate { _timer.Stop(); Hide(); };
        }

        private static void ShowPending()
        {
            if (_owner == null || _owner.IsDisposed || _pending == null) return;
            if (!_owner.Visible) return;
            // курсор всё ещё над контролом?
            Rectangle screenRect = _owner.RectangleToScreen(_owner.ClientRectangle);
            if (!screenRect.Contains(Cursor.Position)) return;

            if (_form == null || _form.IsDisposed) _form = new HintForm();
            Form ownerForm = _owner.FindForm();
            if (ownerForm != null) _form.Owner = ownerForm;
            _form.ShowHint(_pending, new Point(screenRect.Left + 12, screenRect.Bottom), 340);
        }

        public static void Hide()
        {
            _timer.Stop();
            if (_form != null && !_form.IsDisposed) _form.Hide();
        }
    }
}

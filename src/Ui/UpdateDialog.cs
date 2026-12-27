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

    /// <summary>Окно «доступно обновление» в стиле программы.</summary>
    internal sealed class UpdateDialog : Form
    {
        public bool Accepted;

        private readonly Label _lbl;
        private readonly RichTextBox _body;

        public UpdateDialog(string installed, string latest, string changelog)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(560, 400);
            BackColor = Theme.Shell;
            Font = Theme.Body;
            DoubleBuffered = true;

            _lbl = new Label();
            _lbl.AutoSize = false;
            _lbl.Location = new Point(28, 66);
            _lbl.Size = new Size(504, 22);
            _lbl.ForeColor = Theme.Muted;
            _lbl.Font = Theme.Small;
            _lbl.BackColor = Theme.Shell;
            _lbl.Text = "Установлено: " + installed + "   →   новая: " + latest;
            Controls.Add(_lbl);

            _body = new RichTextBox();
            _body.AccessibleName = "Описание обновления";
            _body.Location = new Point(28, 96);
            _body.Size = new Size(504, 200);
            _body.ReadOnly = true;
            _body.BorderStyle = BorderStyle.None;
            _body.BackColor = Theme.Field;
            _body.ForeColor = Theme.Text;
            _body.Font = Theme.Small;
            _body.WordWrap = true;
            _body.Text = string.IsNullOrEmpty(changelog)
                ? "Описание изменений недоступно.\n\nСкачать: " + string.Format(Updater.ReleasePage, latest)
                : changelog;
            Controls.Add(_body);

            SlimScroll sc = new SlimScroll(_body);
            sc.Location = new Point(536, 96);
            sc.Height = 200;
            _body.ScrollBars = RichTextBoxScrollBars.None;
            Controls.Add(sc);

            AccentButton ok = new AccentButton("Обновить сейчас");
            ok.Primary = true;
            ok.Location = new Point(28, 320);
            ok.Width = 180;
            ok.Click += delegate { Accepted = true; Close(); };
            Controls.Add(ok);

            AccentButton later = new AccentButton("Позже");
            later.Location = new Point(218, 320);
            later.Width = 110;
            later.Click += delegate { Accepted = false; Close(); };
            Controls.Add(later);

            Label github = new Label();
            github.AutoSize = false;
            github.Location = new Point(28, 366);
            github.Size = new Size(504, 20);
            github.ForeColor = Theme.Dim;
            github.Font = Theme.Small;
            github.BackColor = Theme.Shell;
            github.Cursor = Cursors.Hand;
            github.Text = "Открыть страницу релиза на GitHub →";
            github.Click += delegate
            {
                try { Process.Start(string.Format(Updater.ReleasePage, latest)); } catch { }
            };
            Controls.Add(github);

            MouseDown += DragDown;
            MouseMove += DragMove;
            MouseUp += delegate { _drag = false; };
            _body.MouseDown += DragDown;
            _body.MouseMove += DragMove;
            _body.MouseUp += delegate { _drag = false; };
            _lbl.MouseDown += DragDown;
            _lbl.MouseMove += DragMove;
            _lbl.MouseUp += delegate { _drag = false; };

            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    // AccentButton сам обрабатывает Enter/Space — не перехватываем,
                    // иначе Enter на «Позже» принял бы обновление
                    if (ActiveControl is AccentButton) return;
                    // Enter в теле описания или на скролле ничего не делает:
                    // установка пакета не должна случаться «из текста»
                    if (ActiveControl != null) return;
                    Accepted = true;
                    Close();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    Accepted = false;
                    Close();
                    e.Handled = true;
                }
            };
        }

        private bool _drag;
        private Point _startScreen;
        private Point _startLoc;

        private void DragDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _drag = true;
            _startScreen = Cursor.Position;
            _startLoc = Location;
        }

        private void DragMove(object sender, MouseEventArgs e)
        {
            if (!_drag) return;
            Point p = Cursor.Position;
            Location = new Point(_startLoc.X + (p.X - _startScreen.X), _startLoc.Y + (p.Y - _startScreen.Y));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            using (GraphicsPath p = Theme.Round(new Rectangle(0, 0, Width, Height), 14))
                Region = new Region(p);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Shell)) g.FillRectangle(b, ClientRectangle);

            Theme.Fill(g, new Rectangle(24, 22, 30, 30), 10, Theme.Accent);
            TextRenderer.DrawText(g, "↓", Theme.Head, new Rectangle(24, 22, 30, 30), Theme.OnAccent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "Доступно обновление zapret", Theme.Head,
                new Rectangle(66, 22, 460, 30), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            base.OnPaint(e);
        }
    }
}

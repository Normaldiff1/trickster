using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace Trickster
{
    /// <summary>Разбор вёрстки: границы контролов, выход за страницу, перекрытия соседей и обрезка текста.</summary>
    internal partial class MainForm
    {
        /// <summary>Снять раскладку всех страниц в текст (режим --layoutdump).</summary>
        internal string LayoutDump()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("PAGE-SIZE " + 740 + "x" + 660 + " pad=" + Pad);
            foreach (KeyValuePair<string, Panel> kv in _pages)
            {
                Panel page = kv.Value;
                page.Visible = true;
                page.PerformLayout();
                sb.AppendLine("PAGE " + kv.Key + " " + page.Width + "x" + page.Height);
                DumpContainer(sb, page, page, new Point(0, 0), 1);
            }
            return sb.ToString();
        }

        private static string Describe(Control c)
        {
            string text = "";
            Label lb = c as Label;
            if (lb != null) text = lb.Text;
            Button bt = c as Button;
            if (bt != null) text = bt.Text;
            CheckBox cb = c as CheckBox;
            if (cb != null) text = cb.Text;
            text = text.Replace("\r", " ").Replace("\n", " ");
            if (text.Length > 44) text = text.Substring(0, 44);
            return c.GetType().Name + "|" + text;
        }

        /// <summary>Печатает детей одного контейнера и проверяет соседей: перекрытие и обрезку текста.</summary>
        private static void DumpContainer(StringBuilder sb, Panel page, Control parent, Point offset, int depth)
        {
            string ind = new string(' ', depth * 2);
            parent.PerformLayout();
            List<Rectangle> rects = new List<Rectangle>();
            List<string> names = new List<string>();
            foreach (Control c in parent.Controls)
            {
                // скрытые служебные контролы в раскладке не участвуют
                if (c is Label && !((Label)c).Visible) continue;
                Rectangle abs = new Rectangle(offset.X + c.Left, offset.Y + c.Top, c.Width, c.Height);
                sb.AppendLine(ind + Describe(c) + " " + abs.X + "," + abs.Y + " " + abs.Width + "x" + abs.Height);
                if (abs.Right > page.Width || abs.Bottom > page.Height || abs.Left < 0 || abs.Top < 0)
                {
                    sb.AppendLine(ind + "  !OUTSIDE right=" + (abs.Right - page.Width) + " bottom=" + (abs.Bottom - page.Height));
                }
                Label clip = c as Label;
                if (clip != null && !clip.AutoSize && !string.IsNullOrEmpty(clip.Text))
                {
                    string[] parts = clip.Text.Replace("\r", "").Split('\n');
                    for (int k = 0; k < parts.Length; k++)
                    {
                        Size need = TextRenderer.MeasureText(parts[k], clip.Font);
                        if (need.Width > clip.Width - 2)
                        {
                            sb.AppendLine(ind + "  !CLIPPED строка " + (k + 1) + ": нужно " + need.Width + ", есть " + clip.Width);
                        }
                    }
                }
                for (int i = 0; i < rects.Count; i++)
                {
                    Rectangle x = Rectangle.Intersect(rects[i], abs);
                    if (x.Width < 4 || x.Height < 4) continue;
                    sb.AppendLine(ind + "  !OVERLAP с " + names[i] + " на " + x.Width + "x" + x.Height);
                }
                rects.Add(abs);
                names.Add(Describe(c));
                Panel p = c as Panel;
                if (p != null && p.Controls.Count > 0)
                {
                    DumpContainer(sb, page, p, new Point(abs.X, abs.Y), depth + 1);
                }
            }
        }
    }
}

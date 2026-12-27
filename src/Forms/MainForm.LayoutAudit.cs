using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Trickster
{
    /// <summary>Разбор вёрстки: границы контролов, выход за страницу, перекрытия соседей и обрезка текста.</summary>
    internal partial class MainForm
    {
        // Control.Visible учитывает и предков: на скрытой странице он false у всех подписей.
        // Для разбора вёрстки нужно собственное состояние контрола — внутренний GetState(2).
        private static readonly MethodInfo _controlGetState =
            typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic);

        private static bool OwnVisible(Control c)
        {
            if (_controlGetState == null) return c.Visible;
            try { return (bool)_controlGetState.Invoke(c, new object[] { 2 }); }
            catch { return c.Visible; }
        }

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
                if (c is Label && !OwnVisible(c)) continue;
                Rectangle abs = new Rectangle(offset.X + c.Left, offset.Y + c.Top, c.Width, c.Height);
                sb.AppendLine(ind + Describe(c) + " " + abs.X + "," + abs.Y + " " + abs.Width + "x" + abs.Height);
                if (abs.Right > page.Width || abs.Bottom > page.Height || abs.Left < 0 || abs.Top < 0)
                {
                    sb.AppendLine(ind + "  !OUTSIDE right=" + (abs.Right - page.Width) + " bottom=" + (abs.Bottom - page.Height));
                }
                // ребёнок не должен вылезать за карточку-родителя: иначе текст обрежется её краем
                if (parent != page && (abs.Right > offset.X + parent.Width || abs.Bottom > offset.Y + parent.Height
                    || abs.Left < offset.X || abs.Top < offset.Y))
                {
                    sb.AppendLine(ind + "  !OUTSIDE-PARENT right=" + (abs.Right - offset.X - parent.Width) + " bottom=" + (abs.Bottom - offset.Y - parent.Height)
                        + " left=" + (offset.X - abs.Left) + " top=" + (offset.Y - abs.Top));
                }
                Label clip = c as Label;
                if (clip != null && !clip.AutoSize && !string.IsNullOrEmpty(clip.Text))
                {
                    if (clip.AutoEllipsis)
                    {
                        // с многоточием подпись однострочная: вбок обрезается намеренно, важна только высота строки
                        Size one = TextRenderer.MeasureText(clip.Text, clip.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine);
                        if (one.Height > clip.Height + 2)
                            sb.AppendLine(ind + "  !CLIPPED высота: нужно " + one.Height + ", есть " + clip.Height);
                    }
                    else
                    {
                        // перенос учитываем по фактической ширине: многострочные проверяем по высоте, однострочные — вбок
                        Size need = TextRenderer.MeasureText(clip.Text, clip.Font, new Size(Math.Max(1, clip.Width), 0), TextFormatFlags.WordBreak);
                        if (need.Width > clip.Width + 2)
                            sb.AppendLine(ind + "  !CLIPPED ширина: нужно " + need.Width + ", есть " + clip.Width);
                        else if (need.Height > clip.Height + 2)
                            sb.AppendLine(ind + "  !CLIPPED высота: нужно " + need.Height + ", есть " + clip.Height);
                    }
                }
                // плашка-подсказка поверх пустого поля (напр. «Здесь появится результат») — намеренное перекрытие
                bool overlay = clip != null && clip.BackColor != Color.Transparent;
                if (!overlay)
                {
                    // у однострочной подписи с многоточием реально занимает место только текст, а не вся ширина контрола
                    Rectangle hit = abs;
                    if (clip != null && clip.AutoEllipsis)
                    {
                        int tw = TextRenderer.MeasureText(clip.Text, clip.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine).Width;
                        if (tw + 2 < hit.Width)
                        {
                            hit.Width = tw + 2;
                            if ((clip.TextAlign & (ContentAlignment.TopRight | ContentAlignment.MiddleRight | ContentAlignment.BottomRight)) != 0)
                                hit.X += abs.Width - hit.Width;
                        }
                    }
                    for (int i = 0; i < rects.Count; i++)
                    {
                        Rectangle x = Rectangle.Intersect(rects[i], hit);
                        if (x.Width < 4 || x.Height < 4) continue;
                        sb.AppendLine(ind + "  !OVERLAP с " + names[i] + " на " + x.Width + "x" + x.Height);
                    }
                    rects.Add(hit);
                    names.Add(Describe(c));
                }
                Panel p = c as Panel;
                if (p != null && p.Controls.Count > 0)
                {
                    DumpContainer(sb, page, p, new Point(abs.X, abs.Y), depth + 1);
                }
            }
        }
    }
}

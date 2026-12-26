using System;
using System.Drawing;
using System.Windows.Forms;

namespace Trickster
{
    /// <summary>
    /// Края окна тянем сами: клиентская область занимает всё окно, поэтому над краем
    /// обычно оказывается дочерняя панель, и WM_NCHITTEST до формы не доходит.
    /// Фильтр перехватывает проверку попадания для любого окна приложения.
    /// </summary>
    internal sealed partial class MainForm
    {
        private const int WmNcHitTest = 0x0084;
        private const int EdgeGrip = 6;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WmNcHitTest) return false;
            Control target = Control.FromHandle(m.HWnd);
            if (target == null || target.FindForm() != this) return false;

            long lp = m.LParam.ToInt64();
            Point screen = new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF)));
            Point pt = PointToClient(screen);
            bool left = pt.X <= EdgeGrip, right = pt.X >= ClientSize.Width - EdgeGrip;
            bool top = pt.Y <= EdgeGrip, bottom = pt.Y >= ClientSize.Height - EdgeGrip;
            if (!(left || right || top || bottom)) return false;

            int code;
            if (top && left) code = HTTOPLEFT;
            else if (top && right) code = HTTOPRIGHT;
            else if (bottom && left) code = HTBOTTOMLEFT;
            else if (bottom && right) code = HTBOTTOMRIGHT;
            else if (left) code = HTLEFT;
            else if (right) code = HTRIGHT;
            else if (top) code = HTTOP;
            else code = HTBOTTOM;

            m.Result = (IntPtr)code;
            return true;
        }
    }
}

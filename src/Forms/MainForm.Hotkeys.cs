using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5)
            {
                if (_btnTest != null && _btnTest.Enabled && !_probeRunning)
                {
                    ShowPage("check");
                    RunDpiTest();
                }
                return true;
            }
            if (keyData == (Keys.Control | Keys.S) && _currentPage == "lists")
            {
                SaveCurrentList();
                return true;
            }
            if (keyData == (Keys.Control | Keys.L))
            {
                ShowPage("log");
                return true;
            }
            if (keyData == (Keys.Control | Keys.D))
            {
                ShowPage("diag");
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}

using System;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private void AddFeatureTrayItems(ContextMenuStrip menu)
        {
            ToolStripMenuItem check = new ToolStripMenuItem("Проверить сейчас");
            check.Click += delegate
            {
                RestoreFromTray();
                ShowPage("check");
                if (_btnTest != null && _btnTest.Enabled && !_probeRunning) RunDpiTest();
            };
            ToolStripMenuItem diag = new ToolStripMenuItem("Диагностика");
            diag.Click += delegate
            {
                RestoreFromTray();
                ShowPage("diag");
            };
            menu.Items.Add(check);
            menu.Items.Add(diag);
            menu.Items.Add(new ToolStripSeparator());
        }
    }
}

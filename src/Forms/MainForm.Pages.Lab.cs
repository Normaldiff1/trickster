// ── Trickster · страница «Приёмы» ────────────────────────────────────────────
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private LabView _labView;

        private void BuildLabPage()
        {
            Panel p = NewPage("lab");
            _labView = new LabView();
            _labView.Dock = DockStyle.Fill;
            p.Controls.Add(_labView);
        }
    }
}

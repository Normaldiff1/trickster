using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Trickster
{
    // Проба провайдера: кнопка в карточке результата «Диагностики».
    // Активный сетевой запрос к чужим серверам, поэтому: спрашиваем владельца каждый раз,
    // ничего не меняем, результат пишем в окно и в provider-reports\ (по сети).

    internal sealed partial class MainForm
    {
        private AccentButton _btnProviderProbe;
        private bool _providerProbeRunning;
        private CancellationTokenSource _providerCts;

        private void AddProviderProbeButton(Panel resultCard)
        {
            _btnProviderProbe = new AccentButton("Проба провайдера")
            {
                Size = new Size(170, 28),
                Location = new Point(resultCard.ClientSize.Width - 186, 4),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AccessibleName = "Проба провайдера: что блокируется на текущем подключении"
            };
            _btnProviderProbe.Click += delegate { ConfirmAndRunProviderProbe(); };
            resultCard.Controls.Add(_btnProviderProbe);
            Hints.Attach(_btnProviderProbe, "Системный DNS против DoH, TCP 443 и TLS для 14 доменов; отчёт по текущей сети");
        }

        private void ConfirmAndRunProviderProbe()
        {
            if (_providerProbeRunning) { SetDiagState("проба провайдера уже идёт", Theme.Warn); return; }
            if (_probeRunning || _diagRunning) { SetDiagState("сначала дождись другой проверки", Theme.Warn); return; }
            bool bypassActive = TricksterEngine.Running || (_winws != null && !_winws.HasExited);
            DialogResult answer = MessageBox.Show(this,
                "Проба провайдера проверит 14 доменов: для каждого — системный DNS и DoH (Cloudflare/Google), TCP 443 и TLS с нужным SNI.\n\n" +
                "Это активные сетевые запросы к чужим серверам (DNS и до 14 целевых соединений TCP/TLS на 443 плюс HTTPS-запросы к серверам DoH Cloudflare/Google), не перехват и не изменение трафика. Настройки, списки и движок не меняются.\n\n" +
                (bypassActive ? "Сейчас включён обход — картина будет с обходом, а не «как у провайдера». Для чистой картины останови обход.\n\n" : "") +
                "Отчёт сохранится в папку данных (provider-reports). Продолжить?",
                "Проба провайдера", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            _providerProbeRunning = true;
            if (_btnProviderProbe != null) _btnProviderProbe.Enabled = false;
            _providerCts = new CancellationTokenSource();
            CancellationToken token = _providerCts.Token;
            _diagBox.Clear();
            SetDiagState("проба провайдера: проверяю 14 доменов…", Theme.Warn);
            Append("Проба провайдера: 14 доменов, системный DNS против DoH, TCP 443 и TLS.", Theme.Dim);

            string netKey = NetworkKey() ?? "";
            bool bypassOn = bypassActive;
            string baseDir = _baseDir;

            Task.Factory.StartNew(delegate
            {
                ProviderReport rep = null;
                string failure = null;
                string saved = null;
                try
                {
                    rep = ProviderProbe.Run(ProviderProbe.DefaultHosts, token);
                    rep.NetKey = netKey;
                    rep.BypassOn = bypassOn;
                    string saveWarning;
                    try { saved = SaveProviderReport(baseDir, rep, out saveWarning); failure = saveWarning; }
                    catch (Exception ex) { failure = "отчёт не сохранён: " + ex.GetBaseException().Message; }
                }
                catch (Exception ex) { failure = ex.GetBaseException().Message; }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _providerProbeRunning = false;
                        if (_btnProviderProbe != null) _btnProviderProbe.Enabled = true;
                        if (rep == null)
                        {
                            SetDiagState("проба провайдера не выполнена", Theme.Err);
                            _diagBox.Text = "Ошибка: " + (failure ?? "нет результата");
                            ScrollDiagToEnd();
                            return;
                        }
                        PrintProviderReport(rep, saved, failure);
                        SetDiagState(rep.Cancelled ? "проба провайдера прервана" : "проба провайдера: " + ProviderProbe.Summary(rep), rep.Cancelled ? Theme.Warn : Theme.Ok);
                        Append("Проба провайдера: " + ProviderProbe.Summary(rep) + (saved != null ? " · отчёт: " + saved : ""), Theme.Dim);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private void PrintProviderReport(ProviderReport rep, string saved, string failure)
        {
            _diagBox.SelectionColor = Theme.Accent;
            _diagBox.AppendText("=== Проба провайдера: " + (string.IsNullOrEmpty(rep.NetKey) ? "сеть не определена" : rep.NetKey) + " ===\r\n");
            _diagBox.SelectionColor = Theme.Muted;
            _diagBox.AppendText(rep.When.ToString("yyyy-MM-dd HH:mm:ss") + (rep.BypassOn ? " · обход включён — картина с обходом" : " · обход выключен") + "\r\n");
            foreach (ProviderHostResult h in rep.Hosts)
            {
                _diagBox.SelectionColor = KindColor(h.Kind);
                _diagBox.AppendText(h.Host + "  " + h.Kind + "  ");
                _diagBox.SelectionColor = Theme.Text;
                string detail;
                if (h.Kind == "dns-fail") detail = "DNS: система " + ProviderProbe.JoinIps(h.SystemIps) + " · DoH " + ProviderProbe.JoinIps(h.DohIps);
                else if (h.Kind == "tcp-fail") detail = h.ProbedIp + " · TCP: " + h.TcpError;
                else if (h.Kind == "tls-fail") detail = h.ProbedIp + " · TCP " + h.TcpMs + " мс · TLS: " + h.TlsError;
                else if (h.Kind == "cancelled") detail = "отменено";
                else detail = h.ProbedIp + " · TCP " + h.TcpMs + " мс · TLS " + h.TlsMs + " мс";
                if (h.SystemIps.Length == 0 && h.DohIps.Length > 0 && h.Kind != "dns-fail" && h.Kind != "cancelled") detail += " · системный DNS пуст (адрес из DoH)";
                if (h.SystemIps.Length > 0 && h.DohIps.Length > 0 && !ProviderProbe.SameIps(h.SystemIps, h.DohIps)) detail += " · DNS≠DoH";
                _diagBox.AppendText(detail + "\r\n");
            }
            _diagBox.SelectionColor = Theme.Text;
            _diagBox.AppendText("Итог: " + ProviderProbe.Summary(rep) + "\r\n");
            if (saved != null)
            {
                _diagBox.SelectionColor = Theme.Muted;
                _diagBox.AppendText("Отчёт: " + saved + "\r\n");
            }
            if (failure != null)
            {
                _diagBox.SelectionColor = Theme.Err;
                _diagBox.AppendText(failure + "\r\n");
            }
            _diagBox.SelectionColor = _diagBox.ForeColor;
            ScrollDiagToEnd();
        }

        private static Color KindColor(string kind)
        {
            if (kind == "tls-ok") return Theme.Ok;
            if (kind == "tls-fail" || kind == "tcp-fail") return Theme.Err;
            return Theme.Warn;
        }

        /// <summary>Отчёт по сети: provider-&lt;сеть&gt;-&lt;дата&gt;.md и свежий provider-&lt;сеть&gt;.md.</summary>
        private static string SaveProviderReport(string baseDir, ProviderReport rep, out string warning)
        {
            warning = null;
            string dir = Path.Combine(baseDir, "provider-reports");
            Directory.CreateDirectory(dir);
            string safe = "unknown";
            if (!string.IsNullOrEmpty(rep.NetKey))
            {
                StringBuilder sb = new StringBuilder();
                foreach (char ch in rep.NetKey)
                    sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '.' ? ch : '_');
                safe = sb.ToString();
                if (safe.Length > 60) safe = safe.Substring(0, 60);
            }
            string text = ProviderProbe.BuildMarkdown(rep);
            string file = Path.Combine(dir, "provider-" + safe + "-" + rep.When.ToString("yyyyMMdd-HHmmss") + ".md");
            if (!AtomicWrite(file, text, new UTF8Encoding(false))) throw new IOException("не удалось записать " + file);
            string latest = Path.Combine(dir, "provider-" + safe + ".md");
            if (!AtomicWrite(latest, text, new UTF8Encoding(false))) warning = "свежая копия отчёта не записана: " + latest;
            return file;
        }
    }
}

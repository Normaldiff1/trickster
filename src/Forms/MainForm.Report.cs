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
    internal sealed partial class MainForm
    {
        private bool _logFollow = true;
        private AccentButton _logPause;

        // ---------------------------------------------------------- страница 3

        // ------------------------------------------------------- отчёт и история

        private static string DiagText(DiagResult r)
        {
            if (r == null) return "(диагностика не запускалась)";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== " + r.Host + " ===");
            sb.AppendLine("DNS системы:  " + r.DnsSystem);
            sb.AppendLine("DNS 8.8.8.8:  " + r.DnsPublic);
            sb.AppendLine("DNS DoH:      " + r.DnsDoh);
            sb.AppendLine("TCP 443:      " + (r.TcpOk ? ("ok, " + r.TcpMs + " мс") : ("нет: " + r.TcpError)));
            sb.AppendLine("TLS:          " + (r.TlsOk ? ("ok, " + r.TlsMs + " мс") : ("нет: " + r.TlsError)));
            sb.AppendLine("вердикт:      " + r.Verdict);
            sb.AppendLine("совет:        " + r.Advice);
            return sb.ToString();
        }

        /// <summary>Собрать отчёт для разбора проблем: настройки, диагностика, замеры, лог.</summary>
        private void ExportReport()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Trickster " + Program.AppVersion);
                sb.AppendLine("сформирован: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine();
                sb.AppendLine("движок:           " + (_engineOwn ? (TricksterEngine.Running ? "Трикстер работает" : "Трикстер остановлен") : "не используется"));
                sb.AppendLine("повторы:          " + (_repeatOverride == 0 ? "по умолчанию (2)" : _repeatOverride.ToString()));
                sb.AppendLine("игровой фильтр:   " + (_gameMode == 0
                    ? "выключен"
                    : ("режим " + _gameMode + " · TCP " + GameTcpValue + " · UDP " + GameUdpValue)));
                sb.AppendLine("монитор:          " + (_healthEnabled ? ("вкл, каждые " + _healthEveryMin + " мин") : "выкл"));
                sb.AppendLine("DoH:              " + (_dohEnabled ? "вкл" : "выкл"));
                sb.AppendLine("автопоиск IP:     " + (_autoIp ? "вкл (TLS-проба, hosts)" : "выкл"));
                sb.AppendLine("движок:           " + (TricksterEngine.Running ? ("WinDivert, имитаций " + TricksterEngine.FakeCount) : "не запущен"));
                sb.AppendLine();

                sb.AppendLine("--- диагностика ---");
                sb.AppendLine(DiagText(_lastDiagYt));
                sb.AppendLine(DiagText(_lastDiagDc));
                sb.AppendLine();

                sb.AppendLine("--- замеры (results.txt) ---");
                try { if (File.Exists(ResultsPath)) sb.AppendLine(File.ReadAllText(ResultsPath)); } catch { }
                sb.AppendLine("--- рейтинг (ranking.txt) ---");
                try { if (File.Exists(RankingPath)) sb.AppendLine(File.ReadAllText(RankingPath)); } catch { }
                sb.AppendLine("--- проверенные на этом ПК ---");
                foreach (string v in _verified) sb.AppendLine("  " + v);
                sb.AppendLine();

                sb.AppendLine("--- последние записи журнала ---");
                try
                {
                    if (File.Exists(LogPath))
                    {
                        string[] all = File.ReadAllLines(LogPath);
                        int from = Math.Max(0, all.Length - 200);
                        for (int i = from; i < all.Length; i++) sb.AppendLine(all[i]);
                    }
                }
                catch { }

                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = "Текст (*.txt)|*.txt";
                    dlg.FileName = "Trickster-report-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt";
                    dlg.Title = "Сохранить отчёт";
                    if (dlg.ShowDialog(this) != DialogResult.OK) { Append("Сохранение отчёта отменено.", Theme.Dim); return; }
                    File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(false));
                    Append("Отчёт сохранён: " + dlg.FileName, Theme.Ok);
                    try { Process.Start("notepad.exe", "\"" + dlg.FileName + "\""); } catch { }
                }
            }
            catch (Exception ex)
            {
                Append("Отчёт не сохранён: " + ex.Message, Theme.Err);
            }
        }
        private void BuildLogPage()
        {
            Panel p = NewPage("log");
            Ui.Header(p,"Журнал","События приложения, проверок и движка в одном файле.");
            Panel logCard = Ui.Card(p,Pad,88,704,480);
            Ui.Label(logCard,"ПОСЛЕДНИЕ СОБЫТИЯ",Theme.Micro,Theme.Dim,16,10,150,20);
            _logPause = new AccentButton("Автопрокрутка: вкл") { Size = new Size(150,24), Location = new Point(170,5) };
            _logPause.Click += delegate
            {
                _logFollow = !_logFollow;
                _logPause.Text = _logFollow ? "Автопрокрутка: вкл" : "Автопрокрутка: пауза";
                _logPause.Invalidate();
                if (_logFollow && _log != null) { _log.SelectionStart = _log.TextLength; _log.ScrollToCaret(); }
            };
            logCard.Controls.Add(_logPause);
            _logPause.BringToFront();
            _log = new RichTextBox();
            _log.AccessibleName = "Журнал событий";
            _log.Location = new Point(16,40); _log.Size = new Size(656,424);
            _log.ReadOnly = true; _log.BorderStyle = BorderStyle.None;
            _log.BackColor = Theme.Field; _log.ForeColor = Theme.Text; _log.Font = Theme.Mono;
            // перенос строк: длинные строки журнала больше не обрезаются справа
            _log.WordWrap = true; _log.ScrollBars = RichTextBoxScrollBars.None;
            logCard.Controls.Add(_log);
            SlimScroll sc = new SlimScroll(_log) { Location = new Point(680,40), Size = new Size(6,424) };
            logCard.Controls.Add(sc);
            AccentButton report = new AccentButton("Сохранить отчёт") { Primary = true, Location = new Point(Pad,584), Size = new Size(210,34) };
            report.Click += delegate { ExportReport(); }; p.Controls.Add(report);
            AccentButton openLog = new AccentButton("Открыть файл журнала") { Location = new Point(Pad+222,584), Size = new Size(230,34) };
            openLog.Click += delegate
            {
                try { Process.Start("notepad.exe", "\"" + LogPath + "\""); }
                catch { OpenFolder(_baseDir); }
            }; p.Controls.Add(openLog);
            Label hint = Ui.Label(p,"Отчёт включает диагностику, замеры, рейтинг, настройки и последние строки лога.",Theme.Small,Theme.Dim,Pad,626,704,20);
            AddLogSnapshotTools(logCard);
            // единый ритм: карточка тянется по странице, кнопки и подсказка идут за ней с шагом 16/42
            p.Layout += delegate
            {
                int w = Math.Max(320, p.ClientSize.Width - Pad * 2);
                int h = Math.Max(280, p.ClientSize.Height - 88 - 92);
                logCard.Size = new Size(w, h);
                _log.Height = Math.Max(180, h - 56);
                sc.Height = _log.Height;
                report.Location = new Point(Pad, logCard.Bottom + 16);
                openLog.Location = new Point(Pad + 222, logCard.Bottom + 16);
                hint.Location = new Point(Pad, logCard.Bottom + 58);
                hint.Width = w;
            };
            logCard.Layout += delegate
            {
                int width = Math.Max(180, logCard.ClientSize.Width - 54);
                _log.Width = width; sc.Left = width + 16;
            };
        }

    }
}

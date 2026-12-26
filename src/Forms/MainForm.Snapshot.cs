using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private void AddLogSnapshotTools(Panel card)
        {
            AccentButton copy = new AccentButton("Копировать статус") { Size = new Size(158,24) };
            copy.Click += delegate { CopyBriefStatus(); };
            AccentButton save = new AccentButton("Снимок для поддержки") { Size = new Size(176,24) };
            save.Click += delegate { SaveSnapshot(); };
            card.Controls.Add(copy);
            card.Controls.Add(save);
            card.Layout += delegate
            {
                save.Location = new Point(card.ClientSize.Width-save.Width-16,4);
                copy.Location = new Point(save.Left-copy.Width-8,4);
            };
        }

        private void CopyBriefStatus()
        {
            try
            {
                Clipboard.SetText(BuildBriefStatus());
                Append("Краткий статус скопирован в буфер обмена.", Theme.Ok);
            }
            catch (Exception ex)
            {
                Append("Не удалось скопировать статус: " + ex.Message, Theme.Err);
                MessageBox.Show(this, "Буфер обмена занят другим приложением. Повтори через секунду.\n" + ex.Message,
                    "Trickster", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private string BuildBriefStatus()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Trickster " + Program.AppVersion);
            sb.AppendLine("Время: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            string network = TricksterEngine.LocalNet;
            sb.AppendLine("Сеть: " + (string.IsNullOrEmpty(network) ? "не определена" : network));
            string profile;
            sb.AppendLine("Профиль по сети: " + (!string.IsNullOrEmpty(network) && _netBindings.TryGetValue(network, out profile) ? profile : "не привязан"));
            sb.AppendLine("Движок: " + (TricksterEngine.Running ? "работает" : "остановлен") +
                " · TTL " + _engineTtl + " · целей " + TricksterEngine.TargetCount);
            sb.AppendLine("Состояние: " + (_lblEngineState == null ? "нет данных" : _lblEngineState.Text.Replace("\r", " ").Replace("\n", " ")));
            sb.AppendLine();
            sb.AppendLine("=== engine-tricks.txt ===");
            sb.Append(ReadText(Path.Combine(_baseDir, "engine-tricks.txt")));
            sb.AppendLine();
            sb.AppendLine("=== последние 10 строк журнала ===");
            sb.Append(TailLinesFromText(ReadText(LogPath), 10));
            return sb.ToString();
        }

        private void SaveSnapshot()
        {
            try
            {
                string dir = Path.Combine(_baseDir, "reports");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "trickster-snapshot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                StringBuilder sb = new StringBuilder(BuildBriefStatus());
                sb.AppendLine();
                AppendSnapshotSection(sb, _baseDir, "engine-report.txt", 0);
                AppendSnapshotSection(sb, _baseDir, "engine-tricks.txt", 0);
                AppendSnapshotSection(sb, _baseDir, "engine-fallbacks.csv", 100);
                AppendSnapshotSection(sb, null, LogPath, 200);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Append("Снимок сохранён: " + path, Theme.Ok);
                MessageBox.Show(this, "Снимок сохранён:\n" + path, "Trickster", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Append("Не удалось сохранить снимок: " + ex.Message, Theme.Err);
                MessageBox.Show(this, "Не удалось сохранить снимок: " + ex.Message,
                    "Trickster", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void AppendSnapshotSection(StringBuilder sb, string dir, string name, int tail)
        {
            string path = dir == null ? name : Path.Combine(dir, name);
            sb.AppendLine();
            sb.AppendLine("=== " + Path.GetFileName(name) + (tail > 0 ? " (хвост)" : "") + " ===");
            string text = ReadText(path);
            sb.Append(tail > 0 ? TailLinesFromText(text, tail) : text);
            if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal)) sb.AppendLine();
        }

        private static string ReadText(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "(нет файла)\n";
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true)) return sr.ReadToEnd();
            }
            catch (Exception ex) { return "(не прочитан: " + ex.Message + ")\n"; }
        }

        private static string TailLinesFromText(string text, int count)
        {
            string normalized = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            int end = lines.Length;
            if (end > 0 && lines[end-1].Length == 0) end--;
            int start = Math.Max(0, end-count);
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < end; i++) sb.AppendLine(lines[i]);
            return sb.ToString();
        }
    }
}

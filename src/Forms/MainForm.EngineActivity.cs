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
        private ToggleSwitch _tgHotspot;
        private Label _lblHotspot;
        private bool _hotspotForward;

        private void AttachEngineActivity(Panel status)
        {
            _lblEngineAccept.Font = Theme.Micro;
            _lblEngineAccept.AutoEllipsis = true;
            status.Layout += delegate
            {
                int right = _btnEngineToggle != null ? _btnEngineToggle.Left-12 : status.ClientSize.Width-210;
                _lblEngineAccept.Width = Math.Max(180, right-_lblEngineAccept.Left);
                _lblEngineAccept.Height = Math.Max(26, status.ClientSize.Height-_lblEngineAccept.Top-6);
            };
            UpdateEngineActivity();
        }

        private void UpdateEngineFeatureUi()
        {
            UpdateEngineActivity();
            UpdateEngineTargets();
        }

        private void UpdateEngineActivity()
        {
            if (_lblEngineAccept == null) return;
            string tuning = _autoTuneRunning != 0 || TricksterEngine.Calibrating ? "идёт" : "нет";
            string learning;
            if (!_shadowLearn) learning = "выкл";
            else if (_shadowRunning != 0) learning = "идёт";
            else if (ShadowLearn.ShouldRun(DateTime.Now)) learning = "готово к запуску";
            else learning = "пауза · осталось проб " + ShadowLearn.ProbesLeft(DateTime.Now);
            _lblEngineAccept.Text = "автоподбор: " + tuning + " · обучение: " + learning + " · последний откат: " + LastFallback();
            _lblEngineAccept.ForeColor = EngineFallback.Count == 0 ? Theme.Dim : Theme.Warn;
            if (_tgHotspot != null)
            {
                if (_tgHotspot.On != _hotspotForward)
                {
                    _suppress = true;
                    try { _tgHotspot.On = _hotspotForward; }
                    finally { _suppress = false; }
                }
                if (_lblHotspot != null)
                {
                    _lblHotspot.Text = TricksterEngine.HotspotForwardText();
                    _lblHotspot.ForeColor = _hotspotForward && TricksterEngine.HotspotForwardError != null ? Theme.Warn : Theme.Muted;
                }
            }
            UpdateHotspotStatus();
            // «Поток» тоже держим в курсе: движок мог стартовать/остановиться, пока окно было
            // в трее или открыта другая страница (раньше статус ждал замера здоровья).
            RefreshDashboardLive();
        }

        private string _lastFallbackCache = "нет";
        private DateTime _lastFallbackStamp;
        private bool _lastFallbackReady;

        private string LastFallback()
        {
            string path = Path.Combine(_baseDir, "engine-fallbacks.csv");
            DateTime fileStamp;
            try { fileStamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; }
            catch { fileStamp = DateTime.MinValue; }
            if (_lastFallbackReady && fileStamp == _lastFallbackStamp) return _lastFallbackCache;
            string raw = ReadText(path);
            // Временную ошибку чтения не кэшируем: иначе до следующей записи файла в UI висит «не прочитан».
            if (raw.StartsWith("(не прочитан", StringComparison.Ordinal)) return _lastFallbackCache;
            _lastFallbackStamp = fileStamp;
            _lastFallbackReady = true;
            _lastFallbackCache = "нет";
            string tail = TailLinesFromText(raw, 2).Trim();
            if (tail.Length == 0 || tail == "(нет файла)") return _lastFallbackCache;
            string[] lines = tail.Split('\n');
            string line = lines[lines.Length-1].Trim();
            if (line.StartsWith("time;", StringComparison.Ordinal)) return _lastFallbackCache;
            string[] parts = line.Split(';');
            if (parts.Length < 2) { _lastFallbackCache = line; return _lastFallbackCache; }
            string when = parts[0].Length >= 16 ? parts[0].Substring(5,11) : parts[0];
            _lastFallbackCache = when + " " + Fit(parts[1], 24);
            return _lastFallbackCache;
        }
        private void UpdateEngineTargets()
        {
            if (_engineTtlBox == null) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("режим: fooling=ts, TTL " + (_engineTtl == 0 ? "не изменяется" : _engineTtl.ToString()));
            sb.Append(FormatTrickSnapshot(TricksterEngine.TrickSnapshot(), ReadTrickDates()));
            string[] rating = StrategyMetrics.Snapshot(12);
            if (rating.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("РЕЙТИНГ ПРИЁМОВ (реальные потоки)");
                foreach (string line in rating) sb.AppendLine(line);
            }
            string[] subnets = TricksterEngine.SubnetSnapshot();
            if (subnets.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("АКТИВНЫЕ ПОДСЕТИ");
                foreach (string s in subnets) sb.AppendLine(s);
            }
            _engineTtlBox.Text = sb.ToString();
            _engineTtlBox.Select(0, 0);
            _engineTtlBox.ScrollToCaret();
        }

        private Dictionary<string,string> ReadTrickDates()
        {
            Dictionary<string,string> dates = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            string text = ReadText(Path.Combine(_baseDir, "engine-tricks.txt"));
            foreach (string raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
                AddTrickDate(dates, raw);
            return dates;
        }

        private static void AddTrickDate(Dictionary<string,string> dates, string raw)
        {
            if (raw.Length == 0 || raw.StartsWith("#", StringComparison.Ordinal)) return;
            string[] f = raw.Split('|');
            if (f.Length >= 4 && (f[0] == "host" || f[0] == "net")) dates[f[0]+"|"+f[1]] = f[3];
            else if (f.Length >= 5 && f[0] == "net-host") dates["nh|"+f[1]+"|"+f[2]] = f[4];
        }

        private static string FormatTrickSnapshot(string[] snapshot, Dictionary<string,string> dates)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ХОСТ / СЕТЬ → ПРИЁМ · ДАТА");
            int rows = 0;
            foreach (string s in snapshot)
            {
                string kind, target, trick;
                if (!ParseTrickRow(s, out kind, out target, out trick)) continue;
                string stamp;
                dates.TryGetValue(kind+"|"+target, out stamp);
                string shownTarget = kind == "nh" ? target.Replace('|', '·') : target;
                sb.AppendLine(shownTarget+" → "+trick+" · "+ShortStamp(stamp));
                rows++;
            }
            if (rows == 0) sb.AppendLine("hostfakesplit по умолчанию");
            return sb.ToString();
        }

        private static bool ParseTrickRow(string row, out string kind, out string target, out string trick)
        {
            kind = ""; target = ""; trick = "";
            string body;
            if (row.StartsWith("приём: ", StringComparison.Ordinal)) { kind = "host"; body = row.Substring(7); }
            else if (row.StartsWith("подсеть: ", StringComparison.Ordinal)) { kind = "net"; body = row.Substring(9); }
            else if (row.StartsWith("сеть+хост: ", StringComparison.Ordinal)) { kind = "nh"; body = row.Substring(11); }
            else return false;
            string separator = kind == "nh" ? " = " : " → ";
            int cut = body.LastIndexOf(separator, StringComparison.Ordinal);
            if (cut <= 0) return false;
            target = body.Substring(0,cut);
            trick = body.Substring(cut+separator.Length);
            if (kind == "nh")
            {
                int arrow = target.IndexOf(" → ", StringComparison.Ordinal);
                if (arrow > 0) target = target.Substring(0,arrow)+"|"+target.Substring(arrow+3);
            }
            return target.Length > 0 && trick.Length > 0;
        }

        private static string ShortStamp(string stamp)
        {
            if (string.IsNullOrEmpty(stamp)) return "—";
            return stamp.Length >= 16 ? stamp.Substring(5,11) : Fit(stamp,11);
        }

        private static string Fit(string text, int width)
        {
            string value = text ?? "";
            return value.Length <= width ? value : value.Substring(0,width-1)+"…";
        }
    }
}

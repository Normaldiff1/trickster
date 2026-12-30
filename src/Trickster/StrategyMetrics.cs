using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Trickster
{
    /// <summary>Пассивный рейтинг приёмов по реальным исходам потоков (2.31.10, этап 3 плана 2.31).
    /// Успехи и обрывы копятся с затуханием (полураспад 72 часа), TTFB/скорость/время жизни — EWMA.
    /// Хранится в памяти под StrategyState.Gate и пишется секцией [metrics] в engine-state.txt;
    /// старые версии секцию не знают и откатываются на снимки старых файлов (без потерь).</summary>
    internal static class StrategyMetrics
    {
        internal const int MaxEntries = 4096;
        internal const double HalfLifeSec = 72.0 * 3600.0;
        private const double Alpha = 0.25;
        private const double FloorWeight = 0.02;
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        internal sealed class Metric
        {
            public string Net;
            public string Host;
            public int Trick;
            public double Ok;
            public double Stall;
            public double TtfbMs;
            public double Bps;
            public double LifeMs;
            public double At;
        }

        private static readonly Dictionary<string, Metric> Map = new Dictionary<string, Metric>(StringComparer.OrdinalIgnoreCase);

        internal static double NowSec()
        {
            return (DateTime.UtcNow - Epoch).TotalSeconds;
        }

        private static string Key(string net, string host, int trick)
        {
            return (net ?? "") + "\n" + (host ?? "").Trim().ToLowerInvariant() + "\n" + trick.ToString(CultureInfo.InvariantCulture);
        }

        private static double Weight(Metric m, double now)
        {
            double age = now - m.At;
            if (age <= 0) return 1.0;
            double w = Math.Pow(0.5, age / HalfLifeSec);
            return w < FloorWeight ? FloorWeight : w;
        }

        internal static void Clear()
        {
            lock (StrategyState.Gate)
            {
                Map.Clear();
            }
        }

        internal static void ClearLocked()
        {
            Map.Clear();
        }

        internal static int Count
        {
            get { lock (StrategyState.Gate) return Map.Count; }
        }

        private static void PruneLocked(double now)
        {
            if (Map.Count < MaxEntries) return;
            double cutoff = now - 30.0 * 86400.0;
            List<string> gone = new List<string>();
            foreach (KeyValuePair<string, Metric> kv in Map)
            {
                if (kv.Value.At < cutoff) gone.Add(kv.Key);
            }
            for (int i = 0; i < gone.Count; i++) Map.Remove(gone[i]);
            if (Map.Count < MaxEntries) return;
            string oldestKey = null;
            double oldest = double.MaxValue;
            foreach (KeyValuePair<string, Metric> kv2 in Map)
            {
                if (kv2.Value.At < oldest)
                {
                    oldest = kv2.Value.At;
                    oldestKey = kv2.Key;
                }
            }
            if (oldestKey != null) Map.Remove(oldestKey);
        }

        /// <summary>Записать исход потока: успех (ok) с TTFB/скоростью/временем жизни или обрыв.
        /// Вызывается под любым замком: Gate — лист (порядок Sync → Gate уже принят в движке).</summary>
        internal static void NoteOutcome(string net, string host, int trick, bool ok, double ttfbMs, double bps, double lifeMs)
        {
            if (trick < 0 || host == null) return;
            string h = host.Trim();
            // переводы строк в имени сломали бы построчный формат файла состояния
            if (h.Length == 0 || h.IndexOf('\r') >= 0 || h.IndexOf('\n') >= 0) return;
            string n = net ?? "";
            lock (StrategyState.Gate)
            {
                double now = NowSec();
                string key = Key(n, h, trick);
                Metric m;
                if (!Map.TryGetValue(key, out m))
                {
                    PruneLocked(now);
                    m = new Metric();
                    m.Net = n;
                    m.Host = h.ToLowerInvariant();
                    m.Trick = trick;
                    m.At = now;
                    Map[key] = m;
                }
                double w = Weight(m, now);
                m.Ok *= w;
                m.Stall *= w;
                if (ok)
                {
                    m.Ok += 1.0;
                    if (ttfbMs > 0 && ttfbMs < 60000) m.TtfbMs = m.TtfbMs <= 0 ? ttfbMs : m.TtfbMs + Alpha * (ttfbMs - m.TtfbMs);
                    if (bps > 0) m.Bps = m.Bps <= 0 ? bps : m.Bps + Alpha * (bps - m.Bps);
                    if (lifeMs > 0 && lifeMs < 3600000) m.LifeMs = m.LifeMs <= 0 ? lifeMs : m.LifeMs + Alpha * (lifeMs - m.LifeMs);
                }
                else
                {
                    m.Stall += 1.0;
                }
                m.At = now;
                StrategyState.MarkDirty();
            }
        }

        /// <summary>Оценка приёма на хосте в сети: доля успехов с затуханием (0..1, нет данных — 0.5)
        /// плюс небольшая надбавка за быстрый первый байт и скорость.</summary>
        internal static double Score(string net, string host, int trick)
        {
            lock (StrategyState.Gate)
            {
                return ScoreLocked(net, host, trick, NowSec());
            }
        }

        private static double ScoreLocked(string net, string host, int trick, double now)
        {
            Metric m;
            if (!Map.TryGetValue(Key(net, host, trick), out m)) return 0.5;
            double w = Weight(m, now);
            double ok = m.Ok * w;
            double stall = m.Stall * w;
            double rate = (ok + 0.5) / (ok + stall + 1.0);
            double bonus = 0.0;
            if (m.TtfbMs > 0) bonus += 0.15 / (1.0 + m.TtfbMs / 300.0);
            if (m.Bps > 0) bonus += 0.10 * (m.Bps / (m.Bps + 262144.0));
            return rate + bonus;
        }

        /// <summary>Устойчивая сортировка id по оценке (по убыванию); при равных оценках порядок не меняется.</summary>
        internal static void SortIdsLocked(string net, string host, List<int> ids)
        {
            if (ids == null || ids.Count < 2) return;
            double now = NowSec();
            int n = ids.Count;
            double[] sc = new double[n];
            for (int i = 0; i < n; i++) sc[i] = ScoreLocked(net, host, ids[i], now);
            for (int i = 1; i < n; i++)
            {
                int id = ids[i];
                double s = sc[i];
                int j = i - 1;
                while (j >= 0 && sc[j] < s)
                {
                    ids[j + 1] = ids[j];
                    sc[j + 1] = sc[j];
                    j--;
                }
                ids[j + 1] = id;
                sc[j + 1] = s;
            }
        }

        private static string SpeedText(double bps)
        {
            if (bps < 1048576.0) return ((int)Math.Round(bps / 1024.0)).ToString(CultureInfo.InvariantCulture) + " КБ/с";
            return (bps / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " МБ/с";
        }

        private static string DescribeLocked(Metric m, double now)
        {
            double w = Weight(m, now);
            StringBuilder sb = new StringBuilder();
            sb.Append("успехов ").Append((m.Ok * w).ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(", обрывов ").Append((m.Stall * w).ToString("0.#", CultureInfo.InvariantCulture));
            if (m.TtfbMs > 0) sb.Append(", TTFB ~").Append(((int)Math.Round(m.TtfbMs)).ToString(CultureInfo.InvariantCulture)).Append(" мс");
            if (m.Bps > 0) sb.Append(", ").Append(SpeedText(m.Bps));
            if (m.LifeMs > 0) sb.Append(", жизнь ~").Append(((int)Math.Round(m.LifeMs)).ToString(CultureInfo.InvariantCulture)).Append(" мс");
            return sb.ToString();
        }

        /// <summary>Короткая строка рейтинга для журнала (пусто — данных нет).</summary>
        internal static string Describe(string host, int trick)
        {
            if (host == null) return "";
            lock (StrategyState.Gate)
            {
                Metric m;
                if (!Map.TryGetValue(Key(TricksterEngine.LocalNet ?? "", host, trick), out m)) return "";
                return DescribeLocked(m, NowSec());
            }
        }

        /// <summary>Топ приёмов текущей сети для UI и отчёта движка.</summary>
        internal static string[] Snapshot(int max)
        {
            lock (StrategyState.Gate)
            {
                if (max <= 0 || Map.Count == 0) return new string[0];
                string net = TricksterEngine.LocalNet ?? "";
                double now = NowSec();
                List<Metric> list = new List<Metric>();
                foreach (KeyValuePair<string, Metric> kv in Map)
                {
                    if (string.Equals(kv.Value.Net ?? "", net, StringComparison.OrdinalIgnoreCase)) list.Add(kv.Value);
                }
                list.Sort(delegate(Metric a, Metric b)
                {
                    double sa = ScoreLocked(a.Net, a.Host, a.Trick, now);
                    double sb = ScoreLocked(b.Net, b.Host, b.Trick, now);
                    if (sa > sb) return -1;
                    if (sa < sb) return 1;
                    return b.Ok.CompareTo(a.Ok);
                });
                int n = list.Count < max ? list.Count : max;
                List<string> res = new List<string>(n);
                for (int i = 0; i < n; i++)
                {
                    Metric m = list[i];
                    string line = m.Host + " → " + TricksterEngine.TrickName(m.Trick);
                    string desc = DescribeLocked(m, now);
                    if (desc.Length > 0) line += ": " + desc;
                    res.Add(line);
                }
                return res.ToArray();
            }
        }

        // ===== сохранение в engine-state.txt секцией [metrics] =====

        private static bool ValidDouble(string s)
        {
            double d;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return false;
            return !double.IsNaN(d) && !double.IsInfinity(d) && d >= 0;
        }

        internal static bool ValidLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string[] f = s.Split('|');
            if (f.Length != 9) return false;
            if (f[0].Length == 0 || f[1].Length == 0) return false;
            if (f[1].IndexOf('\r') >= 0 || f[1].IndexOf('\n') >= 0) return false;
            int t;
            if (!int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out t) || t < 0) return false;
            if (!ValidDouble(f[3]) || !ValidDouble(f[4]) || !ValidDouble(f[5]) || !ValidDouble(f[6]) || !ValidDouble(f[7])) return false;
            long at;
            if (!long.TryParse(f[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out at) || at < 0) return false;
            return true;
        }

        internal static void AppendLines(StringBuilder sb)
        {
            lock (StrategyState.Gate)
            {
                foreach (KeyValuePair<string, Metric> kv in Map)
                {
                    Metric m = kv.Value;
                    sb.Append(StrategyState.Esc(m.Net ?? "")).Append('|').Append(StrategyState.Esc(m.Host)).Append('|').Append(m.Trick.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(m.Ok.ToString("0.###", CultureInfo.InvariantCulture)).Append('|')
                      .Append(m.Stall.ToString("0.###", CultureInfo.InvariantCulture)).Append('|')
                      .Append(m.TtfbMs.ToString("0.#", CultureInfo.InvariantCulture)).Append('|')
                      .Append(m.Bps.ToString("0", CultureInfo.InvariantCulture)).Append('|')
                      .Append(m.LifeMs.ToString("0", CultureInfo.InvariantCulture)).Append('|')
                      .Append(((long)Math.Round(m.At)).ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine();
                }
            }
        }

        internal static void ApplyLinesLocked(List<string> lines)
        {
            Map.Clear();
            if (lines == null) return;
            for (int i = 0; i < lines.Count && Map.Count < MaxEntries; i++)
            {
                string[] f = lines[i].Split('|');
                Metric m = new Metric();
                m.Net = StrategyState.Unesc(f[0]);
                m.Host = StrategyState.Unesc(f[1]);
                m.Trick = int.Parse(f[2], CultureInfo.InvariantCulture);
                m.Ok = double.Parse(f[3], CultureInfo.InvariantCulture);
                m.Stall = double.Parse(f[4], CultureInfo.InvariantCulture);
                m.TtfbMs = double.Parse(f[5], CultureInfo.InvariantCulture);
                m.Bps = double.Parse(f[6], CultureInfo.InvariantCulture);
                m.LifeMs = double.Parse(f[7], CultureInfo.InvariantCulture);
                m.At = long.Parse(f[8], CultureInfo.InvariantCulture);
                Map[Key(m.Net, m.Host, m.Trick)] = m;
            }
        }

        // ===== только для selftest =====

        internal static double TtfbForTest(string host, int trick)
        {
            lock (StrategyState.Gate)
            {
                Metric m;
                if (!Map.TryGetValue(Key(TricksterEngine.LocalNet ?? "", host, trick), out m)) return -1;
                return m.TtfbMs;
            }
        }

        internal static void AgeForTest(string net, string host, int trick, double seconds)
        {
            lock (StrategyState.Gate)
            {
                Metric m;
                if (Map.TryGetValue(Key(net, host, trick), out m)) m.At -= seconds;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Дифференциальная диагностика (2.31.12): короткая проба классифицируется по исходу
    /// (RST на ClientHello, RST после рукопожатия, обрыв/застой после N байт, нет ответа,
    /// TCP не поднялся), и по этой категории выбирается порядок приёмов и подсказка в журнале.
    /// Хранится в engine-state.txt секцией [diag] (последний исход на хост, TTL 7 дней).
    /// </summary>
    internal static class DpiDiag
    {
        internal enum Outcome
        {
            None = 0,
            Ok = 1,
            ResetAtHello = 2,
            ResetAfterHello = 3,
            StallAfterHello = 4,
            Truncated = 5,
            NoAnswer = 6,
            ConnectFailed = 7
        }

        /// <summary>Исход последней пробы текущего потока (пишется в ProbeExchange).</summary>
        [ThreadStatic]
        internal static Outcome Last;

        internal const int MaxEntries = 512;
        internal const long TtlSec = 7 * 24 * 3600;
        private const string KeySep = "\n";

        // Приёмы, которые пробует фоновое обучение (Engine: порядок по умолчанию {3,0,1,4,5,6,13,14,15}).
        // allModes=false — только базовые шесть {3,0,1,4,5,6}.
        private static readonly int[] BaseIds = { 3, 0, 1, 4, 5, 6 };

        private sealed class Entry
        {
            public string Net;
            public string Host;
            public int Trick;
            public Outcome Out;
            public long At;
        }

        private static readonly Dictionary<string, Entry> Map = new Dictionary<string, Entry>(StringComparer.Ordinal);

        private static long NowSec()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private static string Key(string net, string host)
        {
            return (net ?? "") + KeySep + (host ?? "").ToLowerInvariant();
        }

        private static bool IsBase(int id)
        {
            for (int i = 0; i < BaseIds.Length; i++) if (BaseIds[i] == id) return true;
            return false;
        }

        /// <summary>Классификация исхода одной пробы по её ходу.</summary>
        internal static Outcome Classify(bool connected, bool helloDone, bool gotHeaders, bool gotAnyData, bool reset, bool timedOut)
        {
            if (!connected) return Outcome.ConnectFailed;
            if (gotHeaders) return Outcome.Ok;
            if (!helloDone)
            {
                if (reset) return Outcome.ResetAtHello;
                if (timedOut) return Outcome.NoAnswer;
                return Outcome.None;
            }
            // MINOR DeepSeek 29.12.2026: обрыв/застой важнее частичных данных — сначала reset/timedOut,
            // иначе таймаут после первых байт выдавался за «обрыв после первых байт»
            if (reset) return gotAnyData ? Outcome.Truncated : Outcome.ResetAfterHello;
            if (timedOut) return Outcome.StallAfterHello;
            if (gotAnyData) return Outcome.Truncated;
            return Outcome.None;
        }

        /// <summary>Исход — подпись вмешательства в соединение (есть смысл менять приём).</summary>
        internal static bool IsDpi(Outcome o)
        {
            return o == Outcome.ResetAtHello || o == Outcome.ResetAfterHello || o == Outcome.StallAfterHello || o == Outcome.Truncated;
        }

        /// <summary>Исход, при котором перебор приёмов заведомо бесполезен: TCP до сервера не поднялся.</summary>
        internal static bool Hopeless(Outcome o)
        {
            return o == Outcome.ConnectFailed;
        }

        /// <summary>Порядок приёмов под исход. Пусто — обычный порядок обучения.</summary>
        internal static int[] OrderFor(Outcome o, bool allModes)
        {
            int[] full;
            switch (o)
            {
                case Outcome.ResetAtHello:
                    // режут на ClientHello — сначала дробящие/маскирующие начало рукопожатия
                    full = new int[] { 0, 1, 6, 5, 3, 13, 15, 14, 4 };
                    break;
                case Outcome.NoAnswer:
                    // тихий сброс ClientHello — тоже сначала маскировка начала
                    full = new int[] { 0, 1, 3, 5, 6, 13, 14, 15, 4 };
                    break;
                case Outcome.ResetAfterHello:
                case Outcome.StallAfterHello:
                case Outcome.Truncated:
                    // поток режут после рукопожатия — сначала варианты с seqovl и длинным сплитом
                    full = new int[] { 3, 4, 15, 13, 14, 5, 6, 1, 0 };
                    break;
                default:
                    full = new int[] { 3, 0, 1, 4, 5, 6, 13, 14, 15 };
                    break;
            }
            if (allModes) return full;
            List<int> res = new List<int>();
            for (int i = 0; i < full.Length; i++) if (IsBase(full[i])) res.Add(full[i]);
            return res.ToArray();
        }

        /// <summary>Подсказка в журнал: что показала проба.</summary>
        internal static string Describe(Outcome o)
        {
            switch (o)
            {
                case Outcome.Ok: return "соединение открывается";
                case Outcome.ResetAtHello: return "RST сразу после ClientHello — режут по имени хоста";
                case Outcome.ResetAfterHello: return "RST после рукопожатия — режут поток по SNI";
                case Outcome.StallAfterHello: return "поток встал после рукопожатия — режут данные";
                case Outcome.Truncated: return "обрыв после первых байт ответа — режут поток";
                case Outcome.NoAnswer: return "нет ответа на ClientHello — похоже на тихий сброс";
                case Outcome.ConnectFailed: return "TCP-соединение не устанавливается — блок по IP или сеть недоступна";
                default: return "исход пробы неизвестен";
            }
        }

        private static void PruneLocked(long now)
        {
            List<string> dead = null;
            foreach (KeyValuePair<string, Entry> kv in Map)
            {
                if (now - kv.Value.At > TtlSec)
                {
                    if (dead == null) dead = new List<string>();
                    dead.Add(kv.Key);
                }
            }
            if (dead != null) for (int i = 0; i < dead.Count; i++) Map.Remove(dead[i]);
            while (Map.Count > MaxEntries)
            {
                string oldest = null;
                long at = long.MaxValue;
                foreach (KeyValuePair<string, Entry> kv in Map)
                {
                    if (kv.Value.At < at) { at = kv.Value.At; oldest = kv.Key; }
                }
                if (oldest == null) break;
                Map.Remove(oldest);
            }
        }

        /// <summary>Запомнить исход пробы (только подписи DPI; успех/неизвестно не пишутся).</summary>
        internal static void Note(string net, string host, int trick, Outcome outcome)
        {
            // NIT DeepSeek 29.12.2026: пустая сеть не проходит ValidLine — не пишем то, что не прочитается
            if (!IsDpi(outcome) || string.IsNullOrEmpty(host) || string.IsNullOrEmpty(net)) return;
            lock (StrategyState.Gate)
            {
                long now = NowSec();
                Entry e = new Entry();
                e.Net = net;
                e.Host = host;
                e.Trick = trick;
                e.Out = outcome;
                e.At = now;
                Map[Key(e.Net, e.Host)] = e;
                if (Map.Count > MaxEntries) PruneLocked(now);
                StrategyState.MarkDirty();
            }
        }

        /// <summary>Порядок оставшихся приёмов после DPI-исхода: сначала подсказанные исходом, затем прежний
        /// порядок; текущий приём и уже пробованные кандидаты исключаются (NIT DeepSeek 29.12.2026).
        /// Вынесено из ShadowLearnTick, чтобы проверялось selftest'ом.</summary>
        internal static int[] ReorderAfterDiag(int[] order, Outcome outcome, bool allModes, int current, HashSet<int> tried)
        {
            int[] tuned = OrderFor(outcome, allModes);
            List<int> rest = new List<int>();
            for (int k = 0; k < tuned.Length; k++)
            {
                int id = tuned[k];
                if (id == current || (tried != null && tried.Contains(id)) || rest.Contains(id)) continue;
                rest.Add(id);
            }
            if (order != null)
            {
                for (int k = 0; k < order.Length; k++)
                {
                    int id = order[k];
                    if (id == current || (tried != null && tried.Contains(id)) || rest.Contains(id)) continue;
                    rest.Add(id);
                }
            }
            return rest.ToArray();
        }

        /// <summary>Последний известный исход для хоста в сети (None — нет данных или устарел).</summary>
        internal static Outcome LastFor(string net, string host)
        {
            lock (StrategyState.Gate)
            {
                Entry e;
                if (!Map.TryGetValue(Key(net, host), out e)) return Outcome.None;
                if (NowSec() - e.At > TtlSec) return Outcome.None;
                return e.Out;
            }
        }

        internal static int Count
        {
            get { lock (StrategyState.Gate) { return Map.Count; } }
        }

        internal static void Clear()
        {
            lock (StrategyState.Gate) { Map.Clear(); }
        }

        internal static void ClearLocked()
        {
            Map.Clear();
        }

        internal static void AgeForTest(string net, string host, long seconds)
        {
            lock (StrategyState.Gate)
            {
                Entry e;
                if (Map.TryGetValue(Key(net, host), out e)) e.At -= seconds;
            }
        }

        // ===== сохранение в engine-state.txt секцией [diag] =====

        internal static bool ValidLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string[] f = s.Split('|');
            if (f.Length != 5) return false;
            if (f[0].Length == 0 || f[1].Length == 0) return false;
            if (f[1].IndexOf('\r') >= 0 || f[1].IndexOf('\n') >= 0) return false;
            int o, t;
            // в файле допустимы только подписи DPI, которые пишет Note (2..5); Ok/NoAnswer/ConnectFailed/None — нет
            if (!int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out o) || o < (int)Outcome.ResetAtHello || o > (int)Outcome.Truncated) return false;
            if (!int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out t) || t < 0) return false;
            long at;
            if (!long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out at) || at < 0) return false;
            return true;
        }

        internal static void AppendLines(StringBuilder sb)
        {
            lock (StrategyState.Gate)
            {
                foreach (KeyValuePair<string, Entry> kv in Map)
                {
                    Entry e = kv.Value;
                    sb.Append(StrategyState.Esc(e.Net ?? "")).Append('|').Append(StrategyState.Esc(e.Host)).Append('|')
                      .Append(((int)e.Out).ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(e.Trick.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(e.At.ToString(CultureInfo.InvariantCulture));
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
                Entry e = new Entry();
                e.Net = StrategyState.Unesc(f[0]);
                e.Host = StrategyState.Unesc(f[1]);
                e.Out = (Outcome)int.Parse(f[2], CultureInfo.InvariantCulture);
                e.Trick = int.Parse(f[3], CultureInfo.InvariantCulture);
                e.At = long.Parse(f[4], CultureInfo.InvariantCulture);
                Map[Key(e.Net, e.Host)] = e;
            }
        }
    }
}

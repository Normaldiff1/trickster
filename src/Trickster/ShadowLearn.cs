using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Пассивное обучение приёмов: пока движок работает, раз в 10 минут он проверяет
    /// один хост и по очереди пробует кандидатов. Сохранённый приём хоста при этом
    /// НЕ меняется — проба передаёт движку свой приём только для своего потока
    /// (`TricksterEngine.BeginProbe` + `ProbeTrickFor`). Найденное складывается в
    /// `engine-candidates.txt` и используется, когда реактивный откат реально
    /// упрётся в отказ.
    ///
    /// Лимиты: не чаще раза в 10 минут, не больше 400 проб в сутки (суточный счётчик — на запуск приложения), только IPv4.
    /// </summary>
    internal static class ShadowLearn
    {
        public const int IntervalMinutes = 10;
        public const int DayBudget = 400;
        private const string Header = "# сеть|host|приём|дата — альтернативы, найденные фоновым обучением (привязка к сети)";

        /// <summary>Тумблер «Фоновое обучение альтернатив» (по умолчанию выключен).</summary>
        public static bool Enabled;

        private static DateTime _lastRun = DateTime.MinValue;
        private static string _day = "";
        private static int _used;
        internal static string DirOverride;

        public static int UsedToday
        {
            get
            {
                lock (BudgetGate)
                {
                    RollLocked(DateTime.Now);
                    return _used;
                }
            }
        }

        /// <summary>Пора ли по интервалу и бюджету (без учёта тумблера и запущенного движка).</summary>
        internal static bool Due(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                if (_used >= DayBudget) return false;
                if (_lastRun != DateTime.MinValue && (now - _lastRun).TotalMinutes < IntervalMinutes) return false;
                return true;
            }
        }

        /// <summary>Пора ли запускать очередную пробу.</summary>
        public static bool ShouldRun(DateTime now)
        {
            if (!Enabled || !TricksterEngine.Running) return false;
            return Due(now);
        }

        private static readonly object BudgetGate = new object();

        /// <summary>Отметить проход (начало серии проб). Бюджет тратится только на NoteProbe.</summary>
        public static void NoteRun(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                _lastRun = now;
            }
        }

        /// <summary>Остаток проб на сегодня: бюджет считается по фактическим TLS-пробам, а не по проходам.</summary>
        public static int ProbesLeft(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                return DayBudget - _used;
            }
        }

        /// <summary>Учесть одну фактическую пробу (проверка и списание под одним замком).</summary>
        public static bool NoteProbe(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                if (_used >= DayBudget) return false;
                _used++;
                return true;
            }
        }

        private static void RollLocked(DateTime now)
        {
            string day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (day != _day) { _day = day; _used = 0; }
        }

        /// <summary>Новая сессия движка — сбрасывается только интервал; суточный счётчик проб сохраняется до смены даты.</summary>
        public static void ResetSession()
        {
            lock (BudgetGate) { _lastRun = DateTime.MinValue; }
        }

        private static string CandidatesPath
        {
            get { return Path.Combine(DirOverride ?? TricksterEngine.DataDir, "engine-candidates.txt"); }
        }
        /// <summary>Запомнить кандидата (сеть|host|приём|дата). Повтор не дублируется, файл
        /// ограничен 500 строками. Пустая сеть — не запоминаем: иначе кандидат «переедет»
        /// в другую сеть (ревью Medium 4).</summary>
        public static bool AddCandidate(string host, int trick, string net)
        {
            try
            {
                if (string.IsNullOrEmpty(host) || trick < 0 || string.IsNullOrEmpty(net)) return false;
                string dir = DirOverride ?? TricksterEngine.DataDir;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "engine-candidates.txt");
                string line = Esc(net) + "|" + host + "|" + trick + "|" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string trickText = trick.ToString(CultureInfo.InvariantCulture);
                string wantKey = Esc(net).ToLowerInvariant() + "|" + host.ToLowerInvariant() + "|" + trickText;
                List<string> body = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool found = false;
                if (File.Exists(path))
                {
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        string s = raw == null ? "" : raw.Trim();
                        if (s.Length == 0 || s.StartsWith("#")) continue;
                        string[] f = s.Split('|');
                        if (f.Length < 3) continue;
                        string key = f[0].Trim().ToLowerInvariant() + "|" + f[1].Trim().ToLowerInvariant() + "|" + f[2].Trim();
                        if (key == wantKey)
                        {
                            if (!found) { body.Add(line); found = true; }
                            continue;
                        }
                        if (!seen.Add(key)) continue;
                        body.Add(s);
                    }
                }
                if (!found) body.Add(line);
                while (body.Count > 499) body.RemoveAt(0);
                List<string> all = new List<string>();
                all.Add(Header);
                all.AddRange(body);
                if (!WriteAtomic(path, all)) return false;
                List<string[]> fresh = ParseBody(body);
                lock (CacheSync) { lock (BudgetGate) { _cache = fresh; _cacheReady = true; } }   // REV4/5: та же очередь, что Reload
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string Esc(string s)
        {
            return (s ?? "").Replace("%", "%25").Replace("|", "%7C");
        }

        private static string Unesc(string s)
        {
            return (s ?? "").Replace("%7C", "|").Replace("%25", "%");
        }

        /// <summary>
        /// Атомарная замена файла: сначала пробуем File.Replace (нужен существующий файл),
        /// и только при его отсутствии — File.Move. Рабочий файл в catch не удаляем (M4):
        /// при сбое Replace старые данные должны остаться на месте.
        /// </summary>
        private static bool WriteAtomic(string path, List<string> lines)
        {
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); return true; }
                    catch (IOException) { }
                    catch (PlatformNotSupportedException) { }
                    catch (UnauthorizedAccessException) { }
                    // Replace не сработал на этой ФС — заменяем парой Move, сохраняя рабочий файл до успеха
                    string backup = path + ".old";
                    try
                    {
                        File.Move(path, backup);
                        try { File.Move(tmp, path); }
                        catch
                        {
                            try { File.Move(backup, path); } catch { }   // вернуть старую версию
                            throw;
                        }
                        try { File.Delete(backup); } catch { }
                        return true;
                    }
                    catch
                    {
                        try { File.Delete(tmp); } catch { }
                        return false;
                    }
                }
                File.Move(tmp, path);
                return true;
            }
            catch
            {
                try { File.Delete(tmp); } catch { }
                return false;
            }
        }
        private static List<string[]> _cache;
        private static bool _cacheReady;
        private static readonly object CacheSync = new object();   // REV5: файл+публикация кэша — одна очередь

        /// <summary>Перечитать файл кандидатов в память. Вызывать из UI/фонового обучения,
        /// но НЕ из пакетного пути: CandidatesFor обходится без диска (ревью Medium 5).</summary>
        private static List<string[]> ParseBody(List<string> body)
        {
            List<string[]> list = new List<string[]>();
            if (body == null) return list;
            foreach (string raw in body)
            {
                string s = raw == null ? "" : raw.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                string[] f = s.Split('|');
                int t;
                if (f.Length < 3) continue;
                if (!int.TryParse(f[2], out t) || t < 0) continue;
                list.Add(new string[] { Unesc(f[0]), f[1], f[2] });
            }
            return list;
        }

        public static void Reload()
        {
            List<string[]> list = new List<string[]>();
            lock (CacheSync)   // REV5: не публикуем устаревший снимок поверх только что записанного
            {
                try
                {
                    string path = CandidatesPath;
                    if (File.Exists(path))
                    {
                        List<string> rawLines = new List<string>(File.ReadAllLines(path));
                        list = ParseBody(rawLines);
                    }
                }
                catch { }
                lock (BudgetGate) { _cache = list; _cacheReady = true; }
            }
        }
        /// <summary>Кандидаты для хоста в этой сети по порядку записи; пусто — ничего не найдено.
        /// Только память: в пакетном пути никаких File.* (ревью Medium 5).</summary>
        public static int[] CandidatesFor(string host, string net)
        {
            List<int> res = new List<int>();
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(net)) return res.ToArray();
            List<string[]> snap;
            lock (BudgetGate)
            {
                if (!_cacheReady) return res.ToArray();
                snap = _cache;
            }
            if (snap == null) return res.ToArray();
            foreach (string[] e in snap)
            {
                int t;
                if (!string.Equals(e[0], net, StringComparison.Ordinal)) continue;
                if (!string.Equals(e[1], host, StringComparison.OrdinalIgnoreCase)) continue;
                if (!int.TryParse(e[2], out t) || t < 0) continue;
                // расширенные кандидаты — только 13..15 (реализованы и в обычном пути, и в склейке ClientHello);
                // 8..11, 12 и 16 кандидатами не берутся
                if (t > 6 && t < 100 && (t < 13 || t > 15)) continue;
                if (t >= 100 && !CustomStrategies.Exists(t)) continue;
                if (!res.Contains(t)) res.Add(t);
            }
            return res.ToArray();
        }

        /// <summary>Сколько разных кандидатов накоплено (для отчёта).</summary>
        public static int Count()
        {
            try
            {
                string path = CandidatesPath;
                if (!File.Exists(path)) return 0;
                int n = 0;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string s = raw == null ? "" : raw.Trim();
                    if (s.Length > 0 && !s.StartsWith("#")) n++;
                }
                return n;
            }
            catch
            {
                return 0;
            }
        }
    }
}

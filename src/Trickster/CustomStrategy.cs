using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Trickster
{
    /// <summary>
    /// Своя стратегия — не «один из готовых приёмов», а набор параметров десинка:
    /// где резать ClientHello, сколько подделок класть перед ним, с каким перекрытием seq,
    /// каким шаблоном, в каком порядке отправлять части и чем портить подделки.
    ///
    /// Приёмы 0..6 движка — фиксированные алгоритмы; своя стратегия даёт то, чего в них нет:
    /// произвольные позиции нарезки, обратный порядок, seqovl, комбинации fooling.
    /// Записи живут в `engine-strategies.txt`, к хосту привязываются как приём с id >= 100.
    /// </summary>
    internal sealed class CustomStrategy
    {
        public int Id;            // 100..999
        public string Cuts;       // позиции нарезки через запятую: "1", "1,mid", "1,mid,mid+1" (mid = середина имени)
        public int Fakes;         // сколько подделок перед настоящими частями (0..6)
        public int Ovl;           // перекрытие seq для первой части (0..700; 0 = без перекрытия)
        public int Pat;           // 0 = нули, 1 = multi-шаблон (bin), 2 = google-шаблон (681)
        public bool Reverse;      // отправлять настоящие части в обратном порядке
        public int Fool;          // биты: 1 = ломать TS, 2 = badseq (seq подделки −10000·n)
        public string Host = "";  // на каком хосте проверялась
        public string Date = "";  // дата последней проверки
        public bool Verified;     // 1 = проба прошла

        public string Signature
        {
            get { return Cuts + "|" + Fakes + "|" + Ovl + "|" + Pat + "|" + (Reverse ? 1 : 0) + "|" + Fool; }
        }

        public string ToLine(string host, string date, bool ok)
        {
            return Id + "|" + Signature + "|" + (host ?? "") + "|" + date + "|" + (ok ? 1 : 0);
        }

        public static bool TryParse(string line, out CustomStrategy st)
        {
            st = null;
            if (string.IsNullOrEmpty(line)) return false;
            string[] f = line.Trim().Split('|');
            if (f.Length < 7) return false;
            int id;
            if (!int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return false;
            if (id < 100 || id > 999) return false;
            int fakes, ovl, pat, rev, fool;
            if (!int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out fakes)) return false;
            if (!int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ovl)) return false;
            if (!int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out pat)) return false;
            if (!int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out rev)) return false;
            if (!int.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out fool)) return false;
            if (string.IsNullOrEmpty(f[1]) || f[1].Length > 24) return false;
            if (fakes < 0 || fakes > 6 || ovl < 0 || ovl > 700 || pat < 0 || pat > 2) return false;
            if (fakes > 0 && (fool & 3) == 0) return false;   // подделки без fooling только путают seq
            if (ovl > 0 && pat == 0) return false;            // перекрытие без шаблона бессмысленно
            if (ovl == 0 && pat == 2) return false;           // шаблон нужен только для перекрытия
            st = new CustomStrategy
            {
                Id = id,
                Cuts = f[1],
                Fakes = fakes,
                Ovl = ovl,
                Pat = pat,
                Reverse = rev != 0,
                Fool = fool & 3
            };
            if (f.Length >= 10)
            {
                st.Host = f[7] ?? "";
                st.Date = f[8] ?? "";
                int ok;
                st.Verified = int.TryParse(f[9], out ok) && ok != 0;
            }
            return true;
        }
    }

    /// <summary>
    /// Хранилище своих стратегий и их генератор. Живёт в `engine-strategies.txt`:
    /// шапка, затем строки `id|cuts|fakes|ovl|pat|rev|fool|host|date|ok`.
    /// Стратегии, проверенные фоновым обучением, помечаются `1`; не подтверждённые удаляются.
    /// </summary>
    internal static class CustomStrategies
    {
        private const string FileName = "engine-strategies.txt";
        private const string Header = "# id|cuts|fakes|ovl|pat|rev|fool|host|дата|ок — свои стратегии десинка";
        private static readonly object Gate = new object();
        private static readonly Dictionary<int, CustomStrategy> Map = new Dictionary<int, CustomStrategy>();
        private static bool _loaded;

        internal static string DirOverride;

        private static string PathName
        {
            get { return Path.Combine(DirOverride ?? TricksterEngine.DataDir, FileName); }
        }

        private static string Today()
        {
            return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static void Reload()
        {
            lock (Gate)
            {
                Map.Clear();
                _loaded = true;
                try
                {
                    string path = PathName;
                    if (!File.Exists(path)) return;
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        CustomStrategy st;
                        if (CustomStrategy.TryParse(raw, out st)) Map[st.Id] = st;
                    }
                }
                catch
                {
                }
            }
        }

        public static CustomStrategy Get(int id)
        {
            lock (Gate)
            {
                if (!_loaded) { }
                CustomStrategy st;
                return Map.TryGetValue(id, out st) ? st : null;
            }
        }

        public static bool Exists(int id)
        {
            return Get(id) != null;
        }

        public static int Count
        {
            get { lock (Gate) return Map.Count; }
        }

        /// <summary>Зарегистрировать спеку (id выделяется здесь) — нужна до пробы, чтобы движок её знал.</summary>
        public static int Register(CustomStrategy spec)
        {
            lock (Gate)
            {
                if (spec == null) return -1;
                foreach (CustomStrategy known in Map.Values)
                    if (known.Signature == spec.Signature) return known.Id;
                int id = 100;
                while (Map.ContainsKey(id) && id < 999) id++;
                if (Map.ContainsKey(id)) return -1;                           // L11: 999 занят — свободных id нет
                spec.Id = id;
                Map[id] = spec;
                if (!SaveLocked()) { Map.Remove(id); return -1; }   // свой id без файла бесполезен
                return id;
            }
        }

        /// <summary>Итог проверки: подтвердилась — остаётся, нет — удаляется из файла.
        /// Снимок версии сети: если сеть сменилась между пробой и фиксацией, результат не пишем
        /// (ревью Medium 1 круга 6).</summary>
        public static bool SetResult(int id, string host, bool ok, int netVersion)
        {
            lock (TricksterEngine.NetSync)
            {
                if (TricksterEngine.NetVersion != netVersion) return false;
                return SetResultLocked(id, host, ok);
            }
        }

        internal static bool SetResult(int id, string host, bool ok)   // только для selftest: без сверки версии сети
        {
            lock (TricksterEngine.NetSync)
            {
                return SetResultLocked(id, host, ok);
            }
        }

        /// <summary>Есть ли уже зарегистрированная стратегия с такой подписью (до Register:
        /// чтобы понимать, создали ли мы новую запись).</summary>
        internal static bool HasSignature(string sig)
        {
            if (string.IsNullOrEmpty(sig)) return false;
            lock (Gate)
            {
                foreach (CustomStrategy st in Map.Values)
                    if (string.Equals(st.Signature, sig, StringComparison.Ordinal)) return true;
                return false;
            }
        }

        /// <summary>Убрать неподтверждённую запись, созданную только этой пробой (REV7 Low):
        /// иначе stale-результат навсегда исключает вариант из генератора.</summary>
        internal static bool DropUnverified(int id)
        {
            lock (TricksterEngine.NetSync)
            {
                lock (Gate)
                {
                    CustomStrategy st;
                    if (!Map.TryGetValue(id, out st) || st.Verified) return false;
                    Map.Remove(id);
                    return SaveLocked();
                }
            }
        }
        private static bool SetResultLocked(int id, string host, bool ok)
        {
            lock (Gate)
            {
                CustomStrategy st;
                if (!Map.TryGetValue(id, out st)) return false;
                if (ok)
                {
                    st.Host = host ?? "";
                    st.Date = Today();
                    st.Verified = true;
                    if (SaveLocked()) return true;
                    st.Verified = false;                                       // M5: файл не записался — откатываем отметку
                    return false;
                }
                Map.Remove(id);
                if (!SaveLocked())
                {
                    Map[id] = st;                                              // r10 Low: неудача записи не должна терять запись только в памяти
                    return false;                                              // иначе DropUnverified не найдёт id и файл останется грязным
                }
                return true;
            }
        }

        private static bool SaveLocked()
        {
            try
            {
                Directory.CreateDirectory(DirOverride ?? TricksterEngine.DataDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(Header);
                List<int> ids = new List<int>(Map.Keys);
                ids.Sort();
                foreach (int id in ids)
                {
                    CustomStrategy st = Map[id];
                    string host = (st.Host ?? "").Replace('|', '/');
                    string date = string.IsNullOrEmpty(st.Date) ? Today() : st.Date;
                    sb.AppendLine(st.Id + "|" + st.Signature + "|" + host + "|" + date + "|" + (st.Verified ? 1 : 0));
                }
                return WriteAtomic(PathName, sb.ToString());                // M4: при сбое Replace рабочий файл не удаляем
            }
            catch
            {
                return false;
            }
        }

        private static bool WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); return true; }
                    catch (IOException) { }
                    catch (PlatformNotSupportedException) { }
                    catch (UnauthorizedAccessException) { }
                    string backup = path + ".old";
                    try
                    {
                        File.Move(path, backup);
                        try { File.Move(tmp, path); }
                        catch
                        {
                            try { File.Move(backup, path); } catch { }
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

        /// <summary>
        /// Генератор своих стратегий: перебирает параметры, которых нет в готовых приёмах.
        /// Порядок — от простого к экзотике, чтобы дешёвые варианты проверялись раньше.
        /// </summary>
        public static List<CustomStrategy> Generate(int max)
        {
            List<CustomStrategy> res = new List<CustomStrategy>();
            string[] cuts = new string[] { "1", "1,mid", "1,3", "1,mid,mid+4" };
            int[] ovls = new int[] { 0, 681 };
            int[] fools = new int[] { 1, 3 };            // ts; ts+badseq
            int[] pats = new int[] { 0, 2 };
            for (int c = 0; c < cuts.Length && res.Count < max; c++)
                for (int ov = 0; ov < ovls.Length && res.Count < max; ov++)
                    for (int p = 0; p < pats.Length && res.Count < max; p++)
                        for (int fo = 0; fo < fools.Length && res.Count < max; fo++)
                        {
                            if (ovls[ov] == 0 && pats[p] == 2) continue;      // перекрытие без шаблона бессмысленно
                            if (ovls[ov] > 0 && pats[p] == 0) continue;       // шаблон нужен именно для перекрытия
                            for (int rev = 0; rev < 2 && res.Count < max; rev++)
                            {
                                CustomStrategy st = new CustomStrategy
                                {
                                    Cuts = cuts[c],
                                    Fakes = 2,
                                    Ovl = ovls[ov],
                                    Pat = pats[p],
                                    Reverse = rev == 1,
                                    Fool = fools[fo]
                                };
                                if (SignatureExists(st)) continue;
                                res.Add(st);
                            }
                        }
            return res;
        }

        private static bool SignatureExists(CustomStrategy spec)
        {
            lock (Gate)
            {
                foreach (CustomStrategy known in Map.Values)
                    if (known.Signature == spec.Signature) return true;
            }
            return false;
        }
    }
}
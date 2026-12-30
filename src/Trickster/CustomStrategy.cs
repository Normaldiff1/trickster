using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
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
        public string Cuts;       // позиции нарезки через запятую: "1", "1,mid", "1,mid+1", "mid-4" (mid = середина имени)
        public int Fakes;         // сколько подделок перед настоящими частями (0..6)
        public int Ovl;           // перекрытие seq для первой части (0..700; 0 = без перекрытия)
        public int Pat;           // 0 = нули, 1 = multi-шаблон (bin), 2 = google-шаблон (681), 3 = _pattern (как у fake)
        public bool Reverse;      // отправлять настоящие части в обратном порядке
        public int Fool;          // биты: 1 = ломать TS, 2 = badseq (seq подделки −10000·n), 4 = битая сумма TCP,
                                  // 8 = TS в максимум (ts_up), 16 = MD5-опция, 32 = вычесть ack (FakeAckDrop, иначе 69000)
        public int Ttl;           // TTL подделки (0 = как в пакете, 1..255)
        public string Host = "";  // где подтверждалась: хосты через запятую, последний — последняя проверка
        public string Date = "";  // дата последней проверки
        public bool Verified;     // 1 = проба прошла

        public string Signature
        {
            get { return Cuts + "|" + Fakes + "|" + Ovl + "|" + Pat + "|" + (Reverse ? 1 : 0) + "|" + Fool + "|" + Ttl; }
        }

        public CustomStrategy Clone()
        {
            return new CustomStrategy
            {
                Id = Id,
                Cuts = Cuts,
                Fakes = Fakes,
                Ovl = Ovl,
                Pat = Pat,
                Reverse = Reverse,
                Fool = Fool,
                Ttl = Ttl,
                Host = Host,
                Date = Date,
                Verified = Verified
            };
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
            if (string.IsNullOrEmpty(f[1]) || f[1].Length > 48) return false;
            if (rev != 0 && rev != 1) return false;
            if (fakes < 0 || fakes > 6 || ovl < 0 || ovl > 700 || pat < 0 || pat > 3) return false;
            if (fool < 0 || fool > 63) return false;
            int ttl = 0;
            int baseField = 7;
            if (f.Length >= 11)
            {
                if (!int.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out ttl)) return false;
                baseField = 8;
            }
            if (ttl < 0 || ttl > 255) return false;
            if (fakes == 0 && fool != 0) return false;                     // без подделок портить нечего
            if (fakes > 0 && fool == 0 && ttl == 0) return false;          // подделка без fooling и без TTL только путает seq
            if ((fool & 9) == 9) return false;                              // ломать TS и ставить максимум одновременно нельзя
            if (fakes == 0 && ovl == 0 && pat != 0) return false;          // шаблон некуда девать
            if (ovl > 0 && pat == 0) return false;                         // перекрытие без шаблона бессмысленно
            st = new CustomStrategy
            {
                Id = id,
                Cuts = f[1],
                Fakes = fakes,
                Ovl = ovl,
                Pat = pat,
                Reverse = rev == 1,
                Fool = fool,
                Ttl = ttl
            };
            if (f.Length >= baseField + 3)
            {
                st.Host = f[baseField] ?? "";
                st.Date = f[baseField + 1] ?? "";
                int ok;
                st.Verified = int.TryParse(f[baseField + 2], out ok) && ok != 0;
            }
            return true;
        }
    }

    /// <summary>
    /// Свои стратегии: фасад над <see cref="StrategyState"/> (единое состояние 2.31.0) и
    /// генератор новых форм. Хранение — в engine-state.txt (снимок — engine-strategies.txt,
    /// отказы в сети — engine-strategies-tried.txt).
    /// </summary>
    internal static class CustomStrategies
    {
        internal static string DirOverride
        {
            get { return StrategyState.DirOverride; }
            set { StrategyState.DirOverride = value; }
        }

        public static void Reload()
        {
            StrategyState.Load();
        }

        public static CustomStrategy Get(int id)
        {
            return StrategyState.Get(id);
        }

        public static bool Exists(int id)
        {
            return StrategyState.Exists(id);
        }

        public static int Count
        {
            get { return StrategyState.OwnCount; }
        }

        /// <summary>Подтверждённые свои стратегии: по возрастанию id, без отмеченных неподходящими в текущей сети.</summary>
        public static int[] VerifiedIds()
        {
            return StrategyState.VerifiedIds();
        }

        public static bool ConfirmedForHost(CustomStrategy st, string host)
        {
            return StrategyState.ConfirmedForHost(st, host);
        }

        public static int[] VerifiedIdsForHost(string host)
        {
            return StrategyState.VerifiedIdsForHost(host);
        }

        internal static bool ShouldRememberFail(CustomStrategy st, string host)
        {
            return StrategyState.ShouldRememberFail(st, host);
        }

        public static int[] AutoTuneCustomIds(string host)
        {
            return StrategyState.AutoTuneCustomIds(host);
        }

        internal static bool NoteHostFailed(string signature, string host, string net)
        {
            return StrategyState.NoteHostFailed(signature, host, net);
        }

        internal static bool IsHostFailed(CustomStrategy st, string host)
        {
            return StrategyState.IsHostFailed(st, host);
        }

        internal static bool CurrentUsable(CustomStrategy own, string host)
        {
            return StrategyState.CurrentUsable(own, host);
        }

        internal static bool ClearFailMarks(int id, string host, string net)
        {
            return StrategyState.ClearFailMarks(id, host, net);
        }

        public static int[] VerifiedFamilyIds(string host)
        {
            return StrategyState.VerifiedFamilyIds(host);
        }

        internal static string AppendConfirmedHost(string hosts, string host)
        {
            return StrategyState.AppendConfirmedHost(hosts, host);
        }

        internal static string BaseDomain(string host)
        {
            return StrategyState.BaseDomain(host);
        }

        public static int Register(CustomStrategy spec)
        {
            return StrategyState.Register(spec);
        }

        public static bool SetResult(int id, string host, bool ok, int netVersion)
        {
            return StrategyState.SetResult(id, host, ok, netVersion);
        }

        internal static bool SetResult(int id, string host, bool ok)
        {
            return StrategyState.SetResult(id, host, ok);
        }

        internal static bool HasSignature(string sig)
        {
            return StrategyState.HasSignature(sig);
        }

        internal static bool IsVerifiedSignature(string sig)
        {
            return StrategyState.IsVerifiedSignature(sig);
        }

        internal static bool DropUnverified(int id)
        {
            return StrategyState.DropUnverified(id);
        }

        internal static bool NoteFailed(string sig)
        {
            return StrategyState.NoteFailed(sig);
        }

        internal static bool NoteFailed(string sig, string net)
        {
            return StrategyState.NoteFailed(sig, net);
        }

        internal static bool IsFailed(string sig)
        {
            return StrategyState.IsFailed(sig);
        }

        /// <summary>Подтверждена и не отмечена неподходящей в текущей сети — одной проверкой под Gate.</summary>
        internal static bool IsVerifiedUsable(int id)
        {
            return StrategyState.IsVerifiedUsable(id);
        }

        private static bool HasSignatureLocked(string sig)
        {
            return StrategyState.HasSignatureLocked(sig);
        }

        // Наборы разрезов: сначала основные (один проход — один профиль по шести разрезам),
        // затем остальные для второго круга по тем же профилям.
        private static readonly string[] CoreCuts = new string[]
        {
            "1", "1,mid", "mid", "1,3", "1,mid,mid+4", "mid,mid+4"
        };

        private static readonly string[] MoreCuts = new string[]
        {
            "1,mid-4", "3,mid", "1,2,3", "1,mid,mid+8", "5,mid", "1,3,mid",
            "mid-4,mid,mid+4", "1,mid,mid+1", "2,mid", "1,10,mid"
        };

        /// <summary>
        /// Генератор своих стратегий: перебирает параметры, которых нет в готовых приёмах.
        /// Сначала — уже проверенные стратегии (вдруг подойдут и другому хосту), затем
        /// новые: от близких к проверенной #100 к более экзотичным; подписи, уже
        /// записанные в engine-strategies.txt или не подошедшие в этой сети, пропускаются.
        /// </summary>
        public static List<CustomStrategy> Generate(int max)
        {
            return Generate(max, false);
        }

        /// <summary>
        /// freshOnly: только непроверенные варианты (разведка новых приёмов на хосте, который и так открывается).
        /// Проверенные стратегии уже доказали себя и в разведку не идут — иначе первый же успех навсегда
        /// останавливал бы генератор на одной стратегии.
        /// </summary>
        public static List<CustomStrategy> Generate(int max, bool freshOnly)
        {
            List<CustomStrategy> res = new List<CustomStrategy>();
            if (max <= 0) return res;
            string net = TricksterEngine.LocalNet ?? "";
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            lock (StrategyState.Gate)
            {
                foreach (CustomStrategy st in Stream())
                {
                    if (res.Count >= max) break;
                    string sig = st.Signature;
                    if (!seen.Add(sig)) continue;
                    if (StrategyState.FailedKeys.Contains(StrategyState.FailedKey(net, sig))) continue;
                    if (st.Id > 0)
                    {
                        if (!freshOnly) res.Add(st);                   // проверенная — пробуем на другом хосте
                        continue;
                    }
                    if (HasSignatureLocked(sig)) continue;
                    res.Add(st);
                }
            }
            return res;
        }

        private static IEnumerable<CustomStrategy> Stream()
        {
            List<int> ids = new List<int>();
            foreach (KeyValuePair<int, CustomStrategy> kv in StrategyState.Map)
                if (kv.Value.Verified) ids.Add(kv.Key);
            ids.Sort();
            foreach (int id in ids)
            {
                CustomStrategy v = StrategyState.Map[id].Clone();
                yield return v;
            }
            List<CustomStrategy> profiles = Profiles();
            foreach (CustomStrategy tpl in profiles)
                foreach (string cut in CoreCuts)
                    yield return MakeFrom(tpl, cut);
            foreach (CustomStrategy tpl in profiles)
                foreach (string cut in MoreCuts)
                    yield return MakeFrom(tpl, cut);
            // Систематическая сетка в хвосте: шаблон × перекрытие × подделки × режим порчи × TTL × порядок.
            int[] pats = new int[] { 2, 1, 3 };
            int[] ovls = new int[] { 681, 664, 400, 200, 100, 64, 32, 16 };
            int[] fakesArr = new int[] { 1, 2, 4 };
            int[] fools = new int[] { 1, 24, 0 };
            int[] ttls = new int[] { 0, 15, 5 };
            foreach (int pat in pats)
                foreach (int ovl in ovls)
                    foreach (int fk in fakesArr)
                        foreach (int fool in fools)
                            foreach (int ttl in ttls)
                            {
                                if (fool == 0 && ttl == 0) continue;
                                for (int rv = 0; rv < 2; rv++)
                                {
                                    CustomStrategy tpl = new CustomStrategy
                                    {
                                        Fakes = fk, Ovl = ovl, Pat = pat, Reverse = rv == 1, Fool = fool, Ttl = ttl
                                    };
                                    foreach (string cut in CoreCuts) yield return MakeFrom(tpl, cut);
                                }
                            }
        }

        private static CustomStrategy MakeFrom(CustomStrategy tpl, string cut)
        {
            CustomStrategy st = tpl.Clone();
            st.Id = 0;
            st.Cuts = cut;
            st.Host = "";
            st.Date = "";
            st.Verified = false;
            return st;
        }

        private static void AddProfile(List<CustomStrategy> list, int fakes, int ovl, int pat, bool rev, int fool, int ttl)
        {
            list.Add(new CustomStrategy { Fakes = fakes, Ovl = ovl, Pat = pat, Reverse = rev, Fool = fool, Ttl = ttl });
        }

        private static List<CustomStrategy> Profiles()
        {
            List<CustomStrategy> list = new List<CustomStrategy>();
            // 1. multi-шаблон + seqovl — как рабочий приём «fake+multisplit (seqovl)» (8 подделок),
            //    с меньшим числом подделок: эту форму генератор пробует первой на рабочих хостах.
            AddProfile(list, 6, 664, 1, false, 1, 0);
            AddProfile(list, 4, 664, 1, false, 1, 0);
            AddProfile(list, 2, 664, 1, false, 1, 0);
            // 2. Подделка + seqovl по гугл-шаблону — как проверенная #100 и её соседи.
            AddProfile(list, 2, 681, 2, true, 1, 0);
            AddProfile(list, 2, 681, 2, false, 1, 0);
            AddProfile(list, 1, 681, 2, false, 1, 0);
            AddProfile(list, 1, 681, 2, true, 1, 0);
            AddProfile(list, 3, 681, 2, false, 1, 0);
            AddProfile(list, 4, 681, 2, false, 1, 0);
            AddProfile(list, 2, 681, 2, false, 3, 0);      // + badseq
            AddProfile(list, 2, 681, 2, false, 17, 0);     // + MD5
            AddProfile(list, 2, 681, 2, false, 19, 0);     // + badseq + MD5
            AddProfile(list, 2, 681, 2, false, 5, 0);      // + битая сумма TCP
            AddProfile(list, 2, 681, 2, false, 21, 0);     // + сумма + MD5
            AddProfile(list, 2, 681, 2, false, 49, 0);     // + сдвиг ack
            AddProfile(list, 2, 681, 2, false, 33, 0);     // + ack + MD5
            AddProfile(list, 2, 681, 2, false, 1, 15);
            AddProfile(list, 2, 681, 2, false, 1, 8);
            AddProfile(list, 2, 681, 2, false, 1, 5);
            AddProfile(list, 2, 681, 2, false, 1, 3);
            AddProfile(list, 2, 681, 2, false, 1, 6);
            AddProfile(list, 2, 681, 2, false, 1, 10);
            // 2. seqovl без подделок (как приём 4, другие шаблоны/длины/разрезы).
            AddProfile(list, 0, 681, 2, false, 0, 0);
            AddProfile(list, 0, 681, 2, true, 0, 0);
            AddProfile(list, 0, 664, 2, false, 0, 0);
            AddProfile(list, 0, 400, 2, false, 0, 0);
            AddProfile(list, 0, 128, 2, false, 0, 0);
            AddProfile(list, 0, 64, 2, false, 0, 0);
            AddProfile(list, 0, 32, 2, false, 0, 0);
            AddProfile(list, 0, 16, 2, false, 0, 0);
            AddProfile(list, 0, 8, 2, false, 0, 0);
            AddProfile(list, 0, 681, 3, false, 0, 0);
            AddProfile(list, 0, 664, 1, false, 0, 0);
            AddProfile(list, 0, 400, 1, false, 0, 0);
            // 3. multi-шаблон и шаблон fake + seqovl/подделки.
            AddProfile(list, 2, 681, 3, false, 1, 0);
            AddProfile(list, 2, 681, 3, true, 1, 0);
            AddProfile(list, 1, 681, 3, false, 1, 0);
            AddProfile(list, 2, 664, 3, false, 1, 0);
            AddProfile(list, 1, 664, 1, false, 1, 0);
            // 4. Подделка-шаблон без перекрытия.
            AddProfile(list, 2, 0, 2, false, 1, 0);
            AddProfile(list, 1, 0, 2, false, 1, 0);
            AddProfile(list, 2, 0, 3, false, 1, 0);
            AddProfile(list, 1, 0, 3, false, 1, 0);
            AddProfile(list, 2, 0, 1, false, 1, 0);
            AddProfile(list, 1, 0, 1, false, 1, 0);
            AddProfile(list, 2, 0, 0, false, 1, 0);
            AddProfile(list, 1, 0, 0, false, 1, 0);
            AddProfile(list, 2, 0, 2, true, 1, 0);
            // 5. ts_up (как у встроенного fake), TTL-only и их сочетания.
            AddProfile(list, 1, 0, 3, false, 24, 15);
            AddProfile(list, 2, 0, 3, false, 24, 15);
            AddProfile(list, 1, 0, 3, false, 8, 15);
            AddProfile(list, 2, 0, 3, false, 8, 15);
            AddProfile(list, 1, 0, 3, false, 56, 15);
            AddProfile(list, 1, 0, 3, false, 0, 15);
            AddProfile(list, 1, 0, 3, false, 0, 8);
            AddProfile(list, 1, 0, 3, false, 0, 5);
            AddProfile(list, 1, 0, 3, false, 0, 3);
            AddProfile(list, 2, 0, 3, false, 0, 15);
            AddProfile(list, 2, 0, 2, false, 24, 15);
            AddProfile(list, 2, 681, 2, false, 24, 0);
            AddProfile(list, 2, 681, 2, false, 8, 0);
            AddProfile(list, 2, 681, 2, false, 56, 0);
            AddProfile(list, 2, 681, 3, false, 24, 0);
            AddProfile(list, 1, 681, 3, false, 24, 0);
            // 6. TTL-перебор для ключевых профилей.
            foreach (int ttl in new int[] { 12, 20, 64, 4, 2, 1, 32, 128, 7, 9, 11, 13, 14, 16, 18, 24, 28, 40, 50, 60 })
                AddProfile(list, 2, 681, 2, false, 1, ttl);
            foreach (int ttl in new int[] { 8, 5, 3, 6, 10, 12, 20, 64, 4, 2, 1, 32, 128 })
                AddProfile(list, 1, 0, 3, false, 24, ttl);
            foreach (int ttl in new int[] { 15, 8, 5, 3, 6, 10, 12, 20 })
                AddProfile(list, 2, 681, 2, false, 24, ttl);
            foreach (int ttl in new int[] { 6, 10, 12, 20, 64, 4, 2, 1, 32, 128 })
                AddProfile(list, 1, 0, 3, false, 0, ttl);
            foreach (int ttl in new int[] { 15, 8, 5, 3, 6 })
                AddProfile(list, 2, 664, 1, false, 1, ttl);
            // 7. Чистые разрезы и беспорядок.
            AddProfile(list, 0, 0, 0, false, 0, 0);
            AddProfile(list, 0, 0, 0, true, 0, 0);
            // 8. Экзотика: badsum/ack/seq для ts_up и seqovl.
            AddProfile(list, 1, 0, 3, false, 12, 15);     // ts_up + badsum
            AddProfile(list, 1, 0, 3, false, 28, 15);     // ts_up + badsum + md5
            AddProfile(list, 1, 0, 3, false, 40, 15);     // ts_up + ack
            AddProfile(list, 1, 0, 3, false, 10, 15);     // ts_up + badseq
            AddProfile(list, 2, 0, 3, false, 12, 15);
            AddProfile(list, 2, 0, 3, false, 40, 15);
            AddProfile(list, 2, 0, 3, false, 10, 15);
            AddProfile(list, 2, 0, 3, false, 4, 15);      // только badsum + ttl
            AddProfile(list, 1, 0, 3, false, 16, 15);     // только md5 + ttl
            AddProfile(list, 1, 0, 3, false, 32, 15);     // только ack + ttl
            AddProfile(list, 2, 681, 2, false, 12, 0);
            AddProfile(list, 2, 681, 2, false, 40, 0);
            AddProfile(list, 2, 681, 2, false, 10, 0);
            AddProfile(list, 2, 681, 2, false, 44, 0);    // badsum + ack + md5
            AddProfile(list, 2, 681, 2, false, 52, 0);    // ack + md5 + badseq
            AddProfile(list, 4, 681, 2, false, 24, 15);
            AddProfile(list, 3, 681, 2, false, 17, 8);
            return list;
        }
    }
}

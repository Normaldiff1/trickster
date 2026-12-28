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
    /// Хранилище своих стратегий и их генератор. Живёт в `engine-strategies.txt`:
    /// шапка, затем строки `id|cuts|fakes|ovl|pat|rev|fool|ttl|host|date|ok`.
    /// Стратегии, проверенные фоновым обучением, помечаются `1`; не подтверждённые удаляются.
    /// Не подошедшие в этой сети варианты запоминаются в `engine-strategies-tried.txt`,
    /// чтобы генератор не гонял одно и то же по кругу.
    /// </summary>
    internal static class CustomStrategies
    {
        private const string FileName = "engine-strategies.txt";
        private const string Header = "# id|cuts|fakes|ovl|pat|rev|fool|ttl|host|дата|ок — свои стратегии десинка";
        private const string TriedFileName = "engine-strategies-tried.txt";
        private const string TriedHeader = "# сеть|cuts|fakes|ovl|pat|rev|fool|ttl|дата — свои стратегии, не подошедшие в этой сети (повторно не пробуются)";
        private const int MaxFailed = 20000;
        private static readonly object Gate = new object();
        private static readonly Dictionary<int, CustomStrategy> Map = new Dictionary<int, CustomStrategy>();
        private static readonly List<string> FailedOrder = new List<string>();
        private static readonly HashSet<string> FailedKeys = new HashSet<string>(StringComparer.Ordinal);
        // Отказы семейных своих стратегий на конкретном хосте (host + net + signature): стратегия
        // подтверждена на другом хосте семьи и не подошла на этом. В сетевой tried не пишется
        // (иначе пропала бы у своих хостов), но и повторно пробовать её на этом хосте в этой сети
        // не нужно — иначе каждый проход автоподбора снова тратит на неё две пробы. Память в
        // рамках сеанса: после перезапуска или перечитывания списков стратегия проверится снова.
        private static readonly Dictionary<string, DateTime> HostFailed = new Dictionary<string, DateTime>();
        private const int HostFailedMax = 1024;
        private static bool _loaded;

        internal static string DirOverride;

        private static string PathName
        {
            get { return Path.Combine(DirOverride ?? TricksterEngine.DataDir, FileName); }
        }

        private static string TriedPathName
        {
            get { return Path.Combine(DirOverride ?? TricksterEngine.DataDir, TriedFileName); }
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
                FailedOrder.Clear();
                FailedKeys.Clear();
                HostFailed.Clear();
                _loaded = true;
                try
                {
                    string path = PathName;
                    if (File.Exists(path))
                    {
                        foreach (string raw in File.ReadAllLines(path))
                        {
                            CustomStrategy st;
                            if (CustomStrategy.TryParse(raw, out st)) Map[st.Id] = st;
                        }
                    }
                }
                catch
                {
                }
                try
                {
                    string path = TriedPathName;
                    if (File.Exists(path))
                    {
                        foreach (string raw in File.ReadAllLines(path))
                        {
                            string line = (raw ?? "").Trim();
                            if (line.Length == 0 || line[0] == '#') continue;
                            string key = FailedLineKey(line);
                            if (key == null || !FailedKeys.Add(key)) continue;
                            FailedOrder.Add(line);
                        }
                    }
                    if (FailedOrder.Count > MaxFailed) TrimFailedLocked(FailedOrder.Count - MaxFailed);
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

        /// <summary>Подтверждённые свои стратегии для автоподбора: по возрастанию id,
        /// без отмеченных неподходящими в текущей сети (та же логика, что в Generate).</summary>
        public static int[] VerifiedIds()
        {
            lock (Gate)
            {
                string net = TricksterEngine.LocalNet ?? "";
                List<int> ids = new List<int>();
                foreach (KeyValuePair<int, CustomStrategy> kv in Map)
                {
                    if (kv.Value.Verified && !FailedKeys.Contains(FailedKey(net, kv.Value.Signature))) ids.Add(kv.Key);
                }
                ids.Sort();
                return ids.ToArray();
            }
        }

        /// <summary>Подтверждена ли стратегия именно на этом хосте: точное совпадение без учёта
        /// регистра по списку подтверждённых хостов st.Host. Провал стратегии на чужом хосте
        /// (например, подтверждённой на discord.com, но пробуемой на www.youtube.com) не говорит
        /// о её пригодности для своего хоста и не должен вычёркивать её из пула всей сети.</summary>
        public static bool ConfirmedForHost(CustomStrategy st, string host)
        {
            if (st == null) return false;
            string h = (host ?? "").Trim();
            if (h.Length == 0 || string.IsNullOrEmpty(st.Host)) return false;
            foreach (string raw in st.Host.Split(','))
            {
                if (string.Equals(raw.Trim(), h, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>Подтверждённые свои стратегии, подтверждённые именно на этом хосте и не
        /// отмеченные неподходящими в текущей сети — кандидаты автоподбора для хоста.
        /// Чужие стратегии (подтверждённые на других хостах) автоподбор этого хоста не пробует:
        /// их отказ не должен вычёркивать стратегию для её собственных хостов. По возрастанию id.</summary>
        public static int[] VerifiedIdsForHost(string host)
        {
            List<int> ids = new List<int>();
            string h = (host ?? "").Trim();
            if (h.Length == 0) return ids.ToArray();
            lock (Gate)
            {
                string net = TricksterEngine.LocalNet ?? "";
                foreach (KeyValuePair<int, CustomStrategy> kv in Map)
                {
                    CustomStrategy st = kv.Value;
                    if (!st.Verified) continue;
                    if (!ConfirmedForHost(st, h)) continue;
                    if (FailedKeys.Contains(FailedKey(net, st.Signature))) continue;
                    ids.Add(kv.Key);
                }
                ids.Sort();
            }
            return ids.ToArray();
        }

        /// <summary>Писать ли провал своей стратегии в сетевой tried. Проверенную стратегию
        /// с непустым списком хостов пишем, только если она подтверждена на этом хосте
        /// (ShouldRememberFail false → отказ чужого хоста её не вычёркивает). Непроверенную
        /// или старую запись без списка хостов — как раньше, отказ запоминаем.</summary>
        internal static bool ShouldRememberFail(CustomStrategy st, string host)
        {
            if (st == null) return false;
            if (!st.Verified || string.IsNullOrEmpty(st.Host)) return true;
            return ConfirmedForHost(st, host);
        }

        /// <summary>Кандидаты-свои для автоподбора хоста: сначала подтверждённые на самом
        /// хосте, затем подтверждённые на других хостах той же семьи (exact первыми, без
        /// повторов). Отказ чужой стратегии на этом хосте в tried не пишется
        /// (ShouldRememberFail), поэтому она остаётся доступной для своих хостов; но на этом
        /// хосте в этой сети отказ запоминается отдельно (NoteHostFailed) и семейная стратегия
        /// в кандидаты больше не попадает.</summary>
        public static int[] AutoTuneCustomIds(string host)
        {
            int[] exact = VerifiedIdsForHost(host);
            int[] family = VerifiedFamilyIds(host);
            List<int> ids = new List<int>(exact);
            lock (Gate)
            {
                string net = TricksterEngine.LocalNet ?? "";
                for (int i = 0; i < family.Length; i++)
                {
                    bool dup = false;
                    for (int j = 0; j < ids.Count; j++) if (ids[j] == family[i]) { dup = true; break; }
                    if (dup) continue;
                    CustomStrategy st;
                    if (!Map.TryGetValue(family[i], out st)) continue;
                    if (HostFailed.ContainsKey(HostFailedKey(host, net, st.Signature))) continue;
                    ids.Add(family[i]);
                }
            }
            return ids.ToArray();
        }

        private static string HostFailedKey(string host, string net, string signature)
        {
            return (host ?? "").Trim().ToLowerInvariant() + "\n" + (net ?? "") + "\n" + (signature ?? "");
        }

        /// <summary>Запомнить отказ семейной своей стратегии на этом хосте (в этой сети).
        /// Возвращает true, если отметка новая; false — уже была или пустая подпись.</summary>
        internal static bool NoteHostFailed(string signature, string host, string net)
        {
            if (string.IsNullOrEmpty(signature)) return false;
            string key = HostFailedKey(host, net, signature);
            lock (Gate)
            {
                if (HostFailed.ContainsKey(key)) return false;
                if (HostFailed.Count >= HostFailedMax) HostFailed.Clear();   // ponytail: при переполнении просто забываем все отметки, они перепроверятся
                HostFailed[key] = DateTime.UtcNow;
                return true;
            }
        }

        /// <summary>Отмечен ли отказ этой своей стратегии на этом хосте в текущей сети (NoteHostFailed).
        /// Нужен автоподбору, чтобы не подставлять отказавшую семейную стратегию обратно как
        /// текущую (currentOwn) и не пробовать её «на доверии».</summary>
        internal static bool IsHostFailed(CustomStrategy st, string host)
        {
            if (st == null) return false;
            string key = HostFailedKey(host, TricksterEngine.LocalNet ?? "", st.Signature);
            lock (Gate)
            {
                return HostFailed.ContainsKey(key);
            }
        }

        /// <summary>Годится ли действующий приём автоподбора в этом проходе: встроенный (own == null) — да;
        /// своя стратегия — если не отказала ни в этой сети (tried, IsFailed), ни на этом хосте
        /// (NoteHostFailed). Вынесено из AutoTuneTricks, чтобы правило проверялось selftest'ом
        /// (ревью DeepSeek 28.12.2026).</summary>
        internal static bool CurrentUsable(CustomStrategy own, string host)
        {
            if (own == null) return true;
            return !IsFailed(own.Signature) && !IsHostFailed(own, host);
        }

        /// <summary>Снять отметки отказа в сети (engine-strategies-tried.txt) и на хосте (HostFailed)
        /// после успешного подтверждения своей стратегии (ConfirmOwnForHost, ревью DeepSeek 28.12.2026):
        /// иначе Verified=true, но IsVerifiedUsable/AutoTuneCustomIds/CurrentUsable её не видят.
        /// Отметка в tried убирается из памяти и файла; при сбое записи файла — откат (как NoteFailedLocked).</summary>
        internal static bool ClearFailMarks(int id, string host, string net)
        {
            lock (Gate)
            {
                CustomStrategy st;
                if (!Map.TryGetValue(id, out st)) return false;
                string n = net ?? "";
                string key = FailedKey(n, st.Signature);
                if (FailedKeys.Contains(key))
                {
                    string line = null;
                    for (int i = 0; i < FailedOrder.Count; i++)
                    {
                        if (FailedLineKey(FailedOrder[i]) == key) { line = FailedOrder[i]; break; }
                    }
                    FailedKeys.Remove(key);
                    if (line != null) FailedOrder.Remove(line);
                    if (!SaveFailedLocked())
                    {
                        FailedKeys.Add(key);
                        if (line != null) FailedOrder.Add(line);
                        return false;
                    }
                }
                HostFailed.Remove(HostFailedKey(host ?? "", n, st.Signature));
                return true;
            }
        }

        /// <summary>Подтверждённые свои стратегии, проверявшиеся на любом из хостов того же
        /// базового домена (redirector.googlevideo.com → rr6---sn-….googlevideo.com):
        /// запасной вариант для хостов без собственных кандидатов, когда встроенные приёмы
        /// исчерпаны. Точные кандидаты проверяются раньше; если кандидат хоста не сохранился,
        /// семейный список вернёт и стратегию, подтверждённую на самом хосте. По возрастанию id,
        /// без отмеченных неподходящими в текущей сети.</summary>
        public static int[] VerifiedFamilyIds(string host)
        {
            List<int> ids = new List<int>();
            string family = BaseDomain(host);
            if (family.Length == 0) return ids.ToArray();
            lock (Gate)
            {
                string net = TricksterEngine.LocalNet ?? "";
                foreach (KeyValuePair<int, CustomStrategy> kv in Map)
                {
                    CustomStrategy st = kv.Value;
                    if (!st.Verified) continue;
                    if (!HostsInFamily(st.Host, family)) continue;
                    if (FailedKeys.Contains(FailedKey(net, st.Signature))) continue;
                    ids.Add(kv.Key);
                }
                ids.Sort();
            }
            return ids.ToArray();
        }

        /// <summary>Есть ли среди подтверждённых хостов стратегии (через запятую) хост семьи.</summary>
        private static bool HostsInFamily(string hosts, string family)
        {
            if (string.IsNullOrEmpty(hosts)) return false;
            foreach (string raw in hosts.Split(','))
            {
                string h = raw.Trim();
                if (h.Length > 0 && string.Equals(BaseDomain(h), family, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>Добавить хост в список подтверждённых (через запятую, без дублей, не больше 16):
        /// семья стратегии не должна теряться, если её перепроверили на другом хосте.</summary>
        internal static string AppendConfirmedHost(string hosts, string host)
        {
            string h = (host ?? "").Trim();
            if (h.Length == 0) return hosts ?? "";
            List<string> list = new List<string>();
            if (!string.IsNullOrEmpty(hosts))
            {
                foreach (string raw in hosts.Split(','))
                {
                    string x = raw.Trim();
                    if (x.Length == 0) continue;
                    if (string.Equals(x, h, StringComparison.OrdinalIgnoreCase)) continue;   // дубль переносим в конец: последний — последняя проверка
                    bool dup = false;
                    foreach (string y in list) if (string.Equals(y, x, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) list.Add(x);
                }
            }
            list.Add(h);
            while (list.Count > 16) list.RemoveAt(0);
            return string.Join(",", list.ToArray());
        }

        /// <summary>Домены, у которых публичный суффикс — две метки (foo.co.uk → foo.co.uk).</summary>
        private static readonly HashSet<string> SecondLevel = new HashSet<string>(StringComparer.Ordinal)
        {
            "co.uk", "org.uk", "ac.uk", "gov.uk", "me.uk", "net.uk",
            "com.au", "net.au", "org.au", "edu.au", "gov.au",
            "co.jp", "ne.jp", "or.jp", "ac.jp", "go.jp",
            "com.br", "com.cn", "net.cn", "org.cn", "com.tw", "com.hk", "com.sg",
            "co.kr", "co.in", "co.za", "com.mx", "com.tr", "com.ua", "com.ru",
            "co.id", "co.th", "com.my", "com.ph", "com.vn", "com.ar", "com.co", "com.pe"
        };

        /// <summary>Базовый домен хоста — последние две метки (rr6---sn-x.googlevideo.com →
        /// googlevideo.com, youtube.com → youtube.com); для известных составных зон (co.uk и т.п.)
        /// — три метки; IP-литералы семьи не имеют (пусто). Список суффиксов короткий, а не полный
        /// публичный список: цели Трикстера — youtube/google/discord и типовые зоны.</summary>
        internal static string BaseDomain(string host)
        {
            if (string.IsNullOrEmpty(host)) return "";
            string h = host.Trim().TrimEnd('.').ToLowerInvariant();
            if (h.Length == 0) return "";
            IPAddress ip;
            if (IPAddress.TryParse(h, out ip)) return "";
            int last = h.LastIndexOf('.');
            if (last <= 0) return h;
            int prev = h.LastIndexOf('.', last - 1);
            if (prev < 0) return h;
            string two = h.Substring(prev + 1);
            if (!SecondLevel.Contains(two)) return two;
            int prev2 = prev > 0 ? h.LastIndexOf('.', prev - 1) : -1;
            return prev2 < 0 ? h : h.Substring(prev2 + 1);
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

        /// <summary>Подтверждённая запись с такой подписью. Провал на одном хосте не должен
        /// удалять её из файла — только помечать в этой сети как неподходящую.</summary>
        internal static bool IsVerifiedSignature(string sig)
        {
            if (string.IsNullOrEmpty(sig)) return false;
            lock (Gate)
            {
                foreach (CustomStrategy st in Map.Values)
                    if (st.Verified && string.Equals(st.Signature, sig, StringComparison.Ordinal)) return true;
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
                    if (SaveLocked()) return true;
                    Map[id] = st;                                              // r11: неудача записи — запись остаётся в памяти
                    return false;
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
                    st.Host = AppendConfirmedHost(st.Host, host ?? "");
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
                NoteFailedLocked(st.Signature, TricksterEngine.LocalNet ?? "");
                return true;
            }
        }

        /// <summary>Запомнить, что подпись не подошла в текущей сети (без удаления записи из
        /// engine-strategies.txt). Нужна для уже проверенных стратегий: провал на чужом хосте
        /// не должен стирать подтверждённую запись, но и повторять её в этой сети незачем.</summary>
        internal static bool NoteFailed(string sig)
        {
            if (string.IsNullOrEmpty(sig)) return false;
            lock (Gate)
            {
                return NoteFailedLocked(sig, TricksterEngine.LocalNet ?? "");
            }
        }

        /// <summary>Отметить отказ в захваченной сети: сеть могла смениться, пока шла проба.</summary>
        internal static bool NoteFailed(string sig, string net)
        {
            if (string.IsNullOrEmpty(sig)) return false;
            lock (Gate)
            {
                return NoteFailedLocked(sig, net ?? "");
            }
        }

        private static bool NoteFailedLocked(string sig, string net)
        {
            if (string.IsNullOrEmpty(sig)) return false;
            string key = FailedKey(net, sig);
            if (!FailedKeys.Add(key)) return false;
            string line = Esc(net) + "|" + sig + "|" + Today();
            FailedOrder.Add(line);
            List<string> dropped = null;
            if (FailedOrder.Count > MaxFailed)
            {
                int cut = FailedOrder.Count - MaxFailed;
                dropped = FailedOrder.GetRange(0, cut);
                TrimFailedLocked(cut);
            }
            if (SaveFailedLocked()) return true;
            FailedKeys.Remove(key);                                         // запись не ушла на диск — не считаем ключ запомненным
            FailedOrder.Remove(line);
            if (dropped != null)                                           // r12: вернуть и вытесненные trim-записи
            {
                FailedOrder.InsertRange(0, dropped);
                for (int i = 0; i < dropped.Count; i++)
                {
                    string oldKey = FailedLineKey(dropped[i]);
                    if (oldKey != null) FailedKeys.Add(oldKey);
                }
            }
            return false;
        }

        private static bool SaveFailedLocked()
        {
            try
            {
                Directory.CreateDirectory(DirOverride ?? TricksterEngine.DataDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(TriedHeader);
                for (int i = 0; i < FailedOrder.Count; i++) sb.AppendLine(FailedOrder[i]);
                return WriteAtomic(TriedPathName, sb.ToString());
            }
            catch
            {
                return false;
            }
        }

        private static void TrimFailedLocked(int count)
        {
            if (count <= 0) return;
            if (count > FailedOrder.Count) count = FailedOrder.Count;
            for (int i = 0; i < count; i++)
            {
                string oldKey = FailedLineKey(FailedOrder[i]);
                if (oldKey != null) FailedKeys.Remove(oldKey);
            }
            FailedOrder.RemoveRange(0, count);
        }

        private static string FailedKey(string net, string sig)
        {
            return (net ?? "") + "\n" + (sig ?? "");
        }

        private static string FailedLineKey(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            int a = line.IndexOf('|');
            int b = line.LastIndexOf('|');
            if (a < 0 || b <= a) return null; // пустая сеть (LocalNet == "") — допустимый ключ: строка начинается с '|'
            string sig = line.Substring(a + 1, b - a - 1);
            if (sig.Length == 0) return null;
            return FailedKey(Unesc(line.Substring(0, a)), sig);
        }

        private static string Esc(string s)
        {
            return (s ?? "").Replace("%", "%25").Replace("|", "%7C");
        }

        private static string Unesc(string s)
        {
            return (s ?? "").Replace("%7C", "|").Replace("%25", "%");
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
            lock (Gate)
            {
                foreach (CustomStrategy st in Stream())
                {
                    if (res.Count >= max) break;
                    string sig = st.Signature;
                    if (!seen.Add(sig)) continue;
                    if (FailedKeys.Contains(FailedKey(net, sig))) continue;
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

        internal static bool IsFailed(string sig)
        {
            lock (Gate)
            {
                return FailedKeys.Contains(FailedKey(TricksterEngine.LocalNet ?? "", sig));
            }
        }

        /// <summary>Подтверждена и не отмечена неподходящей в текущей сети — одной проверкой под Gate,
        /// без разрыва между Get и чтением Verified/IsFailed при конкурентной перезагрузке.</summary>
        internal static bool IsVerifiedUsable(int id)
        {
            lock (Gate)
            {
                CustomStrategy st;
                if (!Map.TryGetValue(id, out st) || !st.Verified) return false;
                return !FailedKeys.Contains(FailedKey(TricksterEngine.LocalNet ?? "", st.Signature));
            }
        }

        private static bool HasSignatureLocked(string sig)
        {
            foreach (CustomStrategy known in Map.Values)
                if (known.Signature == sig) return true;
            return false;
        }

        private static IEnumerable<CustomStrategy> Stream()
        {
            List<int> ids = new List<int>();
            foreach (KeyValuePair<int, CustomStrategy> kv in Map)
                if (kv.Value.Verified) ids.Add(kv.Key);
            ids.Sort();
            foreach (int id in ids)
            {
                CustomStrategy v = Map[id].Clone();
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

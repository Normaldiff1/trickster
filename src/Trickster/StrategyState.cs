using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Единое состояние стратегий Трикстера (2.31.0): свои стратегии (подтверждённые, отказы в сети,
    /// отказы на хосте), выученные приёмы (хост, подсеть, сеть+хост), кандидаты фонового обучения
    /// и сеансовая память отказов (FailChain, FailHosts, FakeFailAt). Единственный владелец этих
    /// данных и единственная точка записи: <c>engine-state.txt</c> (одна атомарная замена файла).
    /// Старые файлы (engine-strategies.txt, engine-strategies-tried.txt, engine-tricks.txt,
    /// engine-candidates.txt) читаются при первом запуске после обновления (только чтение, ничего
    /// не пишем при загрузке), а затем <see cref="MigrateLegacy"/> делает их резервные копии
    /// (*.bak-2.31.0) и записывает состояние; дальше старые файлы поддерживаются как снимки
    /// для совместимости (лучшее усилие, ошибки снимков не отменяют сохранение состояния).
    ///
    /// Все изменения — под одним замком <see cref="Gate"/>. Порядок блокировок: Sync/NetSync →
    /// Gate; Gate — лист (никогда не берёт Sync/NetSync и не вызывает движковых функций, которые
    /// их берут). Исключение из листа — только вызовы-чтение реестра стратегий
    /// (CustomStrategies.Exists / TricksterEngine.TrickName), которые сами берут Gate повторно
    /// (Monitor реентерабелен).
    /// </summary>
    internal static class StrategyState
    {
        internal static readonly object Gate = new object();

        /// <summary>Каталог состояния. Единый для всех трёх фасадов (StoreDirOverride,
        /// CustomStrategies.DirOverride, ShadowLearn.DirOverride смотрят сюда).</summary>
        internal static string DirOverride;

        internal const string StateFileName = "engine-state.txt";
        internal const string StateHeader = "# Trickster state v1";
        internal const string OwnFileName = "engine-strategies.txt";
        internal const string TriedFileName = "engine-strategies-tried.txt";
        internal const string TricksFileName = "engine-tricks.txt";
        internal const string CandidatesFileName = "engine-candidates.txt";
        internal const string LegacyBackupSuffix = ".bak-2.31.0";

        internal const string OwnHeader = "# id|cuts|fakes|ovl|pat|rev|fool|ttl|host|дата|ок — свои стратегии десинка";
        internal const string TriedHeader = "# сеть|cuts|fakes|ovl|pat|rev|fool|ttl|дата — свои стратегии, не подошедшие в этой сети (повторно не пробуются)";
        internal const string TricksHeader = "# приём по хосту/подсети/сети+хосту: host|<sni>|… ; net|</24>|… ; net-host|<сеть>|<sni>|<приём>|<дата>";
        internal const string CandidatesHeader = "# сеть|host|приём|дата — альтернативы, найденные фоновым обучением (привязка к сети)";

        internal const int TricksEpoch = 3;
        internal const int MaxFailed = 20000;
        internal const int HostFailedMax = 1024;

        // --- свои стратегии ---
        internal static readonly Dictionary<int, CustomStrategy> Map = new Dictionary<int, CustomStrategy>();
        internal static readonly List<string> FailedOrder = new List<string>();
        internal static readonly HashSet<string> FailedKeys = new HashSet<string>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, DateTime> HostFailed = new Dictionary<string, DateTime>();

        // --- выученные приёмы ---
        internal static readonly Dictionary<string, int> TrickByHost = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string, int> TrickByNet = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string, int> TrickByNetHost = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string, DateTime> TrickStamp = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        internal static readonly HashSet<string> NetHostKnown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // --- сеансовая память отказов ---
        internal sealed class FailChainState
        {
            public string Net;

            public readonly HashSet<int> Tried = new HashSet<int>();
        }

        internal static readonly HashSet<string> FailHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string, DateTime> FakeFailAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string, FailChainState> FailChain = new Dictionary<string, FailChainState>(StringComparer.OrdinalIgnoreCase);

        // --- кандидаты фонового обучения ---
        private static List<string> _candLines = new List<string>();
        private static List<string[]> _candCache = new List<string[]>();

        private static bool _legacyMode;
        private static int _legacySkippedNetHost;
        private static volatile bool _dirty;
        private static long _gen;
        // 2.31.4 (ревью DeepSeek, NIT): поколение сохраняется как _gen + 1, поэтому long.MaxValue не принимаем —
        // иначе следующее сохранение записало бы отрицательный номер и состояние перестало бы читаться
        private const long MaxGen = long.MaxValue - 1;

        internal static string StateDir
        {
            get { return DirOverride ?? TricksterEngine.DataDir; }
        }

        internal static string StatePath
        {
            get { return Path.Combine(StateDir, StateFileName); }
        }

        internal static string OwnPath
        {
            get { return Path.Combine(StateDir, OwnFileName); }
        }

        internal static string TriedPath
        {
            get { return Path.Combine(StateDir, TriedFileName); }
        }

        internal static string TricksPath
        {
            get { return Path.Combine(StateDir, TricksFileName); }
        }

        internal static string CandidatesPath
        {
            get { return Path.Combine(StateDir, CandidatesFileName); }
        }

        internal static string Today()
        {
            return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        internal static string Esc(string s)
        {
            return (s ?? "").Replace("%", "%25").Replace("|", "%7C");
        }

        internal static string Unesc(string s)
        {
            return (s ?? "").Replace("%7C", "|").Replace("%25", "%");
        }

        internal static string FailedKey(string net, string sig)
        {
            return (net ?? "") + "\n" + (sig ?? "");
        }

        internal static string FailedLineKey(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            int a = line.IndexOf('|');
            int b = line.LastIndexOf('|');
            if (a < 0 || b <= a) return null;
            string sig = line.Substring(a + 1, b - a - 1);
            if (sig.Length == 0) return null;
            return FailedKey(Unesc(line.Substring(0, a)), sig);
        }

        // =====================================================================================
        // Загрузка
        // =====================================================================================

        /// <summary>Полная перезагрузка состояния из StateDir. Если engine-state.txt нет (или он
        /// нечитаем) — читает старые файлы; при загрузке НИЧЕГО не пишет на диск. Сеансовые
        /// FailChain/FailHosts/FakeFailAt очищаются. Вызывать из UI/старта движка, не из пакетного пути.</summary>
        internal static void Load()
        {
            lock (Gate)
            {
                ClearDataLocked();
                _legacyMode = false;
                _legacySkippedNetHost = 0;
                _dirty = false;
                _gen = 0;
                bool stateExists = false;
                bool loaded = false;
                bool fromBak = false;
                long stateGen = 0;
                try
                {
                    stateExists = File.Exists(StatePath);
                    if (stateExists)
                    {
                        loaded = TryLoadStateFileLocked(StatePath, out stateGen);
                    }
                }
                catch
                {
                    loaded = false;
                }
                // 2.31.4 (ревью DeepSeek): снимки старых файлов пишутся best-effort и могут отстать от
                // engine-state.txt и .bak. Каждое сохранение получает номер поколения (# gen: N в state и
                // во всех снимках); снимки принимаем, только если все четыре целы и одного поколения и
                // не старше .bak, иначе пробуем более новое поколение из .bak. То же правило действует,
                // когда engine-state.txt нет или он повреждён: .bak не хуже снимков (ревью DeepSeek, MINOR).
                long snapGen = 0;
                bool snapsOk = false;
                if (!loaded)
                {
                    snapsOk = SnapshotsValidLocked(out snapGen);
                    long bakGen = 0;
                    bool bakOk = false;
                    try
                    {
                        string bakPath = StatePath + ".bak";
                        if (File.Exists(bakPath)) bakOk = TryLoadStateFileLocked(bakPath, out bakGen);
                    }
                    catch
                    {
                        bakOk = false;
                    }
                    if (bakOk && (!snapsOk || bakGen > snapGen))
                    {
                        loaded = true;
                        fromBak = true;
                        stateGen = bakGen;
                    }
                }
                if (loaded)
                {
                    _gen = stateGen;
                    RebuildKnownLocked();
                    if (fromBak) _dirty = true;   // рабочий файл перезапишется при ближайшем сохранении
                    return;
                }
                ClearDataLocked();
                if (stateExists)
                {
                    // Рабочий файл не прочитан (и либо снимки целы, либо .bak тоже не прочитан): частично
                    // прочитанное состояние не принимаем — читаем снимки старых файлов как есть,
                    // без автоматической миграции (следующая запись создаст новый файл состояния).
                    LoadLegacyLocked(false);
                    if (snapsOk) _gen = snapGen;
                    RebuildKnownLocked();
                    return;
                }
                _legacyMode = true;
                bool any = LoadLegacyLocked(true);
                if (!any)
                {
                    _legacyMode = false;
                }
                else
                {
                    if (snapsOk) _gen = snapGen;
                }
                RebuildKnownLocked();
            }
        }

        /// <summary>Читает и применяет engine-state.txt (или его копию .bak). false — файл не
        /// прочитан целиком или повреждён; в память в этом случае ничего не записано.</summary>
        private static bool TryLoadStateFileLocked(string path, out long gen)
        {
            gen = 0;
            string[] lines = File.ReadAllLines(path);
            if (lines.Length == 0 || !string.Equals((lines[0] ?? "").Trim(), StateHeader, StringComparison.Ordinal)) return false;
            return ParseStateLocked(lines, out gen);
        }

        /// <summary>2.31.4: все четыре снимка старых файлов целы — существуют, с ожидаемым заголовком, без
        /// битых строк и с одним номером поколения (# gen: N). Номер поколения сравнивается с .bak в Load.</summary>
        private static bool SnapshotsValidLocked(out long gen)
        {
            gen = 0;
            try
            {
                long g1, g2, g3, g4;
                if (!SnapshotFileValid(OwnPath, OwnHeader, 1, out g1)) return false;
                if (!SnapshotFileValid(TriedPath, TriedHeader, 2, out g2)) return false;
                if (!SnapshotFileValid(TricksPath, TricksHeader, 3, out g3)) return false;
                if (!SnapshotFileValid(CandidatesPath, CandidatesHeader, 4, out g4)) return false;
                if (g1 != g2 || g1 != g3 || g1 != g4) return false;
                gen = g1;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool SnapshotFileValid(string path, string header, int kind, out long gen)
        {
            gen = 0;
            if (!File.Exists(path)) return false;
            string[] lines = File.ReadAllLines(path);
            if (lines.Length == 0 || !string.Equals((lines[0] ?? "").Trim(), header, StringComparison.Ordinal)) return false;
            bool sawGen = false;
            for (int i = 1; i < lines.Length; i++)
            {
                string s = (lines[i] ?? "").Trim();
                if (s.Length == 0) continue;
                if (s[0] == '#')
                {
                    if (s.StartsWith("# gen:", StringComparison.Ordinal))
                    {
                        long g;
                        if (sawGen || !long.TryParse(s.Substring(6).Trim(), out g) || g < 0 || g > MaxGen) return false;
                        sawGen = true;
                        gen = g;
                    }
                    continue;
                }
                if (kind == 1 && !ValidOwnLine(s)) return false;
                if (kind == 2 && !ValidTriedLine(s)) return false;
                if (kind == 3 && !ValidTrickLine(s)) return false;
                if (kind == 4 && !ValidCandidateLine(s)) return false;
            }
            return true;
        }

        /// <summary>Однократная миграция старых файлов после обновления: резервные копии
        /// (*.bak-2.31.0), затем первая запись engine-state.txt и снимков. Если копию сделать
        /// не удалось — старые файлы не трогаем, попробуем в следующий раз (состояние в памяти
        /// при этом уже загружено из старых файлов). Вызывается из старта движка.</summary>
        internal static void MigrateLegacy()
        {
            string logMessage = null;
            lock (Gate)
            {
                if (!_legacyMode) return;
                if (!BackupLegacyFile(OwnPath) || !BackupLegacyFile(TriedPath) || !BackupLegacyFile(TricksPath) || !BackupLegacyFile(CandidatesPath))
                {
                    return;
                }
                if (!SaveLocked()) return;
                _legacyMode = false;
                if (_legacySkippedNetHost > 0)
                {
                    logMessage = "Трикстер: matrix:legacy матрица сеть+хост: пропущено " + _legacySkippedNetHost + " записей старого формата (до 2.29.1) — приёмы переучим";
                    _legacySkippedNetHost = 0;
                }
            }
            if (logMessage != null && TricksterEngine.Log != null) TricksterEngine.Log(logMessage);
        }

        private static bool BackupLegacyFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return true;
                string backup = path + LegacyBackupSuffix;
                if (File.Exists(backup))
                {
                    // 2.31.2: существующая копия годится, только если она непустая и совпадает с текущим файлом;
                    // битую или устаревшую не затираем — текущий файл сохраняем рядом под уникальным именем
                    if (SameFileContent(path, backup)) return true;
                    File.Copy(path, backup + "-" + Guid.NewGuid().ToString("N").Substring(0, 8), false);
                    return true;
                }
                File.Copy(path, backup);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool SameFileContent(string a, string b)
        {
            try
            {
                byte[] x = File.ReadAllBytes(a);
                byte[] y = File.ReadAllBytes(b);
                if (x.Length == 0 || x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Данные из файлов (свои, приёмы, кандидаты). Сеансовая память отказов
        /// (FailChain, FailHosts, FakeFailAt) при перечитывании файла не трогается — её
        /// сбрасывает только явный ClearSession (старт движка) или истечение записей.</summary>
        private static void ClearDataLocked()
        {
            Map.Clear();
            FailedOrder.Clear();
            FailedKeys.Clear();
            TrickByHost.Clear();
            TrickByNet.Clear();
            TrickByNetHost.Clear();
            TrickStamp.Clear();
            NetHostKnown.Clear();
            _candLines = new List<string>();
            _candCache = new List<string[]>();
            StrategyMetrics.ClearLocked();
            DpiDiag.ClearLocked();
        }

        internal static void ClearSession()
        {
            lock (Gate)
            {
                FailHosts.Clear();
                FakeFailAt.Clear();
                FailChain.Clear();
                HostFailed.Clear();   // 2.31.2: отметки отказов своих на хосте — память сеанса, перечитывание файла их не стирает
            }
        }

        /// <summary>Разбор engine-state.txt. false — файл структурно неполон или повреждён
        /// (нет хотя бы одной из четырёх секций, секция повторяется, неизвестная секция,
        /// битая строка): тогда Load не принимает частично прочитанное состояние и поднимает
        /// данные из снимков старых файлов. До возврата true ничего в память не пишется.</summary>
        private static bool ParseStateLocked(string[] lines, out long gen)
        {
            gen = 0;
            List<string> own = new List<string>();
            List<string> tried = new List<string>();
            List<string> tricks = new List<string>();
            List<string> cand = new List<string>();
            List<string> metrics = new List<string>();
            List<string> diag = new List<string>();
            int section = 0;
            bool sawOwn = false, sawTried = false, sawTricks = false, sawCand = false, sawMetrics = false, sawDiag = false;
            bool ok = true;
            long parsedGen = 0;
            bool sawGen = false;
            for (int i = 1; i < lines.Length; i++)
            {
                string s = (lines[i] ?? "").Trim();
                if (s.Length == 0) continue;
                if (s == "[own]") { if (sawOwn) ok = false; sawOwn = true; section = 1; continue; }
                if (s == "[tried]") { if (sawTried) ok = false; sawTried = true; section = 2; continue; }
                if (s == "[tricks]") { if (sawTricks) ok = false; sawTricks = true; section = 3; continue; }
                if (s == "[candidates]") { if (sawCand) ok = false; sawCand = true; section = 4; continue; }
                if (s == "[metrics]") { if (sawMetrics) ok = false; sawMetrics = true; section = 5; continue; }
                if (s == "[diag]") { if (sawDiag) ok = false; sawDiag = true; section = 6; continue; }
                if (s[0] == '[') { ok = false; section = 0; continue; }
                if (section == 0)
                {
                    if (s[0] != '#') ok = false;
                    else if (s.StartsWith("# gen:", StringComparison.Ordinal))
                    {
                        long g;
                        if (sawGen || !long.TryParse(s.Substring(6).Trim(), out g) || g < 0 || g > MaxGen) ok = false;
                        else { sawGen = true; parsedGen = g; }
                    }
                    continue;
                }
                if (s[0] == '#')
                {
                    if (section == 3) tricks.Add(s);   // строка «# epoch: N» внутри секции приёмов
                    continue;
                }
                if (section == 1)
                {
                    if (!ValidOwnLine(s)) { ok = false; continue; }
                    own.Add(s);
                }
                else if (section == 2)
                {
                    if (!ValidTriedLine(s)) { ok = false; continue; }
                    tried.Add(s);
                }
                else if (section == 3)
                {
                    if (!ValidTrickLine(s)) { ok = false; continue; }
                    tricks.Add(s);
                }
                else if (section == 4)
                {
                    if (!ValidCandidateLine(s)) { ok = false; continue; }
                    cand.Add(s);
                }
                else if (section == 5)
                {
                    if (!StrategyMetrics.ValidLine(s)) { ok = false; continue; }
                    metrics.Add(s);
                }
                else
                {
                    if (!DpiDiag.ValidLine(s)) { ok = false; continue; }
                    diag.Add(s);
                }
            }
            if (!(sawOwn && sawTried && sawTricks && sawCand)) return false;
            if (!ok) return false;
            ApplyOwnLocked(own);
            ApplyTriedLocked(tried);
            bool needRewrite;
            int legacyNetHost;
            ApplyTricksLinesLocked(tricks, out needRewrite, out legacyNetHost);
            _candLines = cand;
            _candCache = ParseCandidateLines(cand);
            StrategyMetrics.ApplyLinesLocked(metrics);
            DpiDiag.ApplyLinesLocked(diag);
            gen = parsedGen;
            return true;
        }

        private static bool ValidOwnLine(string s)
        {
            CustomStrategy st;
            if (!CustomStrategy.TryParse(s, out st)) return false;
            return s.Split('|').Length >= 10;   // id|…сигнатура…|host|date|verified
        }

        private static bool ValidTriedLine(string s)
        {
            if (FailedLineKey(s) == null) return false;
            int b = s.LastIndexOf('|');
            if (b <= 0 || b + 1 >= s.Length) return false;
            DateTime d;
            return DateTime.TryParseExact(s.Substring(b + 1), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        }

        private static bool ValidTrickLine(string s)
        {
            string[] f = s.Split('|');
            int t;
            if (f[0] == "net-host")
            {
                return f.Length >= 5 && f[1].Length > 0 && f[2].Length > 0 && int.TryParse(f[3], out t) && t >= 0;
            }
            if (f[0] == "host" || f[0] == "net")
            {
                return f.Length >= 3 && f[1].Length > 0 && int.TryParse(f[2], out t) && t >= 0;
            }
            return false;
        }

        private static bool ValidCandidateLine(string s)
        {
            string[] f = s.Split('|');
            int t;
            if (f.Length < 3 || f[0].Length == 0 || f[1].Length == 0) return false;
            if (int.TryParse(f[2], out t)) return t >= 0;
            // старый формат кандидатов до привязки к сети: host|trick|date (CandidatesFor их и так пропускает);
            // такие строки остаются в списке после миграции, поэтому не считаем их порчей файла
            DateTime d;
            if (f.Length == 3 && int.TryParse(f[1], out t) && t >= 0)
            {
                return DateTime.TryParseExact(f[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
            }
            return false;
        }

        private static bool LoadLegacyLocked(bool collectLegacyFlags)
        {
            bool any = false;
            try
            {
                if (File.Exists(OwnPath))
                {
                    any = true;
                    ApplyOwnLocked(new List<string>(File.ReadAllLines(OwnPath)));
                }
            }
            catch
            {
            }
            try
            {
                if (File.Exists(TriedPath))
                {
                    any = true;
                    ApplyTriedLocked(new List<string>(File.ReadAllLines(TriedPath)));
                }
            }
            catch
            {
            }
            try
            {
                if (File.Exists(TricksPath))
                {
                    any = true;
                    bool needRewrite;
                    int legacyNetHost;
                    ApplyTricksLinesLocked(new List<string>(File.ReadAllLines(TricksPath)), out needRewrite, out legacyNetHost);
                    if (collectLegacyFlags)
                    {
                        _legacySkippedNetHost = legacyNetHost;
                        _legacyRewrite = needRewrite;
                    }
                }
            }
            catch
            {
            }
            try
            {
                if (File.Exists(CandidatesPath))
                {
                    any = true;
                    _candLines = CleanCandidateLines(new List<string>(File.ReadAllLines(CandidatesPath)));
                    _candCache = ParseCandidateLines(_candLines);
                }
            }
            catch
            {
            }
            return any;
        }

        private static bool _legacyRewrite;

        private static void ApplyOwnLocked(List<string> lines)
        {
            if (lines == null) return;
            for (int i = 0; i < lines.Count; i++)
            {
                CustomStrategy st;
                if (CustomStrategy.TryParse(lines[i], out st)) Map[st.Id] = st;
            }
        }

        private static void ApplyTriedLocked(List<string> lines)
        {
            if (lines == null) return;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = (lines[i] ?? "").Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string key = FailedLineKey(line);
                if (key == null || !FailedKeys.Add(key)) continue;
                FailedOrder.Add(line);
            }
            if (FailedOrder.Count > MaxFailed) TrimFailedLocked(FailedOrder.Count - MaxFailed);
        }

        private static void ApplyTricksLinesLocked(List<string> lines, out bool needRewrite, out int legacyNetHost)
        {
            int epoch = 0;
            bool flag = false;
            legacyNetHost = 0;
            needRewrite = false;
            if (lines == null) return;
            for (int i = 0; i < lines.Count; i++)
            {
                string text = (lines[i] ?? "").Trim();
                if (text.StartsWith("# epoch:"))
                {
                    int result;
                    if (int.TryParse(text.Substring(8).Trim(), out result)) epoch = result;
                    continue;
                }
                if (text.Length == 0 || text.StartsWith("#")) continue;
                string[] f = text.Split('|');
                if (f[0] == "net-host")
                {
                    if (f.Length < 5 || f[1].Length == 0 || f[2].Length == 0) continue;
                    if (!f[1].StartsWith("v2:", StringComparison.Ordinal))
                    {
                        legacyNetHost++;
                        continue;
                    }
                    if (TricksterEngine.IsVoiceMediaHost(f[2]))
                    {
                        flag = true;
                        continue;
                    }
                    int t;
                    if (!int.TryParse(f[3], out t) || t < 0 || (t > TricksterEngine.TrickMaxBuilt && (t < 100 || !CustomStrategies.Exists(t)))) continue;
                    if (epoch < TricksEpoch && TricksterEngine.IsDiscordFamily(f[2]) && t != 0)
                    {
                        // старые записи Discord (эпоха < 3): прежний дефолт 4/3/1 и пробы без проверки тела — сбрасываем
                        flag = true;
                        continue;
                    }
                    DateTime stamp = DateTime.MinValue;
                    bool hasStamp = DateTime.TryParse(f[4], out stamp);
                    if ((t == 2 && !hasStamp) || (hasStamp && (DateTime.Now - stamp).TotalDays > 7.0) || (t == 2 && hasStamp && (DateTime.Now - stamp).TotalHours > 6.0)) continue;
                    TrickByNetHost[f[1] + "|" + f[2]] = t;
                    NetHostKnown.Add(f[2]);
                    if (hasStamp) TrickStamp["nh|" + f[1] + "|" + f[2]] = stamp;
                }
                else
                {
                    int t;
                    if (f.Length < 3 || !int.TryParse(f[2], out t) || t < 0 || (t > TricksterEngine.TrickMaxBuilt && (t < 100 || !CustomStrategies.Exists(t)))) continue;
                    if (f[0] == "host" && TricksterEngine.IsVoiceMediaHost(f[1]))
                    {
                        flag = true;
                        continue;
                    }
                    if (epoch < TricksEpoch && f[0] == "host" && TricksterEngine.IsDiscordFamily(f[1]) && t != 0)
                    {
                        flag = true;
                        continue;
                    }
                    DateTime stamp = DateTime.MinValue;
                    bool hasStamp = f.Length >= 4 && DateTime.TryParse(f[3], out stamp);
                    if ((t == 2 && hasStamp && (DateTime.Now - stamp).TotalHours > 6.0) || (t == 2 && !hasStamp) || (hasStamp && (DateTime.Now - stamp).TotalDays > 7.0)) continue;
                    if (epoch >= TricksEpoch - 1 || f[0] != "host" || !TricksterEngine.IsDiscordFamily(f[1]) || (t != 1 && t != 2))
                    {
                        if (f[0] == "host" && f[1].Length > 0)
                        {
                            TrickByHost[f[1]] = t;
                            if (hasStamp) TrickStamp["host|" + f[1]] = stamp;
                        }
                        else if (f[0] == "net" && f[1].Length > 0)
                        {
                            TrickByNet[f[1]] = t;
                            if (hasStamp) TrickStamp["net|" + f[1]] = stamp;
                        }
                    }
                    else
                    {
                        flag = true;
                    }
                }
            }
            needRewrite = epoch < 2 || flag;
        }

        private static List<string> CleanCandidateLines(List<string> lines)
        {
            List<string> res = new List<string>();
            if (lines == null) return res;
            for (int i = 0; i < lines.Count; i++)
            {
                string s = (lines[i] ?? "").Trim();
                if (s.Length == 0 || s[0] == '#') continue;
                res.Add(s);
            }
            return res;
        }

        private static List<string[]> ParseCandidateLines(List<string> body)
        {
            List<string[]> list = new List<string[]>();
            if (body == null) return list;
            for (int i = 0; i < body.Count; i++)
            {
                string s = (body[i] ?? "").Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                string[] f = s.Split('|');
                int t;
                if (f.Length < 3) continue;
                if (!int.TryParse(f[2], out t) || t < 0) continue;
                list.Add(new string[] { Unesc(f[0]), f[1], f[2] });
            }
            return list;
        }

        // =====================================================================================
        // Запись: единая точка — SaveLocked под Gate
        // =====================================================================================

        internal static bool Save()
        {
            lock (Gate)
            {
                return SaveLocked();
            }
        }

        /// <summary>Единственная запись состояния. Вызывающий уже держит Gate и при false
        /// откатывает свои изменения в памяти. Сначала атомарно пишется engine-state.txt;
        /// только после успеха — снимки старых файлов (лучшее усилие).</summary>
        private static bool SaveLocked()
        {
            // 2.31.4 (ревью Kimi/DeepSeek, NIT): на границе MaxGen не выходим за допустимый диапазон —
            // поколение остаётся MaxGen, и следующее чтение снова принимает и state, и снимки
            long newGen = _gen >= MaxGen ? MaxGen : _gen + 1;
            try
            {
                Directory.CreateDirectory(StateDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(StateHeader);
                sb.AppendLine("# gen: " + newGen);
                sb.AppendLine("[own]");
                AppendOwnLines(sb);
                sb.AppendLine("[tried]");
                AppendTriedLines(sb);
                sb.AppendLine("[tricks]");
                AppendTricksLines(sb);
                sb.AppendLine("[candidates]");
                AppendCandidateLines(sb);
                sb.AppendLine("[metrics]");
                StrategyMetrics.AppendLines(sb);
                sb.AppendLine("[diag]");
                DpiDiag.AppendLines(sb);
                if (!WriteAtomic(StatePath, sb.ToString())) return false;
            }
            catch
            {
                return false;
            }
            _dirty = false;
            _gen = newGen;
            WriteSnapshots(newGen);
            return true;
        }

        private static void AppendOwnLines(StringBuilder sb)
        {
            List<int> ids = new List<int>(Map.Keys);
            ids.Sort();
            for (int i = 0; i < ids.Count; i++)
            {
                CustomStrategy st = Map[ids[i]];
                string host = (st.Host ?? "").Replace('|', '/');
                string date = string.IsNullOrEmpty(st.Date) ? Today() : st.Date;
                sb.AppendLine(st.Id + "|" + st.Signature + "|" + host + "|" + date + "|" + (st.Verified ? 1 : 0));
            }
        }

        private static void AppendTriedLines(StringBuilder sb)
        {
            for (int i = 0; i < FailedOrder.Count; i++) sb.AppendLine(FailedOrder[i]);
        }

        private static void AppendTricksLines(StringBuilder sb)
        {
            sb.AppendLine("# epoch: " + TricksEpoch);
            foreach (KeyValuePair<string, int> item in TrickByHost)
            {
                sb.AppendLine("host|" + item.Key + "|" + item.Value + "|" + StampOf("host|" + item.Key));
            }
            foreach (KeyValuePair<string, int> item2 in TrickByNet)
            {
                sb.AppendLine("net|" + item2.Key + "|" + item2.Value + "|" + StampOf("net|" + item2.Key));
            }
            foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
            {
                int num = item3.Key.IndexOf('|');
                if (num > 0)
                {
                    string net = item3.Key.Substring(0, num);
                    string host = item3.Key.Substring(num + 1);
                    if (net.Length != 0 && host.Length != 0)
                    {
                        sb.AppendLine("net-host|" + net + "|" + host + "|" + item3.Value + "|" + StampOf("nh|" + item3.Key));
                    }
                }
            }
        }

        private static void AppendCandidateLines(StringBuilder sb)
        {
            for (int i = 0; i < _candLines.Count; i++) sb.AppendLine(_candLines[i]);
        }

        /// <summary>Снимки старых файлов для совместимости с тем же номером поколения (# gen: N). Ошибки
        /// игнорируются: источник истины — engine-state.txt (он уже записан). Старые версии пропускают
        /// строки-комментарии, поэтому откат на 2.30.63 читает снимки как раньше.</summary>
        private static void WriteSnapshots(long gen)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(OwnHeader);
                sb.AppendLine("# gen: " + gen);
                AppendOwnLines(sb);
                WriteAtomic(OwnPath, sb.ToString());
            }
            catch
            {
            }
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(TriedHeader);
                sb.AppendLine("# gen: " + gen);
                AppendTriedLines(sb);
                WriteAtomic(TriedPath, sb.ToString());
            }
            catch
            {
            }
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(TricksHeader);
                sb.AppendLine("# gen: " + gen);
                AppendTricksLines(sb);
                WriteAtomic(TricksPath, sb.ToString());
            }
            catch
            {
            }
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(CandidatesHeader);
                sb.AppendLine("# gen: " + gen);
                AppendCandidateLines(sb);
                WriteAtomic(CandidatesPath, sb.ToString());
            }
            catch
            {
            }
        }

        /// <summary>Атомарная замена файла: tmp → File.Replace (с резервной копией .bak), при
        /// отсутствии файла — File.Move; если Replace не поддержан ФС — пара Move через .old
        /// с восстановлением рабочего файла при неудаче. Рабочий файл в catch не удаляется.</summary>
        private static bool WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    string bak = path + ".bak";
                    try
                    {
                        if (File.Exists(bak)) File.Delete(bak);
                        File.Replace(tmp, path, bak);
                        return true;
                    }
                    catch (IOException) { }
                    catch (PlatformNotSupportedException) { }
                    catch (UnauthorizedAccessException) { }
                    string old = path + ".old";
                    try
                    {
                        File.Move(path, old);
                        try { File.Move(tmp, path); }
                        catch
                        {
                            try { File.Move(old, path); } catch { }
                            throw;
                        }
                        try { File.Delete(old); } catch { }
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

        // =====================================================================================
        // Свои стратегии (перенесено из CustomStrategies)
        // =====================================================================================

        public static CustomStrategy Get(int id)
        {
            lock (Gate)
            {
                CustomStrategy st;
                return Map.TryGetValue(id, out st) ? st : null;
            }
        }

        public static bool Exists(int id)
        {
            return Get(id) != null;
        }

        public static int OwnCount
        {
            get { lock (Gate) return Map.Count; }
        }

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

        internal static bool ShouldRememberFail(CustomStrategy st, string host)
        {
            if (st == null) return false;
            lock (Gate)
            {
                if (!st.Verified || string.IsNullOrEmpty(st.Host)) return true;
                return ConfirmedForHost(st, host);
            }
        }

        public static int[] AutoTuneCustomIds(string host)
        {
            int[] exact = VerifiedIdsForHost(host);
            int[] family = VerifiedFamilyIds(host);
            List<int> ids = new List<int>(exact);
            lock (Gate)
            {
                string net = TricksterEngine.LocalNet ?? "";
                // 2.31.10: внутри группы (свой хост, затем семейство) — по рейтингу реальных потоков
                StrategyMetrics.SortIdsLocked(net, host, ids);
                List<int> fam = new List<int>();
                for (int i = 0; i < family.Length; i++)
                {
                    bool dup = false;
                    for (int j = 0; j < ids.Count; j++) if (ids[j] == family[i]) { dup = true; break; }
                    if (dup) continue;
                    CustomStrategy st;
                    if (!Map.TryGetValue(family[i], out st)) continue;
                    if (HostFailed.ContainsKey(HostFailedKey(host, net, st.Signature))) continue;
                    fam.Add(family[i]);
                }
                StrategyMetrics.SortIdsLocked(net, host, fam);
                ids.AddRange(fam);
            }
            return ids.ToArray();
        }

        private static string HostFailedKey(string host, string net, string signature)
        {
            return (host ?? "").Trim().ToLowerInvariant() + "\n" + (net ?? "") + "\n" + (signature ?? "");
        }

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

        internal static bool IsHostFailed(CustomStrategy st, string host)
        {
            if (st == null) return false;
            string key = HostFailedKey(host, TricksterEngine.LocalNet ?? "", st.Signature);
            lock (Gate)
            {
                return HostFailed.ContainsKey(key);
            }
        }

        internal static bool CurrentUsable(CustomStrategy own, string host)
        {
            if (own == null) return true;
            return !IsFailed(own.Signature) && !IsHostFailed(own, host);
        }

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
                    if (!SaveLocked())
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

        private static readonly HashSet<string> SecondLevel = new HashSet<string>(StringComparer.Ordinal)
        {
            "co.uk", "org.uk", "ac.uk", "gov.uk", "me.uk", "net.uk",
            "com.au", "net.au", "org.au", "edu.au", "gov.au",
            "co.jp", "ne.jp", "or.jp", "ac.jp", "go.jp",
            "com.br", "com.cn", "net.cn", "org.cn", "com.tw", "com.hk", "com.sg",
            "co.kr", "co.in", "co.za", "com.mx", "com.tr", "com.ua", "com.ru",
            "co.id", "co.th", "com.my", "com.ph", "com.vn", "com.ar", "com.co", "com.pe"
        };

        internal static string BaseDomain(string host)
        {
            if (string.IsNullOrEmpty(host)) return "";
            string h = host.Trim().TrimEnd('.').ToLowerInvariant();
            if (h.Length == 0) return "";
            System.Net.IPAddress ip;
            if (System.Net.IPAddress.TryParse(h, out ip)) return "";
            int last = h.LastIndexOf('.');
            if (last <= 0) return h;
            int prev = h.LastIndexOf('.', last - 1);
            if (prev < 0) return h;
            string two = h.Substring(prev + 1);
            if (!SecondLevel.Contains(two)) return two;
            int prev2 = prev > 0 ? h.LastIndexOf('.', prev - 1) : -1;
            return prev2 < 0 ? h : h.Substring(prev2 + 1);
        }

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
                    string oldHost = st.Host;
                    string oldDate = st.Date;
                    bool oldVerified = st.Verified;
                    st.Host = AppendConfirmedHost(st.Host, host ?? "");
                    st.Date = Today();
                    st.Verified = true;
                    if (SaveLocked()) return true;
                    st.Host = oldHost;                                         // M5: файл не записался — откатываем все три поля
                    st.Date = oldDate;
                    st.Verified = oldVerified;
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

        internal static bool NoteFailed(string sig)
        {
            if (string.IsNullOrEmpty(sig)) return false;
            lock (Gate)
            {
                return NoteFailedLocked(sig, TricksterEngine.LocalNet ?? "");
            }
        }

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
            if (SaveLocked()) return true;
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

        internal static bool IsFailed(string sig)
        {
            lock (Gate)
            {
                return FailedKeys.Contains(FailedKey(TricksterEngine.LocalNet ?? "", sig));
            }
        }

        internal static bool IsVerifiedUsable(int id)
        {
            lock (Gate)
            {
                CustomStrategy st;
                if (!Map.TryGetValue(id, out st) || !st.Verified) return false;
                return !FailedKeys.Contains(FailedKey(TricksterEngine.LocalNet ?? "", st.Signature));
            }
        }

        internal static bool HasSignatureLocked(string sig)
        {
            foreach (CustomStrategy known in Map.Values)
                if (known.Signature == sig) return true;
            return false;
        }

        // =====================================================================================
        // Выученные приёмы (перенесено из Engine.Tricks)
        // =====================================================================================

        internal static string EncField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("%", "%25").Replace("|", "%7C");
        }

        internal static string DecField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("%7C", "|").Replace("%25", "%");
        }

        internal static string NetHostKey(string net, string host)
        {
            return EncField(net ?? "") + "|" + EncField(host ?? "");
        }

        internal static string NetOfKey(string key)
        {
            int num = key == null ? -1 : key.IndexOf('|');
            if (num > 0) return DecField(key.Substring(0, num));
            return "";
        }

        internal static string HostOfKey(string key)
        {
            int num = key == null ? -1 : key.IndexOf('|');
            if (num >= 0) return DecField(key.Substring(num + 1));
            return key ?? "";
        }

        internal static string StampOf(string key)
        {
            DateTime value;
            if (TrickStamp.TryGetValue(key, out value)) return value.ToString("yyyy-MM-dd HH:mm");
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }

        internal static bool OffExpiredLocked(string stampKey, int t)
        {
            if (t != 2) return false;
            DateTime value;
            if (!TrickStamp.TryGetValue(stampKey, out value)) return true;
            return (DateTime.Now - value).TotalMinutes >= 30.0;
        }

        internal static void RebuildKnownLocked()
        {
            NetHostKnown.Clear();
            foreach (string key in TrickByNetHost.Keys)
            {
                string h = HostOfKey(key);
                if (h.Length > 0) NetHostKnown.Add(h);
            }
        }

        internal static int CountTricks()
        {
            lock (Gate)
            {
                return TrickByHost.Count + TrickByNet.Count + TrickByNetHost.Count;
            }
        }

        /// <summary>Строки для engine-matrix.txt: net|host|имя приёма|дата (под Gate).</summary>
        internal static string[] MatrixLines()
        {
            List<string> res = new List<string>();
            lock (Gate)
            {
                foreach (KeyValuePair<string, int> item in TrickByNetHost)
                {
                    int num = item.Key.IndexOf('|');
                    if (num > 0)
                    {
                        res.Add(item.Key.Substring(0, num) + "|" + item.Key.Substring(num + 1) + "|" + TricksterEngine.TrickName(item.Value) + "|" + StampOf("nh|" + item.Key));
                    }
                }
            }
            return res.ToArray();
        }

        internal static void MarkDirty()
        {
            lock (Gate)
            {
                _dirty = true;
            }
        }

        internal static void FlushIfDirty()
        {
            lock (Gate)
            {
                if (_dirty) SaveLocked();
            }
        }

        /// <summary>Донести несохранённые изменения и перечитать состояние одним захватом Gate,
        /// чтобы Load не затёр изменения, сделанные между Flush и Load. Если сохранить не удалось,
        /// память не перечитывается: несохранённые изменения остаются в памяти и dirty.</summary>
        internal static void FlushAndLoad()
        {
            lock (Gate)
            {
                if (_dirty && !SaveLocked()) return;
                Load();   // Monitor реентерабелен
            }
        }

        /// <summary>Сохранить под Gate; при ошибке оставить состояние dirty, чтобы следующая
        /// запись (FlushIfDirty/FlushAndLoad) повторила попытку. Для изменений, которые не
        /// откатываются в памяти (сброс/удаление записей).</summary>
        private static bool SaveOrDirtyLocked()
        {
            if (SaveLocked()) return true;
            _dirty = true;
            return false;
        }

        internal static int ResetLearnedTricks()
        {
            lock (Gate)
            {
                int count = TrickByHost.Count + TrickByNet.Count + TrickByNetHost.Count;
                TrickByHost.Clear();
                TrickByNet.Clear();
                TrickByNetHost.Clear();
                NetHostKnown.Clear();
                TrickStamp.Clear();
                FailHosts.Clear();
                FakeFailAt.Clear();
                FailChain.Clear();
                SaveOrDirtyLocked();
                return count;
            }
        }

        internal static void ForgetHostTrick(string host)
        {
            if (string.IsNullOrEmpty(host)) return;
            lock (Gate)
            {
                List<string> list = null;
                foreach (KeyValuePair<string, int> item in TrickByNetHost)
                {
                    if (item.Key.IndexOf('|') >= 0 && string.Equals(HostOfKey(item.Key), host, StringComparison.OrdinalIgnoreCase))
                    {
                        if (list == null) list = new List<string>();
                        list.Add(item.Key);
                    }
                }
                if (list != null)
                {
                    foreach (string item2 in list)
                    {
                        TrickByNetHost.Remove(item2);
                        TrickStamp.Remove("nh|" + item2);
                    }
                }
                NetHostKnown.Remove(host);
                TrickByHost.Remove(host);
                TrickStamp.Remove("host|" + host);
                SaveOrDirtyLocked();
            }
        }

        internal static void DropExpiredOff()
        {
            lock (Gate)
            {
                bool flag = false;
                List<string> list = null;
                foreach (KeyValuePair<string, int> item in TrickByHost)
                {
                    if (item.Value == 2 && OffExpiredLocked("host|" + item.Key, item.Value))
                    {
                        if (list == null) list = new List<string>();
                        list.Add(item.Key);
                    }
                }
                if (list != null)
                {
                    foreach (string item2 in list)
                    {
                        TrickByHost.Remove(item2);
                        TrickStamp.Remove("host|" + item2);
                        FakeFailAt.Remove(item2);
                    }
                    flag = true;
                }
                List<string> list2 = null;
                foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
                {
                    if (item3.Value == 2 && OffExpiredLocked("nh|" + item3.Key, item3.Value))
                    {
                        if (list2 == null) list2 = new List<string>();
                        list2.Add(item3.Key);
                    }
                }
                if (list2 != null)
                {
                    foreach (string item4 in list2)
                    {
                        TrickByNetHost.Remove(item4);
                        TrickStamp.Remove("nh|" + item4);
                    }
                    flag = true;
                }
                List<string> list3 = null;
                foreach (KeyValuePair<string, int> item5 in TrickByNet)
                {
                    if (item5.Value == 2 && OffExpiredLocked("net|" + item5.Key, item5.Value))
                    {
                        if (list3 == null) list3 = new List<string>();
                        list3.Add(item5.Key);
                    }
                }
                if (list3 != null)
                {
                    foreach (string item6 in list3)
                    {
                        TrickByNet.Remove(item6);
                        TrickStamp.Remove("net|" + item6);
                    }
                    flag = true;
                }
                if (flag)
                {
                    RebuildKnownLocked();
                    SaveOrDirtyLocked();
                }
            }
        }

        internal static int ClearOffRecords()
        {
            lock (Gate)
            {
                int num = 0;
                bool flag = false;
                List<string> list = null;
                foreach (KeyValuePair<string, int> item in TrickByHost)
                {
                    if (item.Value == 2)
                    {
                        if (list == null) list = new List<string>();
                        list.Add(item.Key);
                    }
                }
                if (list != null)
                {
                    foreach (string item2 in list)
                    {
                        TrickByHost.Remove(item2);
                        TrickStamp.Remove("host|" + item2);
                        FakeFailAt.Remove(item2);
                    }
                    num += list.Count;
                    flag = true;
                }
                List<string> list2 = null;
                foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
                {
                    if (item3.Value == 2)
                    {
                        if (list2 == null) list2 = new List<string>();
                        list2.Add(item3.Key);
                    }
                }
                if (list2 != null)
                {
                    foreach (string item4 in list2)
                    {
                        FakeFailAt.Remove(HostOfKey(item4));
                        TrickByNetHost.Remove(item4);
                        TrickStamp.Remove("nh|" + item4);
                    }
                    num += list2.Count;
                    flag = true;
                }
                List<string> list3 = null;
                foreach (KeyValuePair<string, int> item5 in TrickByNet)
                {
                    if (item5.Value == 2)
                    {
                        if (list3 == null) list3 = new List<string>();
                        list3.Add(item5.Key);
                    }
                }
                if (list3 != null)
                {
                    foreach (string item6 in list3)
                    {
                        TrickByNet.Remove(item6);
                        TrickStamp.Remove("net|" + item6);
                    }
                    num += list3.Count;
                    flag = true;
                }
                if (flag)
                {
                    RebuildKnownLocked();
                    SaveOrDirtyLocked();
                }
                return num;
            }
        }

        // =====================================================================================
        // Кандидаты фонового обучения (перенесено из ShadowLearn)
        // =====================================================================================

        public static bool AddCandidate(string host, int trick, string net)
        {
            if (string.IsNullOrEmpty(host) || trick < 0 || string.IsNullOrEmpty(net)) return false;
            lock (Gate)
            {
                string line = Esc(net) + "|" + host + "|" + trick + "|" + Today();
                string trickText = trick.ToString(CultureInfo.InvariantCulture);
                string wantKey = Esc(net).ToLowerInvariant() + "|" + host.ToLowerInvariant() + "|" + trickText;
                List<string> body = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool found = false;
                for (int i = 0; i < _candLines.Count; i++)
                {
                    string s = (_candLines[i] ?? "").Trim();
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
                if (!found) body.Add(line);
                while (body.Count > 499) body.RemoveAt(0);
                List<string> prevLines = _candLines;
                List<string[]> prevCache = _candCache;
                _candLines = body;
                _candCache = ParseCandidateLines(body);
                if (!SaveLocked())
                {
                    _candLines = prevLines;
                    _candCache = prevCache;
                    return false;
                }
                return true;
            }
        }

        public static int[] CandidatesFor(string host, string net)
        {
            List<int> res = new List<int>();
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(net)) return res.ToArray();
            lock (Gate)
            {
                List<string[]> snap = _candCache;
                if (snap == null) return res.ToArray();
                for (int i = 0; i < snap.Count; i++)
                {
                    string[] e = snap[i];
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
                // 2.31.10: кандидаты по рейтингу реальных потоков (без данных — прежний порядок записи)
                StrategyMetrics.SortIdsLocked(net, host, res);
            }
            return res.ToArray();
        }

        public static int CandidateCount()
        {
            lock (Gate)
            {
                return _candLines.Count;
            }
        }

        internal static void RemoveFailChain(string host)
        {
            if (string.IsNullOrEmpty(host)) return;
            lock (Gate)
            {
                FailChain.Remove(host);
            }
        }
    }
}

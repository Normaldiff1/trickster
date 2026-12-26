using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        // ------------------------- автообновление списков Flowseal и DNS-списков

        // ponytail: раз в сутки скачиваем файлы целиком (они маленькие), без ETag и манифеста;
        // понадобится экономия трафика — сверять .service/version.txt перед скачиванием.
        private const string FlowsealRaw = "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/";
        private const string FlowsealHostsUrl = ".service/hosts";
        private static readonly string[] FlowsealListPaths = new string[]
        {
            "lists/list-general.txt", "lists/list-google.txt", "lists/list-exclude.txt",
            "lists/ipset-exclude.txt", ".service/ipset-service.txt"
        };
        private static readonly string[] FlowsealListNames = new string[]
        {
            "list-general.txt", "list-google.txt", "list-exclude.txt",
            "ipset-exclude.txt", "ipset-all.txt"
        };
        private const string ListsAutoStateFile = "lists-auto.txt";
        private const int ListsUpdateTimeoutMs = 25000;

        private static readonly object ListWriteGate = new object();   // один писатель live-списков: фон и кнопки интерфейса
        private System.Windows.Forms.Timer _listsTimer;
        private volatile bool _listsUpdating;
        private DateTime _listsLastOk = DateTime.MinValue;        // последнее успешное обновление (местное время)
        private DateTime _listsNextAttempt = DateTime.MinValue;   // после ошибки сеть не дёргаем раньше срока
        private Label _lblListsAuto;

        private void InitListsAutoUpdate()
        {
            try
            {
                string path = Path.Combine(_baseDir, ListsAutoStateFile);
                if (File.Exists(path))
                {
                    DateTime ok;
                    if (DateTime.TryParseExact(File.ReadAllText(path, Encoding.UTF8).Trim(), "o",
                            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out ok))
                        _listsLastOk = ok;
                }
            }
            catch { }
            RefreshListsAutoLabel();
            _listsTimer = new System.Windows.Forms.Timer();
            _listsTimer.Interval = 60000;
            _listsTimer.Tick += delegate { ListsAutoTick(); };
            _listsTimer.Start();
        }

        private void ListsAutoTick()
        {
            if (_listsUpdating) return;
            DateTime now = DateTime.Now;
            if (now < _listsNextAttempt) return;
            if (_listsLastOk != DateTime.MinValue && now - _listsLastOk < TimeSpan.FromHours(24)) return;
            UpdateListsFromFlowseal(false);
        }

        private void RefreshListsAutoLabel()
        {
            string when = _listsLastOk == DateTime.MinValue ? "ещё не обновлялись" : _listsLastOk.ToString("dd.MM HH:mm");
            SetListsAutoText("Списки Flowseal и DNS обновляются раз в сутки · последнее: " + when +
                             " · правки в user-списках не трогаются", Theme.Dim);
        }

        private void SetListsAutoText(string text, Color color)
        {
            if (_lblListsAuto == null || _lblListsAuto.IsDisposed) return;
            _lblListsAuto.Text = text;
            _lblListsAuto.ForeColor = color;
        }

        /// <summary>Скачать списки целей и DNS-списки из Flowseal и применить изменения.
        /// manual — нажата кнопка «Обновить списки» (пишем в журнал).</summary>
        private void UpdateListsFromFlowseal(bool manual)
        {
            if (_listsUpdating)
            {
                if (manual) Append("Обновление списков уже идёт.", Theme.Warn);
                return;
            }
            _listsUpdating = true;
            if (manual) Append("Обновление списков из Flowseal...", Theme.Warn);
            SetListsAutoText("Обновляю списки из Flowseal…", Theme.Warn);
            if (_lblListWarn != null) { _lblListWarn.Text = "скачиваю списки..."; _lblListWarn.ForeColor = Theme.Warn; }

            string listsDir = ListsDir, pristineDir = PristineDir, userDir = UserDir, baseDir = _baseDir;
            Task.Factory.StartNew(delegate
            {
                string error = null;
                int changed = 0, kept = 0, addedDomains = 0, addedPinDomains = 0, addedPinIps = 0;
                bool dnsChanged = false;
                try
                {
                    // 1. Скачиваем и проверяем всё до того, как что-то записать на диск.
                    Dictionary<string, string> fresh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < FlowsealListPaths.Length; i++)
                    {
                        string text = Updater.HttpGet(FlowsealRaw + FlowsealListPaths[i], ListsUpdateTimeoutMs);
                        bool cidr = FlowsealListNames[i].StartsWith("ipset-", StringComparison.Ordinal);
                        int lines;
                        if (!ListsAuto.LooksLikeList(text, cidr, cidr ? 3 : 10, out lines))
                            throw new InvalidOperationException(FlowsealListPaths[i] + ": ответ не похож на список");
                        fresh[FlowsealListNames[i]] = ListsAuto.Normalize(text);
                    }
                    int hostLines;
                    Dictionary<string, List<string>> hosts = ListsAuto.ParseHosts(
                        Updater.HttpGet(FlowsealRaw + FlowsealHostsUrl, ListsUpdateTimeoutMs), out hostLines);
                    if (hosts.Count < 5) throw new InvalidOperationException(".service/hosts: ответ не похож на hosts-файл");

                    // Замок общий с SaveCurrentList/ResetCurrentList: правка из интерфейса не может
                    // проиграть фоновой записи, а фон не запишет список поверх только что сохранённого.
                    lock (ListWriteGate)
                    {
                        // 2. Списки целей — заменяем целиком, только если содержимое изменилось.
                        // Список, который владелец правил (есть user\<имя>), не трогаем: иначе правка
                        // пропала бы из live, а ApplyUserLists() такие файлы при запуске не возвращает.
                        for (int i = 0; i < FlowsealListNames.Length; i++)
                        {
                            string name = FlowsealListNames[i];
                            if (File.Exists(Path.Combine(userDir, name))) { kept++; continue; }
                            string live = Path.Combine(listsDir, name);
                            string text = fresh[name];
                            if (!File.Exists(live) || ListsAuto.Normalize(File.ReadAllText(live, Encoding.UTF8)) != text)
                            {
                                WriteVerified(live, text, name);
                                changed++;   // до копии в pristine: live уже заменён, движок обязан перезапуститься
                            }
                            // pristine досинхронизируем и тогда, когда live уже совпадал с upstream:
                            // иначе «Сбросить к исходному» вернуло бы устаревший файл, а повторное
                            // обновление больше не попыталось бы его обновить.
                            string pristine = Path.Combine(pristineDir, name);
                            if (Directory.Exists(pristineDir) &&
                                (!File.Exists(pristine) || ListsAuto.Normalize(File.ReadAllText(pristine, Encoding.UTF8)) != text))
                            {
                                try { File.Copy(live, pristine, true); }
                                catch (Exception ex) { if (error == null) error = "pristine\\" + name + ": " + ex.Message; }
                            }
                        }

                        // 3. DNS-списки — только дополняем недостающим, чужие строки не трогаем.
                        string dohHostsPath = Path.Combine(baseDir, "doh-hosts.txt");
                        if (File.Exists(dohHostsPath))
                        {
                            string merged = ListsAuto.MergeDohHosts(File.ReadAllText(dohHostsPath, Encoding.UTF8), hosts.Keys, out addedDomains);
                            if (addedDomains > 0)
                            {
                                WriteVerified(dohHostsPath, merged, "doh-hosts.txt");
                                dnsChanged = true;
                            }
                        }
                        string dohPinsPath = Path.Combine(baseDir, "doh-pins.txt");
                        if (File.Exists(dohPinsPath))
                        {
                            string merged = ListsAuto.MergeDohPins(File.ReadAllText(dohPinsPath, Encoding.UTF8), hosts, out addedPinDomains, out addedPinIps);
                            if (addedPinDomains > 0 || addedPinIps > 0)
                            {
                                WriteVerified(dohPinsPath, merged, "doh-pins.txt");
                                dnsChanged = true;
                            }
                        }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        OnListsUpdated(error, changed, kept, dnsChanged, addedDomains, addedPinDomains, addedPinIps, manual);
                    });
                }
                catch { }
            });
        }

        private void OnListsUpdated(string error, int changed, int kept, bool dnsChanged, int addedDomains, int addedPinDomains, int addedPinIps, bool manual)
        {
            _listsUpdating = false;   // снимаем в UI-потоке, чтобы ручной запуск/таймер не начали второе задание раньше обработки этого
            bool any = changed > 0 || dnsChanged;
            // Применяем то, что успело записаться, даже если позже случилась ошибка: иначе повторное
            // обновление увидит «изменений нет» (changed == 0) и движок останется со старыми списками.
            if (any)
            {
                if (changed > 0 && _editor != null && !_editor.IsDisposed)
                {
                    if (!_editor.Modified) LoadListIntoEditor();
                    else Append("Список в редакторе не перечитан — есть несохранённые правки.", Theme.Warn);
                }
                if (changed > 0 && (_wantRunning || TricksterEngine.Running))
                {
                    Append("Перезапуск движка, чтобы применить новые списки.", Theme.Warn);
                    RestartForNewTargets();
                }
                if (dnsChanged && DohHostsWanted)
                {
                    Append("DNS-списки дополнены — обновляю записи hosts.", Theme.Warn);
                    ApplyDohHosts(true);
                }
            }

            if (error != null)
            {
                _listsNextAttempt = DateTime.Now.AddMinutes(30);
                string when = _listsLastOk == DateTime.MinValue ? "ещё не было" : _listsLastOk.ToString("dd.MM HH:mm");
                // Слева — короткий статус (380 px), повтор и последнее удачное — справа (308 px).
                SetListsAutoText("Списки Flowseal: ошибка — " + Fit(error, 28), Theme.Err);
                if (_lblListWarn != null) { _lblListWarn.Text = "повтор через 30 мин · последнее удачное: " + when; _lblListWarn.ForeColor = Theme.Dim; }
                Append("Списки Flowseal: ошибка — " + error + " (повтор через 30 мин)", Theme.Err);
                return;
            }
            _listsNextAttempt = DateTime.MinValue;
            _listsLastOk = DateTime.Now;
            try { File.WriteAllText(Path.Combine(_baseDir, ListsAutoStateFile), _listsLastOk.ToString("o"), new UTF8Encoding(false)); } catch { }

            if (any)
            {
                string info = changed > 0 ? "списков обновлено: " + changed : "";
                if (kept > 0) info += (info.Length > 0 ? " · " : "") + "твои списки не тронуты: " + kept;
                if (dnsChanged)
                {
                    string dns = "DNS: +" + addedDomains + " домен.";
                    if (addedPinDomains > 0 || addedPinIps > 0) dns += ", +" + addedPinDomains + " пин., +" + addedPinIps + " адр.";
                    info += (info.Length > 0 ? " · " : "") + dns;
                }
                // Слева — короткий статус в одну строку; счётчики не дублируют его, а идут справа.
                string brief = changed > 0 ? "списков: +" + changed : "";
                if (kept > 0) brief += (brief.Length > 0 ? " · " : "") + "твои: " + kept;
                if (dnsChanged)
                {
                    string dns = "DNS: +" + addedDomains + " домен.";
                    if (addedPinDomains > 0 || addedPinIps > 0) dns += ", +" + addedPinDomains + " пин., +" + addedPinIps + " адр.";
                    brief += (brief.Length > 0 ? " · " : "") + dns;
                }
                if (brief.Length == 0) brief = "обновлено " + _listsLastOk.ToString("HH:mm");
                // 380 px при Segoe UI 9pt: формулировка «правки в user-списках не тронуты» (417 px) обрезалась бы.
                SetListsAutoText("Списки Flowseal обновлены " + _listsLastOk.ToString("dd.MM HH:mm") + " · твои правки не тронуты", Theme.Ok);
                if (_lblListWarn != null) { _lblListWarn.Text = brief; _lblListWarn.ForeColor = Theme.Ok; }
                Append("Списки Flowseal обновлены: " + info, Theme.Ok);
            }
            else
            {
                SetListsAutoText("Списки Flowseal актуальны · твои правки не тронуты", Theme.Dim);
                if (_lblListWarn != null) { _lblListWarn.Text = "проверено " + _listsLastOk.ToString("dd.MM HH:mm") + (kept > 0 ? " · твои: " + kept : ""); _lblListWarn.ForeColor = Theme.Dim; }
                if (manual) Append("Списки Flowseal: изменений нет." + (kept > 0 ? " Твои списки не тронуты: " + kept : ""), Theme.Dim);
            }
        }

        /// <summary>Атомарная замена с проверкой SHA-256: live-файл либо старый, либо новый целиком.
        /// Пишем во временный файл рядом, сверяем хэш временного, затем File.Replace с .bak;
        /// при любой ошибке live-файл не меняется, при расхождении хэша после замены возвращаем .bak.</summary>
        private static void WriteVerified(string path, string text, string what)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            string expected = ListsAuto.Sha256Hex(bytes);
            string tmp = path + ".tmp";
            string bak = path + ".bak";
            bool replaced = false;
            try
            {
                File.WriteAllBytes(tmp, bytes);
                if (ListsAuto.Sha256Hex(File.ReadAllBytes(tmp)) != expected)
                    throw new IOException(what + ": SHA-256 временного файла не совпал");
                if (File.Exists(path))
                {
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Replace(tmp, path, bak, true);
                    replaced = true;
                }
                else
                {
                    File.Move(tmp, path);
                }
                if (ListsAuto.Sha256Hex(File.ReadAllBytes(path)) != expected)
                {
                    if (replaced && File.Exists(bak)) File.Copy(bak, path, true);
                    throw new IOException(what + ": SHA-256 записанного файла не совпал" + (replaced ? ", вернул резервную копию" : ""));
                }
            }
            catch
            {
                try { if (replaced && File.Exists(bak)) File.Copy(bak, path, true); } catch { }
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}

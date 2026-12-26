using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        // ------------------------------------------------ обновление программы

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFile(string path);

        private static void DeleteZoneIdentifier(string exePath)
        {
            try { DeleteFile(exePath + ":Zone.Identifier"); } catch { }
        }

        private void CleanupOldExe()
        {
            try
            {
                string old = Application.ExecutablePath + ".old";
                if (File.Exists(old)) File.Delete(old);
                // «трамплин» самообновления оставляет старые копии с меткой времени
                string exe = Application.ExecutablePath;
                string dir = Path.GetDirectoryName(exe);
                if (!string.IsNullOrEmpty(dir))
                {
                    foreach (string f in Directory.GetFiles(dir, Path.GetFileName(exe) + ".old-*"))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
            catch { }
        }

        private void CheckAppUpdate(bool silent)
        {
            if (_updatingApp) return;
            _updatingApp = true;
            if (!silent) { SetUpdateState("проверяю версию программы...", Theme.Warn); Append("Проверка обновлений программы...", Theme.Dim); }

            Task.Factory.StartNew(delegate
            {
                Updater.AppRelease rel = null;
                string error = null;
                try { rel = Updater.GetAppRelease(); }
                catch (Exception ex) { error = ex.Message; }

                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        // флаг снимается только на выходе: иначе повторный клик во время диалога
                        // запускал вторую проверку и вторую загрузку (ревью самообновления)
                        try
                        {
                            if (error != null || rel == null || string.IsNullOrEmpty(rel.Version))
                        {
                            if (!silent) { SetUpdateState("не удалось проверить программу", Theme.Err); Append("Проверка программы не удалась: " + (error ?? "нет ответа"), Theme.Err); }
                            return;
                        }
                        if (Updater.Compare(rel.Version, Program.AppVersion) <= 0)
                        {
                            SetUpdateState("программа актуальна: v" + Program.AppVersion, Theme.Ok);
                            if (!silent) Append("Программа актуальна: v" + Program.AppVersion, Theme.Ok);
                            return;
                        }

                        Append("Вышла новая версия программы: v" + rel.Version + " (у вас v" + Program.AppVersion + ")", Theme.Warn);
                        SetUpdateState("доступна программа v" + rel.Version, Theme.Warn);

                        if (silent && _quiet)
                        {
                            if (_tray != null) _tray.ShowBalloonTip(4000, "Trickster", "Вышла версия программы v" + rel.Version + ". Открой окно → «О программе».", ToolTipIcon.Info);
                            return;
                        }

                        if (string.IsNullOrEmpty(rel.AssetUrl))
                        {
                            Append("В релизе нет exe — открой релиз вручную.", Theme.Err);
                            try { Process.Start(Updater.AppReleasesPage); } catch { }
                            return;
                        }

                        DialogResult dr = MessageBox.Show(
                            "Вышла новая версия Trickster v" + rel.Version + " (у вас v" + Program.AppVersion + ").\n\n" +
                            "Обновить сейчас? Программа скачает новый exe, заменит файл и перезапустится — движок продолжит работу.",
                            "Trickster", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (dr != DialogResult.Yes) { Append("Обновление программы отложено.", Theme.Warn); return; }

                        DownloadAndApplyApp(rel);
                        }
                        finally { _updatingApp = false; }
                    });
                }
                catch { }
            });
        }

        private void DownloadAndApplyApp(Updater.AppRelease rel)
        {
            if (_downloadInFlight)
            {
                Append("Загрузка обновления уже идёт — дождись её.", Theme.Dim);
                return;
            }
            // уникальное имя: повторная попытка не должна упираться в уже скачанный файл
            string target = Path.Combine(Path.GetTempPath(),
                "Trickster-" + rel.Version + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
            SetUpdateState("скачивание программы...", Theme.Warn);
            Append("Скачиваю Trickster v" + rel.Version + " ...", Theme.Warn);

            _downloadInFlight = true;
            try
            {
            Task.Factory.StartNew(delegate
            {
                string part = target + ".part";
                string error = null;
                string want = null;
                try
                {
                    Updater.DownloadTo(rel.AssetUrl, part, null);
                    string shaSource;
                    want = FindReleaseSha(rel, out shaSource, out error);
                    if (want == null) { if (error == null) error = "SHA256 не найден — обновление отменено"; }
                    else
                    {
                        string got = Sha256OfFile(part);
                        if (!string.Equals(want, got, StringComparison.OrdinalIgnoreCase))
                            error = "SHA256 не совпал (ожидали " + want + ", получили " + got + ") — обновление отменено";
                        else
                        {
                            string usedSource = shaSource;
                            BeginInvoke((MethodInvoker)delegate
                            { Append("SHA256 сверен по источнику: " + usedSource + ".", Theme.Dim); });
                            if (File.Exists(target)) File.Delete(target);
                            File.Move(part, target);
                        }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                finally { try { if (File.Exists(part)) File.Delete(part); } catch { } }

                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        try
                        {
                            if (error != null)
                            {
                                Append("Не удалось скачать программу: " + error, Theme.Err);
                                SetUpdateState("обновление не удалось: " + Short(error, 60), Theme.Err);
                                // явную попытку не бросаем молча: показываем причину и путь к журналу
                                if (!_quiet)
                                    MessageBox.Show("Обновление не установлено.\n\n" + error +
                                        "\n\nПодробности — в журнале программы.", "Trickster",
                                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                return;
                            }
                            try
                            {
                                using (FileStream fs = File.OpenRead(target))
                                {
                                    if (fs.Length < 200000 || fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                                    {
                                        Append("Скачанный файл не похож на exe — обновление отменено.", Theme.Err);
                                        SetUpdateState("файл повреждён, обнови вручную", Theme.Err);
                                        return;
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                Append("Не удалось проверить скачанный файл: " + ex.Message, Theme.Err);
                                SetUpdateState("скачанный файл не читается: " + Short(ex.Message, 60), Theme.Err);
                                return;
                            }
                            SelfReplace(target, want);
                        }
                        finally { _downloadInFlight = false; }
                    });
                }
                catch { _downloadInFlight = false; }
            });
            }
            catch (Exception ex)
            {
                _downloadInFlight = false;
                Append("Не удалось запустить загрузку: " + ex.Message, Theme.Err);
                SetUpdateState("обновление не удалось: " + Short(ex.Message, 60), Theme.Err);
            }
        }

        /// <summary>SHA256 файла в hex (для проверки обновления).</summary>
        private static string Sha256OfFile(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// SHA-256 ожидаемого файла. Источники: digest выбранного asset (GitHub считает его сам) →
        /// блок «## SHA256» в теле релиза → SHA256.txt рядом в assets. Файла SHA256.txt в релизах
        /// проекта исторически нет (проверено 27.11.2026, HTTP 404), поэтому жёсткий гейт только на
        /// нём отменял любое обновление. Если два источника дают разные валидные хеши — обновление
        /// отменяется как противоречивое; полное отсутствие хеша — тоже отмена.
        /// </summary>
        private static string FindReleaseSha(Updater.AppRelease rel, out string source, out string error)
        {
            source = null;
            error = null;
            if (rel == null) { error = "нет данных о релизе"; return null; }

            string fromDigest = Updater.IsSha256Hex(rel.DigestSha) ? rel.DigestSha.ToUpperInvariant() : null;
            string fromBody = ShaFromBody(rel.Body);

            if (fromDigest != null && fromBody != null &&
                !string.Equals(fromDigest, fromBody, StringComparison.OrdinalIgnoreCase))
            {
                error = "источники SHA256 противоречат друг другу (digest " + fromDigest +
                        ", описание " + fromBody + ") — обновление отменено";
                return null;
            }
            if (fromDigest != null) { source = "digest GitHub"; return fromDigest; }
            if (fromBody != null) { source = "описание релиза"; return fromBody; }

            string why;
            string fromFile = FetchShaFile(rel.AssetUrl, out why);
            if (fromFile != null)
            {
                source = "SHA256.txt";
                return fromFile;
            }

            error = "не удалось получить SHA256: нет ни digest, ни блока SHA256 в описании, ни SHA256.txt (" +
                    (why ?? "файл недоступен") + ") — обновление отменено";
            return null;
        }

        /// <summary>64 hex-символа из тела релиза (блок «## SHA256» / «## Проверка целостности», строка «SHA-256 …»).</summary>
        private static string ShaFromBody(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            // Метка бывает «SHA-256» (с дефисом), а между ней и хешем стоит имя файла
            // «Trickster.exe» — его буквы a/e сами hex-символы, поэтому прежний шаблон
            // [^0-9a-f] не пропускал ни одно тело релиза.
            MatchCollection matches = Regex.Matches(body, @"(?is)sha-?256(?![0-9a-f]).{0,80}?(?<![0-9a-f])([0-9a-f]{64})(?![0-9a-f])");
            List<string> all = new List<string>();
            List<string> named = new List<string>();
            foreach (Match m in matches)
            {
                string hex = m.Groups[1].Value.ToUpperInvariant();
                if (!Updater.IsSha256Hex(hex)) continue;
                if (!all.Contains(hex)) all.Add(hex);
                if (m.Value.IndexOf("Trickster.exe", StringComparison.OrdinalIgnoreCase) >= 0 && !named.Contains(hex)) named.Add(hex);
            }
            if (all.Count == 1) return all[0];
            // Несколько разных хешей: берём только однозначно подписанный Trickster.exe, иначе — отказ.
            if (named.Count == 1) return named[0];
            return null;
        }

        /// <summary>SHA256.txt того же релиза (рядом в assets), если он есть; в why — причина отказа.</summary>
        private static string FetchShaFile(string assetUrl, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(assetUrl)) { why = "нет ссылки на asset"; return null; }
            int slash = assetUrl.LastIndexOf('/');
            if (slash <= 0) { why = "не разобрать ссылку на asset"; return null; }

            string shaUrl = assetUrl.Substring(0, slash + 1) + "SHA256.txt";
            string tmp = Path.Combine(Path.GetTempPath(), "zo-sha-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                Updater.DownloadTo(shaUrl, tmp, null);
                foreach (string line in File.ReadAllLines(tmp))
                {
                    string s = line.Trim();
                    if (s.Length < 64) continue;
                    string hex = s.Substring(0, 64);
                    if (Updater.IsSha256Hex(hex)) return hex.ToUpperInvariant();
                }
                why = "в файле нет строки из 64 hex-символов";
                return null;
            }
            catch (Exception ex) { why = ex.Message; return null; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        /// <summary>
        /// Подмена работающего exe. Замену делает отдельный скрипт PowerShell: он ждёт выхода старого
        /// процесса, переносит exe с повторами, сверяет SHA-256, при необходимости возвращает прежний
        /// файл и обязательно запускает программу заново. Всё пишется в журнал обновления, чтобы
        /// «установлено» не было обещанием без результата.
        /// </summary>
        private void SelfReplace(string newExe, string wantSha)
        {
            string cur = Application.ExecutablePath;
            try
            {
                DeleteZoneIdentifier(newExe);

                // Имя стратегии восстанавливается из настроек (LastStrategy), поэтому в аргументы его
                // не передаём: так в скрипт не попадают кавычки и & из пользовательского файла.
                string argLine = "--start --delay=2000 --after-update";
                if (_quiet) argLine = "--quiet " + argLine;

                string dir = Path.Combine(Path.GetTempPath(), "zo-update-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(dir);
                string scriptPath = Path.Combine(dir, "apply.ps1");
                string logPath = Path.Combine(dir, "apply.log");

                string ps = PsTemplate
                    .Replace("@@CUR@@", PsQuote(cur))
                    .Replace("@@NEW@@", PsQuote(newExe))
                    .Replace("@@WANT@@", PsQuote(wantSha ?? ""))
                    .Replace("@@ARGS@@", PsQuote(argLine))
                    .Replace("@@PID@@", Process.GetCurrentProcess().Id.ToString())
                    .Replace("@@LOG@@", PsQuote(logPath));
                File.WriteAllText(scriptPath, ps, new UTF8Encoding(true));

                Process.Start(new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });

                Append("Обновление: замена запущена, журнал — " + logPath, Theme.Warn);
                SetUpdateState("установка запущена, перезапуск", Theme.Warn);
                _reallyExit = true;
                CleanupBeforeExit();
                Program.ReleaseSingleInstance();   // новый экземпляр должен получить мьютекс сразу
                Application.Exit();
            }
            catch (Exception ex)
            {
                Append("Автообновление не удалось: " + ex.Message + " — скачай exe вручную из релиза.", Theme.Err);
                SetUpdateState("обнови вручную", Theme.Err);
            }
        }

        /// <summary>Кавычки внутри одинарной строки PowerShell удваиваются.</summary>
        private static string PsQuote(string s)
        {
            return (s ?? "").Replace("'", "''");
        }
        private const string PsTemplate = @"
$ErrorActionPreference = 'Continue'
$log = '@@LOG@@'
function L($m) { Add-Content -LiteralPath $log -Value ((Get-Date -Format 'HH:mm:ss') + ' ' + $m) }
$cur = '@@CUR@@'
$new = '@@NEW@@'
$want = '@@WANT@@'
$argLine = '@@ARGS@@'
L ('start: ' + $cur)
for ($i = 0; $i -lt 80; $i++) {
    if ((Get-Process -Id @@PID@@ -ErrorAction SilentlyContinue) -eq $null) { break }
    Start-Sleep -Milliseconds 500
}
L 'old process gone'
if (-not (Test-Path -LiteralPath $cur)) { L 'no current exe'; exit 1 }
if (-not (Test-Path -LiteralPath $new)) {
    L 'no new exe'
    try { Start-Process -FilePath $cur -ArgumentList $argLine } catch { L ('start cur: ' + $_.Exception.Message) }
    exit 1
}
$old = $cur + '.old-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + (Get-Random -Maximum 9999)
function Restore-Old {
    for ($r = 0; $r -lt 20; $r++) {
        if (-not (Test-Path -LiteralPath $old)) { return $false }
        try { Remove-Item -LiteralPath $cur -Force -ErrorAction Stop } catch { }
        if (Test-Path -LiteralPath $cur) { Start-Sleep -Milliseconds 300; continue }
        try { Move-Item -LiteralPath $old -Destination $cur -Force -ErrorAction Stop; L 'restored old'; return $true }
        catch { L ('restore: ' + $_.Exception.Message); Start-Sleep -Milliseconds 300 }
    }
    return $false
}
$ok = $false
$moved = $false
for ($i = 0; $i -lt 20; $i++) {
    try { Move-Item -LiteralPath $cur -Destination $old -Force -ErrorAction Stop; $moved = $true }
    catch { L ('move: ' + $_.Exception.Message); Start-Sleep -Milliseconds 500; continue }
    $copied = $false
    try { Copy-Item -LiteralPath $new -Destination $cur -Force -ErrorAction Stop; $copied = $true }
    catch { L ('copy: ' + $_.Exception.Message) }
    if ($copied -and $want -ne '') {
        $h = ''
        try { $h = (Get-FileHash -LiteralPath $cur -Algorithm SHA256).Hash } catch { L ('hash: ' + $_.Exception.Message) }
        if ($h -eq $want) { $ok = $true; break }
        L ('hash mismatch: ' + $h + ' != ' + $want)
    }
    break
}
$started = $false
if ($ok) {
    L 'replaced ok'
    try { Start-Process -FilePath $cur -ArgumentList $argLine -ErrorAction Stop; $started = $true } catch { L ('start new: ' + $_.Exception.Message) }
    if ($started) {
        try { Remove-Item -LiteralPath $old -Force -ErrorAction SilentlyContinue } catch { }
        try { Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue } catch { }
    }
}
if (-not $started) {
    if (-not $ok) { L ('FAILED: launch old (move=' + $moved + ')') }
    # если перенос не удался ни разу, текущий exe не тронут — его и запускаем;
    # если перенос состоялся, запускать можно только подтверждённо восстановленный old
    $safe = -not $moved
    if ($moved) {
        L 'rollback'
        $safe = Restore-Old
        if (-not $safe) { L 'FATAL: old file kept as .old-*, main exe missing' }
    }
    if (Test-Path -LiteralPath $cur) {
        if ($safe) {
            try { Start-Process -FilePath $cur -ArgumentList $argLine -ErrorAction Stop; L 'started old' } catch { L ('start old: ' + $_.Exception.Message) }
        } else {
            L 'main exe left unverified: not starting it'
        }
    } else {
        L 'nothing to start: main exe missing'
    }
}
";

        private void BuildAboutPage()
        {
            Panel p = NewPage("about");
            Ui.Header(p,"О программе","Trickster: собственный движок обработки трафика, списки целей, диагностика и профили сетей.");
            Panel hero = Ui.Card(p,Pad,88,704,112,Theme.Mix(Theme.AccentSoft,Theme.Panel,0.45f));
            Panel badge = new Panel { Location = new Point(16,24), Size = new Size(56,56), BackColor = Color.Transparent };
            badge.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                // квадрат и буква — по фактическому размеру панели (WinForms масштабирует её под DPI)
                int side = Math.Max(1, Math.Min(badge.Width, badge.Height)) - 1;
                var box = new Rectangle(0, 0, side, side);
                Theme.Card(e.Graphics,box,16,Theme.AccentSoft);
                Theme.Stroke(e.Graphics,box,16,Theme.Alpha(Theme.Accent,110),1f);
                Theme.DrawGlyphCentered(e.Graphics, "T", Theme.Display, Theme.Accent, box);
            };
            hero.Controls.Add(badge);
            Ui.Label(hero,"Trickster",Theme.Head,Theme.Text,88,20,360,28);
            Ui.Label(hero,"локальная панель управления сетевым движком",Theme.Body,Theme.Muted,88,54,400,24);
            Label heroVer = Ui.Label(hero,"v"+Program.AppVersion,Theme.Head,Theme.Accent,544,24,144,28);
            heroVer.TextAlign = ContentAlignment.MiddleRight; heroVer.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Label heroCore = Ui.Label(hero,"ядро Trickster",Theme.Small,Theme.Dim,504,56,184,22);
            heroCore.TextAlign = ContentAlignment.MiddleRight; heroCore.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            Panel pack = Ui.Card(p,Pad,216,344,248);
            Ui.Label(pack,"ДВИЖОК «ТРИКСТЕР»",Theme.Micro,Theme.Dim,16,12,300,20);
            Ui.Label(pack,"Собственные приёмы движка",Theme.Head,Theme.Text,16,44,300,26);
            Ui.Label(pack,"Собственные приёмы обработки TCP, метка md5sig и настройки по доменам. Никаких внешних утилит в поставке.",Theme.Small,Theme.Muted,16,82,312,58);
            Label corePath = Ui.Label(pack,_baseDir+"\\core",Theme.Mono,Theme.Accent,16,146,312,22);
            corePath.Cursor = Cursors.Hand;
            corePath.Click += delegate { OpenFolder(_baseDir + "\\core"); };
            Ui.Label(pack,"обработка пакетов — код Trickster",Theme.Small,Theme.Dim,16,190,312,36);

            Panel data = Ui.Card(p,384,216,344,248);
            Ui.Label(data,"ТВОИ ДАННЫЕ",Theme.Micro,Theme.Dim,16,12,300,20);
            Ui.Label(data,"Отдельно от обновлений",Theme.Head,Theme.Text,16,44,300,26);
            Ui.Label(data,"Правки списков, профили и настройки не перезаписываются при обновлении пакета.",Theme.Small,Theme.Muted,16,82,312,58);
            Label userPath = Ui.Label(data,_userDirForPaint,Theme.Mono,Theme.Accent,16,146,312,22);
            userPath.Cursor = Cursors.Hand;
            userPath.Click += delegate { OpenFolder(UserDir); };
            Ui.Label(data,"Ctrl+Alt+Z — включить или выключить движок из любого окна.",Theme.Small,Theme.Dim,16,190,312,36);

            Panel updates = Ui.Card(p,Pad,480,704,128);
            Ui.Label(updates,"ОБНОВЛЕНИЯ",Theme.Micro,Theme.Dim,16,10,240,20);
            _btnAppUpdate = new AccentButton("Обновить программу") { Primary = true, Location = new Point(16,42), Size = new Size(210,34) };
            _btnAppUpdate.Click += delegate { CheckAppUpdate(false); }; updates.Controls.Add(_btnAppUpdate);
            _lblUpdateState = Ui.Label(updates,"Проверка только по запросу или по расписанию в настройках",Theme.Small,Theme.Muted,16,86,672,24);
            _lblHotkey = new Label { Visible = false };
            p.Controls.Add(_lblHotkey);
            p.Layout += delegate
            {
                int width = Math.Max(600,p.ClientSize.Width-Pad*2);
                hero.Width = width; updates.Width = width;
                int half = (width-16)/2; pack.Width = half; data.Left = Pad+half+16; data.Width = width-half-16;
                _lblUpdateState.Width = updates.ClientSize.Width-32;
            };
        }
        private string _userDirForPaint { get { return UserDir; } }

        // --------------------------------------------------------- обновления

        private void SetUpdateState(string text, Color color)
        {
            if (_lblUpdateState != null) { _lblUpdateState.Text = text; _lblUpdateState.ForeColor = color; }
        }

        private static string Short(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        private static void OpenFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch { }
        }

    }
}

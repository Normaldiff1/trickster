using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private struct POINT
        {
            public int X;
            public int Y;
        }

        #pragma warning disable 0649
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }
        #pragma warning restore 0649
        private void StripCaption()
        {
            if (Handle == IntPtr.Zero)
            {
                return;
            }
            try
            {
                int windowLong = GetWindowLong(Handle, -16);
                if ((windowLong & 0xC00000) != 0)
                {
                    SetWindowLong(Handle, -16, windowLong & -12582913);
                    SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 39u);
                }
            }
            catch
            {
            }
        }

        private static void KillAllWinws()
        {
            Process[] processesByName = Process.GetProcessesByName("winws");
            foreach (Process process in processesByName)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch
                {
                }
            }
            Thread.Sleep(400);
        }

        private void ToggleByUser()
        {
            if (_engineOwn)
            {
                if (TricksterEngine.Running)
                {
                    StopStrategy(true);
                }
                else
                {
                    StartTricksterEngine();
                }
            }
            else if (_winws != null && !_winws.HasExited)
            {
                StopStrategy(true);
            }
            else
            {
                StartStrategy(true);
            }
        }

        private void StartStrategy(bool manual)
        {
            if (_engineOwn)
            {
                StartTricksterEngine();
                return;
            }
            Strategy selected = Selected;
            if (selected == null)
            {
                Append("Стратегия не выбрана.", Theme.Err);
                return;
            }
            if (!File.Exists(WinwsPath))
            {
                try
                {
                    EnsurePayload();
                }
                catch (Exception ex)
                {
                    Append("Ошибка: " + ex.Message, Theme.Err);
                    return;
                }
            }
            StopStrategy(false);
            if (manual)
            {
                _restartAttempts = 0;
            }
            _wantRunning = true;
            _restarting = false;
            _lastStrategy = selected.Name;
            try
            {
                ProcessStartInfo processStartInfo = new ProcessStartInfo(WinwsPath, BuildArgs(selected));
                processStartInfo.WorkingDirectory = BinDir;
                processStartInfo.UseShellExecute = false;
                processStartInfo.CreateNoWindow = true;
                processStartInfo.RedirectStandardOutput = true;
                processStartInfo.RedirectStandardError = true;
                Process process = new Process();
                process.StartInfo = processStartInfo;
                process.EnableRaisingEvents = true;
                process.OutputDataReceived += (object s, DataReceivedEventArgs a) =>
                {
                    if (a.Data != null)
                    {
                        AppendAsync(a.Data, Theme.Text);
                    }
                };
                process.ErrorDataReceived += (object s, DataReceivedEventArgs a) =>
                {
                    if (a.Data != null)
                    {
                        AppendAsync(a.Data, Theme.Err);
                    }
                };
                process.Exited += OnWinwsExited;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                _winws = process;
                Append("Запуск: " + selected.Name + " (PID " + process.Id + ")", Theme.Ok);
                UpdateState(true, selected.Name, process.Id);
            }
            catch (Exception ex2)
            {
                    Append("Не удалось запустить движок: " + ex2.Message, Theme.Err);
                UpdateState(false, null, 0);
                if (_wantRunning && !_engineOwn && !_engineRescueTried)
                {
                    _engineRescueTried = true;
                    Append("Движок не запустился — пробую снова через «Трикстер».", Theme.Warn);
                    SetEngineMode(true);
                }
            }
        }

        private void OnWinwsExited(object sender, EventArgs e)
        {
            if (_reallyExit)
            {
                return;
            }
            Process process = sender as Process;
            if (process != null && _winws != null && process.Id != _winws.Id)
            {
                return;
            }
            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    HandleWinwsExit();
                }));
            }
            catch
            {
            }
        }

        private void HandleWinwsExit()
        {
            _winws = null;
            if (_engineOwn)
            {
                _restarting = false;
                UpdateEngineUi();
            }
            else if (!_wantRunning)
            {
                UpdateState(false, null, 0);
            }
            else if (!_autoRestart)
            {
                Append("Движок завершился, автоперезапуск выключен.", Theme.Err);
                _wantRunning = false;
                UpdateState(false, null, 0);
            }
            else
            {
                if (_restarting)
                {
                    return;
                }
                _restarting = true;
                _restartAttempts++;
                if (_restartAttempts > 5)
                {
                Append("Движок завершился 5 раз подряд — автоперезапуск остановлен.", Theme.Err);
                    _wantRunning = false;
                    UpdateState(false, null, 0);
                    if (!_engineOwn && !_engineRescueTried)
                    {
                        _engineRescueTried = true;
                        Append("Пробую запустить «Трикстер».", Theme.Warn);
                        SetEngineMode(true);
                    }
                    return;
                }
                int delay = 1500 * _restartAttempts;
                Append("Движок завершился, перезапуск через " + delay + " мс (" + _restartAttempts + "/5)", Theme.Warn);
                Task.Factory.StartNew(() =>
                {
                    Thread.Sleep(delay);
                    try
                    {
                        BeginInvoke((MethodInvoker)(() =>
                        {
                            _restarting = false;
                            if (_wantRunning && !_engineOwn)
                            {
                                StartStrategy(false);
                            }
                        }));
                    }
                    catch
                    {
                    }
                });
            }
        }

        private void UpdateState(bool running, string name, int pid)
        {
            _suppress = true;
            if (_tgBypass != null)
            {
                _tgBypass.On = running;
            }
            _suppress = false;
            if (running)
            {
                if (_lblStatus != null)
                {
                    _lblStatus.Text = "Трикстер — работает";
                }
                if (_lblStatus != null)
                {
                    _lblStatus.ForeColor = Theme.Ok;
                }
                _tray.Visible = true;
                _tray.Text = "Trickster: " + name;
                _miToggle.Text = "Остановить";
            }
            else
            {
                if (_lblStatus != null)
                {
                    _lblStatus.Text = "остановлено";
                }
                if (_lblStatus != null)
                {
                    _lblStatus.ForeColor = Theme.Muted;
                }
                _tray.Text = "Trickster";
                _miToggle.Text = "Запустить";
            }
            RefreshDashboardLive();
        }

        private void RunDpiTest()
        {
            if (_checkBusy) return;
            _checkBusy = true;
            _btnTest.Enabled = false;
            _btnAB.Enabled = false;
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i].Set("…", Theme.Warn);
            }
            _lblSummary.Text = "проверяю...";
            _lblSummary.ForeColor = Theme.Warn;
            Task.Factory.StartNew(() =>
            {
                List<Task<KeyValuePair<int, KeyValuePair<string, int>>>> tasks = new List<Task<KeyValuePair<int, KeyValuePair<string, int>>>>();
                for (int j = 0; j < TestTargets.Length; j++)
                {
                    int idx = j;
                    string url = TestTargets[j];
                    tasks.Add(Task.Factory.StartNew(() => new KeyValuePair<int, KeyValuePair<string, int>>(idx, new KeyValuePair<string, int>(Probe(url), 0))));
                }
                try
                {
                    Task.WaitAll(tasks.ToArray());
                }
                catch
                {
                }
                try
                {
                    BeginInvoke((MethodInvoker)(() =>
                    {
                        try
                        {
                            int num = 0;
                            int warnings = 0;
                            foreach (Task<KeyValuePair<int, KeyValuePair<string, int>>> item in tasks)
                            {
                                KeyValuePair<int, KeyValuePair<string, int>> result = item.Result;
                                string status = result.Value.Key;
                                bool flag = status.StartsWith("OK");
                                bool warn = status.StartsWith("WARN");
                                if (flag)
                                {
                                    num++;
                                }
                                else if (warn)
                                {
                                    warnings++;
                                }
                                Color color = flag ? Theme.Ok : (warn ? Theme.Warn : Theme.Err);
                                _rows[result.Key].Set(status, color);
                                Append("  " + TestTargets[result.Key] + "  →  " + status, color);
                            }
                            Label lblSummary = _lblSummary;
                            string text;
                            if (num == TestTargets.Length)
                            {
                                text = "Все " + num + " целей отвечают — движок работает";
                            }
                            else if (num == 0 && warnings == 0)
                            {
                                text = "Ни одна цель не отвечает — движок не работает";
                            }
                            else
                            {
                                text = num + " из " + TestTargets.Length + " целей отвечают" + (warnings > 0 ? " · с предупреждением: " + warnings : "");
                            }
                            lblSummary.Text = text;
                            _lblSummary.ForeColor = (num == TestTargets.Length) ? Theme.Ok : ((num == 0 && warnings == 0) ? Theme.Err : Theme.Warn);
                        }
                        finally
                        {
                            _checkBusy = false;
                            _btnTest.Enabled = true;
                            _btnAB.Enabled = true;
                        }
                    }));
                }
                catch
                {
                    _checkBusy = false;
                }
            });
        }

        /// <summary>Exe, на который должна указывать задача автозапуска: стабильная копия в ProgramData.
        /// Задачу Планировщика, запускающую exe из рабочей папки (например D:\AISpace\release\...),
        /// Windows стартует с низкой целостностью (Low IL): процесс не может писать в ProgramData\Trickster
        /// и зависает на старте без окна и без трея. Копия в ProgramData запускается нормально (High IL).</summary>
        private static string AutostartTargetPath()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Trickster"), "app", "Trickster.exe");
        }

        private string QueryAutostartXml()
        {
            try
            {
                ProcessStartInfo processStartInfo = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + TaskName + "\" /XML");
                processStartInfo.UseShellExecute = false;
                processStartInfo.CreateNoWindow = true;
                processStartInfo.RedirectStandardOutput = true;
                processStartInfo.RedirectStandardError = true;
                processStartInfo.StandardOutputEncoding = Encoding.UTF8;
                using (Process process = Process.Start(processStartInfo))
                {
                    string xml = process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit(8000);
                    if (process.ExitCode != 0) return null;
                    return xml;
                }
            }
            catch
            {
                return null;
            }
        }

        private bool IsAutostartOn()
        {
            // Задача наша, если запускает Trickster.exe с --quiet --start из любого места:
            // старая версия могла указать на папку релиза или %TEMP%, MigrateAutostart перенаправит её на копию.
            string xml = QueryAutostartXml();
            if (xml == null) return false;
            try
            {
                return AutostartXmlIsOurs(xml);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Задача Планировщика запускает Trickster.exe с --quiet --start — путь может быть любым
        /// (папка старого релиза, %TEMP%, стабильная копия в ProgramData).</summary>
        private static bool AutostartXmlIsOurs(string xml)
        {
            XDocument doc = XDocument.Parse(xml);
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            foreach (XElement exec in doc.Descendants(ns + "Exec"))
            {
                string command = ((string)exec.Element(ns + "Command") ?? "").Trim().Trim('"');
                string args = (string)exec.Element(ns + "Arguments") ?? "";
                if (command.EndsWith("\\Trickster.exe", StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(args, @"(^|\s)--quiet(\s|$)", RegexOptions.IgnoreCase)
                    && Regex.IsMatch(args, @"(^|\s)--start(\s|$)", RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Пора ли перенаправить задачу на стабильную копию: задача наша, но указывает не на target
        /// (старый путь), либо запущен exe не из target (новая версия из папки релиза — обновляем копию).</summary>
        private static bool AutostartNeedsMigrate(string xml, string currentExe, string target)
        {
            if (string.IsNullOrEmpty(xml)) return false;
            if (!AutostartXmlIsOurs(xml)) return false;
            if (AutostartXmlMatches(xml, target) && currentExe.Equals(target, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>Задача автозапуска всегда должна указывать на копию в ProgramData\Trickster\app.
        /// Старая задача (на папку релиза, %TEMP% и т.п.) перенаправляется; если программу запустили
        /// из новой версии в другой папке — обновляем копию, чтобы после перезагрузки поднялась эта версия.</summary>
        private void MigrateAutostart()
        {
            try
            {
                string xml = QueryAutostartXml();
                if (AutostartNeedsMigrate(xml, Application.ExecutablePath, AutostartTargetPath())) ApplyAutostart(true);
            }
            catch { }
        }

        private void RefreshAutostartLabel()
        {
            if (_ready)
            {
                bool flag = IsAutostartOn();
                if (_tgAutostart.On != flag)
                {
                    _suppress = true;
                    _tgAutostart.On = flag;
                    _suppress = false;
                }
            }
        }

        /// <summary>XML задачи планировщика описывает запуск именно этого exe с --quiet --start.
        /// schtasks экранирует путь (&amp; и т.п.), поэтому разбираем документ, а не ищем подстроку.</summary>
        private static bool AutostartXmlMatches(string xml, string exe)
        {
            XDocument doc = XDocument.Parse(xml);
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            foreach (XElement exec in doc.Descendants(ns + "Exec"))
            {
                string command = ((string)exec.Element(ns + "Command") ?? "").Trim().Trim('"');
                string args = (string)exec.Element(ns + "Arguments") ?? "";
                if (command.Equals(exe, StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(args, @"(^|\s)--quiet(\s|$)", RegexOptions.IgnoreCase)
                    && Regex.IsMatch(args, @"(^|\s)--start(\s|$)", RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Обновлять ли стабильную копию запущенным exe: более старая версия (например, запущен
        /// exe из старой папки релиза) не должна затирать новую копию в ProgramData; неизвестная версия
        /// не затирает известную. Нет версии у обеих или нет target — копируем.</summary>
        private static bool ShouldUpdateStableCopy(string runningExe, string target)
        {
            try
            {
                if (!File.Exists(target)) return true;
                Version oldVersion = ParseExeVersion(FileVersionInfo.GetVersionInfo(target).FileVersion);
                Version newVersion = ParseExeVersion(FileVersionInfo.GetVersionInfo(runningExe).FileVersion);
                if (oldVersion != null && newVersion == null) return false;
                if (oldVersion != null && newVersion != null && newVersion < oldVersion) return false;
            }
            catch { }
            return true;
        }

        /// <summary>Версия из ресурса exe в виде 4 частей: «2.30.18» и «2.30.18.0» — одна и та же версия.</summary>
        private static Version ParseExeVersion(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] parts = text.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return null;
            int[] nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out nums[i]) || nums[i] < 0) return null;
            }
            return new Version(nums[0], nums[1], nums[2], nums[3]);
        }

        private void ApplyAutostart(bool on)
        {
            try
            {
                string executablePath = Application.ExecutablePath;
            string arguments;
                if (on)
                {
                    string target = AutostartTargetPath();
                    if (!executablePath.Equals(target, StringComparison.OrdinalIgnoreCase) && ShouldUpdateStableCopy(executablePath, target))
                    {
                        string dir = Path.GetDirectoryName(target);
                        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        // копируем во временный файл рядом и подменяем атомарно: при обрыве старая копия цела
                        string tmp = target + ".new";
                        try
                        {
                            File.Copy(executablePath, tmp, true);
                            if (File.Exists(target)) File.Replace(tmp, target, null);
                            else File.Move(tmp, target);
                        }
                        catch
                        {
                            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                            throw;
                        }
                    }
                    string text2 = "\\\"" + target + "\\\" --quiet --start";
                    arguments = "/Create /F /TN \"" + TaskName + "\" /SC ONLOGON /RL HIGHEST /TR \"" + text2 + "\"";
                }
                else
                {
                    arguments = "/Delete /F /TN \"" + TaskName + "\"";
                }
                ProcessStartInfo processStartInfo = new ProcessStartInfo("schtasks.exe", arguments);
                processStartInfo.UseShellExecute = false;
                processStartInfo.CreateNoWindow = true;
                processStartInfo.RedirectStandardOutput = true;
                processStartInfo.RedirectStandardError = true;
                using (Process process = Process.Start(processStartInfo))
                {
                    string text3 = process.StandardOutput.ReadToEnd();
                    string text4 = process.StandardError.ReadToEnd();
                    process.WaitForExit(10000);
                    if (on && process.ExitCode == 0)
                    {
                    Append("Автозапуск включён.", Theme.Ok);
                    }
                    else if (!on && process.ExitCode == 0)
                    {
                        Append("Автозапуск выключен.", Theme.Warn);
                    }
                    else
                    {
                        Append((on ? "Не удалось включить автозапуск: " : "Не удалось выключить автозапуск: ")
                            + ((text4.Length > 0) ? text4.Trim() : text3.Trim()), Theme.Err);
                    }
                }
                SaveSettings();
            }
            catch (Exception ex)
            {
                Append("Автозапуск: " + ex.Message, Theme.Err);
            }
            RefreshAutostartLabel();          // тумблер показывает фактическое состояние задачи
        }

        private void ApplySettings()
        {
            string text = _preset;
            int val = 0;
            bool flag = true;
            int val2 = 0;
            string gameTcp = "1024-65535";
            string gameUdp = "1024-65535";
            int val3 = 15;
            bool rstSuppress = false;
            bool badsumFooling = false;
            bool md5Sig = false;
            bool shadowLearn = false;
            bool udpUnknown = false;
            bool allModes = false;
            bool sabotage = false;
            bool voiceFakeSetting = false;
            bool hotspotForward = false;
            bool hotspotCutQuic = true;
            bool hotspotUserOff = false;
            bool wssizeOn = false;
		bool streamConfirm = true;
		bool ackWatch = true;
		// 2.31.17: прозрачный локальный релей включён по умолчанию (если значения LocalRelay в реестре нет).
		bool localRelay = true;
		int fakeAckDrop = 0;
            int fakeBlob = 0;
            bool fakeTsUp = false;
            int raw = -1;
            bool dohEnabled = false;
            bool autoIp = true;
            bool healthEnabled = false;
            int num2 = 10;
            _settingsReadOk = true;
            try
            {
                using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Trickster"))
                {
                    if (registryKey != null)
                    {
                        if (text == null)
                        {
                            object value = registryKey.GetValue("LastStrategy");
                            if (value != null)
                            {
                                text = value.ToString();
                            }
                        }
                        object value2 = registryKey.GetValue("MinimizeToTray");
                        if (value2 != null)
                        {
                            _tgTray.On = Convert.ToInt32(value2) == 1;
                        }
                        else
                        {
                            _tgTray.On = true;
                        }
                        object value3 = registryKey.GetValue("RepeatOverride");
                        if (value3 != null)
                        {
                            val = Convert.ToInt32(value3);
                        }
                        object value4 = registryKey.GetValue("AutoRestart");
                        if (value4 != null)
                        {
                            flag = Convert.ToInt32(value4) == 1;
                        }
                        object value5 = registryKey.GetValue("DismissedVersion");
                        if (value5 != null)
                        {
                            _dismissedVersion = value5.ToString();
                        }
                        object value6 = registryKey.GetValue("EngineMode");
                        if (value6 != null)
                        {
                            Convert.ToInt32(value6);
                        }
                        object value7 = registryKey.GetValue("EngineTtl");
                        if (value7 != null)
                        {
                            val3 = Convert.ToInt32(value7);
                        }
                        object value8 = registryKey.GetValue("RstSuppress");
                        if (value8 != null)
                        {
                            rstSuppress = Convert.ToInt32(value8) == 1;
                        }
                        object value9 = registryKey.GetValue("BadsumFooling");
                        if (value9 != null)
                        {
                            badsumFooling = Convert.ToInt32(value9) == 1;
                        }
                        object value10 = registryKey.GetValue("Md5Sig");
                        if (value10 != null)
                        {
                            md5Sig = Convert.ToInt32(value10) == 1;
                        }
                        object value11 = registryKey.GetValue("ShadowLearn");
                        if (value11 != null)
                        {
                            shadowLearn = Convert.ToInt32(value11) == 1;
                        }
                        object value12 = registryKey.GetValue("UdpUnknown");
                        if (value12 != null)
                        {
                            udpUnknown = Convert.ToInt32(value12) == 1;
                        }
                        object valueHotspot = registryKey.GetValue("HotspotForward");
                        if (valueHotspot != null)
                        {
                            hotspotForward = Convert.ToInt32(valueHotspot) == 1;
                        }
                        object valueHotspotQuic = registryKey.GetValue("HotspotCutQuic");
                        if (valueHotspotQuic != null)
                        {
                            hotspotCutQuic = Convert.ToInt32(valueHotspotQuic) != 0;
                        }
                        object valueHotspotOff = registryKey.GetValue("HotspotUserOff");
                        if (valueHotspotOff != null)
                        {
                            hotspotUserOff = Convert.ToInt32(valueHotspotOff) != 0;
                        }
                        object value13 = registryKey.GetValue("AllModes");
                        if (value13 != null)
                        {
                            allModes = Convert.ToInt32(value13) == 1;
                        }
                        object value14 = registryKey.GetValue("Sabotage");
                        object value15 = registryKey.GetValue("VoiceFake");
                        object value16 = registryKey.GetValue("Wssize");
                        if (value16 != null)
                        {
                            wssizeOn = Convert.ToInt32(value16) == 1;
                        }
                        object valueStreamConfirm = registryKey.GetValue("StreamConfirm");
                        if (valueStreamConfirm != null)
                        {
                            streamConfirm = Convert.ToInt32(valueStreamConfirm) != 0;
                        }
			object valueAckWatch = registryKey.GetValue("AckWatch");
			if (valueAckWatch != null)
			{
				ackWatch = Convert.ToInt32(valueAckWatch) != 0;
			}
			object valueLocalRelay = registryKey.GetValue("LocalRelay");
			if (valueLocalRelay != null)
			{
				localRelay = Convert.ToInt32(valueLocalRelay) != 0;
			}
			object value17 = registryKey.GetValue("FakeAckDrop");
                        if (value17 != null)
                        {
                            fakeAckDrop = Convert.ToInt32(value17);
                        }
                        object value18 = registryKey.GetValue("FakeTsUp");
                        if (value18 != null)
                        {
                            fakeTsUp = Convert.ToInt32(value18) == 1;
                        }
                        object value19 = registryKey.GetValue("FakeBlob");
                        if (value19 != null)
                        {
                            fakeBlob = Convert.ToInt32(value19);
                        }
                        if (value15 != null)
                        {
                            voiceFakeSetting = Convert.ToInt32(value15) == 1;
                        }
                        object value20 = registryKey.GetValue("VoiceTrick");
                        if (value20 != null)
                        {
                            raw = Convert.ToInt32(value20);
                        }
                        if (value14 != null)
                        {
                            sabotage = Convert.ToInt32(value14) == 1;
                        }
                        object value21 = registryKey.GetValue("DohEnabled");
                        if (value21 != null)
                        {
                            dohEnabled = Convert.ToInt32(value21) == 1;
                        }
                        object value21b = registryKey.GetValue("AutoIp");
                        if (value21b != null)
                        {
                            autoIp = Convert.ToInt32(value21b) == 1;
                        }
                        object value22 = registryKey.GetValue("HealthEnabled");
                        if (value22 != null)
                        {
                            healthEnabled = Convert.ToInt32(value22) == 1;
                        }
                        object value24 = registryKey.GetValue("HealthEvery");
                        if (value24 != null)
                        {
                            num2 = Convert.ToInt32(value24);
                        }
                        object value27 = registryKey.GetValue("GameMode");
                        if (value27 != null)
                        {
                            val2 = Convert.ToInt32(value27);
                        }
                        object value28 = registryKey.GetValue("GameTcp");
                        if (value28 != null && value28.ToString().Length > 0)
                        {
                            gameTcp = value28.ToString();
                        }
                        object value29 = registryKey.GetValue("GameUdp");
                        if (value29 != null && value29.ToString().Length > 0)
                        {
                            gameUdp = value29.ToString();
                        }
                    }
                    else
                    {
                        _tgTray.On = true;
                    }
                }
            }
            catch (Exception ex)
            {
                _settingsReadOk = false;
                Append("Настройки не сохраняются: значение в реестре не прочиталось (" + ex.Message + ")", Theme.Warn);
            }
            try
            {
                _repeatOverride = Math.Max(0, Math.Min(20, val));
                _slRepeat.Value = _repeatOverride;
                _autoRestart = flag;
                _tgRestart.On = flag;
                if (text == null)
                {
                text = OwnerPresetName;
                }
                _gameMode = Math.Max(0, Math.Min(3, val2));
                _gameTcp = gameTcp;
                _gameUdp = gameUdp;
                if (_inTcp != null)
                {
                    _inTcp.Value = _gameTcp;
                }
                if (_inUdp != null)
                {
                    _inUdp.Value = _gameUdp;
                }
                SetGameMode(_gameMode, false);
                _engineOwn = true;
                TricksterEngine.FakeRepeats = ((_repeatOverride > 0) ? _repeatOverride : 2);
                if (_segZapret != null)
                {
                    _segZapret.Selected = false;
                    _segZapret.Accent = false;
                    _segZapret.Invalidate();
                }
                if (_segEngine != null)
                {
                    _segEngine.Selected = _engineOwn;
                    _segEngine.Accent = _engineOwn;
                    _segEngine.Invalidate();
                }
                if (_lblStatus != null)
                {
                    _lblStatus.Invalidate();
                }
                _engineTtl = Math.Max(0, Math.Min(32, val3));
                _rstSuppress = rstSuppress;
                _badsumFooling = badsumFooling;
                _md5Sig = md5Sig;
                _shadowLearn = shadowLearn;
                _udpUnknown = udpUnknown;
                TricksterEngine.RstSuppressSetting = _rstSuppress;
                TricksterEngine.BadsumFoolingSetting = _badsumFooling;
                TricksterEngine.Md5SigFoolingSetting = _md5Sig;
                ShadowLearn.Enabled = _shadowLearn;
                TricksterEngine.UdpUnknownSetting = _udpUnknown;
                _hotspotForward = hotspotForward;
                TricksterEngine.SetHotspotForward(_hotspotForward);
                _hotspotCutQuic = hotspotCutQuic;
                TricksterEngine.HotspotCutQuicEnabled = _hotspotCutQuic;
                _hotspotUserOff = hotspotUserOff;
                TricksterEngine.HotspotUserOff = _hotspotUserOff;
                if (_tgHotspot != null)
                {
                    _suppress = true;
                    _tgHotspot.On = _hotspotForward;
                    _suppress = false;
                }
                if (_tgHotspotCutQuic != null)
                {
                    _suppress = true;
                    _tgHotspotCutQuic.On = _hotspotCutQuic;
                    _suppress = false;
                }
                _allModes = allModes;
                _sabotage = sabotage;
                TricksterEngine.AllModesEnabled = _allModes;
                TricksterEngine.SabotageAllowed = _sabotage && _allModes;
                TricksterEngine.VoiceFakeSetting = voiceFakeSetting;
                TricksterEngine.WssizeOn = wssizeOn;
			TricksterEngine.StreamConfirmOn = streamConfirm;
			TricksterEngine.AckWatchOn = ackWatch;
			TricksterEngine.SetLocalRelay(localRelay);
			TricksterEngine.FakeAckDrop = fakeAckDrop;
                TricksterEngine.FakeTsUp = fakeTsUp;
                TricksterEngine.FakeBlob = fakeBlob;
                TricksterEngine.ForcedVoiceTrick = TricksterEngine.NormalizeForcedVoiceTrick(raw);
                if (_tgRstSuppress != null)
                {
                    _suppress = true;
                    _tgRstSuppress.On = _rstSuppress;
                    _suppress = false;
                }
                if (_tgBadsum != null)
                {
                    _suppress = true;
                    _tgBadsum.On = _badsumFooling;
                    _suppress = false;
                }
                if (_tgMd5Sig != null)
                {
                    _suppress = true;
                    _tgMd5Sig.On = _md5Sig;
                    _suppress = false;
                }
                if (_tgShadow != null)
                {
                    _suppress = true;
                    _tgShadow.On = _shadowLearn;
                    _suppress = false;
                }
                if (_tgUdpUnknown != null)
                {
                    _suppress = true;
                    _tgUdpUnknown.On = _udpUnknown;
                    _suppress = false;
                }
                if (_tgAllModes != null)
                {
                    _suppress = true;
                    _tgAllModes.On = _allModes;
                    _suppress = false;
                }
                if (_tgSabotage != null)
                {
                    _suppress = true;
                    _tgSabotage.On = _sabotage;
                    _suppress = false;
                }
                _dohEnabled = dohEnabled;
                if (_tgDoh != null)
                {
                    _suppress = true;
                    _tgDoh.On = _dohEnabled;
                    _suppress = false;
                }
                _autoIp = autoIp;
                if (_tgAutoIp != null)
                {
                    _suppress = true;
                    _tgAutoIp.On = _autoIp;
                    _suppress = false;
                }
                _healthEnabled = healthEnabled;
                _healthEveryMin = ((num2 == 5 || num2 == 30) ? num2 : 10);
                if (_tgHealth != null)
                {
                    _suppress = true;
                    _tgHealth.On = _healthEnabled;
                    _suppress = false;
                }
                if (_healthTabs != null)
                {
                    int[] array = new int[3] { 5, 10, 30 };
                    for (int i = 0; i < _healthTabs.Count && i < array.Length; i++)
                    {
                        _healthTabs[i].Selected = array[i] == _healthEveryMin;
                        _healthTabs[i].Invalidate();
                    }
                }
                SelectStrategy(text, false);
                RefreshAutostartLabel();
            }
            finally
            {
                _settingsLoaded = true;
            }
        }

        private void SaveSettings()
        {
            if (!_settingsLoaded || !_settingsReadOk)
            {
                return;
            }
            try
            {
                using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Trickster"))
                {
                    if (registryKey != null)
                    {
                        // Выбор акцентного цвета убран в 2.30.44 — подчищаем значения от прежних версий.
                        registryKey.DeleteValue("Accent", false);
                        registryKey.DeleteValue("AccentHex", false);
                        registryKey.DeleteValue("AccentScheme", false);
                        Strategy selected = Selected;
                        if (selected != null)
                        {
                            registryKey.SetValue("LastStrategy", selected.Name);
                        }
                        registryKey.SetValue("MinimizeToTray", _tgTray.On ? 1 : 0);
                        registryKey.SetValue("RepeatOverride", _repeatOverride);
                        registryKey.SetValue("AutoRestart", _autoRestart ? 1 : 0);
                        if (_dismissedVersion != null)
                        {
                            registryKey.SetValue("DismissedVersion", _dismissedVersion);
                        }
                        registryKey.SetValue("EngineMode", _engineOwn ? 1 : 0);
                        registryKey.SetValue("EngineTtl", _engineTtl);
                        registryKey.SetValue("RstSuppress", _rstSuppress ? 1 : 0);
                        registryKey.SetValue("BadsumFooling", _badsumFooling ? 1 : 0);
                        registryKey.SetValue("Md5Sig", _md5Sig ? 1 : 0);
                        registryKey.SetValue("ShadowLearn", _shadowLearn ? 1 : 0);
                        registryKey.SetValue("UdpUnknown", _udpUnknown ? 1 : 0);
                        registryKey.SetValue("HotspotForward", _hotspotForward ? 1 : 0);
                        registryKey.SetValue("HotspotCutQuic", _hotspotCutQuic ? 1 : 0);
                        registryKey.SetValue("HotspotUserOff", _hotspotUserOff ? 1 : 0);
                        registryKey.SetValue("AllModes", _allModes ? 1 : 0);
                        registryKey.SetValue("Sabotage", _sabotage ? 1 : 0);
                        registryKey.SetValue("VoiceFake", TricksterEngine.VoiceFakeSetting ? 1 : 0);
                        registryKey.SetValue("Wssize", TricksterEngine.WssizeOn ? 1 : 0);
			registryKey.SetValue("StreamConfirm", TricksterEngine.StreamConfirmOn ? 1 : 0);
			registryKey.SetValue("AckWatch", TricksterEngine.AckWatchOn ? 1 : 0);
			registryKey.SetValue("LocalRelay", TricksterEngine.LocalRelayEnabled ? 1 : 0);
			registryKey.SetValue("FakeAckDrop", TricksterEngine.FakeAckDrop);
                        registryKey.SetValue("FakeTsUp", TricksterEngine.FakeTsUp ? 1 : 0);
                        registryKey.SetValue("FakeBlob", TricksterEngine.FakeBlob);
                        registryKey.SetValue("VoiceTrick", TricksterEngine.ExternalForcedVoiceTrick());
                        registryKey.SetValue("DohEnabled", _dohEnabled ? 1 : 0);
                        registryKey.SetValue("AutoIp", _autoIp ? 1 : 0);
                        registryKey.SetValue("HealthEnabled", _healthEnabled ? 1 : 0);
                        registryKey.SetValue("HealthEvery", _healthEveryMin);
                        registryKey.SetValue("GameMode", _gameMode);
                        registryKey.SetValue("GameTcp", _gameTcp);
                        registryKey.SetValue("GameUdp", _gameUdp);
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>Быстрая настройка: пресет владельца (движок, голос, автопоиск IP) без его DNS-списков.
        /// Запись в реестр с откатом: при сбое посередине возвращаем прежние значения.</summary>
        private void ApplyQuickSetup()
        {
            string[] names = new string[]
            {
                "LastStrategy","MinimizeToTray","RepeatOverride","AutoRestart","EngineMode","EngineTtl",
                "RstSuppress","BadsumFooling","Md5Sig","ShadowLearn","UdpUnknown","AllModes","Sabotage",
			"VoiceFake","VoiceTrick","Wssize","StreamConfirm","AckWatch","LocalRelay","FakeAckDrop","FakeTsUp","FakeBlob","DohEnabled","AutoIp",
                "HealthEnabled","AutoFailover","HealthEvery","GameMode","GameTcp",
                "GameUdp","Jitter","UdpFakeRepeats","UdpFrag2","UdpFrag2Pos","DesyncStart","DesyncCutoff",
                "HotspotForward","HotspotCutQuic","HotspotUserOff"
            };
            Dictionary<string, object> before = new Dictionary<string, object>();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Trickster"))
                {
                    if (k != null)
                    {
                        foreach (string n in names) before[n] = k.GetValue(n, null);
                k.SetValue("LastStrategy", OwnerPresetName);
                        k.SetValue("MinimizeToTray", 1);
                        k.SetValue("RepeatOverride", 0);
                        k.SetValue("AutoRestart", 1);
                        k.SetValue("EngineMode", 1);
                        k.SetValue("EngineTtl", 15);
                        k.SetValue("RstSuppress", 1);
                        k.SetValue("BadsumFooling", 1);
                        k.SetValue("Md5Sig", 1);
                        k.SetValue("ShadowLearn", 1);
                        k.SetValue("UdpUnknown", 0);
                        k.SetValue("AllModes", 1);
                        k.SetValue("Sabotage", 1);
                        k.SetValue("VoiceFake", 1);
                        k.SetValue("VoiceTrick", -1);
                        k.SetValue("Wssize", 0);
			k.SetValue("StreamConfirm", 1);
			k.SetValue("AckWatch", 1);
			k.SetValue("LocalRelay", 1);
			k.SetValue("FakeAckDrop", 69000);
                        k.SetValue("FakeTsUp", 1);
                        k.SetValue("FakeBlob", 0);
                        k.SetValue("DohEnabled", 0);
                        k.SetValue("AutoIp", 1);
                        k.SetValue("HealthEnabled", 1);
                        k.SetValue("AutoFailover", 0);
                        k.SetValue("HealthEvery", 5);
                        k.SetValue("GameMode", 0);
                        k.SetValue("GameTcp", "1024-65535");
                        k.SetValue("GameUdp", "1024-65535");
                        k.SetValue("Jitter", 0);
                        k.SetValue("UdpFakeRepeats", 4);
                        k.SetValue("UdpFrag2", 0);
                        k.SetValue("UdpFrag2Pos", 8);
                        k.SetValue("HotspotForward", 0);
                        k.SetValue("HotspotCutQuic", 1);
                        k.SetValue("HotspotUserOff", 0);
                        k.DeleteValue("DesyncStart", false);
                        k.DeleteValue("DesyncCutoff", false);
                    }
                }
            }
            catch (Exception ex)
            {
                bool restored = false;
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Trickster", true))
                        if (k != null)
                        {
                            foreach (KeyValuePair<string, object> kv in before)
                            {
                                if (kv.Value == null) k.DeleteValue(kv.Key, false);
                                else k.SetValue(kv.Key, kv.Value);
                            }
                            restored = true;
                        }
                }
                catch { }
                Append("Быстрая настройка: не удалось записать реестр — " + ex.Message +
                       (restored ? ". Прежние настройки восстановлены." : ". ВНИМАНИЕ: откат не удался — проверь настройки вручную."), Theme.Err);
                return;
            }
            ApplySettings();
            TricksterEngine.ReloadFragSettings();
            TricksterEngine.ReloadCutSettings();
            TricksterEngine.ReloadJitter();
            StopStrategy(true);
            StartTricksterEngine();
            if (_autoIp)
            {
                StartAutoIpTimer();
                AutoSearchIps();
            }
            Append("Быстрая настройка: применён пресет «Трикстер: универсальный» (TTL 15, все приёмы, голос, автопоиск IP); doh-hosts.txt и doh-servers.txt не тронуты, автопоиск обновит hosts и doh-pins.txt.", Theme.Ok);
        }

        private void Append(string text, Color color)
        {
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke((MethodInvoker)(() =>
                    {
                        Append(text, color);
                    }));
                    return;
                }
                catch
                {
                    return;
                }
            }
            RecordDashboardEvent(text, color);
            if (_log != null)
            {
                // Прокручиваем только при включённой автопрокрутке и если пользователь был внизу.
                bool follow = _logFollow && IsLogAtBottom();
                int topIndex = -1;
                int selStart = _log.SelectionStart, selLen = _log.SelectionLength;
                if (!follow)
                {
                    // AppendText сам уводит вид к концу — запоминаем верхнюю видимую строку и вернём её.
                    int topChar = _log.GetCharIndexFromPosition(new Point(2, 2));
                    if (topChar >= 0) topIndex = _log.GetFirstCharIndexFromLine(_log.GetLineFromCharIndex(topChar));
                }
                _log.SelectionStart = _log.TextLength;
                _log.SelectionLength = 0;
                _log.SelectionColor = color;
                _log.AppendText(string.Format("[{0:HH:mm:ss}] {1}{2}", DateTime.Now, text, Environment.NewLine));
                _log.SelectionColor = _log.ForeColor;
                if (follow)
                {
                    _log.SelectionStart = _log.TextLength;
                    _log.SelectionLength = 0;
                    _log.ScrollToCaret();
                    // RichEdit прокручивает по пикселям, и верхняя строка срезается по полубуквам.
                    // Доводим вид до границы строки: ставим каретку на начало следующей за срезанной.
                    int first = _log.GetLineFromCharIndex(_log.GetCharIndexFromPosition(new Point(4, 2)));
                    if (first > 0)
                    {
                        int idx = _log.GetFirstCharIndexFromLine(first + 1);
                        if (idx >= 0)
                        {
                            _log.SelectionStart = idx;
                            _log.SelectionLength = 0;
                            _log.ScrollToCaret();
                        }
                    }
                }
                else if (topIndex >= 0)
                {
                    _log.SelectionStart = topIndex;
                    _log.SelectionLength = 0;
                    _log.ScrollToCaret();
                }
                // выделение пользователя не теряем, пока он читает журнал на паузе
                if (!follow && selLen > 0 && selStart + selLen <= _log.TextLength) _log.Select(selStart, selLen);
                if (!UiPreviewMode)
                {
                    AppendLogFile(text);
                }
            }
        }

        /// <summary>Вид журнала у нижнего края: конец текста (каретка после последнего перевода строки) виден.</summary>
        private bool IsLogAtBottom()
        {
            if (_log == null || _log.IsDisposed) return false;
            if (_log.TextLength == 0) return true;
            // RichTextBox не принимает индекс, равный TextLength (ArgumentOutOfRangeException)
            int last = Math.Max(0, _log.TextLength - 1);
            return _log.GetPositionFromCharIndex(last).Y <= _log.ClientSize.Height;
        }

        private void AppendLogFile(string text)
        {
            try
            {
                Directory.CreateDirectory(_baseDir);
                FileInfo fileInfo = new FileInfo(LogPath);
                if (fileInfo.Exists && fileInfo.Length > 2097152)
                {
                    string text2 = LogPath + ".1";
                    bool flag = false;
                    try
                    {
                        if (File.Exists(text2))
                        {
                            File.Delete(text2);
                        }
                        File.Move(LogPath, text2);
                        flag = true;
                    }
                    catch
                    {
                    }
                    if (!flag)
                    {
                        try
                        {
                            File.Delete(LogPath);
                        }
                        catch
                        {
                        }
                    }
                }
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private void AppendAsync(string text, Color color)
        {
            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    Append(text, color);
                }));
            }
            catch
            {
            }
        }

        private void RestoreFromTray()
        {
            ShowInTaskbar = true;
            StripCaption();
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (UiPreviewMode)
            {
                _reallyExit = true;
                if (_flowView != null) _flowView.StopLive();
                if (_tray != null)
                {
                    _tray.Visible = false;
                }
            }
            else if (!_reallyExit && e.CloseReason == CloseReason.UserClosing && _tgTray.On)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                StripCaption();
                _tray.Visible = true;
                _tray.ShowBalloonTip(1500, "Trickster", "Свёрнуто в трей, движок продолжает работать.", ToolTipIcon.Info);
            }
            else if (!_reallyExit)
            {
                _reallyExit = true;
                CleanupBeforeExit();
            }
        }

        private void CleanupBeforeExit()
        {
            if (_cleaned)
            {
                return;
            }
            _cleaned = true;
            if (_flowView != null) _flowView.StopLive();
            if (UiPreviewMode)
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                }
                return;
            }
            _wantRunning = false;
            try
            {
                if (_autoIpTimer != null)
                {
                    _autoIpTimer.Stop();
                    _autoIpTimer.Dispose();
                    _autoIpTimer = null;
                }
            }
            catch
            {
            }
            try
            {
                SaveSettings();
            }
            catch
            {
            }
            try
            {
                StopStrategy(false);
            }
            catch
            {
            }
            if (_tray != null)
            {
                _tray.Visible = false;
            }
        }

        private void ExitApp()
        {
            if (!_reallyExit)
            {
                _reallyExit = true;
                CleanupBeforeExit();
                Close();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                if (_hotkeyOk)
                {
                    UnregisterHotKey(Handle, 23063);
                }
            }
            catch
            {
            }
            try
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                }
            }
            catch
            {
            }
            base.OnFormClosed(e);
        }
        private void StopStrategy(bool byUser)
        {
            if (_engineOwn)
            {
                TricksterEngine.Stop();
                _wantRunning = false;
                if (_lblStatus != null)
                {
                    _lblStatus.Text = "Трикстер остановлен";
                    _lblStatus.ForeColor = Theme.Muted;
                }
                if (_tgBypass != null)
                {
                    _suppress = true;
                    _tgBypass.On = false;
                    _suppress = false;
                }
                if (_tray != null)
                {
                    _tray.Text = "Trickster";
                }
                UpdateState(false, null, 0);
                UpdateEngineUi();
                return;
            }
            if (byUser)
            {
                _wantRunning = false;
            }
            Process winws = _winws;
            _winws = null;
            if (winws != null)
            {
                try
                {
                    winws.EnableRaisingEvents = false;
                    winws.Exited -= OnWinwsExited;
                }
                catch
                {
                }
                try
                {
                    if (!winws.HasExited)
                    {
                        winws.Kill();
                        winws.WaitForExit(3000);
                    }
                }
                catch
                {
                }
            }
            if (byUser || !_wantRunning)
            {
                UpdateState(false, null, 0);
                if (byUser)
                {
                    Append("Остановлено.", Theme.Warn);
                }
            }
        }





        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        #pragma warning disable 0649
        private struct NCCALCSIZE_PARAMS
        {
            public RECT rgrc0;
            public RECT rgrc1;
            public RECT rgrc2;
            public IntPtr lppos;
        }
        private static string Probe(string url)
        {
            try
            {
                Uri probeUri;
                if (TricksterEngine.LocalRelayCoversHost(Uri.TryCreate(url, UriKind.Absolute, out probeUri) ? probeUri.Host : null))
                {
                    int directCode;
                    double directMs;
                    string directError;
                    // проба проверяет сертификат (как HttpWebRequest): skipCertCheck = false
                    if (TricksterEngine.DirectHttpsGet(url, 7000, false, false, out directCode, out directMs, out directError))
                    {
                        return ProbeStatus(directCode);
                    }
                    return "FAIL · " + (directError ?? "нет соединения");
                }
                HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(url);
                httpWebRequest.Timeout = 7000;
                httpWebRequest.ReadWriteTimeout = 7000;
                httpWebRequest.AllowAutoRedirect = false;
                httpWebRequest.UserAgent = "Trickster/2.0";
                using (HttpWebResponse httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse())
                {
                    int statusCode = (int)httpWebResponse.StatusCode;
                    httpWebResponse.Close();
                    return ProbeStatus(statusCode);
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse httpWebResponse2 = ex.Response as HttpWebResponse;
                if (httpWebResponse2 != null)
                {
                    int statusCode2 = (int)httpWebResponse2.StatusCode;
                    httpWebResponse2.Close();
                    return ProbeStatus(statusCode2);
                }
                return "FAIL · " + ProbeErrorText(ex);
            }
            catch (Exception ex2)
            {
                return "FAIL · " + ex2.Message;
            }
        }

        /// <summary>HTTP-ответ пробы: 2xx/3xx — цель доступна, 4xx/5xx — предупреждение (не «OK»).</summary>
        private static string ProbeStatus(int statusCode)
        {
            if (statusCode >= 200 && statusCode < 400) return "OK · HTTP " + statusCode;
            return "WARN · HTTP " + statusCode;
        }

        /// <summary>Понятный текст сетевой ошибки; для остальных статусов — имя статуса, без обрезки.</summary>
        private static string ProbeErrorText(WebException ex)
        {
            switch (ex.Status)
            {
                case WebExceptionStatus.NameResolutionFailure: return "DNS не разрешился";
                case WebExceptionStatus.ConnectFailure: return "нет соединения";
                case WebExceptionStatus.Timeout: return "таймаут";
                case WebExceptionStatus.TrustFailure: return "сертификат не прошёл проверку";
            }
            SocketException socketError = ex.InnerException as SocketException;
            if (socketError != null && socketError.SocketErrorCode == SocketError.TimedOut) return "таймаут";
            return ex.Status.ToString();
        }

        private const int HTCLIENT = 1;
        private const int HTCAPTION = 2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        private bool _cleaned;
        private bool _checkBusy;

        private string LogPath
        {
            get { return Path.Combine(_baseDir, "trickster.log"); }
        }

    }
}

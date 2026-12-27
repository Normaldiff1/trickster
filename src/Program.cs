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

[assembly: System.Reflection.AssemblyFileVersion(Trickster.Program.AppVersion)]

namespace Trickster
{
    // ---------------------------------------------------------------- запуск

    internal static class Program
    {
        public const string PayloadVersion = "2.29-core";
        public const string AppVersion = "2.30.35";
        public const string RegPath = "Software\\Trickster";

        private static Mutex _mutex;

        /// <summary>Пишем падения в журнал, чтобы по жалобе «вылетело» был стек, а не только окно.</summary>
        private static void InstallCrashHandlers()
        {
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                WriteCrash("UI-поток", e.Exception);
                MessageBox.Show("Trickster: внутренняя ошибка, подробности в журнале.\n" + e.Exception.Message,
                                "Trickster", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                WriteCrash("фон", e.ExceptionObject as Exception);
            };
        }

        private static void WriteCrash(string where, Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Trickster");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "trickster.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  СБОЙ (" + where + "): " + (ex == null ? "нет исключения" : ex.ToString()) + Environment.NewLine);
            }
            catch { }
        }

        /// <summary>Отпускаем мьютекс перед запуском новой копии, иначе она сразу выйдет.</summary>
        public static void ReleaseSingleInstance()
        {
            try
            {
                if (_mutex != null)
                {
                    _mutex.ReleaseMutex();
                    _mutex.Dispose();
                    _mutex = null;
                }
            }
            catch { }
        }

        /// <summary>Версия файла exe должна совпадать с AppVersion: по ней защита автозапуска
        /// не даёт старой копии затереть новую.</summary>
        private static string VersionSelfTest()
        {
            try
            {
                string fv = FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).FileVersion;
                if (fv == AppVersion) return "ok версия exe: " + fv;
                return "FAIL версия exe: " + fv + " вместо " + AppVersion;
            }
            catch (Exception ex)
            {
                return "FAIL версия exe: " + ex.Message;
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            // офлайн-песочница: проверка сборки сегментов, WinDivert и сеть не затрагиваются
            foreach (string a0 in args)
            {
                if (string.Equals(a0, "--selftest", StringComparison.OrdinalIgnoreCase))
                {
                    string res0 = TricksterEngine.SelfTest();
                    res0 += "\r\n" + MainForm.FeatureSelfTest();
                    res0 += "\r\n" + ProviderProbe.SelfTest();
                    res0 += "\r\n" + VersionSelfTest();
                    Console.WriteLine(res0);
                    try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "trickster-selftest.txt"), res0, Encoding.UTF8); } catch { }
                    Environment.Exit(res0.Contains("FAIL") ? 1 : 0);
                }
            }
            // разбор вёрстки: печатает границы контролов всех страниц в файл (без окна и без движка)
            if (HasFlag(args, "--layoutdump"))
            {
                MainForm.UiPreviewMode = true;
                using (MainForm dumpForm = new MainForm(true, false, null))
                {
                    string dump = dumpForm.LayoutDump();
                    System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "zo-layout.txt"), dump, new UTF8Encoding(false));
                }
                Environment.Exit(0);
            }
            // рендер всех страниц в PNG: окно показывается на экране, снимается PrintWindow (без движка и без мьютекса)
            string previewDir = GetOption(args, "--preview=");
            if (previewDir != null)
            {
                MainForm.UiPreviewMode = true;
                Directory.CreateDirectory(previewDir);
                string sizeArg = GetOption(args, "--preview-size=");
                using (MainForm pf = new MainForm(true, false, null))
                {
                    if (sizeArg != null)
                    {
                        string[] wh = sizeArg.Split(new char[] { 'x', 'X' });
                        int pw, ph;
                        if (wh.Length == 2 && int.TryParse(wh[0], out pw) && int.TryParse(wh[1], out ph) && pw >= 980 && ph >= 640)
                            pf.ClientSize = new Size(pw, ph);
                    }
                    pf.StartPosition = FormStartPosition.Manual;
                    pf.Location = new Point(40, 40);
                    pf.Show();
                    Application.DoEvents();
                    string[] keys = new string[] { "home", "lab", "lists", "check", "help", "engine", "hotspot", "diag", "log", "settings", "about" };
                    int failed = 0;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        pf.PreviewShowPage(keys[i]);
                        Application.DoEvents();
                        Thread.Sleep(450);
                        Application.DoEvents();
                        if (!PreviewCapture(pf.Handle, Path.Combine(previewDir, (i + 1).ToString("00") + "-" + keys[i] + ".png"))) failed++;
                    }
                    pf.Close();
                    Environment.Exit(failed > 0 ? 1 : 0);
                }
                Environment.Exit(0);
            }
            // тест разворота/восстановления окна: окно показывается, разворачивается и возвращается, снимаются PNG
            string maxDir = GetOption(args, "--maxtest=");
            if (maxDir != null)
            {
                MainForm.UiPreviewMode = true;
                Directory.CreateDirectory(maxDir);
                using (MainForm pf = new MainForm(true, false, null))
                {
                    pf.StartPosition = FormStartPosition.Manual;
                    pf.Location = new Point(361, 168);
                    pf.ClientSize = new Size(1036, 779);
                    pf.Show();
                    Application.DoEvents();
                    Thread.Sleep(500);
                    Application.DoEvents();
                    bool ok = true;
                    Size beforeClient = pf.ClientSize;
                    Rectangle beforeBounds = pf.Bounds;
                    string s1 = "before: state=" + pf.WindowState + " bounds=" + pf.Bounds + " client=" + pf.ClientSize + "\n";
                    if (!PreviewCapture(pf.Handle, Path.Combine(maxDir, "before.png"))) ok = false;
                    pf.WindowState = FormWindowState.Maximized;
                    Application.DoEvents(); Thread.Sleep(700); Application.DoEvents();
                    Size workClient = Screen.FromControl(pf).WorkingArea.Size;
                    string s2 = "max: state=" + pf.WindowState + " bounds=" + pf.Bounds + " client=" + pf.ClientSize + "\n";
                    if (pf.WindowState != FormWindowState.Maximized || pf.ClientSize != workClient) ok = false;
                    if (!PreviewCapture(pf.Handle, Path.Combine(maxDir, "max.png"))) ok = false;
                    pf.WindowState = FormWindowState.Normal;
                    Application.DoEvents(); Thread.Sleep(700); Application.DoEvents();
                    string s3 = "restored: state=" + pf.WindowState + " bounds=" + pf.Bounds + " client=" + pf.ClientSize + "\n";
                    if (pf.WindowState != FormWindowState.Normal || pf.Bounds != beforeBounds || pf.ClientSize != beforeClient) ok = false;
                    if (!PreviewCapture(pf.Handle, Path.Combine(maxDir, "restored.png"))) ok = false;
                    System.IO.File.WriteAllText(Path.Combine(maxDir, "state.txt"), s1 + s2 + s3 + "result: " + (ok ? "OK" : "FAIL") + "\n");
                    pf.Close();
                    Environment.Exit(ok ? 0 : 1);
                }
                Environment.Exit(0);
            }
            bool quiet = HasFlag(args, "--quiet");
            bool startNow = HasFlag(args, "--start");
            string preset = GetOption(args, "--strategy=");

            // при самообновлении даём старому экземпляру выйти и отпустить мьютекс
            string delayArg = GetOption(args, "--delay=");
            int delayMs;
            if (delayArg != null && int.TryParse(delayArg, out delayMs) && delayMs > 0)
                Thread.Sleep(Math.Min(delayMs, 15000));

            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            // Проверка сертификата штатная: раньше стоял accept-all, из-за чего подмена API,
            // exe и хеша на канале не отличалась от нормальной загрузки (ревью самообновления).

            bool created;
            _mutex = new Mutex(true, "Global\\Trickster_SingleInstance", out created);

            // после самообновления старый экземпляр мог ещё не отпустить мьютекс: ждём его
            if (!created && HasFlag(args, "--after-update"))
            {
                for (int i = 0; i < 40 && !created; i++)
                {
                    Thread.Sleep(250);
                    try
                    {
                        if (_mutex != null) { _mutex.Dispose(); _mutex = null; }
                        _mutex = new Mutex(true, "Global\\Trickster_SingleInstance", out created);
                    }
                    catch { created = false; }
                }
            }
            if (!created) { ActivateExisting(); return; }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            InstallCrashHandlers();
            MainForm form;
            try { form = new MainForm(quiet, startNow, preset); }
            catch (Exception ex)
            {
                // В quiet-режиме (автозапуск, самообновление) модальное окно без владельца недопустимо:
                // родитель уже вышел, и машина осталась бы без движка и без ненулевого кода.
                if (quiet)
                {
                    try { File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Trickster", "trickster.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  запуск не удался: " + ex + Environment.NewLine); } catch { }
                    Environment.Exit(2);
                    return;
                }
                MessageBox.Show("Trickster не удалось запустить: " + ex.Message, "Trickster",
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (quiet) { form.ShowInTaskbar = false; form.WindowState = FormWindowState.Minimized; }
            Application.Run(form);
            GC.KeepAlive(_mutex);
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            foreach (string a in args) if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string GetOption(string[] args, string prefix)
        {
            if (args == null) return null;
            foreach (string a in args) if (a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return a.Substring(prefix.Length);
            return null;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private static bool PreviewCapture(IntPtr hwnd, string path)
        {
            RECT r;
            if (!GetWindowRect(hwnd, out r)) return false;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return false;
            bool painted;
            using (Bitmap bmp = new Bitmap(w, h))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { painted = PrintWindow(hwnd, hdc, 2); }
                    finally { g.ReleaseHdc(hdc); }
                }
                if (!painted) return false;
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            return true;
        }

        private static void ActivateExisting()
        {
            try
            {
                Process me = Process.GetCurrentProcess();
                foreach (Process p in Process.GetProcessesByName(me.ProcessName))
                {
                    if (p.Id == me.Id) continue;
                    IntPtr h = p.MainWindowHandle;
                    if (h != IntPtr.Zero) { ShowWindow(h, 9); SetForegroundWindow(h); break; }
                }
            }
            catch { }
        }
    }
}

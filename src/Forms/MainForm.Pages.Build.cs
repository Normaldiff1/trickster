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
        // ---------------------------------------------------------- страница 5

        // ------------------------------------------------- страница «Подбор»

        // ------------------------------------------------- страница «Подбор»

        private sealed class BenchResult
        {
            public string Name;
            public double YtMs = 10000;
            public double DcMs = 10000;
            public double GoMs = 10000;
            public bool YtOk;
            public bool DcOk;
            public bool GoOk;
            public double YtWarm = 10000;
            public double DcWarm = 10000;
            public double GoWarm = 10000;
            public string Error;

            public bool AllOk { get { return YtOk && DcOk && GoOk; } }

            public double Score
            {
                get
                {
                    double s = 0;
                    s += YtOk ? YtMs : 5000;
                    s += DcOk ? DcMs : 5000;
                    s += GoOk ? GoMs : 5000;
                    return s;
                }
            }
        }

        private static readonly string[] BenchQuick = new string[]
        {
            "ALT2", "ALT4", "ALT5", "ALT8", "ALT10", "ALT11", "ALT12", "EXP"
        };

        private static readonly string[] BenchYt = new string[]
        {
            "https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg"
        };
        private static readonly string[] BenchDc = new string[]
        {
            "https://discord.com/api/v10/gateway"
        };
        private static readonly string[] BenchGo = new string[]
        {
            "https://www.gstatic.com/generate_204"
        };

        private void BuildBenchPage()
        {
            Panel p = NewPage("bench");
            Ui.Header(p,"Подбор стратегии","Измеряет задержки и помогает выбрать лучший вариант по результатам.");

            _btnBenchStart = new AccentButton("Начать подбор") { Primary = true, Location = new Point(Pad,88), Size = new Size(185,34) };
            _btnBenchStart.Click += delegate { StartBench(); };
            p.Controls.Add(_btnBenchStart);
            _btnBenchStop = new AccentButton("Остановить") { Location = new Point(Pad+197,88), Size = new Size(140,34), Enabled = false };
            _btnBenchStop.Click += delegate
            {
                _benchCancel = true;
                _lblBenchProgress.Text = "останавливаю...";
                _lblBenchProgress.ForeColor = Theme.Warn;
            };
            p.Controls.Add(_btnBenchStop);
            _lblBenchProgress = Ui.Label("не запускался",Theme.Muted,Theme.Small,new Point(Pad+353,88),new Size(351,34));
            p.Controls.Add(_lblBenchProgress);

            Panel sets = Ui.Card(p,Pad,136,704,72);
            Ui.Label(sets,"НАБОР ДЛЯ ПЕРЕБОРА",Theme.Dim,Theme.Micro,new Point(16,8),new Size(340,18));
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                TabButton tb = new TabButton(i == 0 ? "Быстрый набор (" + BenchQuick.Length + ")" : "Все стратегии");
                tb.SetBounds(16+i*196,32,188,28);
                tb.Click += delegate
                {
                    if (_benchRunning) return;
                    _benchAll = (idx == 1);
                    _benchTabs[0].Selected = !_benchAll;
                    _benchTabs[1].Selected = _benchAll;
                    foreach (TabButton t in _benchTabs) t.Invalidate();
                };
                _benchTabs.Add(tb);
                sets.Controls.Add(tb);
            }
            _benchTabs[0].Selected = true;

            Panel results = Ui.Card(p,Pad,224,704,320);
            Ui.Label(results,"РЕЗУЛЬТАТЫ",Theme.Dim,Theme.Micro,new Point(16,8),new Size(180,18));
            Ui.Label(results,"2 замера на цель · учитывается лучшее время",Theme.Dim,Theme.Small,new Point(210,8),new Size(460,18));
            _benchLog = new RichTextBox
            {
                AccessibleName = "Результаты проверки стратегий",
                Location = new Point(16,40), Size = new Size(656,264), ReadOnly = true,
                BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Text,
                Font = Theme.Mono, WordWrap = true, ScrollBars = RichTextBoxScrollBars.None,
                Text = "Результаты появятся после подбора.\r\n\r\nБыстрый набор проверяет основные стратегии; полный перебор занимает больше времени."
            };
            results.Controls.Add(_benchLog);
            SlimScroll sc = new SlimScroll(_benchLog) { Location = new Point(680,40), Size = new Size(8,264) };
            results.Controls.Add(sc);

            _btnBenchApply = new AccentButton("Поставить лучшую") { Primary = true, Location = new Point(Pad,560), Size = new Size(225,36), Enabled = false };
            _btnBenchApply.Click += delegate { ApplyBenchBest(); };
            p.Controls.Add(_btnBenchApply);
            _lblBenchBest = Ui.Label("",Theme.Muted,Theme.Small,new Point(Pad+241,560),new Size(463,36));
            p.Controls.Add(_lblBenchBest);
            Label hint = Ui.Label(p,"Во время подбора движок перезапускается на каждой стратегии — Discord будет переподключаться.",Theme.Dim,Theme.Small,new Point(Pad,612),new Size(704,20));

            results.Layout += delegate
            {
                _benchLog.SetBounds(16,40,Math.Max(80,results.ClientSize.Width-48),Math.Max(80,results.ClientSize.Height-56));
                sc.SetBounds(results.ClientSize.Width-24,40,8,Math.Max(80,results.ClientSize.Height-56));
            };
            p.Layout += delegate
            {
                int cw = p.ClientSize.Width-Pad*2;
                sets.Width = cw; results.Width = cw;
                // кнопки держим у нижнего края, от них считаем высоту результатов
                int bottom = p.ClientSize.Height - 24;
                _btnBenchApply.Top = bottom - 58;
                _lblBenchBest.Top = _btnBenchApply.Top;
                hint.Top = bottom - 20; hint.Width = cw;
                results.Height = Math.Max(200, _btnBenchApply.Top - 16 - results.Top);
                _lblBenchBest.SetBounds(Pad+241,_btnBenchApply.Top,Math.Max(120,cw-241),36);
            };
        }
        private void StartBench()
        {
            if (_engineOwn)
            {
                Append("«Подбор» работает только на стратегиях zapret: сначала переключи движок на zapret.", Theme.Warn);
                return;
            }
            List<string> names = new List<string>();
            if (_benchAll)
            {
                foreach (Strategy st in _strategies) names.Add(st.Name);
            }
            else
            {
                foreach (string n in BenchQuick)
                {
                    foreach (Strategy st in _strategies) if (st.Name == n) { names.Add(n); break; }
                }
            }
            StartBenchWith(names, false);
        }

        private void StartBenchWith(List<string> names, bool customScope)
        {
            if (_benchRunning) { SetCustomState("уже идёт тест", Theme.Warn); return; }
            if (names == null || names.Count == 0) { SetCustomState("нет стратегий для теста", Theme.Warn); return; }

            _benchRunning = true;
            _benchCancel = false;
            _benchResults.Clear();
            _benchBestName = null;
            _benchOriginal = _selectedName;      // вернём после подбора

            if (!customScope)
            {
                _benchLog.Clear();
                _btnBenchStart.Enabled = false;
                _btnBenchStop.Enabled = true;
                _btnBenchApply.Enabled = false;
                _lblBenchBest.Text = "";
                _lblBenchProgress.ForeColor = Theme.Warn;
                _lblBenchProgress.Text = "0/" + names.Count;
            }
            SetCustomState("тест: 0/" + names.Count, Theme.Warn);
            Append("Тест стратегий: " + names.Count + " шт. (Discord + YouTube + Google)", Theme.Warn);

            List<string> work = names;
            Task.Factory.StartNew(delegate
            {
                try
                {
                for (int i = 0; i < work.Count; i++)
                {
                    if (_benchCancel) break;
                    string name = work[i];
                    int done = i + 1;

                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (!customScope) _lblBenchProgress.Text = "проверяю " + name + "  (" + done + "/" + work.Count + ")";
                            SetCustomState("тест " + name + "  (" + done + "/" + work.Count + ")", Theme.Warn);
                        });
                    }
                    catch { }

                    bool started;
                    try
                    {
                        Invoke((MethodInvoker)delegate
                        {
                            SelectStrategy(name, false);
                            StartStrategy(false);
                        });
                        Thread.Sleep(1400);
                        Process w = _winws;
                        started = w != null && !w.HasExited;
                    }
                    catch { started = false; }

                    BenchResult r = new BenchResult();
                    r.Name = name;
                    if (!started) r.Error = "winws не стартовал";
                    else MeasureAll(r);

                    _benchResults.Add(r);
                    try
                    {
                        BenchResult cr = r;
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _customResults[cr.Name] = cr;   // словарь меняем только в UI-потоке
                            if (!customScope) AppendBenchRow(cr);
                            RefreshCustomList();
                            SaveResults();
                        });
                    }
                    catch { }
                }

                try { BeginInvoke((MethodInvoker)delegate { FinishBench(null, customScope); }); } catch { _benchRunning = false; }
                }
                catch (Exception ex)
                {
                    // что бы ни случилось, снимаем блокировку и показываем причину
                    try { BeginInvoke((MethodInvoker)delegate { FinishBench(ex.Message, customScope); }); } catch { _benchRunning = false; }
                }
            });
        }

        /// <summary>Три цели: YouTube, Discord, Google — каждая по 2 замера.</summary>
        private static void MeasureAll(BenchResult r)
        {
            bool ok;
            double t = 0;
            foreach (string u in BenchYt) { double v = MeasureBest(u, 2, out ok); if (ok) { r.YtOk = true; t = (t <= 0) ? v : Math.Min(t, v); } }
            r.YtMs = r.YtOk ? t : 10000;

            t = 0;
            foreach (string u in BenchDc) { double v = MeasureBest(u, 2, out ok); if (ok) { r.DcOk = true; t = (t <= 0) ? v : Math.Min(t, v); } }
            r.DcMs = r.DcOk ? t : 10000;

            t = 0;
            foreach (string u in BenchGo) { double v = MeasureBest(u, 2, out ok); if (ok) { r.GoOk = true; t = (t <= 0) ? v : Math.Min(t, v); } }
            r.GoMs = r.GoOk ? t : 10000;

            // тёплый замер: второй запрос на уже открытом соединении
            r.DcWarm = MeasureWarm(BenchDc[0], 6000);
            r.YtWarm = MeasureWarm(BenchYt[0], 6000);
            r.GoWarm = MeasureWarm(BenchGo[0], 6000);
        }

        private static string Ms(bool ok, double v)
        {
            return ok ? ((int)v).ToString() : "нет";
        }

        /// <summary>«холодный/тёплый».</summary>
        private static string MsPair(bool ok, double cold, double warm)
        {
            if (!ok) return "нет";
            string w = warm >= 9999 ? "—" : ((int)warm).ToString();
            return ((int)cold) + "/" + w;
        }

        /// <summary>Второй запрос на уже открытом соединении (keep-alive).</summary>
        private static double MeasureWarm(string url, int timeoutMs)
        {
            Uri warmUri;
            if (TricksterEngine.LocalRelayCoversHost(Uri.TryCreate(url, UriKind.Absolute, out warmUri) ? warmUri.Host : null))
            {
                int directCode;
                double directMs;
                string directError;
                if (TricksterEngine.DirectHttpsGet(url, timeoutMs, true, true, out directCode, out directMs, out directError))
                {
                    return directMs;
                }
                return 10000;
            }
            string group = "warm-" + Guid.NewGuid().ToString("N");
            double best = 10000;
            for (int i = 0; i < 2; i++)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = timeoutMs;
                    req.ReadWriteTimeout = timeoutMs;
                    req.AllowAutoRedirect = false;
                    req.KeepAlive = true;
                    req.ConnectionGroupName = group;
                    req.UserAgent = "Trickster/2.5";
                    req.ServerCertificateValidationCallback = delegate { return true; };
                    Stopwatch sw = Stopwatch.StartNew();
                    long ms;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        sw.Stop();
                        ms = sw.ElapsedMilliseconds;
                        // тело дочитываем уже вне замера — иначе сокет не вернётся в пул и «тёплого» замера не будет
                        using (Stream body = resp.GetResponseStream())
                        {
                            byte[] buf = new byte[8192];
                            while (body.Read(buf, 0, buf.Length) > 0) { }
                        }
                        resp.Close();
                    }
                    if (i > 0 && ms < best) best = ms;
                }
                catch
                {
                    return 10000;
                }
            }
            return best;
        }

        private void AppendBenchRow(BenchResult r)
        {
            string line = string.Format("{0,-12} dc {1,-9} yt {2,-9} g {3,-9}\r\n",
                r.Name, MsPair(r.DcOk, r.DcMs, r.DcWarm), MsPair(r.YtOk, r.YtMs, r.YtWarm), MsPair(r.GoOk, r.GoMs, r.GoWarm));
            _benchLog.SelectionStart = _benchLog.TextLength;
            _benchLog.SelectionLength = 0;
            _benchLog.SelectionColor = r.AllOk ? Theme.Text : Theme.Err;
            _benchLog.AppendText(line);
            if (!string.IsNullOrEmpty(r.Error))
            {
                _benchLog.SelectionColor = Theme.Err;
                _benchLog.AppendText(string.Format("{0,-12} {1}\r\n", "", r.Error));
            }
            _benchLog.SelectionColor = _benchLog.ForeColor;
            _benchLog.ScrollToCaret();
        }

        private void FinishBench(string error, bool customScope)
        {
            _benchRunning = false;
            _btnBenchStart.Enabled = true;
            _btnBenchStop.Enabled = false;
            _btnBenchApply.Enabled = true;

            // подбор переключал стратегии — возвращаем ту, что была до него
            if (!string.IsNullOrEmpty(_benchOriginal) && _selectedName != _benchOriginal)
            {
                string original = _benchOriginal;
                _benchOriginal = null;
                SelectStrategy(original, false);
                if (_wantRunning) StartStrategy(false);
            }

            if (error != null)
            {
                SetCustomState(error, Theme.Err);
                _lblBenchProgress.Text = error;
                _lblBenchProgress.ForeColor = Theme.Err;
                return;
            }

            if (_benchResults.Count == 0)
            {
                SetCustomState("остановлено, результатов нет", Theme.Warn);
                _lblBenchProgress.Text = "остановлено";
                _lblBenchProgress.ForeColor = Theme.Warn;
                return;
            }

            List<BenchResult> sorted = new List<BenchResult>(_benchResults);
            sorted.Sort(delegate(BenchResult a, BenchResult b) { return a.Score.CompareTo(b.Score); });
            SaveRanking(sorted);
            foreach (BenchResult r in sorted)
            {
                if (r.AllOk) { if (_verified.Add(r.Name)) { SaveVerified(); } }
            }
            ApplyVerifiedNotes();

            if (!customScope)
            {
                _benchLog.Clear();
                _benchLog.SelectionColor = Theme.Accent;
                _benchLog.AppendText("стратегия    Discord   YouTube   Google    сумма\r\n");
                _benchLog.AppendText("значения: холодный/тёплый, мс\r\n");
                _benchLog.AppendText("--------------------------------------------------\r\n");
                foreach (BenchResult r in sorted)
                {
                    _benchLog.SelectionColor = r.AllOk ? Theme.Text : Theme.Err;
                    _benchLog.AppendText(string.Format("{0,-12} {1,-9} {2,-9} {3,-9} {4}\r\n",
                        r.Name, MsPair(r.DcOk, r.DcMs, r.DcWarm), MsPair(r.YtOk, r.YtMs, r.YtWarm),
                        MsPair(r.GoOk, r.GoMs, r.GoWarm),
                        r.AllOk ? ((int)r.Score).ToString() + " мс" : "—"));
                }
                _benchLog.SelectionColor = _benchLog.ForeColor;
            }

            RefreshCustomList();
            SaveResults();

            BenchResult best = null;
            foreach (BenchResult r in sorted) if (r.AllOk) { best = r; break; }

            if (best == null)
            {
                SetCustomState("ни одна не прошла все три цели", Theme.Err);
                _lblBenchProgress.Text = "ни одна не прошла все три цели";
                _lblBenchProgress.ForeColor = Theme.Err;
                _benchBestName = null;
            _benchOriginal = _selectedName;      // вернём после подбора
                _btnBenchApply.Enabled = false;
                Append("Тест: ни одна стратегия не прошла все три цели.", Theme.Err);
                return;
            }

            _benchBestName = best.Name;
            string bestText = "лучшая: " + best.Name + " · dc " + (int)best.DcMs +
                              " · yt " + (int)best.YtMs + " · g " + (int)best.GoMs;
            SetCustomState("готово, " + sorted.Count + " проверено", Theme.Ok);
            _lblBenchProgress.Text = "готово: " + sorted.Count + " проверено";
            _lblBenchProgress.ForeColor = Theme.Ok;
            _lblBenchBest.Text = bestText;
            _lblBenchBest.ForeColor = Theme.Ok;
            Append(bestText, Theme.Ok);
        }

        private void ApplyBenchBest()
        {
            if (_engineOwn)
            {
                Append("В режиме Трикстер стратегии zapret не применяются.", Theme.Warn);
                return;
            }
            if (string.IsNullOrEmpty(_benchBestName)) return;
            Append("Ставлю лучшую стратегию: " + _benchBestName, Theme.Ok);
            SelectStrategy(_benchBestName, false);
            StartStrategy(true);
            _lblBenchProgress.Text = "применено: " + _benchBestName;
            _lblBenchProgress.ForeColor = Theme.Ok;
        }

        private static double MeasureBest(string url, int attempts, out bool ok)
        {
            double best = 10000;
            ok = false;
            for (int i = 0; i < attempts; i++)
            {
                bool one;
                double v = MeasureOnce(url, 6000, out one);
                if (one) { ok = true; if (v < best) best = v; }
            }
            return ok ? best : 10000;
        }

        private static double MeasureOnce(string url, int timeoutMs, out bool ok)
        {
            ok = false;
            Uri measureUri;
            if (TricksterEngine.LocalRelayCoversHost(Uri.TryCreate(url, UriKind.Absolute, out measureUri) ? measureUri.Host : null))
            {
                int directCode;
                double directMs;
                string directError;
                if (TricksterEngine.DirectHttpsGet(url, timeoutMs, false, true, out directCode, out directMs, out directError))
                {
                    ok = true;
                    return directMs;
                }
                return 10000;
            }
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = false;
                req.KeepAlive = false;
                req.ConnectionGroupName = Guid.NewGuid().ToString("N");
                req.UserAgent = "Trickster/2.5";
                req.ServerCertificateValidationCallback = delegate { return true; };
                Stopwatch sw = Stopwatch.StartNew();
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    sw.Stop();
                    int code = (int)resp.StatusCode;
                    resp.Close();
                    if (code <= 0) return 10000;
                    ok = true;
                    return sw.Elapsed.TotalMilliseconds;
                }
            }
            catch
            {
                return 10000;
            }
        }

        // -------------------------------------------------- страница «Свои»

        private void BuildCustomPage()
        {
            Panel p = NewPage("custom");
            Ui.Header(p,"Свои стратегии","Редактирование, проверка и генераторы вариантов — в двух рабочих колонках.");
            Panel left = Ui.Card(p,Pad,88,344,520);
            Panel right = Ui.Card(p,Pad+360,88,344,520);
            Ui.Label(left,"СПИСОК СТРАТЕГИЙ",Theme.Dim,Theme.Micro,new Point(16,8),new Size(300,18));
            Ui.Label(left,"клик — выбрать · двойной — применить · Delete — удалить",Theme.Dim,Theme.Small,new Point(16,30),new Size(312,20));
            Ui.Label(right,"ДОБАВИТЬ ИЛИ ИЗМЕНИТЬ",Theme.Dim,Theme.Micro,new Point(16,8),new Size(300,18));
            Ui.Label(right,"Имя и аргументы winws",Theme.Muted,Theme.Small,new Point(16,30),new Size(300,20));

            _customList = new RichTextBox
            {
                AccessibleName = "Мои стратегии",
                Location = new Point(16,56), Size = new Size(296,224), ReadOnly = true,
                BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Text,
                Font = Theme.Mono, WordWrap = true, ScrollBars = RichTextBoxScrollBars.None
            };
            _customList.MouseDown += delegate(object s2, MouseEventArgs e2)
            {
                if (e2.Button != MouseButtons.Left) return;
                int idx = _customList.GetCharIndexFromPosition(e2.Location);
                int line = _customList.GetLineFromCharIndex(idx);
                if (line < 0 || line >= _customNames.Count) return;
                HighlightCustomLine(line);
            };
            _customList.DoubleClick += delegate { string picked = CustomNameAtCaret(); if (picked != null) SelectStrategy(picked, true); };
            _customList.MouseUp += delegate(object s5, MouseEventArgs e5)
            {
                if (e5.Button != MouseButtons.Right) return;
                int i5 = _customList.GetCharIndexFromPosition(e5.Location);
                int l5 = _customList.GetLineFromCharIndex(i5);
                if (l5 >= 0 && l5 < _customNames.Count) DeleteCustomByName(_customNames[l5]);
            };
            _customList.KeyDown += delegate(object s3, KeyEventArgs e3) { if (e3.KeyCode == Keys.Delete) { DeleteCustom(); e3.Handled = true; } };
            left.Controls.Add(_customList);
            SlimScroll sc = new SlimScroll(_customList) { Location = new Point(320,56), Size = new Size(8,224) };
            left.Controls.Add(sc);

            AccentButton apply = new AccentButton("Применить") { Primary = true, Location = new Point(16,296), Size = new Size(152,32) };
            apply.Click += delegate { ApplyCustomAtCaret(); }; left.Controls.Add(apply);
            AccentButton del = new AccentButton("Удалить") { Location = new Point(176,296), Size = new Size(152,32) };
            del.Click += delegate { DeleteCustom(); }; left.Controls.Add(del);
            AccentButton testOne = new AccentButton("Тест выбранной") { Location = new Point(16,336), Size = new Size(152,32) };
            testOne.Click += delegate { TestSelectedCustom(); }; left.Controls.Add(testOne);
            AccentButton testAll = new AccentButton("Проверить все свои") { Location = new Point(176,336), Size = new Size(152,32) };
            testAll.Click += delegate { TestAllCustom(); }; left.Controls.Add(testAll);
            AccentButton gen = new AccentButton("Для Discord") { Location = new Point(16,376), Size = new Size(152,32) };
            gen.Click += delegate { GenerateVariants(); }; left.Controls.Add(gen);
            AccentButton genYt = new AccentButton("Для YouTube") { Location = new Point(176,376), Size = new Size(152,32) };
            genYt.Click += delegate { GenerateYtVariants(); }; left.Controls.Add(genYt);
            AccentButton genFoo = new AccentButton("Метка") { Location = new Point(16,414), Size = new Size(152,32) };
            genFoo.Click += delegate { GenerateFoolingVariants(); }; left.Controls.Add(genFoo);
            AccentButton genTtl = new AccentButton("TTL 1–8") { Location = new Point(176,414), Size = new Size(152,32) };
            genTtl.Click += delegate { GenerateTtlVariants(); }; left.Controls.Add(genTtl);
            AccentButton losers = new AccentButton("Удалить проигравшие") { Location = new Point(16,452), Size = new Size(312,32) };
            losers.Click += delegate { RemoveLosers(); }; left.Controls.Add(losers);
            Ui.Label(left,"Генераторы создают варианты текущей стратегии.",Theme.Dim,Theme.Small,new Point(16,490),new Size(312,20));

            _customName = new DarkInput("") { Location = new Point(16,56), Size = new Size(312,34), AccessibleName = "Имя своей стратегии" };
            right.Controls.Add(_customName);
            Ui.Label(right,"Буквы, цифры и дефис; можно кириллицу. Пустое имя будет создано автоматически.",Theme.Dim,Theme.Small,new Point(16,96),new Size(312,36));
            _customArgs = new RichTextBox
            {
                AccessibleName = "Аргументы winws",
                Location = new Point(16,140), Size = new Size(296,182), BorderStyle = BorderStyle.None,
                BackColor = Theme.Field, ForeColor = Theme.Text, Font = Theme.Mono,
                WordWrap = true, ScrollBars = RichTextBoxScrollBars.None
            };
            right.Controls.Add(_customArgs);
            SlimScroll sc2 = new SlimScroll(_customArgs) { Location = new Point(320,140), Size = new Size(8,182) };
            right.Controls.Add(sc2);
            AccentButton prefill = new AccentButton("Взять аргументы выбранной") { Location = new Point(16,330), Size = new Size(312,32) };
            prefill.Click += delegate { PrefillCustomFromSelected(); }; right.Controls.Add(prefill);
            AccentButton save = new AccentButton("Сохранить стратегию") { Primary = true, Location = new Point(16,370), Size = new Size(312,34) };
            save.Click += delegate { SaveCustomFromEditor(); }; right.Controls.Add(save);
            _lblCustomState = Ui.Label("",Theme.Muted,Theme.Small,new Point(16,416),new Size(312,78));
            right.Controls.Add(_lblCustomState);
            Ui.Label(p,"Плейсхолдеры: {BIN} {LISTS} {GameTCP} {GameUDP}. Аргументы начинаются с --wf-tcp=.",Theme.Dim,Theme.Small,new Point(Pad,616),new Size(704,20));

            left.Layout += delegate
            {
                int iw = left.ClientSize.Width-32;
                _customList.SetBounds(16,56,Math.Max(80,iw-16),224); sc.SetBounds(left.ClientSize.Width-24,56,8,224);
                int bw = (iw-8)/2;
                apply.Width = bw; del.SetBounds(16+bw+8,296,bw,32);
                testOne.Width = bw; testAll.SetBounds(16+bw+8,336,bw,32);
                gen.Width = bw; genYt.SetBounds(16+bw+8,376,bw,32);
                genFoo.Width = bw; genTtl.SetBounds(16+bw+8,414,bw,32);
                losers.Width = iw;
            };
            right.Layout += delegate
            {
                int iw = right.ClientSize.Width-32;
                _customName.Width = iw; _customArgs.SetBounds(16,140,Math.Max(80,iw-16),182);
                sc2.SetBounds(right.ClientSize.Width-24,140,8,182);
                prefill.Width = iw; save.Width = iw; _lblCustomState.Width = iw;
            };
            p.Layout += delegate
            {
                int cw = p.ClientSize.Width-Pad*2, lw = (cw-16)/2;
                left.SetBounds(Pad,88,lw,520); right.SetBounds(Pad+lw+16,88,cw-lw-16,520);
            };
        }
        private string CustomPath { get { return Path.Combine(_baseDir, "custom-strategies.txt"); } }

        /// <summary>Атомарная запись: temp + подмена с резервной копией. Обрыв записи не оставит обрезанный файл.</summary>
        private static bool AtomicWrite(string path, string text, Encoding enc)
        {
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text, enc);
                string bak = path + ".bak";
                try { if (File.Exists(bak)) File.Delete(bak); } catch { }
                if (File.Exists(path)) File.Replace(tmp, path, bak);
                else File.Move(tmp, path);
                return true;
            }
            catch
            {
                try { File.WriteAllText(path, text, enc); return true; } catch { return false; }
            }
        }

        private void HighlightCustomLine(int line)
        {
            if (_customList == null || line < 0) return;
            int start = _customList.GetFirstCharIndexFromLine(line);
            if (start < 0) return;
            int len = _customList.Lines.Length > line ? _customList.Lines[line].Length : 0;
            _customList.SelectionStart = start;
            _customList.SelectionLength = len;
            _customList.ScrollToCaret();
            string name = (line < _customNames.Count) ? _customNames[line] : null;
            SetCustomState(name == null ? "строка выбрана" : ("выбрано: " + name + " — «Применить», «Тест выбранной» или «Удалить»"), Theme.Dim);
        }

        private void ApplyCustomAtCaret()
        {
            int line = _customList.GetLineFromCharIndex(_customList.SelectionStart);
            if (line < 0 || line >= _customNames.Count) { SetCustomState("выбери строку в списке", Theme.Warn); return; }
            SelectStrategy(_customNames[line], true);
        }

        private string CustomNameAtCaret()
        {
            int line = _customList.GetLineFromCharIndex(_customList.SelectionStart);
            if (line < 0 || line >= _customNames.Count) return null;
            return _customNames[line];
        }

        private void TestSelectedCustom()
        {
            string name = CustomNameAtCaret();
            if (string.IsNullOrEmpty(name)) { SetCustomState("выбери строку в списке", Theme.Warn); return; }
            StartBenchWith(new List<string>(new string[] { name }), true);
        }

        private void TestAllCustom()
        {
            List<string> names = new List<string>(_customNames);
            if (names.Count == 0) { SetCustomState("своих стратегий пока нет", Theme.Warn); return; }
            StartBenchWith(names, true);
        }

        private void LoadCustomStrategies()
        {
            try
            {
                if (!File.Exists(CustomPath)) return;
                foreach (string line in File.ReadAllLines(CustomPath, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) continue;
                    int sep = t.IndexOf('|');
                    if (sep <= 0) continue;
                    string name = t.Substring(0, sep).Trim();
                    string args = t.Substring(sep + 1).Trim();
                    if (name.Length == 0 || args.Length == 0) continue;
                    bool dup = false;
                    foreach (Strategy e in _strategies) if (e.Name == name) { dup = true; break; }
                    if (dup) continue;
                    Strategy st = new Strategy();
                    st.Name = name;
                    st.Note = "своя";
                    st.Args = args;
                    _strategies.Add(st);
                }
            }
            catch (Exception ex)
            {
                Append("Свои стратегии: " + ex.Message, Theme.Err);
            }
        }

        private void SaveCustomFile()
        {
            try
            {
                Directory.CreateDirectory(_baseDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# Trickster: свои стратегии (имя|аргументы)");
                foreach (Strategy s in _strategies)
                {
                    if (s.Note != "своя") continue;
                    sb.AppendLine(s.Name + "|" + s.Args);
                }
                AtomicWrite(CustomPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Append("Не удалось сохранить свои стратегии: " + ex.Message, Theme.Err);
            }
        }

        private void RefreshCustomList()
        {
            if (_customList == null) return;
            _customNames.Clear();
            StringBuilder sb = new StringBuilder();
            foreach (Strategy s in _strategies)
            {
                if (s.Note != "своя") continue;
                _customNames.Add(s.Name);

                string marks = "не тестировалась";
                BenchResult r;
                if (_customResults.TryGetValue(s.Name, out r))
                {
                    marks = "dc " + MsPair(r.DcOk, r.DcMs, r.DcWarm) + " yt " + MsPair(r.YtOk, r.YtMs, r.YtWarm) + " g " + MsPair(r.GoOk, r.GoMs, r.GoWarm);
                }
                string nm = s.Name.Length > 18 ? s.Name.Substring(0, 18) : s.Name;
                string mark = (s.Name == _selectedName) ? "> " : "  ";
                sb.AppendLine(mark + nm.PadRight(15) + marks);
            }
            _customList.Text = _customNames.Count == 0
                ? "пока пусто — добавь свою или сгенерируй"
                : sb.ToString();

            if (_benchTabs != null && _benchTabs.Count > 1)
            {
                _benchTabs[1].Text = "Все стратегии";
                _benchTabs[1].Invalidate();
            }
        }

        /// <summary>Подставить аргументы текущей стратегии в редактор.</summary>
        private void PrefillCustomFromSelected()
        {
            Strategy sel = Selected;
            if (sel == null) { SetCustomState("нет выбранной стратегии", Theme.Warn); return; }

            _customArgs.Text = sel.Args;
            string name = (_customName.Value ?? "").Trim();
            if (name.Length == 0)
            {
                string suggest = sel.Name + "-copy";
                if (suggest.Length > 28) suggest = suggest.Substring(0, 28);
                _customName.Value = suggest;
            }
            SetCustomState("аргументы взяты из «" + sel.Name + "» — поправь и сохрани", Theme.Ok);
        }

        private void SaveCustomFromEditor()
        {
            string name = (_customName.Value ?? "").Trim();
            string args = (_customArgs.Text ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
            args = Regex.Replace(args, @"\s+", " ");

            // пустое имя — подставляем сами, чтобы сохранение не «молчало»
            if (name.Length == 0)
            {
                name = SuggestCustomName();
                _customName.Value = name;
            }
            name = Regex.Replace(name, @"\s+", "-");
            if (name.Length > 28) name = name.Substring(0, 28);
            if (!Regex.IsMatch(name, @"^[0-9A-Za-zА-Яа-яЁё_.\-]{1,28}$"))
            {
                SetCustomState("в имени допустимы буквы, цифры, точка, дефис и подчёркивание", Theme.Err);
                Append("Своя стратегия не сохранена: недопустимое имя «" + name + "»", Theme.Err);
                return;
            }

            // пустые аргументы — берём из выбранной стратегии, а не отказываем
            if (args.Length < 20)
            {
                PrefillCustomFromSelected();
                args = (_customArgs.Text ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
                args = Regex.Replace(args, @"\s+", " ");
                if (args.Length < 20) { SetCustomState("нечего сохранять: аргументы пустые", Theme.Err); Append("Своя стратегия не сохранена: нет аргументов.", Theme.Err); return; }
            }

            string err;
            if (!ValidateCustomArgs(args, out err))
            {
                SetCustomState(err, Theme.Err);
                Append("Своя стратегия не сохранена: " + err, Theme.Err);
                return;
            }

            Strategy existing = null;
            foreach (Strategy s in _strategies) if (s.Name == name) { existing = s; break; }
            if (existing != null && existing.Note != "своя")
            {
                SetCustomState("имя занято встроенной стратегией", Theme.Err);
                return;
            }
            if (existing == null)
            {
                Strategy st = new Strategy();
                st.Name = name;
                st.Note = "своя";
                st.Args = args;
                _strategies.Add(st);
            }
            else existing.Args = args;

            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();

            int idx = _customNames.IndexOf(name);
            if (idx >= 0 && _customList != null)
            {
                int start = _customList.GetFirstCharIndexFromLine(idx);
                if (start >= 0) { _customList.SelectionStart = start; _customList.SelectionLength = 0; _customList.ScrollToCaret(); }
            }

            SetCustomState("сохранено: " + name + "  (всего своих: " + _customNames.Count + ")", Theme.Ok);
            Append("Своя стратегия сохранена: " + name + " (всего " + _customNames.Count + ")", Theme.Ok);
            ShowPage("custom");
        }

        private string SuggestCustomName()
        {
            Strategy sel = Selected;
            string root = (sel != null ? sel.Name : "my") + "-copy";
            string candidate = root;
            int n = 2;
            while (NameTaken(candidate)) { candidate = root + n; n++; }
            return candidate;
        }

        private bool NameTaken(string name)
        {
            foreach (Strategy s in _strategies) if (s.Name == name) return true;
            return false;
        }

        private static bool ValidateCustomArgs(string args, out string error)
        {
            error = null;
            if (args == null || args.Trim().Length < 20) { error = "аргументы пустые — нажми «Взять аргументы выбранной»"; return false; }
            if (!args.TrimStart().StartsWith("--wf-tcp=")) { error = "аргументы должны начинаться с --wf-tcp="; return false; }
            if (args.IndexOf("--filter-", StringComparison.Ordinal) < 0) { error = "нет ни одного --filter-…"; return false; }
            return true;
        }

        /// <summary>Удалить свою стратегию по имени (с подтверждением).</summary>
        private void DeleteCustomByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            Strategy found = null;
            foreach (Strategy s in _strategies) if (s.Name == name && s.Note == "своя") { found = s; break; }
            if (found == null) { SetCustomState("«" + name + "» не своя стратегия — удалять нельзя", Theme.Warn); return; }

            if (MessageBox.Show("Удалить свою стратегию «" + name + "»?\n\nОна исчезнет из списка своих и с общих плиток.",
                    "Trickster", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                SetCustomState("удаление отменено", Theme.Dim);
                return;
            }

            bool wasSelected = (_selectedName == name);
            _strategies.Remove(found);
            _customResults.Remove(name);
            UnmarkVerified(name);
            SaveResults();
            if (wasSelected) SelectStrategy(_strategies.Count > 0 ? _strategies[0].Name : "ALT11", false);

            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();
            SetCustomState("удалено: " + name + "  (осталось своих: " + _customNames.Count + ")", Theme.Warn);
            Append("Своя стратегия удалена: " + name + " (осталось " + _customNames.Count + ")", Theme.Warn);
        }

        private void DeleteCustom()
        {
            string name = CustomNameAtCaret();
            if (string.IsNullOrEmpty(name))
            {
                SetCustomState("кликни строку в списке, затем «Удалить»", Theme.Warn);
                Append("Удаление: сначала выбери свою стратегию в списке.", Theme.Warn);
                return;
            }

            if (MessageBox.Show("Удалить свою стратегию «" + name + "»?\n\nОна исчезнет из списка и с общих плиток.",
                    "Trickster", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                SetCustomState("удаление отменено", Theme.Dim);
                return;
            }

            Strategy victim = null;
            foreach (Strategy s in _strategies) if (s.Name == name && s.Note == "своя") { victim = s; break; }
            if (victim == null) { SetCustomState("не нашёл такую стратегию", Theme.Err); return; }

            bool wasSelected = (_selectedName == name);
            _strategies.Remove(victim);
            _customResults.Remove(name);
            UnmarkVerified(name);
            SaveResults();
            if (wasSelected) SelectStrategy(_strategies.Count > 0 ? _strategies[0].Name : "ALT11", false);

            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();
            SetCustomState("удалено: " + name + "  (осталось своих: " + _customNames.Count + ")", Theme.Warn);
            Append("Своя стратегия удалена: " + name + " (осталось " + _customNames.Count + ")", Theme.Warn);
        }

        private void GenerateVariants()
        {
            Strategy baseSt = Selected;
            if (baseSt == null) { SetCustomState("нет базовой стратегии", Theme.Err); return; }

            bool hasRep = baseSt.Args.IndexOf("--dpi-desync-repeats=", StringComparison.Ordinal) >= 0;
            bool hasPosR = baseSt.Args.IndexOf("--dpi-desync-split-pos=", StringComparison.Ordinal) >= 0;
            if (!hasRep && !hasPosR)
            {
                string m = "в «" + baseSt.Name + "» нет ни повторов, ни разбиения — перебирать нечего.";
                SetCustomState(m, Theme.Warn);
                Append("Для Discord: " + m, Theme.Warn);
                return;
            }

            string[] reps = new string[] { "6", "8", "10", "12" };
            string[] positions = hasPosR ? new string[] { "1", "2" } : new string[] { "1" };
            int added = 0, skipped = 0;

            foreach (string r in reps)
            {
                foreach (string ps in positions)
                {
                    string args = baseSt.Args;
                    if (hasRep) args = Regex.Replace(args, @"--dpi-desync-repeats=\d+", "--dpi-desync-repeats=" + r);
                    else args = AddArgToProfiles(args, "--dpi-desync-repeats=" + r, "--dpi-desync=");
                    if (hasPosR) args = Regex.Replace(args, @"--dpi-desync-split-pos=\d+", "--dpi-desync-split-pos=" + ps);
                    if (args == baseSt.Args) { skipped++; continue; }

                    string name = baseSt.Name + "-r" + r + "p" + ps;
                    if (name.Length > 28) name = name.Substring(0, 28);

                    Strategy existing = null;
                    foreach (Strategy s in _strategies) if (s.Name == name) { existing = s; break; }
                    if (existing != null)
                    {
                        if (existing.Note == "своя") existing.Args = args;
                        skipped++;
                        continue;
                    }
                    Strategy st = new Strategy();
                    st.Name = name;
                    st.Note = "своя";
                    st.Args = args;
                    _strategies.Add(st);
                    added++;
                }
            }

            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();
            SetCustomState("добавлено вариантов: " + added + " (пропущено " + skipped + ")", Theme.Ok);
            Append("Сгенерированы варианты из " + baseSt.Name + ": +" + added, Theme.Ok);
        }

        /// <summary>Варианты, которые двигают YouTube/Google: seqovl и позиция сплита.</summary>
        private void GenerateYtVariants()
        {
            Strategy baseSt = Selected;
            if (baseSt == null) { SetCustomState("нет базовой стратегии", Theme.Err); return; }

            bool hasSeq = baseSt.Args.IndexOf("--dpi-desync-split-seqovl=", StringComparison.Ordinal) >= 0;
            bool hasPos = baseSt.Args.IndexOf("--dpi-desync-split-pos=", StringComparison.Ordinal) >= 0;

            if (!hasSeq && !hasPos)
            {
                Strategy alt = FindBaseWith("--dpi-desync-split-pos=");
                if (alt == null)
                {
                    string msg = "ни у одной встроенной стратегии нет --dpi-desync-split-pos — генерировать нечего.";
                    SetCustomState(msg, Theme.Warn);
                    Append("Для YouTube: " + msg, Theme.Warn);
                    return;
                }
                bool fromRank = LoadRanking().Contains(alt.Name);
                string note = "в «" + baseSt.Name + "» нет разбиения ClientHello, поэтому варианты построены от " + alt.Name + (fromRank ? " — это лучшая по твоим замерам" : " — прогони «Подбор», чтобы выбирать по своим");
                Append("Для YouTube: " + note, Theme.Warn);
                SetCustomState(note, Theme.Warn);
                baseSt = alt;
                hasSeq = baseSt.Args.IndexOf("--dpi-desync-split-seqovl=", StringComparison.Ordinal) >= 0;
                hasPos = true;
            }

            string pattern = "{BIN}\\tls_clienthello_www_google_com.bin";
            string[] seq = hasSeq
                ? new string[] { "0", "600", "664", "681", "1200", "1400" }
                : new string[] { "664", "681", "1200" };
            string[] positions = hasPos ? new string[] { "1", "2" } : new string[] { "1" };
            int added = 0, skipped = 0;

            foreach (string sv in seq)
            {
                foreach (string ps in positions)
                {
                    string args = baseSt.Args;
                    if (hasSeq)
                    {
                        if (sv == "0")
                        {
                            args = Regex.Replace(args, @"--dpi-desync-split-seqovl=\d+\s*", "");
                            args = Regex.Replace(args, @"--dpi-desync-split-seqovl-pattern=\S+\s*", "");
                        }
                        else
                        {
                            args = Regex.Replace(args, @"--dpi-desync-split-seqovl=\d+", "--dpi-desync-split-seqovl=" + sv);
                        }
                    }
                    else
                    {
                        args = AddArgToProfiles(args,
                            "--dpi-desync-split-seqovl=" + sv + " --dpi-desync-split-seqovl-pattern=" + pattern,
                            "--dpi-desync-split-pos=");
                    }
                    if (hasPos) args = Regex.Replace(args, @"--dpi-desync-split-pos=\d+", "--dpi-desync-split-pos=" + ps);
                    args = Regex.Replace(args, @"\s+", " ").Trim();
                    if (args == baseSt.Args) { skipped++; continue; }

                    string name = baseSt.Name + "-s" + sv + "p" + ps;
                    if (name.Length > 28) name = name.Substring(0, 28);

                    Strategy existing = null;
                    foreach (Strategy s in _strategies) if (s.Name == name) { existing = s; break; }
                    if (existing != null)
                    {
                        if (existing.Note == "своя") existing.Args = args;
                        skipped++;
                        continue;
                    }
                    Strategy st = new Strategy();
                    st.Name = name;
                    st.Note = "своя";
                    st.Args = args;
                    _strategies.Add(st);
                    added++;
                }
            }

            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();
            SetCustomState("добавлено вариантов для YouTube: " + added + " (пропущено " + skipped + ")", Theme.Ok);
            Append("Сгенерированы варианты для YouTube из " + baseSt.Name + ": +" + added, Theme.Ok);
        }
        /// <summary>Добавить аргумент в каждый профиль (по --new), при необходимости только в те, где есть маркер.</summary>
        private static string AddArgToProfiles(string args, string arg, string onlyWith)
        {
            string[] parts = args.Split(new string[] { " --new " }, StringSplitOptions.None);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (onlyWith == null || p.IndexOf(onlyWith, StringComparison.Ordinal) >= 0) p = p + " " + arg;
                if (i > 0) sb.Append(" --new ");
                sb.Append(p);
            }
            return sb.ToString();
        }

        /// <summary>Найти встроенную стратегию, в которой есть нужный параметр.</summary>
        /// <summary>
        /// База для генератора: 1) текущая стратегия, если в ней есть параметр;
        /// 2) лучшая по замерам пользователя (ranking.txt после «Подбора»); 3) первая подходящая встроенная.
        /// </summary>
        private Strategy FindBaseWith(string marker)
        {
            Strategy cur = Selected;
            if (cur != null && cur.Args.IndexOf(marker, StringComparison.Ordinal) >= 0) return cur;

            foreach (string name in LoadRanking())
            {
                foreach (Strategy s in _strategies)
                {
                    if (s.Note == "своя") continue;
                    if (s.Name == name && s.Args.IndexOf(marker, StringComparison.Ordinal) >= 0) return s;
                }
            }

            foreach (Strategy s in _strategies)
            {
                if (s.Note == "своя") continue;
                if (s.Args.IndexOf(marker, StringComparison.Ordinal) >= 0) return s;
            }
            return null;
        }
        private bool AddVariant(string name, string args)
        {
            Strategy existing = null;
            foreach (Strategy s in _strategies) if (s.Name == name) { existing = s; break; }
            if (existing != null)
            {
                if (existing.Note == "своя") existing.Args = args;
                return false;
            }
            Strategy st = new Strategy();
            st.Name = name;
            st.Note = "своя";
            st.Args = args;
            _strategies.Add(st);
            return true;
        }

        private void FinishVariants(string baseName, string kind, int added, int skipped)
        {
            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();
            SetCustomState("добавлено " + kind + ": " + added + " (пропущено " + skipped + ")", Theme.Ok);
            Append("Варианты " + kind + " из " + baseName + ": +" + added, Theme.Ok);
        }

        /// <summary>Варианты --dpi-desync-fooling: ts, md5sig, badseq, hopbyhop, без него.</summary>
        private void GenerateFoolingVariants()
        {
            Strategy baseSt = Selected;
            if (baseSt == null) { SetCustomState("нет базовой стратегии", Theme.Err); return; }
            bool hasFool = baseSt.Args.IndexOf("--dpi-desync-fooling=", StringComparison.Ordinal) >= 0;
            if (!hasFool && baseSt.Args.IndexOf("--dpi-desync=", StringComparison.Ordinal) < 0)
            {
                SetCustomState("в «" + baseSt.Name + "» нет --dpi-desync — fooling добавлять некуда", Theme.Warn);
                return;
            }

            string[] values = new string[] { "ts", "md5sig", "badseq", "hopbyhop", "none" };
            int added = 0, skipped = 0;

            foreach (string v in values)
            {
                string args;
                if (!hasFool)
                {
                    args = (v == "none") ? baseSt.Args : AddArgToProfiles(baseSt.Args, "--dpi-desync-fooling=" + v, "--dpi-desync=");
                }
                else
                {
                    args = (v == "none")
                        ? Regex.Replace(baseSt.Args, @"--dpi-desync-fooling=\S+\s*", "")
                        : Regex.Replace(baseSt.Args, @"--dpi-desync-fooling=\S+", "--dpi-desync-fooling=" + v);
                }
                args = Regex.Replace(args, @"\s+", " ").Trim();
                if (args == baseSt.Args) { skipped++; continue; }

                string name = baseSt.Name + "-f" + v;
                if (name.Length > 28) name = name.Substring(0, 28);
                if (AddVariant(name, args)) added++; else skipped++;
            }
            FinishVariants(baseSt.Name, "fooling", added, skipped);
        }

        /// <summary>Варианты --dpi-desync-ttl от 1 до 8 (добавляется во все профили).</summary>
        private void GenerateTtlVariants()
        {
            Strategy baseSt = Selected;
            if (baseSt == null) { SetCustomState("нет базовой стратегии", Theme.Err); return; }

            int added = 0, skipped = 0;
            for (int ttl = 1; ttl <= 8; ttl++)
            {
                string args = Regex.Replace(baseSt.Args, @"--dpi-desync-ttl=\d+\s*", "");
                args = args.Replace("--new", "--dpi-desync-ttl=" + ttl + " --new");
                string tail = "--dpi-desync-ttl=" + ttl;
                string trimmed = args.TrimEnd();
                if (!trimmed.EndsWith(tail)) args = trimmed + " " + tail;
                args = Regex.Replace(args, @"\s+", " ").Trim();
                if (args == baseSt.Args) { skipped++; continue; }

                string name = baseSt.Name + "-t" + ttl;
                if (name.Length > 28) name = name.Substring(0, 28);
                if (AddVariant(name, args)) added++; else skipped++;
            }
            FinishVariants(baseSt.Name, "TTL", added, skipped);
        }

        /// <summary>Оставить только варианты в пределах 2% от лучшего результата.</summary>
        private void RemoveLosers()
        {
            if (_benchRunning) { SetCustomState("идёт тест — дождись окончания", Theme.Warn); return; }
            if (_customResults.Count == 0) { SetCustomState("сначала прогони тест", Theme.Warn); return; }

            double best = double.MaxValue;
            string bestName = null;
            foreach (KeyValuePair<string, BenchResult> kv in _customResults)
            {
                if (kv.Value.AllOk && kv.Value.Score < best) { best = kv.Value.Score; bestName = kv.Value.Name; }
            }
            if (bestName == null) { SetCustomState("нет успешных результатов — удалять нечего", Theme.Warn); return; }

            List<Strategy> victims = new List<Strategy>();
            foreach (Strategy s in _strategies)
            {
                if (s.Note != "своя") continue;
                BenchResult r;
                if (!_customResults.TryGetValue(s.Name, out r)) continue;
                if (!r.AllOk) { victims.Add(s); continue; }
                if (r.Score > best * 1.02) victims.Add(s);
            }

            if (victims.Count == 0)
            {
                SetCustomState("все в пределах 2% от лучшей — удалять нечего", Theme.Ok);
                return;
            }

            bool selRemoved = false;
            foreach (Strategy v in victims)
            {
                if (_selectedName == v.Name) selRemoved = true;
                _customResults.Remove(v.Name);
                _strategies.Remove(v);
            }
            if (selRemoved)
            {
                SelectStrategy(bestName, false);
                if (_wantRunning || (_winws != null && !_winws.HasExited)) StartStrategy(false);
            }

            SaveCustomFile();
            RefreshCustomList();
            RebuildStrategyChips();
            SetCustomState("удалено проигравших: " + victims.Count + ", лучшая " + bestName, Theme.Ok);
            Append("Удалены проигравшие варианты: " + victims.Count + ", лучшая " + bestName, Theme.Ok);
        }
        private void SetCustomState(string text, Color color)
        {
            if (_lblCustomState == null) return;
            _lblCustomState.Text = text;
            _lblCustomState.ForeColor = color;
        }

    }
}

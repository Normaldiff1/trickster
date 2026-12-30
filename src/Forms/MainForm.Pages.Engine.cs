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
        // --------------------------------------------------- страница «Трикстер»

        private void BuildEnginePage()
        {
            Panel p = NewPage("engine");
            p.AutoScroll = true;   // карточка «Свои домены» растёт под длинный результат проверки
            Ui.Header(p,"Трикстер","Собственный движок обработки трафика: приёмы по SNI, автоподбор и обучение по сетям.");

            Panel status = Ui.Card(p,Pad,84,704,64);
            _lblEngineState = Ui.Label(status,"движок остановлен",Theme.Head,Theme.Muted,16,8,420,28);
            _lblEngineState.AutoEllipsis = true;
            _lblEngineAccept = Ui.Label(status, "", Theme.Small, Theme.Dim, 16, 38, 480, 20);
            _btnEngineToggle = new AccentButton("Запустить") { Primary = true, Size = new Size(96,34) };
            _btnEngineToggle.Click += delegate { if (TricksterEngine.Running) StopStrategy(true); else StartTricksterEngine(); };
            status.Controls.Add(_btnEngineToggle);
            status.Layout += delegate
            {
                _btnEngineToggle.Location = new Point(status.ClientSize.Width-_btnEngineToggle.Width-14,19);
                _lblEngineState.Width = Math.Max(180,_btnEngineToggle.Left-_lblEngineState.Left-12);
            };
            AttachEngineActivity(status);

            Panel tricks = Ui.Card(p,Pad,158,440,292);
            Ui.Label(tricks,"ПРИЁМЫ И ПОДСЕТИ",Theme.Micro,Theme.Dim,14,10,260,20);
            Ui.Label(tricks,"Выбранные правила и обучение по сетям",Theme.Small,Theme.Muted,14,30,390,20);
            _engineTtlBox = new RichTextBox
            {
                Location = new Point(14,56), Size = new Size(412,124), ReadOnly = true,
                BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Text,
                Font = Theme.Mono, WordWrap = true, ScrollBars = RichTextBoxScrollBars.None,
                AccessibleName = "Приёмы и подсети движка"
            };
            tricks.Controls.Add(_engineTtlBox);
            SlimScroll ttlScroll = new SlimScroll(_engineTtlBox) { Location = new Point(428,56), Size = new Size(6,124) };
            tricks.Controls.Add(ttlScroll);
            AccentButton calibrate = new AccentButton("Подстройка TTL") { Size = new Size(123,32) };
            calibrate.Click += delegate { CalibrateEngine(); };
            AccentButton hosts = new AccentButton("Список хостов") { Size = new Size(114,32) };
            hosts.Click += delegate
            {
                try { Process.Start("notepad.exe","\""+Path.Combine(ListsDir,"list-general.txt")+"\""); } catch { }
            };
            tricks.Controls.Add(calibrate); tricks.Controls.Add(hosts);
            AccentButton resetTricks = new AccentButton("Сбросить приёмы") { Size = new Size(136,32) };
            resetTricks.Click += delegate
            {
                if (MessageBox.Show(this,"Забыть выученные приёмы? Движок подберёт их заново при следующих подключениях.",
                        "Трикстер",MessageBoxButtons.OKCancel,MessageBoxIcon.Question) != DialogResult.OK) return;
                int removed = TricksterEngine.ResetLearnedTricks();
                Append("Выученные приёмы сброшены: " + removed,Theme.Warn);
                SetEngineNotice("Выученные приёмы сброшены: " + removed,Theme.Warn);
                UpdateEngineUi();
            };
            tricks.Controls.Add(resetTricks);
            tricks.Layout += delegate
            {
                int rowY = tricks.ClientSize.Height - 48;
                int avail = tricks.ClientSize.Width - 28;
                calibrate.Width = TextRenderer.MeasureText(calibrate.Text, Theme.Body).Width + 20;
                hosts.Width = TextRenderer.MeasureText(hosts.Text, Theme.Body).Width + 20;
                resetTricks.Width = TextRenderer.MeasureText(resetTricks.Text, Theme.Body).Width + 20;
                int need = calibrate.Width + hosts.Width + resetTricks.Width + 16;
                if (need > avail) calibrate.Width = Math.Max(110, calibrate.Width - (need - avail));
                calibrate.Location = new Point(14, rowY);
                hosts.Location = new Point(calibrate.Right + 8, rowY);
                resetTricks.Location = new Point(hosts.Right + 8, rowY);
                _engineTtlBox.Width = Math.Max(160, tricks.ClientSize.Width - 42);
                _engineTtlBox.Height = Math.Max(80, rowY - 12 - _engineTtlBox.Top);
                ttlScroll.Left = _engineTtlBox.Right + 4;
                ttlScroll.Top = _engineTtlBox.Top;
                ttlScroll.Height = _engineTtlBox.Height;
            };

            Panel options = Ui.Card(p,472,158,256,292);
            Label optionsTitle = Ui.Label(options,"ПОВЕДЕНИЕ",Theme.Micro,Theme.Dim,14,10,74,20);
            Label deferredBadge = Ui.Label(options,"RST, UDP и MD5-подпись —\nпосле перезапуска движка",Theme.Micro,Theme.Dim,92,2,155,28);

            _tgRstSuppress = new ToggleSwitch { On = _rstSuppress, Size = new Size(44,24) };
            _tgRstSuppress.ValueChanged += delegate
            {
                if (_suppress) return;
                _rstSuppress = _tgRstSuppress.On;
                TricksterEngine.RstSuppressSetting = _rstSuppress;
                SaveSettings();
                // Выключение действует сразу: для эксперимента, способного подвесить соединение,
                // ждать перезапуска движка нельзя. Включение — со следующего старта (нужен DROP-хендл).
                bool wasActive = TricksterEngine.RstActive;
                if (!_rstSuppress) TricksterEngine.DisarmRstSuppression();
                SetEngineNotice(_rstSuppress
                    ? "RST-подавление включится при следующем старте"
                    : (wasActive ? "RST-подавление выключено — наблюдатель закрыт до перезапуска движка"
                                 : "RST-подавление уже было в режиме наблюдения"),Theme.Warn);
            };
            Label rstLabel = Ui.Label("Подавление RST",Theme.Text,Theme.Small,new Point(14,34),new Size(180,20));
            _btnRstTest = new AccentButton("Тест RST") { Size = new Size(79,28) };
            _btnRstTest.Click += delegate { ConfirmAndRunRstTest(); };
            Hints.Attach(_btnRstTest, "Проверить, подавляются ли RST-пакеты провайдера на этом подключении.");
            options.Controls.Add(rstLabel); options.Controls.Add(_tgRstSuppress); options.Controls.Add(_btnRstTest);

            _tgBadsum = new ToggleSwitch { On = _badsumFooling, Size = new Size(44,24) };
            _tgBadsum.ValueChanged += delegate
            {
                if (_suppress) return;
                _badsumFooling = _tgBadsum.On;
                TricksterEngine.BadsumFoolingSetting = _badsumFooling;
                SaveSettings();
                SetEngineNotice("имитация с неверной суммой "+(_badsumFooling ? "включена" : "выключена"),Theme.Warn);
            };
            Label badsumLabel = Ui.Label("Портить TCP-сумму",Theme.Text,Theme.Small,new Point(14,64),new Size(180,20));
            options.Controls.Add(badsumLabel); options.Controls.Add(_tgBadsum);

            AccentButton fakeBtn = new AccentButton("Параметры имитации…") { Size = new Size(166,28) };
            fakeBtn.Click += delegate { OpenFakeDialog(); };
            Hints.Attach(fakeBtn, "Дополнительные параметры служебного пакета: сумма, метка MD5, UDP.");
            options.Controls.Add(fakeBtn);


            _tgAllModes = new ToggleSwitch { On = _allModes, Size = new Size(44,24) };
            _tgAllModes.ValueChanged += delegate
            {
                if (_suppress) return;
                _allModes = _tgAllModes.On;
                TricksterEngine.AllModesEnabled = _allModes;
                SaveSettings();
            Append(_allModes ? "Расширенные режимы Трикстера: включены" : "Расширенные режимы Трикстера: выключены", _allModes ? Theme.Ok : Theme.Dim);
            };
        Label allLabel = Ui.Label("Все режимы Трикстера",Theme.Text,Theme.Small,new Point(14,184),new Size(180,20));
            options.Controls.Add(allLabel); options.Controls.Add(_tgAllModes);

            _tgSabotage = new ToggleSwitch { On = _sabotage, Size = new Size(44,24) };
            _tgSabotage.ValueChanged += delegate
            {
                if (_suppress) return;
                _sabotage = _tgSabotage.On;
                TricksterEngine.SabotageAllowed = _sabotage && _allModes;
                SaveSettings();
                Append(_sabotage ? "sabotage включён (может рвать соединение)" : "sabotage выключен", _sabotage ? Theme.Warn : Theme.Dim);
            };
            Label sabLabel = Ui.Label("sabotage (эксперимент)",Theme.Text,Theme.Small,new Point(14,214),new Size(180,20));
            options.Controls.Add(sabLabel); options.Controls.Add(_tgSabotage);

            _tgMd5Sig = new ToggleSwitch { On = _md5Sig, Size = new Size(44,24) };
            _tgMd5Sig.ValueChanged += delegate
            {
                if (_suppress) return;
                _md5Sig = _tgMd5Sig.On;
                TricksterEngine.Md5SigFoolingSetting = _md5Sig;
                SaveSettings();
                SetEngineNotice("Метка MD5 в служебных пакетах " + (_md5Sig ? "включена — со следующего соединения"
                                                                       : "выключена"), Theme.Warn);
            };
            Label md5Label = Ui.Label("MD5-подпись (md5sig)",Theme.Text,Theme.Small,new Point(14,94),new Size(180,20));
            options.Controls.Add(md5Label); options.Controls.Add(_tgMd5Sig);

            _tgShadow = new ToggleSwitch { On = _shadowLearn, Size = new Size(44,24) };
            _tgShadow.ValueChanged += delegate
            {
                if (_suppress) return;
                _shadowLearn = _tgShadow.On;
                ShadowLearn.Enabled = _shadowLearn;
                if (_shadowLearn) ShadowLearn.ResetSession();
                SaveSettings();
                SetEngineNotice(_shadowLearn
                    ? "Фоновое обучение: раз в 10 мин, сохранённый приём не меняется"
                    : "Фоновое обучение выключено", Theme.Dim);
            };
            Label shadowLabel = Ui.Label("Фоновое обучение",Theme.Text,Theme.Small,new Point(14,124),new Size(180,20));
            options.Controls.Add(shadowLabel); options.Controls.Add(_tgShadow);

            _tgUdpUnknown = new ToggleSwitch { On = _udpUnknown, Size = new Size(44,24) };
            _tgUdpUnknown.ValueChanged += delegate
            {
                if (_suppress) return;
                _udpUnknown = _tgUdpUnknown.On;
                TricksterEngine.UdpUnknownSetting = _udpUnknown;
                SaveSettings();
                // Хендл открывается при старте движка: широкий UDP-фильтр на живом трафике
                // нельзя включать «на лету» без перезапуска — так же, как RST-подавление.
                SetEngineNotice(_udpUnknown
                    ? "UDP неизвестных/игр: обработка к целям включится при следующем запуске движка"
                    : "UDP неизвестных/игр выключен — хендл закроется при перезапуске движка", Theme.Warn);
            };
            Label udpLabel = Ui.Label("UDP неизвестных/игр",Theme.Text,Theme.Small,new Point(14,154),new Size(180,20));
            options.Controls.Add(udpLabel); options.Controls.Add(_tgUdpUnknown);
            options.Layout += delegate
            {
                // Тумблеры ставим по вертикали их подписей: при 125/150 % WinForms уже
                // отмасштабировал подписи, поэтому прежние литералы Y «съезжали» с строк.
                int toggleRight = options.ClientSize.Width - 14;
                _tgRstSuppress.Location = new Point(toggleRight - _tgRstSuppress.Width, rstLabel.Top + (rstLabel.Height - _tgRstSuppress.Height) / 2);
                _tgBadsum.Location = new Point(toggleRight - _tgBadsum.Width, badsumLabel.Top + (badsumLabel.Height - _tgBadsum.Height) / 2);
                _tgMd5Sig.Location = new Point(toggleRight - _tgMd5Sig.Width, md5Label.Top + (md5Label.Height - _tgMd5Sig.Height) / 2);
                _tgShadow.Location = new Point(toggleRight - _tgShadow.Width, shadowLabel.Top + (shadowLabel.Height - _tgShadow.Height) / 2);
                _tgUdpUnknown.Location = new Point(toggleRight - _tgUdpUnknown.Width, udpLabel.Top + (udpLabel.Height - _tgUdpUnknown.Height) / 2);
                _tgAllModes.Location = new Point(toggleRight - _tgAllModes.Width, allLabel.Top + (allLabel.Height - _tgAllModes.Height) / 2);
                _tgSabotage.Location = new Point(toggleRight - _tgSabotage.Width, sabLabel.Top + (sabLabel.Height - _tgSabotage.Height) / 2);
                // Кнопки — в футере карточки, одной строкой под тумблерами; высота карточки
                // масштабируется вместе с окном, поэтому Y считаем от её низа.
                int rowY = options.ClientSize.Height - _btnRstTest.Height - 14;
                _btnRstTest.Width = TextRenderer.MeasureText(_btnRstTest.Text, Theme.Body).Width + 20;
                fakeBtn.Width = TextRenderer.MeasureText(fakeBtn.Text, Theme.Body).Width + 20;
                _btnRstTest.Location = new Point(12, rowY);
                fakeBtn.Location = new Point(_btnRstTest.Right + 8, rowY);
                // Постоянная подпись о перезапуске — в шапке справа, чтобы не теснить тумблеры.
                int badgeWidth = Math.Max(TextRenderer.MeasureText("RST, UDP и MD5-подпись —", Theme.Micro).Width,
                                          TextRenderer.MeasureText("после перезапуска движка", Theme.Micro).Width) + 2;
                int badgeHeight = TextRenderer.MeasureText(deferredBadge.Text, Theme.Micro, new Size(badgeWidth, 0), TextFormatFlags.WordBreak).Height + 2;
                deferredBadge.Size = new Size(badgeWidth, badgeHeight);
                deferredBadge.Location = new Point(optionsTitle.Right + 4, 2);
            };


            Panel own = Ui.Card(p,Pad,462,W - SidebarW - Pad * 2,180);
            _empDomainCard = own;
            Ui.Label(own,"СВОИ ДОМЕНЫ",Theme.Micro,Theme.Dim,16,10,240,20);
            Ui.Label(own,"Добавь цель, которой нет в основном списке",Theme.Small,Theme.Muted,16,30,450,20);
            _empDomainBox = new DarkInput("") { Location = new Point(16,56), Size = new Size(340,34), AccessibleName = "Свой домен или адрес" };
            own.Controls.Add(_empDomainBox);
            AccentButton addOwn = new AccentButton("Добавить") { Size = new Size(110,34) };
            addOwn.Click += delegate { AddOwnDomain(); };
            _empDomainTest = new AccentButton("Проверить") { Size = new Size(140,34) };
            _empDomainTest.Click += delegate { ConfirmAndTestOwnDomain(); };
            own.Controls.Add(addOwn); own.Controls.Add(_empDomainTest);
            Label hint = Ui.Label(own,"Можно вставить URL — он будет приведён к домену. Поддомены включаются автоматически.\nЗапись сохраняется в list-general-user.txt; обычные сайты движок не затрагивает.",Theme.Small,Theme.Dim,16,92,660,36);
            _empDomainStatus = Ui.Label(own,"",Theme.Body,Theme.Muted,16,132,660,44);
            own.Layout += delegate
            {
                // Y берём у поля: на 125/150 % оно уже отмасштабировано, а литерал 56 — нет
                int rowY = _empDomainBox.Top;
                _empDomainTest.Location = new Point(own.ClientSize.Width-_empDomainTest.Width-16,rowY);
                addOwn.Location = new Point(_empDomainTest.Left-addOwn.Width-8,rowY);
                _empDomainBox.Width = Math.Max(160,addOwn.Left-_empDomainBox.Left-8);
                hint.Width = Math.Max(240,own.ClientSize.Width-32);
                _empDomainStatus.Width = hint.Width;
                FitOwnDomainStatusHeight();
            };
            p.Layout += delegate
            {
                // p.Width, а не ClientSize: при появлении полосы прокрутки ширина клиента
                // уменьшается на её ширину, и раскладка начала бы «дышать» на каждом результате.
                int width = Math.Max(320,p.Width-Pad*2);
                status.Width = width; own.Width = width;
                int tricksNeed = 28 + (TextRenderer.MeasureText(calibrate.Text, Theme.Body).Width + 20) +
                                      (TextRenderer.MeasureText(hosts.Text, Theme.Body).Width + 20) +
                                      (TextRenderer.MeasureText(resetTricks.Text, Theme.Body).Width + 20) + 16;
                int optionsNeed = 12 + (TextRenderer.MeasureText(_btnRstTest.Text, Theme.Body).Width + 20) + 8 +
                                       (TextRenderer.MeasureText(fakeBtn.Text, Theme.Body).Width + 20) + 16;
                tricks.Width = Math.Max(Math.Max(280, tricksNeed), width - 8 - Math.Max(220, optionsNeed));
                options.Left = tricks.Right+8;
                options.Width = Math.Max(220,p.Width-Pad-options.Left);
            };
            RefreshOwnDomainStatus();
        }

        // ------------------------------------------ «Свои домены» (цели движка)

        private DarkInput _empDomainBox;
        private AccentButton _empDomainTest;
        private Label _empDomainStatus;
        private Panel _empDomainCard;
        private AccentButton _btnEngineToggle;
        private bool _empProbing;
        private CancellationTokenSource _empCts;
        private bool _rstTesting;

        /// <summary>Базовый набор: эти хосты режутся чаще всего и движок знает их без списков.</summary>
        private static readonly string[] EngineBaseHosts = new string[]
        {
            "youtube.com", "www.youtube.com", "m.youtube.com", "youtu.be", "ytimg.com", "i.ytimg.com",
            "ggpht.com", "yt3.ggpht.com", "googlevideo.com", "redirector.googlevideo.com",
            "discord.com", "discord.gg", "discordapp.com", "discordapp.net",
            "cdn.discordapp.com", "media.discordapp.net", "gateway.discord.gg"
        };

        private string OwnDomainsPath { get { return Path.Combine(UserDir, "list-general-user.txt"); } }

        private void SetOwnDomainStatus(string text, Color color)
        {
            if (_empDomainStatus == null) return;
            _empDomainStatus.Text = text;
            _empDomainStatus.ForeColor = color;
            FitOwnDomainStatusHeight();
        }

        /// <summary>Высота строки результата «Своих доменов» по фактическому переносу текста;
        /// карточка растёт на ту же дельту (она последняя на странице, ниже только прокрутка).</summary>
        private void FitOwnDomainStatusHeight()
        {
            if (_empDomainStatus == null) return;
            int min = (44 * Math.Max(96, _empDomainStatus.DeviceDpi) + 48) / 96;   // 44 px при 96 DPI
            int width = _empDomainStatus.Width > 0 ? _empDomainStatus.Width : 660;
            int need = TextRenderer.MeasureText(_empDomainStatus.Text ?? "", Theme.Body, new Size(width, 0), TextFormatFlags.WordBreak).Height + 6;
            if (need < min) need = min;
            if (need == _empDomainStatus.Height) return;
            int d = need - _empDomainStatus.Height;
            _empDomainStatus.Height = need;
            if (_empDomainCard != null) _empDomainCard.Height += d;
        }

        /// <summary>Короткое сообщение в строку состояния движка («Трикстер»). Через пять секунд
        /// строка возвращается к настоящему состоянию, а сообщение об ошибке не затирается вовсе.</summary>
        private void SetEngineNotice(string text, Color color)
        {
            if (_lblEngineState == null) return;
            if (_engineHardError) return;                    // ошибку запуска не скрываем
            _lblEngineState.Text = text;
            _lblEngineState.ForeColor = color;
            if (_noticeTimer == null)
            {
                _noticeTimer = new System.Windows.Forms.Timer();
                _noticeTimer.Interval = 5000;
                _noticeTimer.Tick += delegate
                {
                    _noticeTimer.Stop();
                    UpdateEngineUi();
                };
            }
            _noticeTimer.Stop();
            _noticeTimer.Start();
        }

        private void RefreshOwnDomainStatus()
        {
            int own = 0;
            try
            {
                string path = OwnDomainsPath;
                if (File.Exists(path)) own = DomainList.CountDomains(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { }
            SetOwnDomainStatus("Своих доменов: " + own + ". Они попадают в цели движка вместе с общими списками; " +
                               "поддомены включаются автоматически. Исключение родителя в list-exclude убирает и его поддомены.", Theme.Muted);
        }

        /// <summary>Есть ли домен (или покрывающий его родитель) в файле списка.</summary>
        private static bool FileHasDomain(string path, string domain)
        {
            try
            {
                if (!File.Exists(path)) return false;
                return DomainList.FindCovering(File.ReadAllLines(path, Encoding.UTF8), domain) != null;
            }
            catch { return false; }
        }

        /// <summary>
        /// Где домен уже встречается (базовый набор или файл списка). bareParent — найденная запись
        /// покрывает домен как родитель, но записана без `^`: zapret поймёт её как точный домен,
        /// а Трикстер — вместе с поддоменами. covering — сама найденная запись.
        /// Проверяются обе копии пользовательского списка: живую читает движок, снимок переживает обновление.
        /// </summary>
        private string FindDomainSource(string domain, out bool bareParent, out string covering)
        {
            bareParent = false;
            covering = null;
            // базовый набор — цели самого Трикстера, он и так понимает поддомены
            string inBase = DomainList.FindCovering(EngineBaseHosts, domain);
            if (inBase != null)
            {
                covering = inBase;
                return "базовом наборе движка";
            }

            // Просматриваем все источники целиком: точное совпадение или явное `^`/`*.` должно
            // побеждать найденную ранее голую запись родителя в другом файле.
            string[] paths = new string[]
            {
                Path.Combine(ListsDir, "list-general.txt"),
                Path.Combine(ListsDir, "list-google.txt"),
                Path.Combine(ListsDir, "list-general-user.txt"),
                OwnDomainsPath
            };
            string bestFile = null;
            string bestEntry = null;
            int bestScore = 0;
            for (int i = 0; i < paths.Length && bestScore < 3; i++)
            {
                string path = paths[i];
                try
                {
                    if (!File.Exists(path)) continue;
                    string name = Path.GetFileName(path);
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string entry = DomainList.EntryHost(raw);
                        if (entry == null || !DomainList.HostMatches(domain, entry)) continue;
                        bool exact = string.Equals(entry, domain, StringComparison.OrdinalIgnoreCase);
                        int score = exact ? 3 : (DomainList.CoversSubdomains(raw) ? 2 : 1);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestFile = name;
                            bestEntry = entry;
                        }
                        if (score == 3) break;
                    }
                }
                catch { }
            }
            if (bestFile == null) return null;
            covering = bestEntry;
            bareParent = bestScore == 1;
            return bestFile;
        }

        private string FindExclusion(string domain)
        {
            foreach (string path in new string[]
            {
                Path.Combine(ListsDir, "list-exclude.txt"),
                Path.Combine(ListsDir, "list-exclude-user.txt"),
                Path.Combine(UserDir, "list-exclude-user.txt")
            })
            {
                if (FileHasDomain(path, domain)) return Path.GetFileName(path);
            }
            return null;
        }

        /// <summary>
        /// Честное объяснение для исключённого домена. Движок сравнивает SNI с готовым набором целей,
        /// поэтому узкое исключение поддомена не действует, пока в целях остался его родитель.
        /// </summary>
        private string DescribeExclusion(string domain, string excludedFile)
        {
            string still = null;
            try { still = DomainList.FindCovering(EngineTargets(), domain); }
            catch { }
            if (still != null)
                return "«" + domain + "» исключён списком " + excludedFile + ", но в целях остался «" + still + "»: " +
                       "движок не умеет узких исключений и всё равно применит приёмы к этому домену. " +
                       "Чтобы исключить по-настоящему, добавь «" + still + "» в list-exclude.";
            return "«" + domain + "» исключён списком " + excludedFile + " — движок его не трогает.";
        }

        /// <summary>
        /// Перезапуск обхода после изменения списков. Действующий Трикстер сам цели не перечитывает,
        /// поэтому сначала гасим его; иначе добавленный домен не применится.
        /// </summary>
        private void RestartForNewTargets()
        {
            Append("Перезапуск движка для нового домена.", Theme.Warn);
            if (TricksterEngine.Running)
            {
                StopStrategy(true);
                Thread.Sleep(250);
            }
            StartStrategy(false);
        }

        /// <summary>Живая проверка подавления RST: свой настоящий TLS-поток к www.youtube.com,
        /// после рукопожатия шлём мусор — сервер отвечает RST, движок его отбрасывает.</summary>
        private void ConfirmAndRunRstTest()
        {
            if (_rstTesting) return;
            if (!TricksterEngine.Running)
            {
                SetEngineNotice("проверка RST: движок не запущен", Theme.Warn);
                return;
            }
            if (TricksterEngine.Calibrating)
            {
                SetEngineNotice("проверка RST: идёт калибровка приёмов — повтори через полминуты", Theme.Warn);
                return;
            }
            if (!TricksterEngine.RstActive)
            {
                SetEngineNotice(TricksterEngine.RstOpenFailed
                    ? "проверка RST: режим подавления не поднялся (WinDivertOpen не удался) — смотри журнал"
                    : (TricksterEngine.RstSuppressSetting
                        ? "проверка RST: тумблер включён, но подавление ждёт перезапуска движка"
                        : "проверка RST: движок в режиме наблюдения — включи тумблер и перезапусти"), Theme.Warn);
                return;
            }
            DialogResult yes = MessageBox.Show(this,
                "Проверка откроет настоящее TLS-соединение к www.youtube.com:443 (системный DNS, один адрес),\n" +
                "после рукопожатия отправит немного мусора, чтобы сервер ответил сбросом, и посмотрит,\n" +
                "отбросил ли движок этот сброс. Настройки движка не меняются, приём хоста не переключается.\n\n" +
                "Продолжить?",
                "Проверка подавления RST", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (yes != DialogResult.Yes) return;

            _rstTesting = true;
            _btnRstTest.Enabled = false;
            SetEngineNotice("проверяю подавление RST…", Theme.Warn);
            Task.Factory.StartNew(delegate
            {
                int suppressed = 0;
                bool closed = false;
                string result;
                try { result = TricksterEngine.RunRstLiveTest("www.youtube.com", out suppressed, out closed); }
                catch (Exception ex) { result = "проверка сорвалась: " + ex.GetType().Name + " " + ex.Message; }
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _rstTesting = false;
                        if (_btnRstTest != null) _btnRstTest.Enabled = true;
                        SetEngineNotice("проверка RST: " + result, suppressed > 0 ? Theme.Ok : Theme.Warn);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private void AddOwnDomain()
        {
            string domain;
            string error;
            if (!DomainList.TryNormalize(_empDomainBox == null ? "" : _empDomainBox.Value, out domain, out error))
            {
                if (_empDomainBox != null) _empDomainBox.Invalid = true;
                SetOwnDomainStatus("Не добавил: " + error + ".", Theme.Err);
                return;
            }
            if (_empDomainBox != null) _empDomainBox.Invalid = false;

            string excluded = FindExclusion(domain);
            if (excluded != null)
            {
                SetOwnDomainStatus(DescribeExclusion(domain, excluded) +
                                   " Убери строку из этого файла или сузь исключение, иначе добавление бессмысленно.", Theme.Err);
                return;
            }

            bool bareParent;
            string covering;
            string source = FindDomainSource(domain, out bareParent, out covering);
            if (source != null && !bareParent)
            {
                SetOwnDomainStatus("«" + domain + "» уже покрыт списком " + source +
                                   (covering != null && !string.Equals(covering, domain, StringComparison.OrdinalIgnoreCase)
                                       ? " записью «" + covering + "» —" : " —") +
                                   " добавлять не нужно, движок его знает.", Theme.Warn);
                return;
            }
            string bareNote = bareParent && covering != null
                ? " Трикстер уже покрывал «" + domain + "» через голую запись «" + covering + "» (" + source +
                  "). Для домена добавлена отдельная запись ^" + domain + "; остальные поддомены «" + covering + "» она не меняет."
                : null;

            try
            {
                Directory.CreateDirectory(UserDir);
                string path = OwnDomainsPath;
                string livePath = Path.Combine(ListsDir, "list-general-user.txt");
                bool haveLive = Directory.Exists(ListsDir) && !string.Equals(livePath, path, StringComparison.OrdinalIgnoreCase);

                string userOld = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
                bool liveExisted = haveLive && File.Exists(livePath);
                string liveOld = liveExisted ? File.ReadAllText(livePath, Encoding.UTF8) : "";
                // Живой файл правили вручную или обновление пакета могло разойтись со снимком.
                // Объединяем обе копии, а не выбираем «более полную»: сравнение количества записей теряет данные.
                string updated = DomainList.AppendLine(DomainList.MergeLines(userOld, liveOld), DomainList.ToTargetEntry(domain));
                UTF8Encoding enc = new UTF8Encoding(false);

                if (haveLive && !AtomicWrite(livePath, updated, enc))
                    throw new IOException("не удалось применить список в payload — изменения отменены");
                if (!AtomicWrite(path, updated, enc))
                {
                    // откатываем живой файл к прежнему тексту; исход отката проверяем, чтобы не обещать отмену впустую
                    bool rolledBack = true;
                    if (haveLive)
                    {
                        if (liveExisted) rolledBack = AtomicWrite(livePath, liveOld, enc);
                        else
                        {
                            try { File.Delete(livePath); }
                            catch { rolledBack = false; }
                        }
                    }
                    if (rolledBack)
                        throw new IOException("не удалось записать пользовательский список — изменения отменены");
                    throw new IOException("не удалось записать пользовательский снимок, и откат живого списка не удался. " +
                                          "Проверь list-general-user.txt: возможна частичная запись");
                }

                int own = DomainList.CountDomains(updated);
                if (_empDomainBox != null) _empDomainBox.Value = "";
                Append("Свои домены: добавлен ^" + domain + " (включая поддомены).", Theme.Ok);

                bool running = _wantRunning || TricksterEngine.Running || (_winws != null && !_winws.HasExited);
                string tail = (bareNote == null ? "" : bareNote);
                if (running)
                {
                    SetOwnDomainStatus("Добавил «" + domain + "» (поддомены тоже). Всего своих: " + own +
                                       ". Перезапускаю движок, чтобы применить." + tail, Theme.Ok);
                    RestartForNewTargets();
                }
                else
                {
                    SetOwnDomainStatus("Добавил «" + domain + "» (поддомены тоже). Всего своих: " + own +
                                       ". Включи движок — домен применится при запуске." + tail, Theme.Warn);
                }
            }
            catch (Exception ex)
            {
                SetOwnDomainStatus("Не удалось записать список: " + ex.Message, Theme.Err);
            }
        }

        /// <summary>
        /// Проверка одного домена активной пробой. Как и проба на странице диагностики:
        /// спрашиваем каждый раз, ничего не меняем, результат — предположение, а не приговор.
        /// </summary>
        private void ConfirmAndTestOwnDomain()
        {
            if (_empProbing) return;
            string domain;
            string error;
            if (!DomainList.TryNormalize(_empDomainBox == null ? "" : _empDomainBox.Value, out domain, out error))
            {
                if (_empDomainBox != null) _empDomainBox.Invalid = true;
                SetOwnDomainStatus("Не проверил: " + error + ".", Theme.Err);
                return;
            }
            if (_empDomainBox != null) _empDomainBox.Invalid = false;

            bool bypassActive = TricksterEngine.Running || (_winws != null && !_winws.HasExited);
            DialogResult answer = MessageBox.Show(this,
                "Сначала системный DNS-запрос для " + domain + ", затем до ЧЕТЫРЁХ соединений TCP/TLS на 443: " +
                "одно контрольное к 1.1.1.1 (SNI one.one.one.one) и до трёх — к IPv4-адресам " + domain + " с его SNI.\n\n" +
                "Это активные сетевые запросы к чужим серверам — проба не меняет трафик.\n" +
                (bypassActive ? "Сейчас движок включён: проверяется, проходит ли домен с ним.\n" : "") +
                "Проверка сертификатов включена. Списки и настройки не меняются. Продолжить?",
                "Проверка домена", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            _empProbing = true;
            if (_empDomainTest != null) _empDomainTest.Enabled = false;
            if (_empCts != null) { try { _empCts.Cancel(); _empCts.Dispose(); } catch { } }
            _empCts = new CancellationTokenSource();
            CancellationToken token = _empCts.Token;
            SetOwnDomainStatus("Проверяю " + domain + ": DNS, TCP 443, TLS…", Theme.Warn);

            Task.Factory.StartNew(delegate
            {
                ProbeResult res = null;
                string failure = null;
                try
                {
                    string dnsError = null;
                    string[] ips = ResolveProbeIps(domain, token, out dnsError);
                    if (dnsError != null) failure = dnsError;
                    else res = IpSniProbe.Run(domain, ips, token);
                }
                catch (Exception ex) { failure = ex.Message; }

                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _empProbing = false;
                        if (_empDomainTest != null) _empDomainTest.Enabled = true;
                        if (failure != null || res == null)
                        {
                            SetOwnDomainStatus("Проверка «" + domain + "» не выполнена: " + (failure ?? "нет результата"), Theme.Err);
                            return;
                        }
                        ReportOwnDomainProbe(domain, res, bypassActive);
                    });
                }
                catch (InvalidOperationException)
                {
                }
            });
        }

        private void ReportOwnDomainProbe(string domain, ProbeResult r, bool bypassActive)
        {
            bool bareParent;
            string covering;
            string source = FindDomainSource(domain, out bareParent, out covering);
            string excluded = FindExclusion(domain);
            bool blocked = r.Verdict.IndexOf("похоже на ограничение", StringComparison.Ordinal) >= 0;

            StringBuilder sb = new StringBuilder();
            sb.Append(domain).Append(" — ").Append(r.Verdict).Append('.');
            if (bypassActive)
                sb.Append(" Движок был включён: проверка показывает, проходит ли домен с ним.");
            sb.Append('\n').Append("Детали: ").Append(r.Detail).Append('.');
            if (excluded != null)
                sb.Append('\n').Append(DescribeExclusion(domain, excluded));
            else if (source != null)
            {
                sb.Append('\n').Append("Домен уже в ").Append(source).Append(" — движок его знает.");
                if (bareParent && covering != null)
                sb.Append(" Запись «").Append(covering).Append("» без «^»: движок покроет только сам домен. " +
                    "Для поддоменов нужна строка ^").Append(covering).Append('.');
            }
            sb.Append('\n').Append("Один замер — предположение, а не приговор; для устойчивой картины повтори.");

            if (blocked) SetOwnDomainStatus(sb.ToString(), Theme.Warn);
            else if (r.Verdict.IndexOf("ограничений не видно", StringComparison.Ordinal) >= 0)
                SetOwnDomainStatus(sb.ToString(), Theme.Ok);
            else SetOwnDomainStatus(sb.ToString(), Theme.Muted);
            Append("Проверка домена " + domain + ": " + r.Verdict, blocked ? Theme.Warn : Theme.Dim);

            if (blocked && (source == null || bareParent) && excluded == null)
            {
                DialogResult add = MessageBox.Show(this,
                    "Похоже на ограничение: " + r.Verdict + ".\n\nДобавить «" + domain + "» в свои домены, " +
                    "чтобы движок применял приёмы и к нему (вместе с поддоменами)?",
                    "Добавить домен", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (add == DialogResult.Yes)
                {
                    if (_empDomainBox != null) _empDomainBox.Value = domain;
                    AddOwnDomain();
                }
            }
        }
        // ----------------------------------------------------- движок «Трикстер»

        private string EngineTtlPath { get { return Path.Combine(_baseDir, "engine-ttl.txt"); } }

        private void LoadEngineTtl()
        {
            try
            {
                if (!File.Exists(EngineTtlPath)) return;
                foreach (string line in File.ReadAllLines(EngineTtlPath, Encoding.UTF8))
                {
                    string v = line.Trim();
                    if (v.Length == 0 || v.StartsWith("#")) continue;
                    int eq = v.IndexOf('=');
                    if (eq <= 0) continue;
                    int ttl;
                    if (!int.TryParse(v.Substring(eq + 1).Trim(), out ttl)) continue;
                    string key = v.Substring(0, eq).Trim();
                    if (string.Equals(key, "default", StringComparison.OrdinalIgnoreCase)) continue;
                    if (ttl < 0 || ttl > 32) continue;
                    TricksterEngine.SetSubnetTtl(key, ttl);
                }
            }
            catch { }
        }

        private void SaveEngineTtl()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# подсеть=TTL  (калибровка своего движка)");
                sb.AppendLine("default=" + _engineTtl);
                foreach (string s in TricksterEngine.SubnetSnapshot()) sb.AppendLine(s);
                AtomicWrite(EngineTtlPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private string EnginePatternPath()
        {
            string direct = Path.Combine(BinDir, "tls_clienthello_www_google_com.bin");
            if (File.Exists(direct)) return direct;
            try
            {
                string[] found = Directory.GetFiles(BinDir, "tls_clienthello_*.bin");
                if (found.Length > 0) return found[0];
            }
            catch { }
            return null;
        }

        private static bool IsExcludedTarget(HashSet<string> exclude, string host)
        {
            if (exclude == null) return false;
            foreach (string e in exclude) if (DomainList.HostMatches(host, e)) return true;
            return false;
        }

        private string[] EngineTargets()
        {
            List<string> list = new List<string>();
            HashSet<string> exclude = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string ef in new string[] { "list-exclude.txt", "list-exclude-user.txt" })
                {
                    string ep = Path.Combine(ListsDir, ef);
                    if (!File.Exists(ep)) continue;
                    foreach (string line in File.ReadAllLines(ep, Encoding.UTF8))
                    {
                        string v = DomainList.EntryHost(line);
                        if (v != null && v.Length > 2) exclude.Add(v);
                    }
                }
            }
            catch { }

            // базовый набор: эти хосты режутся чаще всего (общий с блоком «Свои домены»)
            foreach (string core in EngineBaseHosts)
            {
                if (!IsExcludedTarget(exclude, core) && !list.Contains(core)) list.Add(core);
            }

            foreach (string f in new string[] { "list-general.txt", "list-general-user.txt", "list-google.txt" })
            {
                string path = Path.Combine(ListsDir, f);
                if (!File.Exists(path)) continue;
                try
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string v = DomainList.EntryHost(line);
                        if (v == null || v.Length <= 2) continue;
                        if (!IsExcludedTarget(exclude, v) && !list.Contains(v)) list.Add(v);
                    }
                }
                catch { }
            }
            return list.ToArray();
        }

        private void StartTricksterEngine()
        {
            string pattern = EnginePatternPath();
            if (pattern == null) { Append("Трикстер: в пакете нет tls_clienthello_*.bin", Theme.Err); UpdateEngineUi(); return; }

            byte[] pat = null;
            try { pat = File.ReadAllBytes(pattern); } catch { }
            if (TricksterEngine.Running) { UpdateEngineUi(); return; }
            TricksterEngine.Log = delegate(string s) { Append(s, Theme.Dim); };
            _restarting = false;                  // и никаких отложенных перезапусков winws
            _restartAttempts = 0;
            Thread.Sleep(250);
            if (EngineTargets().Length == 0)
                Append("Трикстер: списки целей пусты или не прочитались — движку не с чем работать. Проверь папку core\\lists.", Theme.Warn);
            string error;
            if (!TricksterEngine.Start(EngineTargets(), pat, _engineTtl, BinDir, Path.Combine(ListsDir, "ipset-all.txt"), out error))
            {
                Append("Трикстер не запустился: " + error, Theme.Err);
                _engineHardError = true;
                _engineHardText = "не запустился: " + error;
                EngineFallback.Note("движок не запустился: " + error);
            }
            else
            {
                _wantRunning = true;
                _engineFailSeen = 0;
                _engineHardError = false;
                _engineHardText = null;
                if (_lblStatus != null)
                {
                    _lblStatus.Text = "Трикстер · " + (_engineTtl == 0 ? "fooling=ts" : "TTL " + _engineTtl) + " · хостов " + TricksterEngine.TargetCount;
                    _lblStatus.ForeColor = Theme.Ok;
                }
                Append("Трикстер запущен: хостов " + TricksterEngine.TargetCount + ", TTL " + _engineTtl, Theme.Ok);
                AutoTuneTricks();             // проверяем приём на ключевых хостах (Discord: hfs → ALT6 → ALT12 → fake)
            }
            UpdateEngineUi();
        }

        private void SetEngineMode(bool own)
        {
            if (!own)
            {
                // 2.29: zapret в поставке нет — режим движка единственный и не выключается
                Append("Движок «Трикстер» работает.", Theme.Dim);
                UpdateEngineUi();
                return;
            }
            if (_engineOwn && TricksterEngine.Running) { UpdateEngineUi(); return; }
            _engineHardError = false;             // смена режима снимает «жёсткую» ошибку прошлого запуска
            _engineHardText = null;
            _engineDeadTicks = 0;                 // смена режима — новый отсчёт самовосстановления
            _engineRestartFails = 0;
            if (own)
            {
                // два перехватчика одновременно ломают друг друга — сначала гасим zapret
                _wantRunning = false;
                _engineOwn = true;
                Thread.Sleep(300);
                SaveSettings();
                StartTricksterEngine();
                if (TricksterEngine.Running)
                {
                    Append("Трикстер: работает.", Theme.Ok);
                    // автокалибровка не нужна: работает fooling=ts; при желании — кнопка «Подстройка TTL»
                }
            }
            else
            {
                _engineOwn = false;
                TricksterEngine.Stop();
                SaveSettings();
                Append("Трикстер остановлен.", Theme.Dim);
            }
            UpdateEngineUi();
        }

        /// <summary>Единая строка состояния движка для «Трикстера» и монитора (MainForm.Health.cs).
        /// rstMode: 0 — RST наблюдаются, любое другое значение — RST подавляются.</summary>
        internal static string FormatEngineState(DateTime start, long fakes, long quic, long voice, int rstMode, int ttl, int hosts)
        {
            return "активен с " + start.ToString("HH:mm") +
                   " · имитаций " + fakes + " (QUIC " + quic + ", голос " + voice + ") · RST " + (rstMode != 0 ? "подавляю" : "наблюдаю") +
                   " · " + (ttl > 0 ? "TTL " + ttl : "TTL не изменяется") + " · хостов " + hosts;
        }

        private void UpdateEngineUi()
        {
            if (_segZapret != null) { _segZapret.Selected = !_engineOwn; _segZapret.Accent = !_engineOwn; _segZapret.Invalidate(); }
            if (_segEngine != null) { _segEngine.Selected = _engineOwn; _segEngine.Accent = _engineOwn; _segEngine.Invalidate(); }
            if (_lblStatus != null) _lblStatus.Invalidate();

            if (_btnEngineToggle != null)
            {
                string toggleText = TricksterEngine.Running ? "Остановить" : "Запустить";
                if (_btnEngineToggle.Text != toggleText) { _btnEngineToggle.Text = toggleText; _btnEngineToggle.Invalidate(); }
            }


            if (_lblEngineState != null)
            {
                if (!_engineOwn) { _lblEngineState.Text = "движок остановлен"; _lblEngineState.ForeColor = Theme.Muted; }
                else if (TricksterEngine.Running)
                {
                    _engineHardError = false;
                    _engineHardText = null;
                    if (_tgBypass != null && !_tgBypass.On) { _suppress = true; _tgBypass.On = true; _suppress = false; }
                    _lblEngineState.Text = FormatEngineState(TricksterEngine.StartedAt, TricksterEngine.FakeCount, TricksterEngine.QuicFakeCount,
                        TricksterEngine.VoiceFakeCount, TricksterEngine.RstActive ? 1 : 0, _engineTtl, TricksterEngine.TargetCount);
                    _lblEngineState.ForeColor = Theme.Ok;
                }
                else if (_engineHardError)
                {
                    _lblEngineState.Text = _engineHardText != null ? _engineHardText : "движок не запустился";
                    _lblEngineState.ForeColor = Theme.Err;
                }
                else { _lblEngineState.Text = "включён, но не запущен"; _lblEngineState.ForeColor = Theme.Warn; }
            }

            UpdateEngineFeatureUi();

            foreach (StrategyChip c in _chips) if (c != null) c.Enabled = !_engineOwn;

        }

        /// <summary>Перебор TTL по ядру хостов: ищем окно, где подделка доходит до DPI.</summary>
        /// <summary>Быстрая проверка хоста: TLS + чтение тела. false — залипло/не открылось.</summary>
        private bool ProbeTrick(string host, int trick, int minBytes, int timeoutMs)
        {
            return ProbeTrick(host, trick, minBytes, timeoutMs, DateTime.MaxValue);
        }

        /// <summary>
        /// Проба с общим дедлайном: каждая блокирующая операция получает остаток времени,
        /// а цикл чтения проверяет дедлайн сам (ревью 3 Medium 2: двух минут хватало не всегда).
        /// </summary>
        private bool ProbeTrick(string host, int trick, int minBytes, int timeoutMs, DateTime hardDeadline)
        {
            string req = "GET / HTTP/1.1\r\nHost: " + host +
                         "\r\nUser-Agent: Trickster-probe\r\nAccept: */*\r\nConnection: close\r\n\r\n";
            string resp = ProbeExchange(host, trick, timeoutMs, hardDeadline, req, minBytes, minBytes + 16384, null);
            // порог считаем по телу после заголовков: иначе он проходил на одних заголовках,
            // когда TSPU уже душит поток (ревью Kimi 20.12.2026, MINOR)
            return ProbeTrickOk(resp, minBytes);
        }

        /// <summary>
        /// Годится ли ответ обычной пробы: код есть, и либо тело не меньше порога, либо это 3xx-редирект
        /// с Location. У youtube.com (и других редиректоров) тело ответа пустое (301 + Location), поэтому
        /// порог по телу не подтверждал НИ ОДИН приём в фоновом обучении — «ни готовый приём, ни своя
        /// стратегия не подошли». TLS-рукопожатие с проверкой сертификата уже доказывает, что поток жив.
        /// </summary>
        internal static bool ProbeTrickOk(string resp, int minBytes)
        {
            int code = HttpStatus(resp);
            if (code <= 0) return false;
            if (IsRedirectStatus(code) && HasLocationHeader(resp)) return true;
            return HttpBody(resp).Length >= minBytes;
        }

        /// <summary>Настоящий редирект (304 — не редирект и Location не несёт).</summary>
        private static bool IsRedirectStatus(int code)
        {
            return code == 301 || code == 302 || code == 303 || code == 307 || code == 308;
        }

        private static bool HasLocationHeader(string resp)
        {
            if (resp == null) return false;
            int end = resp.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end <= 0) return false;
            string head = resp.Substring(0, end);
            int at = head.IndexOf("\r\nLocation:", StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            string value = head.Substring(at + 11);
            int nl = value.IndexOf("\r\n", StringComparison.Ordinal);
            if (nl >= 0) value = value.Substring(0, nl);
            return value.Trim().Length > 0;
        }

        /// <summary>Шлюз Discord: WebSocket-рукопожатие (101) и первый кадр Hello — по нему видно, что поток живёт.</summary>
        private bool ProbeGatewayWs(string host, int trick, int timeoutMs, DateTime hardDeadline)
        {
            string req = "GET /?v=9&encoding=json HTTP/1.1\r\nHost: " + host +
                         "\r\nUser-Agent: Trickster-probe\r\nConnection: Upgrade\r\nUpgrade: websocket\r\n" +
                         "Sec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n";
            string resp = ProbeExchange(host, trick, timeoutMs, hardDeadline, req, 8, 8192, "heartbeat_interval");
            return HttpStatus(resp) == 101 && HttpBody(resp).IndexOf("heartbeat_interval", StringComparison.Ordinal) >= 0;
        }


        /// <summary>Апдейтер Discord: настоящий манифест (тот же путь, что у клиента) — тело должно дойти целиком.</summary>
        private bool ProbeUpdatesManifest(string host, int trick, int timeoutMs, DateTime hardDeadline)
        {
            string req = "GET /distributions/app/manifests/latest?channel=stable&platform=win&arch=x64 HTTP/1.1\r\nHost: " + host +
                         "\r\nUser-Agent: Trickster-probe\r\nAccept: application/json\r\nConnection: close\r\n\r\n";
            string resp = ProbeExchange(host, trick, timeoutMs, hardDeadline, req, 1024, 65536, "package_sha256");
            return HttpStatus(resp) == 200 && HttpBody(resp).IndexOf("package_sha256", StringComparison.Ordinal) >= 0;
        }

        /// <summary>Проба хоста с учётом его роли: шлюз — WebSocket (101 + Hello), апдейтер — манифест, прочие — GET / и тело.</summary>
        private bool ProbeHost(string host, int trick, int minBytes, int timeoutMs, DateTime hardDeadline)
        {
            if (host == "gateway.discord.gg") return ProbeGatewayWs(host, trick, timeoutMs, hardDeadline);
            if (host == "updates.discord.com") return ProbeUpdatesManifest(host, trick, timeoutMs, hardDeadline);
            return ProbeTrick(host, trick, minBytes, timeoutMs, hardDeadline);
        }

        /// <summary>Код ответа HTTP из первой строки (0 — ответ не HTTP).</summary>
        private static int HttpStatus(string resp)
        {
            if (resp == null || !resp.StartsWith("HTTP/", StringComparison.Ordinal)) return 0;
            int sp = resp.IndexOf(' ');
            int code = 0;
            if (sp > 0 && resp.Length >= sp + 4) int.TryParse(resp.Substring(sp + 1, 3), out code);
            return code;
        }

        /// <summary>Тело HTTP-ответа после заголовков (пустая строка — заголовки не получены).</summary>
        private static string HttpBody(string resp)
        {
            if (resp == null) return "";
            int i = resp.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            return i < 0 ? "" : resp.Substring(i + 4);
        }

        /// <summary>
        /// Обмен через движок: TLS-соединение с атрибуцией пробы (свой локальный порт), запрос request,
        /// чтение ответа до minBody байт тела после заголовков (и до bodyMarker, если задан).
        /// Возвращает ответ (ASCII) или null. Приём применён не этой пробой — тоже null.
        /// </summary>
        private string ProbeExchange(string host, int trick, int timeoutMs, DateTime hardDeadline, string request, int minBody, int maxTotal, string bodyMarker)
        {
            DpiDiag.Last = DpiDiag.Outcome.None;
            // budgetOut — пробу прервал общий дедлайн прохода, а не таймаут самой пробы: это не признак DPI
            // (MINOR DeepSeek 29.12.2026)
            bool helloDone = false, gotAny = false, reset = false, timedOut = false, budgetOut = false;
            try
            {
                int left = RemainingMs(hardDeadline, timeoutMs);
                if (left <= 1) { DpiDiag.Last = DpiDiag.Outcome.NoAnswer; return null; }
                using (System.Net.Sockets.TcpClient tcp = new System.Net.Sockets.TcpClient())
                {
                    // только IPv4: движок работает по IPv4-фильтру, IPv6-поток он не увидит
                    // и атрибуция пробы не сработает
                    System.Net.IPAddress addr = null;
                    try
                    {
                        System.Net.IPAddress[] resolved = TricksterEngine.ResolveHostDirect(host, 1500);
                        if (resolved != null)
                            foreach (System.Net.IPAddress a in resolved)
                                if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) { addr = a; break; }
                    }
                    catch { }
                    if (addr == null) { DpiDiag.Last = DpiDiag.Outcome.ConnectFailed; return null; }
                    left = RemainingMs(hardDeadline, timeoutMs);            // DNS мог съесть часть дедлайна
                    if (left <= 1) { DpiDiag.Last = DpiDiag.Outcome.NoAnswer; return null; }
                    IAsyncResult ar = tcp.BeginConnect(addr, 443, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(left)) { DpiDiag.Last = DpiDiag.Outcome.NoAnswer; return null; }
                    try { tcp.EndConnect(ar); }
                    catch { DpiDiag.Last = DpiDiag.Outcome.ConnectFailed; return null; }
                    tcp.ReceiveTimeout = left;
                    tcp.SendTimeout = left;

                    // Атрибуция: подтверждение приёма засчитывается только из потока этой пробы
                    // (свой локальный порт) — иначе фоновое соединение к тому же хосту могло
                    // «подтвердить» кандидата, которого проба не касалась (ревью R4, High)
                    int localPort = 0;
                    try { localPort = ((System.Net.IPEndPoint)tcp.Client.LocalEndPoint).Port; } catch { }
                    TricksterEngine.BeginProbe(host, trick, localPort);
                    string resp = null;
                    try
                    {
                        using (System.Net.Security.SslStream ssl = new System.Net.Security.SslStream(tcp.GetStream()))
                        {
                            // явно TLS 1.2 (1.1 оставлен для старых серверов): иначе .NET может уйти в TLS 1.0
                            // и Cloudflare рвёт рукопожатие — автоподбор «не видит» рабочий приём
                            left = RemainingMs(hardDeadline, timeoutMs);       // TLS/запись/чтение — по остатку
                            if (left <= 1) { if (ProbeBudgetOut(hardDeadline, timeoutMs, left)) budgetOut = true; else timedOut = true; return null; }
                            tcp.ReceiveTimeout = left;
                            tcp.SendTimeout = left;
                            try
                            {
                                ssl.AuthenticateAsClient(host, null,
                                    System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls11,
                                    false);
                                helloDone = true;
                            }
                            catch (Exception ex)
                            {
                                int fk = ProbeFailureKind(ex);
                                if (fk == 1) { if (ProbeBudgetOut(hardDeadline, timeoutMs, left)) budgetOut = true; else timedOut = true; }
                                else if (fk == 2) reset = true;
                                return null;
                            }
                            left = RemainingMs(hardDeadline, timeoutMs);       // TLS мог съесть почти весь дедлайн (ревью 5 Medium)
                            if (left <= 1) { if (ProbeBudgetOut(hardDeadline, timeoutMs, left)) budgetOut = true; else timedOut = true; return null; }
                            tcp.SendTimeout = left;
                            byte[] buf = Encoding.ASCII.GetBytes(request);
                            try
                            {
                                ssl.Write(buf, 0, buf.Length);
                                ssl.Flush();
                            }
                            catch (Exception ex)
                            {
                                int fk = ProbeFailureKind(ex);
                                if (fk == 1) { if (ProbeBudgetOut(hardDeadline, timeoutMs, left)) budgetOut = true; else timedOut = true; }
                                else if (fk == 2) reset = true;
                                return null;
                            }

                            byte[] got = new byte[4096];
                            System.IO.MemoryStream ms = new System.IO.MemoryStream();
                            int headerEnd = -1;
                            while (ms.Length < maxTotal)
                            {
                                left = RemainingMs(hardDeadline, timeoutMs);                                       // каждое чтение — по остатку
                                if (left <= 1) { if (ProbeBudgetOut(hardDeadline, timeoutMs, left)) budgetOut = true; else timedOut = true; break; }
                                tcp.ReceiveTimeout = left;
                                int n;
                                try { n = ssl.Read(got, 0, got.Length); }
                                catch (Exception ex)
                                {
                                    int fk = ProbeFailureKind(ex);
                                    if (fk == 1) { if (ProbeBudgetOut(hardDeadline, timeoutMs, left)) budgetOut = true; else timedOut = true; }
                                    else if (fk == 2) reset = true;
                                    break;
                                }
                                if (n <= 0)
                                {
                                    // чистый FIN — не RST и не признак DPI (MINOR DeepSeek 29.12.2026)
                                    break;
                                }
                                gotAny = true;
                                ms.Write(got, 0, n);
                                if (headerEnd < 0) headerEnd = HeaderEndIndex(ms.GetBuffer(), (int)ms.Length);
                                if (headerEnd >= 0)
                                {
                                    int bodyLen = (int)ms.Length - (headerEnd + 4);
                                    if (bodyLen >= minBody && (bodyMarker == null ||
                                        Encoding.ASCII.GetString(ms.GetBuffer(), headerEnd + 4, bodyLen).IndexOf(bodyMarker, StringComparison.Ordinal) >= 0))
                                        break;
                                    // редирект с Location: тело пустое, и сервер может не закрыть соединение — шапки уже достаточно
                                    string head = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEnd + 4);
                                    if (IsRedirectStatus(HttpStatus(head)) && HasLocationHeader(head)) break;
                                }
                            }
                            if (headerEnd >= 0)
                            {
                                byte[] all = ms.ToArray();
                                resp = Encoding.ASCII.GetString(all, 0, all.Length);
                            }
                        }
                    }
                    finally
                    {
                        bool seen = TricksterEngine.EndProbe();
                        if (!seen) resp = null;      // приём применён не этой пробой — результат не засчитываем
                        DpiDiag.Last = (seen && !budgetOut) ? DpiDiag.Classify(true, helloDone, resp != null, gotAny, reset, timedOut) : DpiDiag.Outcome.None;
                    }
                    return resp;
                }
            }
            catch { return null; }
        }

        /// <summary>Позиция разделителя заголовков в буфере (-1 — ещё не пришёл).</summary>
        private static int HeaderEndIndex(byte[] buf, int len)
        {
            for (int i = 0; i + 3 < len; i++)
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) return i;
            return -1;
        }
        /// <summary>
        /// Проба объёма: после успешного рукопожатия отправляем 20 КБ и ждём хоть какой-то ответ.
        /// Приём, который держит рукопожатие, но душит отгрузку, для демонстрации экрана бесполезен —
        /// ловится только объёмом (приём из Flowseal: POST с --range 16–20 КБ).
        /// </summary>
        /// <summary>
        /// Проба объёма: после рукопожатия отправляем 20 КБ и смотрим, что с ними стало.
        /// Возврат: 1 — сервер ответил (объём проходит), -1 — соединение оборвалось посреди отгрузки
        /// (подпись DPI, режущего объём), 0 — неясно (EOF, таймаут, чужой статус) — кандидата не трогаем.
        /// </summary>
        private int ProbeUpload(string host, int trick, int timeoutMs, DateTime hardDeadline)
        {
            try
            {
                System.Net.IPAddress addr = null;
                try
                {
                    System.Net.IPAddress[] resolved = TricksterEngine.ResolveHostDirect(host, 1500);
                    if (resolved != null)
                        foreach (System.Net.IPAddress a in resolved)
                            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) { addr = a; break; }
                }
                catch { }
                if (addr == null) return 0;
                int left = RemainingMs(hardDeadline, timeoutMs);
                if (left <= 1) return 0;
                using (System.Net.Sockets.TcpClient tcp = new System.Net.Sockets.TcpClient())
                {
                    IAsyncResult ar = tcp.BeginConnect(addr, 443, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(left)) return 0;
                    tcp.EndConnect(ar);
                    left = RemainingMs(hardDeadline, timeoutMs);
                    if (left <= 1) return 0;
                    tcp.ReceiveTimeout = left;
                    tcp.SendTimeout = left;
                    int localPort = 0;
                    try { localPort = ((System.Net.IPEndPoint)tcp.Client.LocalEndPoint).Port; } catch { }
                    TricksterEngine.BeginProbe(host, trick, localPort);
                    int verdict = 0;
                    try
                    {
                        using (System.Net.Security.SslStream ssl = new System.Net.Security.SslStream(tcp.GetStream()))
                        {
                            left = RemainingMs(hardDeadline, timeoutMs);
                            if (left <= 1) return 0;
                            tcp.ReceiveTimeout = left;
                            tcp.SendTimeout = left;
                            ssl.AuthenticateAsClient(host, null,
                                System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls11,
                                false);
                            int size = 20 * 1024;
                            byte[] body = new byte[size];
                            for (int i = 0; i < size; i++) body[i] = (byte)(i * 7 + 13);
                            string head = "POST / HTTP/1.1\r\nHost: " + host + "\r\nUser-Agent: Trickster-probe\r\n" +
                                          "Content-Type: application/octet-stream\r\nContent-Length: " + size +
                                          "\r\nConnection: close\r\n\r\n";
                            byte[] hb = Encoding.ASCII.GetBytes(head);
                            bool reset = false;
                            bool bodyStarted = false;
                            try
                            {
                                left = RemainingMs(hardDeadline, timeoutMs);
                                if (left <= 1) return 0;
                                tcp.SendTimeout = left;
                                ssl.Write(hb, 0, hb.Length);
                                int off = 0;
                                while (off < size)
                                {
                                    left = RemainingMs(hardDeadline, timeoutMs);
                                    if (left <= 1) return 0;
                                    tcp.SendTimeout = left;
                                    int chunk = Math.Min(4096, size - off);
                                    bodyStarted = true;   // выставляем до записи: обрыв на первом чанке — тоже резка
                                    ssl.Write(body, off, chunk);
                                    off += chunk;
                                }
                                ssl.Flush();
                            }
                            // наш собственный таймаут сокета (или исчерпанный общий дедлайн) — не признак резки объёма:
                            // одна временная просадка не должна навсегда исключать стратегию (ревью DeepSeek 28.12.2026)
                            catch (System.IO.IOException ex) { reset = bodyStarted && !IsTimeoutException(ex) && !TuneDeadlinePassed(hardDeadline); }
                            catch (System.Net.Sockets.SocketException ex) { reset = bodyStarted && ex.SocketErrorCode != System.Net.Sockets.SocketError.TimedOut && !TuneDeadlinePassed(hardDeadline); }
                            if (reset)
                            {
                                verdict = -1;      // обрыв после начала отгрузки тела — признак резки объёма
                            }
                            else
                            {
                                left = RemainingMs(hardDeadline, timeoutMs);
                                if (left > 1)
                                {
                                    tcp.ReceiveTimeout = left;
                                    byte[] got = new byte[512];
                                    int n = 0;
                                    try { n = ssl.Read(got, 0, got.Length); } catch { n = 0; }
                                    if (n > 8 && Encoding.ASCII.GetString(got, 0, 8).StartsWith("HTTP/", StringComparison.Ordinal))
                                    {
                                        string line = Encoding.ASCII.GetString(got, 0, Math.Min(n, 32));
                                        int code = 0;
                                        int sp = line.IndexOf(' ');
                                        if (sp > 0 && line.Length >= sp + 4) int.TryParse(line.Substring(sp + 1, 3), out code);
                                        // подтверждает объём только 2xx: 3xx/4xx/5xx сервер отдаёт по заголовкам, не читая тело
                                        verdict = (code >= 200 && code < 300) ? 1 : 0;
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        bool seen = TricksterEngine.EndProbe();
                        if (!seen && verdict == 1) verdict = 0;   // приём применён не этой пробой — результат не засчитываем
                    }
                    return verdict;
                }
            }
            catch { return 0; }
        }
        /// <summary>Сколько миллисекунд осталось до жёсткого дедлайна пробы (не больше штатного лимита).</summary>
        private static int RemainingMs(DateTime hardDeadline, int timeoutMs)
        {
            int ms = timeoutMs;
            if (hardDeadline != DateTime.MaxValue)
                ms = (int)Math.Max(0, Math.Min(timeoutMs, (hardDeadline - DateTime.UtcNow).TotalMilliseconds));
            return ms;
        }

        /// <summary>Есть ли у хоста IPv4-адрес: движок обрабатывает только IPv4-потоки.</summary>
        private static bool HasIpv4(string host)
        {
            try
            {
                System.Net.IPAddress[] resolved = TricksterEngine.ResolveHostDirect(host, 1500);
                if (resolved != null)
                    foreach (System.Net.IPAddress a in resolved)
                        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return true;
            }
            catch { }
            return false;
        }

        /// <summary>Кандидаты автоподбора: фиксированный порядок; перед «не трогать» (2) — подтверждённые свои стратегии.</summary>
        internal static int[] BuildAutoTuneCandidates(bool isDiscord, int[] own)
        {
            int[] order = isDiscord ? new int[] { 0, 4, 3, 1, 5, 6, 2 } : new int[] { 3, 0, 1, 4, 5, 6, 2 };
            List<int> candidates = new List<int>(order.Length + (own == null ? 0 : own.Length));
            for (int oi = 0; oi < order.Length; oi++)
            {
                if (order[oi] == 2 && own != null)
                {
                    for (int ci = 0; ci < own.Length; ci++) candidates.Add(own[ci]);
                }
                candidates.Add(order[oi]);
            }
            return candidates.ToArray();
        }

        /// <summary>Дедлайн истёк так же, как его видит ProbeExchange: с остатком меньше двух миллисекунд проба не состоится.</summary>
        private static bool TuneDeadlinePassed(DateTime tuneDeadline)
        {
            return RemainingMs(tuneDeadline, 2) <= 1;
        }

        /// <summary>Исключение — таймаут сокета (свой SendTimeout или дедлайн), а не обрыв соединения.</summary>
        private static bool IsTimeoutException(Exception ex)
        {
            for (int i = 0; ex != null && i < 8; i++, ex = ex.InnerException)
            {
                System.Net.Sockets.SocketException se = ex as System.Net.Sockets.SocketException;
                if (se != null && se.SocketErrorCode == System.Net.Sockets.SocketError.TimedOut) return true;
            }
            return false;
        }

        /// <summary>Исход исключения пробы: 0 — не признак DPI (TLS-ошибка и пр.), 1 — таймаут, 2 — обрыв
        /// (RST/abort или IOException). AuthenticationException без обрыва сокета — ошибка TLS, а не DPI
        /// (MINOR DeepSeek 29.12.2026).</summary>
        internal static int ProbeFailureKind(Exception ex)
        {
            if (IsTimeoutException(ex)) return 1;
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                System.Net.Sockets.SocketException se = e as System.Net.Sockets.SocketException;
                if (se != null && (se.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionReset || se.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionAborted)) return 2;
            }
            if (ex is System.Security.Authentication.AuthenticationException) return 0;
            if (ex is System.IO.IOException) return 2;
            return 0;
        }

        /// <summary>Таймаут пробы вызван исчерпанием общего дедлайна прохода (остаток меньше штатного лимита
        /// пробы или дедлайн уже прошёл) — такой исход не признак DPI (MINOR DeepSeek 29.12.2026).</summary>
        private static bool ProbeBudgetOut(DateTime hardDeadline, int timeoutMs, int left)
        {
            if (hardDeadline == DateTime.MaxValue) return false;
            return left < timeoutMs || TuneDeadlinePassed(hardDeadline);
        }

        /// <summary>Своя стратегия не подошла на хосте. В tried (отказы сети) пишем, только если она
        /// подтверждена именно на этом хосте: провал на чужом хосте (стратегия discord.com на
        /// www.youtube.com) ничего не говорит о её пригодности для своего хоста и не должен
        /// вычёркивать её из кандидатов всей сети (живой лог 28.12.2026, 13:20–13:22: пять
        /// подтверждённых своих, провалившихся на www.youtube.com, выпали из пула всех хостов).
        /// Остановка движка, таймаут дедлайна и смена сети отказом не считаются (ревью DeepSeek 28.12.2026).
        /// Возвращает true, если отказ состоялся (движок работал, дедлайн и сеть те же): вызывающий
        /// помечает этим отказавший текущий приём хоста, чтобы не восстановить его в конце прохода.</summary>
        private bool RememberOwnFail(string host, int trick, string netAtStart, DateTime tuneDeadline)
        {
            if (trick < 100 || !TricksterEngine.Running || TuneDeadlinePassed(tuneDeadline) || TricksterEngine.LocalNet != netAtStart) return false;
            CustomStrategy failedOwn = CustomStrategies.Get(trick);
            if (failedOwn == null) return false;
            if (!CustomStrategies.ShouldRememberFail(failedOwn, host))
            {
                // проверенная на других хостах семьи: в сетевой tried не пишем (у своих хостов
                // стратегия остаётся), но на этом хосте в этой сети больше не пробуем — иначе
                // каждый проход автоподбора заново тратит на неё две пробы (NIT DeepSeek 28.12.2026)
                if (CustomStrategies.NoteHostFailed(failedOwn.Signature, host, netAtStart))
                {
                    try { BeginInvoke((MethodInvoker)delegate { Append("Приём: " + host + " — " + TricksterEngine.TrickName(trick) + " не подошла на этом хосте (у своих хостов остаётся)", Theme.Dim); }); } catch { }
                }
                return true;
            }
            if (CustomStrategies.NoteFailed(failedOwn.Signature, netAtStart))
            {
                try { BeginInvoke((MethodInvoker)delegate { Append("Приём: " + host + " — " + TricksterEngine.TrickName(trick) + " не подошла, в этой сети больше не пробую", Theme.Dim); }); } catch { }
            }
            return true;
        }

        /// <summary>Автоподбор приёма для ключевых хостов (Discord: hfs → ALT6 → ALT12 → fake; прочие: ALT12 → hfs → fake), берём первый рабочий.</summary>
        private void AutoTuneTricks()
        {
            // повторный вход запрещён: проход по шести хостам с пробами занимает до нескольких
            // минут, а тик в EngineWatchTick приходит каждые 4 секунды
            if (System.Threading.Interlocked.Exchange(ref _autoTuneRunning, 1) == 1) return;
            if (TricksterEngine.Calibrating)             // идёт ручная «Подстройка TTL» — тот же флаг
            {
                System.Threading.Interlocked.Exchange(ref _autoTuneRunning, 0);
                return;
            }
            if (_shadowRunning != 0)                     // фоновое обучение уже занимает слот пробы
            {
                System.Threading.Interlocked.Exchange(ref _autoTuneRunning, 0);
                return;
            }
            _lastAutoTune = DateTime.Now;
            // верхняя граница прохода: 6 хостов × 7 кандидатов × 2 пробы по 7 с — это почти 10 минут
            // без границы (ревью N4). По исчерпании продолжаем со следующего тика.
            DateTime tuneDeadline = DateTime.UtcNow.AddMinutes(5);
            // флаг «идёт калибровка» ставим до запуска задачи: иначе четыре секунды сна — окно,
            // в которое ручная «Подстройка TTL» пройдёт проверку и обе пойдут одновременно (ревью R2-M4)
            TricksterEngine.Calibrating = true;
            try
            {
            Task.Factory.StartNew(delegate
            {
                // gateway.discord.gg: IsTarget=false, но IsTcpTarget пускает его по ipset (162.159.128.0/19),
                // поэтому движок его обрабатывает и автоподбор для него нужен (ревью 20.12.2026)
                string[] hosts = new string[] { "www.youtube.com", "discord.com", "cdn.discordapp.com",
                                                "media.discordapp.net", "gateway.discord.gg", "updates.discord.com" };
                try
                {
                string netAtStart = TricksterEngine.LocalNet;    // сеть фиксируем: иначе приём сети A запишется в B (ревью High 2)
                if (netAtStart.Length == 0) return;                     // сеть неизвестна — не учим
                System.Threading.Thread.Sleep(4000);          // даём движку подняться
                int hostCount = hosts.Length;
                int startIdx = ((_autoTuneNextHost % hostCount) + hostCount) % hostCount;   // следующий проход начинаем с места остановки (ревью 20.12.2026)
                for (int hi = 0; hi < hostCount; hi++)
                {
                    string host = hosts[(startIdx + hi) % hostCount];
                    if (!TricksterEngine.Running) return;
                    if (DateTime.UtcNow > tuneDeadline)     // проход длиннее пяти минут — остальное со следующего тика (ревью N4)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { Append("Подбор приёмов: пауза по времени, остальные хосты — следующим проходом", Theme.Dim); }); } catch { }
                        _autoTuneNextHost = (startIdx + hi) % hostCount;   // продолжим с этого хоста
                        return;
                    }
                    // порог «ответ идёт» — больше заголовков: у discord.com заголовков 8,3 КБ, и проба 1024
                    // проходит даже когда тело уже встало (TSPU душит поток после заголовков, 20.12.2026).
                    // у шлюза и апдейтера ответы не HTTP-GET (101/JSON), их проверяет ProbeHost своей пробой
                    int min = 1024;
                    if (host == "www.youtube.com" || host == "discord.com") min = 16384;
                    else if (host == "cdn.discordapp.com" || host == "media.discordapp.net") min = 4096;
                    // шлюз (WebSocket 101 + Hello) и апдейтер (манифест с package_sha256) — функциональные
                    // пробы: «ответ идёт» у них уже значит, что поток живой, и ProbeUpload им не нужен
                    // (ревью Kimi 20.12.2026, MAJOR 2)
                    bool functional = host == "gateway.discord.gg" || host == "updates.discord.com";
                    // без A-записи движок этот хост не увидит: это ограничение, а не отказ приёма
                    // (ревью R5) — не перебираем кандидатов и не пишем «ни один не подошёл»
                    if (!HasIpv4(host))
                    {
                        try { BeginInvoke((MethodInvoker)delegate { Append("Приём: " + host + " — нет IPv4-адреса, движок хост не обрабатывает", Theme.Dim); }); } catch { }
                        continue;
                    }
                    if (TricksterEngine.LocalNet != netAtStart)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { Append("Подбор приёмов: сеть сменилась — прерываю, чтобы не перенести приёмы", Theme.Warn); }); } catch { }
                        return;
                    }
                    int current = TricksterEngine.GetHostTrick(host);
                    // действующее «не трогать» не перебираем: оно временное и истекает само,
                    // а перебор заменил бы его последним кандидатом (ревью R2-M3). GetHostTrick уже
                    // возвращает приём по умолчанию для истёкшего Off, поэтому проверять срок вторым
                    // вызовом не нужно — между вызовами он мог истечь, и тогда остался бы последний
                    // неудачный кандидат (ревью R3-M1)
                    if (current == 2) continue;
                    // своя стратегия, уже помеченная как неподходящая в этой сети, не должна восстанавливаться
                    // после неудачного перебора (ревью Kimi 28.12.2026)
                    CustomStrategy currentOwn = current >= 100 ? CustomStrategies.Get(current) : null;
                    // отказавшую в этой сети ИЛИ на этом хосте (семейная, NoteHostFailed) свою не
                    // восстанавливаем в конце прохода и не проверяем «на доверии» (ревью DeepSeek 28.12.2026)
                    bool currentFailed = !CustomStrategies.CurrentUsable(currentOwn, host);
                    // Discord-семейству не доверяем действующему приёму, кроме hostfakesplit (0): ALT6/ALT12
                    // (4/3) проходят рукопожатие, но TSPU душит поток после заголовков — на discord.com
                    // это ловит порог 16384, а на gateway/updates/cdn ответ не 2xx и ProbeUpload отвечает 0
                    // («неясно»), поэтому старый приём 4/3 остался бы навсегда. С 0 — доверяем как обычно.
                    bool isDiscord = host.IndexOf("discord", StringComparison.OrdinalIgnoreCase) >= 0;
                    // хост доказал достижимость в этом проходе (прошёл рукопожатие действующий «на доверии» или
                    // любой кандидат): только тогда отказ своей стратегии значим. Иначе хост может быть просто
                    // недоступен (gateway/updates/cdn Discord), и подтверждённые стратегии списывались бы зазря
                    // (ревью DeepSeek 28.12.2026, MINOR 1)
                    bool anyHandshake = false;
                    List<int> deferredOwnFail = new List<int>();
                    // держим приём только по двум успехам подряд — как и при смене:
                    // одиночная удачная проба закрепляла мёртвый приём до следующего цикла.
                    // Успех включает атрибуцию: проба передаёт движку свой локальный порт,
                    // и засчитывается только событие этого потока (ревью R4, High)
                    if (!currentFailed && (!isDiscord || current == 0) &&
                        ProbeHost(host, current, min, 6000, tuneDeadline) && ProbeHost(host, current, min, 6000, tuneDeadline))
                    {
                        anyHandshake = true;
                        // приём держит рукопожатие; объём проверяем отдельно — приём, который душит
                        // отгрузку, не годится для демонстрации экрана (ошибка 2007 у Discord).
                        // У шлюза и апдейтера объём не проверить (ответ не 2xx) — там уже сама
                        // функциональная проба подтверждает, что поток живой
                        int vol = functional ? 1 : ProbeUpload(host, current, 8000, tuneDeadline);
                        if (vol == 1)
                        {
                            Append("Приём: " + host + " — работает (" + TricksterEngine.TrickName(current) + ")", Theme.Dim);
                            continue;
                        }
                        if (vol == 0) continue;   // объём не подтверждён (у шлюза и апдейтера ответ не 2xx) — приём оставляем молча
                        Append("Приём: " + host + " — " + TricksterEngine.TrickName(current) + " режет объём, ищу замену", Theme.Warn);
                    }
                    int winner = -1;
                    int fallbackWinner = -1;       // рукопожатие держит, объём не подтверждён
                    // для Discord-семейства первым идёт hostfakesplit (0) — он один держит поток на всех
                    // Discord-хостах (ALT6/ALT12 проходят рукопожатие, но душат объём), затем ALT6 (multisplit 681),
                    // fake+multisplit (ALT12), fake, fake+multidisorder, fake+fakedsplit; последним — «не трогать»:
                    // возможно, домен вообще не заблокирован, и наши вставки только мешают ему открыться.
                    // Прямого подтверждения (TLS без обхода проходит) у этого кандидата нет — его выбирают
                    // только две пробы подряд. Для прочих хостов: ALT12 → hostfakesplit → fake → ALT6 → ...
                    // Свои кандидаты — подтверждённые на этом хосте, затем семейные (тот же базовый домен,
                    // ещё не подтверждённые здесь); отказ такой стратегии на чужом хосте запоминается
                    // на хосте (NoteHostFailed), а в tried сети не пишется — её пул у своих хостов цел.
                    int[] candidates = BuildAutoTuneCandidates(isDiscord, TricksterEngine.AutoTuneCustomIds(host));
                    // активная своя стратегия может быть ещё не подтверждённой (например, выбрана вручную):
                    // включаем её в общий цикл, чтобы отказ тоже запомнился; уже отказавшую не добавляем
                    // (ревью DeepSeek 28.12.2026)
                    if (currentOwn != null && CustomStrategies.CurrentUsable(currentOwn, host)
                        && System.Array.IndexOf(candidates, current) < 0)
                    {
                        List<int> withCurrent = new List<int>(candidates);
                        withCurrent.Insert(withCurrent.Count - 1, current);   // перед «не трогать» (2)
                        candidates = withCurrent.ToArray();
                    }
                    foreach (int trick in candidates)
                    {
                        // у Discord действующий приём 4/3 «на доверии» не проверялся — его тоже перебираем.
                        // Свою стратегию в общем цикле не пропускаем: если проверка «на доверии» её не подтвердила,
                        // она получает те же две пробы и отказ в этой сети (ревью Kimi 28.12.2026)
                        if (trick == current && current < 100 && (!isDiscord || current == 0)) continue;
                        if (TuneDeadlinePassed(tuneDeadline)) break;
                        if (TricksterEngine.LocalNet != netAtStart) return;
                        if (!TricksterEngine.SetHostTrick(host, trick, netAtStart)) return;   // сеть сменилась — пробу не записываем
                        System.Threading.Thread.Sleep(350);
                        // два успеха подряд: один удачный замер бывает случайным; каждая проба
                        // подтверждает, что движок применил приём именно в её потоке
                        bool hs1 = ProbeHost(host, trick, min, 7000, tuneDeadline);
                        if (TuneDeadlinePassed(tuneDeadline) || TricksterEngine.LocalNet != netAtStart || !TricksterEngine.Running) break;
                        // своей стратегии при первом провале даём второй шанс: отказ записываем только
                        // после двух неудачных проб подряд (ревью DeepSeek 28.12.2026)
                        bool hs2 = (hs1 || trick >= 100) && ProbeHost(host, trick, min, 7000, tuneDeadline);
                        if (TuneDeadlinePassed(tuneDeadline) || TricksterEngine.LocalNet != netAtStart || !TricksterEngine.Running) break;
                        if (hs1 && hs2)
                        {
                            anyHandshake = true;
                            // рукопожатие держит — проверяем объём: приём, который душит отгрузку,
                            // для демонстрации экрана хуже, чем никакой (ошибка 2007 у Discord)
                            int vol = functional ? 1 : ProbeUpload(host, trick, 8000, tuneDeadline);
                            if (vol == 1)
                            {
                                winner = trick;
                                break;
                            }
                            // рукопожатие есть, объём не подтверждён — держим как запасной вариант,
                            // чтобы совсем без приёма не остаться
                            if (vol == 0 && fallbackWinner < 0) fallbackWinner = trick;
                            if (vol == -1)
                            {
                                try { BeginInvoke((MethodInvoker)delegate { Append("Приём: " + host + " — " + TricksterEngine.TrickName(trick) + " держит рукопожатие, но режет объём", Theme.Warn); }); } catch { }
                                // своя стратегия режет объём — в этой сети больше не пробуем
                                if (RememberOwnFail(host, trick, netAtStart, tuneDeadline) && trick == current) currentFailed = true;
                            }
                        }
                        else if (trick >= 100 && !hs1 && !hs2)
                        {
                            // своя стратегия не прошла рукопожатие дважды: запоминаем отказ в этой сети
                            // (как фоновое обучение), иначе каждый проход заново тратит на неё дедлайн
                            // и не доходит до «не трогать». Но только если хост в этом проходе доказал
                            // достижимость: на мёртвом хосте отказ ничего не говорит о стратегии
                            if (anyHandshake)
                            {
                                if (RememberOwnFail(host, trick, netAtStart, tuneDeadline) && trick == current) currentFailed = true;
                            }
                            else deferredOwnFail.Add(trick);
                        }
                    }
                    // хост оказался достижим (какой-то приём прошёл рукопожатие) — теперь отказы отложенных значимы
                    if (anyHandshake)
                        foreach (int ft in deferredOwnFail)
                            if (RememberOwnFail(host, ft, netAtStart, tuneDeadline) && ft == current) currentFailed = true;
                    bool fallbackUsed = false;
                    if (winner < 0 && fallbackWinner >= 0)
                    {
                        // в движке остался последний испробованный приём — возвращаем запасной явно
                        if (TricksterEngine.SetHostTrick(host, fallbackWinner, netAtStart))
                        {
                            winner = fallbackWinner;
                            fallbackUsed = true;
                        }
                    }
                    if (winner >= 0)
                    {
                        string name = TricksterEngine.TrickName(winner);
                        bool fb = fallbackUsed;             // снимок: к моменту BeginInvoke цикл уйдёт дальше
                        string hh = host;
                        int w = winner;                    // снимок: BeginInvoke выполнится позже, когда цикл уже уйдёт дальше
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (fb)
                                    Append("Приём: " + hh + " → " + name + " (запасной: объём не подтверждён)", Theme.Warn);
                                else if (w == 2)
                                    Append("Приём: " + host + " → без обработки (открывается сам)", Theme.Ok);
                                else
                                    Append("Приём: " + host + " → " + name + " (подобран автоматически)", Theme.Ok);
                            });
                        }
                        catch { }
                    }
                    else
                    {
                        // «не трогать» (2) не снимаем: запись временная и сама истекает
                        // (OffHoldMinutes), а снимать её здесь — значит каждый цикл заново
                        // подставлять хосту нерабочий приём. Прочие приёмы возвращаем как было.
                        // подтверждённо отказавшую свою стратегию не возвращаем как рабочую (ревью Kimi 28.12.2026)
                        if (current != 2 && !currentFailed) TricksterEngine.SetHostTrick(host, current, netAtStart);
                        try { BeginInvoke((MethodInvoker)delegate { Append("Приём: " + host + " — ни один не подошёл", Theme.Warn); }); } catch { }
                    }
                }
                _autoTuneNextHost = startIdx;   // полный круг пройден
                }
                finally
                {
                    TricksterEngine.Calibrating = false;
                    TricksterEngine.ClearFailures();      // пробы — не сбои работы
                    _engineFailSeen = 0;
                    System.Threading.Interlocked.Exchange(ref _autoTuneRunning, 0);
                }
                // хосты, на которые жаловался наблюдатель, только пишем в журнал:
                // одиночная проба — не повод менять приём (уже был случай с cdn.discordapp.com)
                foreach (string host in TricksterEngine.FlaggedHosts())
                {
                    if (System.Array.IndexOf(hosts, host) >= 0) continue;
                    Append(host + " — похоже, ответ встал; если не открывается, смени приём для хоста", Theme.Warn);
                }
            });
            }
            catch
            {
                // задача не запустилась: снимаем флаг и guard, иначе автоподбор замолчит навсегда
                TricksterEngine.Calibrating = false;
                System.Threading.Interlocked.Exchange(ref _autoTuneRunning, 0);
                throw;
            }
        }

        /// <summary>
        /// Фоновое обучение: раз в 10 минут проверяем один хост пользователями не замеченно —
        /// своим сокетом, не меняя сохранённый приём хоста (движок подменяет приём только
        /// для потока пробы, см. TricksterEngine.BeginProbe/ProbeTrickFor).
        /// Найденные альтернативы копятся в engine-candidates.txt.
        /// </summary>
        private void ShadowLearnTick()
        {
            if (!_shadowLearn || !TricksterEngine.Running || _engineCalibrating || _autoTuneRunning != 0) return;
            if (!ShadowLearn.ShouldRun(DateTime.Now)) return;
            if (System.Threading.Interlocked.Exchange(ref _shadowRunning, 1) == 1) return;
            try
            {
            Task.Factory.StartNew(delegate
            {
                try
                {
                    DateTime started = DateTime.Now;
                    string netAtStart = TricksterEngine.LocalNet;    // кандидаты копятся только для этой сети
                    int netVer = TricksterEngine.NetVersion;         // REV6: фиксация результата только для этой версии сети
                    if (netAtStart.Length == 0) return;
                    ShadowLearn.Reload();   // 2.31.1: FlushAndLoad под одним Gate — несохранённые записи не теряются
                    DateTime deadline = DateTime.UtcNow.AddMinutes(2);
                    ShadowLearn.NoteRun(started);
                    // 1 — приём подтвердился, 0 — не подошёл, -1 — проба не состоялась
                    // (таймаут, смена сети, исчерпан бюджет): это не провал приёма.
                    System.Func<string, int, int> probe = delegate(string h2, int t2)
                    {
                        if (DateTime.UtcNow > deadline) return -1;
                        if (TricksterEngine.LocalNet != netAtStart) return -1;   // сеть сменилась — пробы не считаем (ревью Medium 1)
                        if (!ShadowLearn.NoteProbe(DateTime.Now)) return -1;
                        if (ProbeTrick(h2, t2, 1024, 5000, deadline)) return 1;
                        if (DateTime.UtcNow > deadline || TricksterEngine.LocalNet != netAtStart) return -1;
                        return 0;
                    };
                    string[] targets = TricksterEngine.TargetList();
                    if (targets == null || targets.Length == 0) return;
                    int start = _shadowIndex;
                    for (int n = 0; n < targets.Length; n++)
                    {
                        if (TricksterEngine.LocalNet != netAtStart) return;   // REV4: сеть сменилась — дальше учить нельзя
                        string host = targets[(start + n) % targets.Length];
                        if (string.IsNullOrEmpty(host)) continue;
                        if (host.StartsWith("^", StringComparison.Ordinal)) continue;
                        if (!HasIpv4(host)) continue;
                        _shadowIndex = (start + n + 1) % targets.Length;
                        int current = TricksterEngine.GetHostTrick(host);
                        // расширенные приёмы 13..15 (есть и в обычном пути, и в склейке ClientHello) — только при «Все режимы»:
                        // иначе движок в реальном трафике сводит их к fake (NormalizeTrick); 8..11, 12 и 16 кандидатами не берутся
                        bool allModes = TricksterEngine.AllModesEnabled;
                        int[] order = allModes
                            ? new int[] { 3, 0, 1, 4, 5, 6, 13, 14, 15 }
                            : new int[] { 3, 0, 1, 4, 5, 6 };
                        int found = -1;
                        bool aborted = false;
                        bool diagDone = false;
                        // уже пробованные в этом переборе приёмы (включая те, что не прошли со второго раза)
                        HashSet<int> tried = new HashSet<int>();
                        for (int oi = 0; oi < order.Length; oi++)
                        {
                            int t = order[oi];
                            if (t == current) continue;
                            if (!tried.Add(t)) continue;   // NIT DeepSeek 29.12.2026: не пробуем кандидата заново
                            int r1 = probe(host, t);
                            if (r1 < 0) { aborted = true; break; }
                            if (r1 == 0)
                            {
                                // 2.31.12: первая неудачная проба классифицируется — что именно режет;
                                // под исход перестраивается порядок оставшихся кандидатов
                                if (!diagDone)
                                {
                                    diagDone = true;
                                    DpiDiag.Outcome oc = DpiDiag.Last;
                                    if (DpiDiag.Hopeless(oc)) { aborted = true; break; }   // TCP не поднялся — перебор бесполезен
                                    if (DpiDiag.IsDpi(oc))
                                    {
                                        DpiDiag.Note(netAtStart, host, t, oc);
                                        string what = DpiDiag.Describe(oc);
                                        string dh = host;
                                        int dt = t;
                                        try { BeginInvoke((MethodInvoker)delegate { Append("Диагностика: " + dh + " — " + what + " (" + TricksterEngine.TrickName(dt) + ")", Theme.Dim); }); }
                                        catch { }
                                        order = DpiDiag.ReorderAfterDiag(order, oc, allModes, current, tried);
                                        oi = -1;
                                    }
                                }
                                continue;
                            }
                            int r2 = probe(host, t);
                            if (r2 < 0) { aborted = true; break; }
                            if (r2 == 1) { found = t; break; }   // второй раз — не случайность
                        }
                        if (aborted) break;   // проба не состоялась — хост не считаем проверенным, проход окончен
                        // Текущий приём в переборе пропущен (t == current). Если остальные не подошли,
                        // проверяем его отдельно: хост может спокойно работать через hostfakesplit, и
                        // тогда это не «ничего не подошло» — свежие формы получают честный отказ в tried,
                        // а кандидат в запас записывается. «Без обхода» (2) не пробуем.
                        int customId = -1;
                        if (found < 0 && current != 2)
                        {
                            int rc1 = probe(host, current);
                            int okCount = 0;
                            if (rc1 < 0) aborted = true;
                            else
                            {
                                if (rc1 == 1) okCount = 1;
                                if (rc1 == 1)
                                {
                                    int rc2 = probe(host, current);
                                    if (rc2 < 0) aborted = true;
                                    else if (rc2 == 1) okCount = 2;
                                }
                            }
                            // текущий приём после двух успешных проб подтверждается в реестре так же,
                            // как в основном цикле своих стратегий (активная своя >= 100): иначе
                            // неподтверждённая осталась бы Verified=false и выпала бы из пула
                            if (!aborted && okCount == 2)
                            {
                                int status = TricksterEngine.ResolveCurrentProbe(current, host, netAtStart, netVer, out customId, out found);
                                if (status == 1) return;
                                if (status == 2) Append("Фон: сеть сменилась — результат по стратегии " + current + " не записываю", Theme.Warn);
                                else if (status == 3) Append("Фон: стратегию " + current + " проверил, но сохранить не смог", Theme.Warn);
                            }
                            if (aborted) break;
                        }
                        string h = host;
                        int fnd = found;
                        // свои стратегии: генератор перебирает позиции нарезки, порядок, seqovl и fooling,
                        // которых в фиксированных приёмах нет. Готовый приём работает — разведываем свежие
                        // формы (проверенные пропускаем: они уже доказали себя, и первый же их успех
                        // навсегда останавливал бы генератор). Ни один готовый не подошёл — сначала
                        // подтверждённые свои (хост может открываться именно ими), затем свежие формы:
                        // found < 0 не значит «хост мёртв», готовые приёмы могли просто не подойти.
                        // Отказ свежей формы значим только на доказанно достижимом хосте: готовый приём
                        // сработал или подтверждённая своя прошла пробу. На хосте, где ничего не сработало,
                        // свежую форму убираем без отметки в tried (хост может быть недоступен), а отказ
                        // подтверждённой не списываем (не проходит на рабочем хосте — её спишет автоподбор).
                        if (TricksterEngine.LocalNet != netAtStart) return;   // сеть сменилась — не учим чужие
                        bool hostProven = found >= 0;
                        foreach (CustomStrategy gen in TricksterEngine.ShadowCandidates(found >= 0, 6))
                        {
                                if (TricksterEngine.LocalNet != netAtStart) return;   // REV4: свои стратегии тоже только для этой сети
                                bool preExisted = CustomStrategies.HasSignature(gen.Signature);   // REV7: различаем новую запись от ранее проверенной
                                bool preVerified = preExisted && CustomStrategies.IsVerifiedSignature(gen.Signature);
                                int id = CustomStrategies.Register(gen);
                                if (id < 0) continue;
                                int r1 = probe(host, id);
                                if (r1 < 0)
                                {
                                    if (!preExisted) CustomStrategies.DropUnverified(id);
                                    aborted = true;
                                    break;
                                }
                                int r2 = (r1 == 1) ? probe(host, id) : 0;
                                if (r2 < 0)
                                {
                                    if (!preExisted) CustomStrategies.DropUnverified(id);
                                    aborted = true;
                                    break;
                                }
                                if (r1 == 1 && r2 == 1)
                                {
                                    if (TricksterEngine.LocalNet != netAtStart) return;   // REV5: сеть сменилась между пробой и записью
                                    if (CustomStrategies.SetResult(id, host, true, netVer))      // M5: подтверждённая запись обязательна
                                    {
                                        customId = id;
                                        hostProven = true;   // своя подтвердилась — хост жив, отказы свежих дальше значимы
                                        if (!preVerified) break;
                                        continue;            // подтверждённая своя сработала — пробуем и свежие формы
                                    }
                                    if (!preExisted) CustomStrategies.DropUnverified(id);   // REV7/r10: запись не должна блокировать генератор
                                    Append(TricksterEngine.NetVersion != netVer
                                        ? "Фон: сеть сменилась — результат по стратегии " + id + " не записываю"
                                        : "Фон: стратегию " + id + " проверил, но сохранить не смог", Theme.Warn);
                                    continue;
                                }
                                if (preVerified)
                                {
                                    // подтверждённая не подошла на хосте, где не сработал ни один готовый приём, —
                                    // оставляем её в кандидатах сети: такой хост часто просто недоступен
                                    continue;
                                }
                                if (TricksterEngine.LocalNet != netAtStart) return;   // REV5: сеть сменилась — чужую стратегию не трогаем
                                if (!hostProven)
                                {
                                    // хост без рабочего приёма: отказ свежей формы ничего не доказывает — убираем запись,
                                    // но в tried не пишем, чтобы форма не сгорела на недоступном хосте
                                    if (!preExisted) CustomStrategies.DropUnverified(id);
                                    continue;
                                }
                                bool removed = CustomStrategies.SetResult(id, host, false, netVer);   // M5: сбой удаления не скрываем
                                if (!removed && !preExisted) CustomStrategies.DropUnverified(id);      // REV7/r8: stale-запись не остаётся и не блокирует генератор
                                if (!removed)
                                    Append(TricksterEngine.NetVersion != netVer
                                        ? "Фон: сеть сменилась — результат по стратегии " + id + " не записываю"
                                        : "Фон: стратегию " + id + " не подтвердил, но убрать из файла не смог", Theme.Warn);
                        }
                        // проход окончен — неподтверждённого кандидата не записываем; но подтверждённый готовый
                        // приём на рабочем хосте записываем, даже если разведка упёрлась в дедлайн/бюджет
                        // (ревью DeepSeek 28.12.2026, MINOR: иначе aborted терял уже найденный fnd)
                        // (ревью Kimi 28.12.2026: подтверждённая своя уже найдена — её кандидата abort свежих форм не отменяет)
                        if (aborted && ((found < 0 && customId < 0) || TricksterEngine.LocalNet != netAtStart)) break;
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                int picked = customId >= 0 ? customId : fnd;
                                if (picked >= 0)
                                {
                                    bool sameNet = TricksterEngine.LocalNet == netAtStart;
                                    // своя подтвердилась на рабочем хосте — готовый приём тоже запоминаем кандидатом
                                    if (sameNet && customId >= 0 && fnd >= 0 && fnd != customId)
                                        ShadowLearn.AddCandidate(h, fnd, netAtStart);
                                    if (sameNet && ShadowLearn.AddCandidate(h, picked, netAtStart))
                                        Append("Фон: " + h + " открывается через " + TricksterEngine.TrickName(picked) +
                                               " — приём не меняю, кандидат в запас", Theme.Dim);
                                    else
                                        Append("Фон: " + h + " открывается через " + TricksterEngine.TrickName(picked) +
                                               " — записать кандидата не удалось", Theme.Warn);
                                }
                                else
                                    Append("Фон: " + h + " — ни готовый приём, ни своя стратегия не подошли", Theme.Dim);
                            });
                        }
                        catch { }
                        break;                        // один хост за проход
                    }
                }
                catch
                {
                }
                finally
                {
                    // пробы не должны стирать отказы реального трафика
                    System.Threading.Interlocked.Exchange(ref _shadowRunning, 0);
                }
            });
            }
            catch (Exception ex)
            {
                System.Threading.Interlocked.Exchange(ref _shadowRunning, 0);   // задача не началась — guard не должен залипнуть
                Append("Фон: не удалось запустить обучение (" + ex.Message + ")", Theme.Warn);
            }
        }

        private void CalibrateEngine()
        {
            if (_engineCalibrating || !TricksterEngine.Running) return;
            // ручная калибровка не должна пересекаться с автоподбором: смена TTL и смена приёмов
            // одновременно искажают и выбор приёма, и калибровку (ревью R2-M4)
            if (_autoTuneRunning != 0 || TricksterEngine.Calibrating || _shadowRunning != 0)
            {
                Append("Сейчас идёт автоподбор приёмов или фоновое обучение — подстройку TTL запущу после них.", Theme.Warn);
                return;
            }
            _engineCalibrating = true;
            TricksterEngine.Calibrating = true;
            _engineFailSeen = 0;
            Append("Калибровка TTL: перебираю 1..24 на YouTube и Discord.", Theme.Warn);

            try
            {
            Task.Factory.StartNew(delegate
            {
                int yt = -1, dc = -1;
                bool stop = false;                 // движок выключили посреди перебора
                try
                {
                    string[] probes = new string[] { "https://www.youtube.com/", "https://discord.com/" };
                    for (int i = 0; i < probes.Length && !stop; i++)
                    {
                        string subnet = "";
                        try
                        {
                            Uri uri = new Uri(probes[i]);
                            IPAddress[] ips = TricksterEngine.ResolveHostDirect(uri.Host, 2000) ?? new IPAddress[0];
                            foreach (IPAddress a in ips)
                                if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                                {
                                    byte[] b = a.GetAddressBytes();
                                    subnet = b[0] + "." + b[1] + "." + b[2] + ".0/24";
                                    break;
                                }
                        }
                        catch { }

                        // сначала без вмешательства: если сайт открывается — обход для этой подсети не нужен
                        TricksterEngine.DefaultTtl = 0;
                        if (subnet.Length > 0) TricksterEngine.SetSubnetTtl(subnet, 0);
                        bool noNeed;
                        MeasureOnce(probes[i], 4000, out noNeed);
                        if (noNeed)
                        {
                            if (subnet.Length > 0) TricksterEngine.SetSubnetTtl(subnet, 0);
                            if (i == 0) yt = 0; else dc = 0;
                            try
                            {
                                int idx0 = i;
                                BeginInvoke((MethodInvoker)delegate
                                {
                                    if (_lblEngineState != null)
                                    {
                                        _lblEngineState.Text = (idx0 == 0 ? "youtube" : "discord") + ": движок не требуется";
                                        _lblEngineState.ForeColor = Theme.Ok;
                                    }
                                });
                            }
                            catch { }
                            continue;
                        }

                        for (int ttl = 1; ttl <= 24 && !stop; ttl++)
                        {
                            // движок выключили посреди перебора: выходим из циклов, но не из задачи —
                            // иначе Calibrating и _engineCalibrating остались бы включёнными навсегда
                            // и движок перестал бы замечать отказы, автоподбор и страховку
                            if (!TricksterEngine.Running || !_engineOwn) { stop = true; break; }
                            if (subnet.Length > 0) TricksterEngine.SetSubnetTtl(subnet, 0);  // подсеть важнее DefaultTtl
                            TricksterEngine.DefaultTtl = ttl;
                            bool okFlag;
                            MeasureOnce(probes[i], 4000, out okFlag);
                            int current = ttl;
                            int idx = i;
                            try
                            {
                                BeginInvoke((MethodInvoker)delegate
                                {
                                    if (_lblEngineState != null)
                                    {
                                        _lblEngineState.Text = "калибровка " + (idx == 0 ? "youtube" : "discord") +
                                                               ": TTL " + current + " из 24" + (okFlag ? " — работает" : "");
                                        _lblEngineState.ForeColor = okFlag ? Theme.Ok : Theme.Warn;
                                    }
                                });
                            }
                            catch { }
                            if (okFlag)
                            {
                                if (i == 0) yt = ttl; else dc = ttl;
                                if (subnet.Length > 0) TricksterEngine.SetSubnetTtl(subnet, ttl);
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    try { BeginInvoke((MethodInvoker)delegate { Append("Калибровка прервана: " + ex.Message, Theme.Err); }); } catch { }
                }
                finally
                {
                    // снимаем флаг и возвращаем TTL даже если форма уже закрывается
                    TricksterEngine.Calibrating = false;
                    TricksterEngine.DefaultTtl = _engineTtl;
                    _engineFailSeen = 0;

                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _engineCalibrating = false;
                            if (yt > 0) _engineTtl = yt; else if (dc > 0) _engineTtl = dc;
                            TricksterEngine.DefaultTtl = _engineTtl;
                            SaveSettings();
                            SaveEngineTtl();
                            Append("Калибровка: youtube TTL " + (yt > 0 ? yt.ToString() : "не найден") +
                                   ", discord TTL " + (dc > 0 ? dc.ToString() : "не найден") +
                                   " → использую " + _engineTtl, yt > 0 ? Theme.Ok : Theme.Warn);
                            UpdateEngineUi();
                        });
                    }
                    catch { }
                }
            });
            }
            catch (Exception ex)
            {
                // задача не запустилась: делегат с finally не выполнится, поэтому флаги снимаем здесь,
                // иначе и ручная калибровка, и автоподбор отклонялись бы до перезапуска (ревью R3-L2)
                TricksterEngine.Calibrating = false;
                TricksterEngine.DefaultTtl = _engineTtl;
                _engineCalibrating = false;
                Append("Калибровка не запустилась: " + ex.Message, Theme.Err);
            }
        }

        private static string FakeBlobName(int blob)
        {
            if (blob == 2) return "tls_google2";
            if (blob == 3) return "tls_google3";
            return "своя";
        }

        private void OpenFakeDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Параметры имитации";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(400, 292);
                dlg.BackColor = Theme.Bg;
                dlg.ForeColor = Theme.Text;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;

                Label state = Ui.Label("", Theme.Dim, Theme.Small, new Point(16,12), new Size(368,18));

                Label ackLabel = Ui.Label("Сдвиг TCP ack (0 — выкл)", Theme.Text, Theme.Small, new Point(16,46), new Size(180,20));
                DarkInput ack = new DarkInput("");
                ack.AccessibleName = "Сдвиг TCP ack (0 — выкл)";
                ack.Location = new Point(200,42);
                ack.Size = new Size(160,30);
                ack.Value = TricksterEngine.FakeAckDrop.ToString();

                Label tsLabel = Ui.Label("TSval = максимум", Theme.Text, Theme.Small, new Point(16,90), new Size(180,20));
                ToggleSwitch ts = new ToggleSwitch { On = TricksterEngine.FakeTsUp, Size = new Size(44,24), Location = new Point(200,86) };

                Label blobLabel = Ui.Label("Заготовка", Theme.Text, Theme.Small, new Point(16,134), new Size(180,20));
                int blobVal = TricksterEngine.FakeBlob;
                AccentButton blobBtn = new AccentButton(FakeBlobName(blobVal)) { Location = new Point(200,130), Size = new Size(160,28) };
                blobBtn.Click += delegate
                {
                    blobVal = (blobVal == 0) ? 2 : ((blobVal == 2) ? 3 : 0);
                    blobBtn.Text = FakeBlobName(blobVal);
                };

                Func<string> describe = delegate
                {
                    int n = 0;
                    int.TryParse(ack.Value.Trim(), out n);
                    string text = "Сейчас: " + (n == 0 ? "сдвиг ack выключен" : "сдвиг ack " + n) +
                        " · TSval " + (ts.On ? "максимум" : "обычный") + " · заготовка " + FakeBlobName(blobVal);
                    if (n != TricksterEngine.FakeAckDrop || ts.On != TricksterEngine.FakeTsUp || blobVal != TricksterEngine.FakeBlob)
                        text += "  · изменено, не сохранено";
                    return text;
                };
                Action refresh = delegate { state.Text = describe(); };
                ack.ValueChanged += delegate { refresh(); };
                ts.ValueChanged += delegate { refresh(); };
                blobBtn.Click += delegate { refresh(); };
                refresh();

                Label hint = Ui.Label("Рекомендации: сдвиг ack 66000 — для Discord Media; TSval = максимум включать при новых ограничениях; заготовка tls_google2 — для YouTube/Google, своя — универсальная.", Theme.Muted, Theme.Micro, new Point(16,170), new Size(368,46));
                hint.AutoSize = false;
                AccentButton ok = new AccentButton("Сохранить") { Primary = true, Location = new Point(170,238), Size = new Size(110,30) };
                AccentButton cancel = new AccentButton("Отмена") { Location = new Point(288,238), Size = new Size(96,30) };
                cancel.Click += delegate { dlg.Close(); };
                ok.Click += delegate
                {
                    int value = 0;
                    int.TryParse(ack.Value.Trim(), out value);
                    if (value < 0) value = 0;
                    if (value > 1000000) value = 1000000;
                    TricksterEngine.FakeAckDrop = value;
                    TricksterEngine.FakeTsUp = ts.On;
                    TricksterEngine.FakeBlob = blobVal;
                    SaveSettings();
                    Append("Имитация: сдвиг ack " + value + ", TSval " + (ts.On ? "максимум" : "обычный") + ", заготовка " + FakeBlobName(blobVal), Theme.Dim);
                    SetEngineNotice("параметры имитации сохранены", Theme.Dim);
                    dlg.Close();
                };

                dlg.Controls.Add(state);
                dlg.Controls.Add(hint);
                dlg.Controls.Add(ackLabel);
                dlg.Controls.Add(ack);
                dlg.Controls.Add(tsLabel);
                dlg.Controls.Add(ts);
                dlg.Controls.Add(blobLabel);
                dlg.Controls.Add(blobBtn);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                dlg.ShowDialog(this);
            }
        }
    }
}

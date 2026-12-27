// ── Главная: «Поток» — живые соединения, приёмы движка и кнопка питания ──────
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private readonly List<HealthSample> _dashboardSamples = new List<HealthSample>();
        private FlowView _flowView;

        private void BuildDashboardPage()
        {
            Panel p = NewPage("home");
            _flowView = new FlowView();
            _flowView.Dock = DockStyle.Fill;
            _flowView.Power.Click += delegate { ToggleByUser(); };
            _flowView.LaneActivated += delegate(string host, string family) { OpenTrickFromFlow(host, family); };
            p.Controls.Add(_flowView);
            RefreshDashboardLive();
        }

        // Клик по строке «Потока»: открыть «Приёмы» с карточкой семейства этого приёма.
        // family — уже ключ семейства (hfs, fake, split, disorder, fakedsplit, direct, custom),
        // а не короткое имя полосы: «fakedsplit» у полосы бывает и у приёма 6, и у «fakedsplit (tls mod)».
        private void OpenTrickFromFlow(string host, string family)
        {
            if (string.IsNullOrEmpty(family) || _labView == null) return;
            if (_currentPage != "lab") ShowPage("lab");
            _labView.SelectKey(family);
        }

        private bool DashboardEngineRunning()
        {
            try
            {
                if (_engineOwn) return TricksterEngine.Running;
                return _winws != null && !_winws.HasExited;
            }
            catch { return false; }
        }

        /// <summary>Обновляет «Поток»: состояние движка, доступность, отказы и живые полосы.</summary>
        private void RefreshDashboardLive()
        {
            if (_flowView == null) return;
            bool running = DashboardEngineRunning();
            bool health = _tgHealth != null && _tgHealth.On;
            int ttl = TricksterEngine.DefaultTtl;
            if (!_engineOwn || !running) ttl = _engineTtl;
            FlowStatus st = new FlowStatus();
            st.Running = running;
            st.Hosts = TricksterEngine.TargetCount;
            st.Ttl = ttl;
            st.Net = TricksterEngine.LocalNet ?? "";
            st.Failures = TricksterEngine.HardFailures;
            st.OkTargets = -1;
            if (health && _dashboardSamples.Count > 0)
            {
                HealthSample latest = _dashboardSamples[_dashboardSamples.Count - 1];
                if (latest.At != DateTime.MinValue)
                {
                    TimeSpan stale = TimeSpan.FromMinutes(Math.Max(5, _healthEveryMin * 2 + 1));
                    if (DateTime.Now - latest.At <= stale)
                        st.OkTargets = (latest.Dc > 0 ? 1 : 0) + (latest.Yt > 0 ? 1 : 0) + (latest.Go > 0 ? 1 : 0);
                }
            }
            if (UiPreviewMode)
            {
                st.Running = true;   // для снимков страница показывает работающий движок, как в макете
                st.OkTargets = 3;
                if (st.Hosts == 0) st.Hosts = 91;
                if (st.Ttl <= 0) st.Ttl = 15;
                if (st.Net.Length == 0) st.Net = "192.168.137.0/24";
            }
            _flowView.SetStatus(st);
            _flowView.RefreshNow(UiPreviewMode);
        }

        private void RecordDashboardSample(int dc, int yt, int go)
        {
            if (_dashboardSamples == null) return;
            _dashboardSamples.Add(new HealthSample(DateTime.Now, dc, yt, go));
            if (_dashboardSamples.Count > 50000) _dashboardSamples.RemoveRange(0, _dashboardSamples.Count - 50000);
            if (_currentPage == "home") RefreshDashboardLive();
        }

        private void RecordDashboardEvent(string text, Color color)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { RecordDashboardEvent(text, color); }); } catch { }
                return;
            }
            if (_flowView != null) _flowView.FeedEvent(text);
        }
    }
}

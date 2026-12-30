// ── Trickster · «Поток»: живые полосы соединений, плитки навигации, кнопка питания ──
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Trickster
{
    /// <summary>Один замер доступности из истории монитора.</summary>
    internal sealed class HealthSample
    {
        internal DateTime At;
        internal int Dc;
        internal int Yt;
        internal int Go;

        internal HealthSample(DateTime at, int dc, int yt, int go)
        {
            At = at; Dc = dc; Yt = yt; Go = go;
        }
    }

    /// <summary>Короткая человеческая запись скорости и задержки.</summary>
    internal static class FlowFmt
    {
        internal static string Speed(long bps)
        {
            if (bps < 1024) return "";
            long kb = bps / 1024;
            if (kb < 1024) return kb + " КБ/с";
            long mb = kb / 1024;
            long frac = (kb % 1024) * 10 / 1024;
            return mb + "," + frac + " МБ/с";
        }

        internal static string Latency(double ms)
        {
            if (ms < 0) return "—";
            return ((int)Math.Round(ms)) + " мс";
        }
    }

    /// <summary>Одна полоса «Потока» — хост и что движок делает с его потоком.</summary>
    internal sealed class FlowLane
    {
        internal string Host = "";
        internal string Ip = "";
        internal string Trick = "";
        // Ключ семейства «Приёмов» из исходного имени приёма движка; "" — строка не открывает карточку.
        internal string Family = "";
        internal string OldTrick = "";
        internal string Tag = "";
        internal int Kind;
        internal bool Relay;
        internal bool Waiting;
        internal double Ms = -1;
        internal long SpeedBps;
        internal double Period = 3.0;
        internal double Phase;
        internal DateTime SeenAt;
        internal DateTime HotUntil;
        internal long Bytes;
        internal DateTime BytesAt;

        internal bool Hot(DateTime now) { return HotUntil > now; }

        internal bool Idle(DateTime now)
        {
            return Waiting || (SpeedBps < 1024 && (now - SeenAt).TotalSeconds > 6.0);
        }
    }

    /// <summary>Модель «Потока»: разбирает строки журнала и живые счётчики, копит полосы.</summary>
    internal sealed class FlowBoard
    {
        internal const int MaxLanes = 10;
        internal readonly List<FlowLane> Lanes = new List<FlowLane>();
        internal string TickerText = "";
        internal DateTime TickerAt = DateTime.MinValue;
        internal bool Demo;

        private readonly Dictionary<string, string> _trick = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _kind = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _old = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _family = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal void Clear()
        {
            Lanes.Clear();
            _trick.Clear();
            _kind.Clear();
            _old.Clear();
            _family.Clear();
            TickerText = "";
            TickerAt = DateTime.MinValue;
        }

        internal FlowLane Find(string host)
        {
            if (string.IsNullOrEmpty(host)) return null;
            for (int i = 0; i < Lanes.Count; i++)
                if (string.Equals(Lanes[i].Host, host, StringComparison.OrdinalIgnoreCase)) return Lanes[i];
            return null;
        }

        internal void Age(DateTime now)
        {
            for (int i = Lanes.Count - 1; i >= 0; i--)
            {
                FlowLane l = Lanes[i];
                if (!l.Relay && (now - l.SeenAt).TotalSeconds > 90.0)
                {
                    // Приём за хостом помним: строка «хост → приём» пишется в журнал один раз за запуск,
                    // а полоса возвращается по живому трафику — без памяти она стала бы «напрямую».
                    Lanes.RemoveAt(i);
                }
            }
        }

        // ── разбор журнала ────────────────────────────────────────────────────
        internal bool Feed(string line, DateTime now)
        {
            if (string.IsNullOrEmpty(line)) return false;
            string s = line.Trim();
            const string prefix = "Трикстер: ";
            if (!s.StartsWith(prefix, StringComparison.Ordinal)) return false;
            s = s.Substring(prefix.Length).Trim();
            if (s.Length == 0) return false;
            Age(now);

            // «host не пробилось old → переключаюсь на new (запомнил за хостом)»
            int f = s.IndexOf(" не пробилось ", StringComparison.Ordinal);
            int t = s.IndexOf(" → переключаюсь на ", StringComparison.Ordinal);
            if (f > 0 && t > f)
            {
                string host = s.Substring(0, f).Trim();
                string oldRaw = s.Substring(f + " не пробилось ".Length, t - f - " не пробилось ".Length).Trim();
                string newRaw = s.Substring(t + " → переключаюсь на ".Length).Trim();
                int par = newRaw.IndexOf(" (запомнил", StringComparison.Ordinal);
                if (par > 0) newRaw = newRaw.Substring(0, par).Trim();
                FlowLane lane = Find(host);
                if (lane == null) lane = NewLane(host, now);
                lane.OldTrick = ShortTrick(oldRaw);
                lane.Trick = ShortTrick(newRaw);
                lane.Family = TrickShow.FamilyForTrick(newRaw);
                if (lane.OldTrick == lane.Trick) lane.OldTrick = "";
                lane.Kind = KindFor(lane.Trick);
                lane.Tag = "сменил приём";
                lane.HotUntil = now.AddSeconds(8);
                lane.SeenAt = now;
                lane.Waiting = false;
                RememberTrick(lane);
                Lanes.Remove(lane);
                Lanes.Insert(0, lane);
                TickerText = host + ": " + (lane.OldTrick.Length > 0 ? lane.OldTrick + " → " : "") + lane.Trick + " · сменил приём";
                TickerAt = now;
                return true;
            }

            // «host — fake не помог дважды, хост без обхода (30 мин, потом проверю снова)»
            int d = s.IndexOf(" — fake не помог дважды", StringComparison.Ordinal);
            if (d > 0)
            {
                string host = s.Substring(0, d).Trim();
                FlowLane lane = Find(host);
                if (lane == null) lane = NewLane(host, now);
                    lane.OldTrick = "";
                    lane.Trick = "без обхода";
                    lane.Family = "direct";
                    lane.Kind = 4;
                    lane.Tag = "";
                    lane.Waiting = false;
                    lane.HotUntil = DateTime.MinValue;
                    lane.SeenAt = now;
                    RememberTrick(lane);
                    Touch(lane);
                    TickerText = host + ": fake не помог дважды · без обхода";
                TickerAt = now;
                return true;
            }

            // «host → приём»
            int a = s.IndexOf(" → ", StringComparison.Ordinal);
            if (a > 0)
            {
                string host = s.Substring(0, a).Trim();
                string raw = s.Substring(a + 3).Trim();
                if (LooksLikeHost(host) && raw.Length > 0)
                {
                    FlowLane lane = Find(host);
                    if (lane != null && lane.Relay)
                    {
                        TickerText = host + ": приём " + ShortTrick(raw) + " · через релей";
                        TickerAt = now;
                        return false;
                    }
                    if (lane == null) lane = NewLane(host, now);
                    string trick = ShortTrick(raw);
                    string fam = TrickShow.FamilyForTrick(raw);
                    bool changed = false;
                    if (lane.Trick != trick)
                    {
                        lane.Trick = trick;
                        lane.Kind = KindFor(trick);
                        lane.Tag = "";
                        lane.Waiting = false;
                        changed = true;
                    }
                    if (lane.Family != fam) { lane.Family = fam; changed = true; }
                    if (changed) RememberTrick(lane);
                    lane.SeenAt = now;
                    Touch(lane);
                    TickerText = host + ": " + trick + " · поток пошёл";
                    TickerAt = now;
                    return true;
                }
            }

            TickerText = ShortLine(s, 160);
            TickerAt = now;
            return false;
        }

        private static bool LooksLikeHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            if (host.IndexOf(' ') >= 0 || host.IndexOf(':') >= 0 || host.IndexOf('—') >= 0) return false;
            return host.IndexOf('.') > 0;
        }

        private static string ShortLine(string s, int max)
        {
            if (s.Length <= max) return s;
            return s.Substring(0, max - 1).TrimEnd() + "…";
        }

        internal static string ShortTrick(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith("fake (", StringComparison.Ordinal))
            {
                int close = s.IndexOf(')');
                if (close > 0)
                {
                    s = s.Substring(close + 1).Trim();
                    if (s.StartsWith("+", StringComparison.Ordinal)) s = s.Substring(1).Trim();
                }
            }
            int p = s.IndexOf(" (", StringComparison.Ordinal);
            if (p > 0) s = s.Substring(0, p).Trim();
            if (s.StartsWith("fake+", StringComparison.Ordinal)) s = s.Substring(5);
            if (s.StartsWith("multisplit+seqovl", StringComparison.Ordinal)) s = "multisplit";
            if (s.StartsWith("split-pos", StringComparison.Ordinal)) s = "split-pos";
            if (s.StartsWith("HTTP:", StringComparison.Ordinal)) s = "http";
            if (s.StartsWith("приём не подтвердился", StringComparison.Ordinal)) s = "частично";
            if (s == "без приёма") s = "без обхода";
            return s;
        }

        internal static int KindFor(string trick)
        {
            if (trick == "релей") return 2;
            if (trick == "multisplit") return 1;
            if (trick == "multidisorder") return 3;
            if (trick == "без обхода" || trick == "частично" || trick == "напрямую" || trick == "http") return 4;
            return 0;
        }

        // ── живые счётчики ────────────────────────────────────────────────────
        internal void UpdateRelayLive(string snapshot, DateTime now)
        {
            if (snapshot == null) snapshot = "";
            Age(now);
            Dictionary<string, long> bytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> ips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, double> msSum = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> msCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string[] lines = snapshot.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] p = lines[i].Trim().Split('\t');
                if (p.Length < 4) continue;
                string host = p[0].Trim();
                if (host.Length == 0) continue;
                long b;
                long.TryParse(p[2], out b);
                int ttfb;
                int.TryParse(p[3], out ttfb);
                long cur;
                bytes.TryGetValue(host, out cur);
                bytes[host] = cur + b;
                string ip = p[1].Trim();
                if (ip.Length > 0) ips[host] = ip;
                if (ttfb >= 0)
                {
                    double sum;
                    msSum.TryGetValue(host, out sum);
                    msSum[host] = sum + ttfb;
                    int c;
                    msCount.TryGetValue(host, out c);
                    msCount[host] = c + 1;
                }
            }
            foreach (KeyValuePair<string, long> kv in bytes)
            {
                FlowLane lane = Find(kv.Key);
                bool fresh = lane == null || !lane.Relay;
                if (lane == null) lane = NewLane(kv.Key, now);
                if (fresh)
                {
                    lane.Relay = true;
                    lane.Kind = 2;
                    lane.Trick = "релей";
                    lane.Family = "";
                    lane.OldTrick = "";
                    lane.Tag = "";
                    lane.Waiting = false;
                    lane.Bytes = 0;
                    lane.BytesAt = DateTime.MinValue;
                    lane.SpeedBps = 0;
                    lane.Ms = -1;
                    RememberTrick(lane);
                }
                string ip;
                if (ips.TryGetValue(kv.Key, out ip) && ip.Length > 0) lane.Ip = ip;
                int c2;
                if (msCount.TryGetValue(kv.Key, out c2) && c2 > 0)
                {
                    double sum;
                    msSum.TryGetValue(kv.Key, out sum);
                    lane.Ms = sum / c2;
                }
                UpdateSpeed(lane, kv.Value, now);
                if (lane.SeenAt == now) Touch(lane);
            }
            for (int i = Lanes.Count - 1; i >= 0; i--)
            {
                if (!Lanes[i].Relay) continue;
                if (bytes.ContainsKey(Lanes[i].Host)) continue;
                ForgetTrick(Lanes[i].Host);
                Lanes.RemoveAt(i);
            }
        }

        internal void UpdateDirectLive(string snapshot, DateTime now)
        {
            if (snapshot == null) snapshot = "";
            Age(now);
            Dictionary<string, long> bytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> ips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = snapshot.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] p = lines[i].Trim().Split('\t');
                if (p.Length < 4) continue;
                string host = p[0].Trim();
                if (host.Length == 0) continue;
                long b;
                long.TryParse(p[2], out b);
                long cur;
                bytes.TryGetValue(host, out cur);
                bytes[host] = cur + b;
                string ip = p[1].Trim();
                if (ip.Length > 0) ips[host] = ip;
            }
            foreach (KeyValuePair<string, long> kv in bytes)
            {
                FlowLane lane = Find(kv.Key);
                if (lane != null && lane.Relay) continue;
                if (lane == null)
                {
                    lane = NewLane(kv.Key, now);
                    if (lane.Trick.Length == 0) { lane.Trick = "напрямую"; lane.Kind = KindFor("напрямую"); }
                }
                string ip;
                if (lane.Ip.Length == 0 && ips.TryGetValue(kv.Key, out ip)) lane.Ip = ip;
                UpdateSpeed(lane, kv.Value, now);
                if (lane.SeenAt == now) Touch(lane);
            }
        }

        private static void UpdateSpeed(FlowLane l, long bytes, DateTime now)
        {
            if (l.BytesAt == DateTime.MinValue)
            {
                l.Bytes = bytes;
                l.BytesAt = now;
                if (bytes > 0)
                {
                    l.SeenAt = now;
                    l.Waiting = false;
                }
                return;
            }
            if (bytes > l.Bytes)
            {
                // свежие байты: полоса живая уже сейчас, не дожидаясь окна замера (NIT DeepSeek 29.12.2026:
                // иначе DropOldest успевал вытеснить её до следующего такта)
                l.SeenAt = now;
                l.Waiting = false;
            }
            double dt = (now - l.BytesAt).TotalSeconds;
            if (dt < 0.35) return;
            long delta = bytes - l.Bytes;
            if (delta < 0) delta = 0;
            double inst = delta / dt;
            l.SpeedBps = l.SpeedBps <= 0 ? (long)inst : (long)(l.SpeedBps * 0.5 + inst * 0.5);
            l.Bytes = bytes;
            l.BytesAt = now;
            l.Period = PeriodFor(l.SpeedBps);
        }

        /// <summary>Движок остановлен: прямые полосы больше не получают трафика — гасим скорость.</summary>
        internal void ClearDirectSpeed()
        {
            for (int i = 0; i < Lanes.Count; i++)
            {
                FlowLane l = Lanes[i];
                if (l.Relay) continue;
                l.SpeedBps = 0;
                l.BytesAt = DateTime.MinValue;
                l.Waiting = false;
            }
        }

        private static double PeriodFor(long bps)
        {
            if (bps <= 0) return 3.0;
            double p = 6.0 / (1.0 + Math.Log10(1.0 + bps / 65536.0));
            if (p < 1.4) p = 1.4;
            if (p > 5.0) p = 5.0;
            return p;
        }

        private static int StableHash(string s)
        {
            unchecked
            {
                int h = 17;
                for (int i = 0; i < s.Length; i++) h = h * 31 + s[i];
                return h & 0x7FFFFFFF;
            }
        }

        private FlowLane NewLane(string host, DateTime now)
        {
            if (Lanes.Count >= MaxLanes) DropOldest(now);
            FlowLane l = new FlowLane();
            l.Host = host ?? "";
            l.SeenAt = now;
            l.Phase = (StableHash(l.Host) % 1000) / 1000.0;
            string t;
            if (_trick.TryGetValue(l.Host, out t))
            {
                l.Trick = t;
                int k;
                if (_kind.TryGetValue(l.Host, out k)) l.Kind = k;
            }
            string o;
            if (_old.TryGetValue(l.Host, out o)) l.OldTrick = o;
            string f;
            if (_family.TryGetValue(l.Host, out f)) l.Family = f;
            // новые — в начало: иначе при переполнении вытеснялся бы как раз последний добавленный
            Lanes.Insert(0, l);
            return l;
        }

        private void DropOldest(DateTime now)
        {
            // вытесняем самую давнюю полосу по SeenAt (сначала не-reлей и не «горячие»),
            // а не последнюю в списке: новые подключения должны оставаться, старые — уходить
            int victim = -1;
            for (int pass = 0; pass < 3 && victim < 0; pass++)
            {
                for (int i = 0; i < Lanes.Count; i++)
                {
                    FlowLane l = Lanes[i];
                    if (pass == 0 && (l.Relay || l.Hot(now))) continue;
                    if (pass == 1 && l.Relay) continue;
                    // при равном SeenAt (пачка подключений в одном такте) жертва — нижняя, самая старая по позиции
                    if (victim < 0 || l.SeenAt <= Lanes[victim].SeenAt) victim = i;
                }
            }
            if (victim >= 0) Lanes.RemoveAt(victim);
        }

        // полоса с новым событием или свежими байтами — наверх списка
        private void Touch(FlowLane lane)
        {
            int idx = Lanes.IndexOf(lane);
            if (idx <= 0) return;
            Lanes.RemoveAt(idx);
            Lanes.Insert(0, lane);
        }

        private void RememberTrick(FlowLane lane)
        {
            // ponytail: память приёмов ограничена 512 хостами; при переполнении просто чистим целиком
            if (_trick.Count >= 512 && !_trick.ContainsKey(lane.Host))
            {
                _trick.Clear();
                _kind.Clear();
                _old.Clear();
                _family.Clear();
            }
            _trick[lane.Host] = lane.Trick ?? "";
            _kind[lane.Host] = lane.Kind;
            _old[lane.Host] = lane.OldTrick ?? "";
            _family[lane.Host] = lane.Family ?? "";
        }

        private void ForgetTrick(string host)
        {
            _trick.Remove(host);
            _kind.Remove(host);
            _old.Remove(host);
            _family.Remove(host);
        }

        /// <summary>Демо-данные для --preview: ровно как в макете, без живого движка.</summary>
        internal void SeedDemo(DateTime now)
        {
            Clear();
            Demo = true;
            AddDemo("youtubei.googleapis.com", "142.251.150.4", "fake", "multisplit", 1, false, false, 41, 2202009L, now, now.AddSeconds(30));
            AddDemo("redirector.googlevideo.com", "142.251.150.119", "", "multisplit", 1, false, false, 18, 4823449L, now, DateTime.MinValue);
            AddDemo("rr3---sn-jvhnu5g-n8ml.googlevideo.com", "142.250.74.46", "", "релей", 2, true, false, 9, 6606028L, now, DateTime.MinValue);
            AddDemo("s.youtube.com", "142.251.150.4", "", "multidisorder", 3, false, false, 34, 419430L, now, DateTime.MinValue);
            AddDemo("www.google.com", "142.250.74.36", "", "hostfakesplit", 0, false, false, 12, 104857L, now, DateTime.MinValue);
            AddDemo("discord.com", "162.159.135.232", "", "fake", 0, false, false, 55, 314572L, now, DateTime.MinValue);
            AddDemo("yt3.ggpht.com", "142.250.74.46", "", "", 4, false, true, -1, 0L, now, DateTime.MinValue);
            TickerText = "youtubei.googleapis.com: fake → multisplit · поток пошёл";
            TickerAt = now;
        }

        private void AddDemo(string host, string ip, string oldTrick, string trick, int kind, bool relay, bool waiting,
            double ms, long speedBps, DateTime now, DateTime hotUntil)
        {
            FlowLane l = new FlowLane();
            l.Host = host;
            l.Ip = ip;
            l.OldTrick = oldTrick;
            l.Trick = trick;
            l.Family = TrickShow.FamilyForTrick(trick);
            l.Kind = kind;
            l.Relay = relay;
            l.Waiting = waiting;
            l.Ms = ms;
            l.SpeedBps = speedBps;
            l.Period = PeriodFor(speedBps);
            l.Phase = (StableHash(host) % 1000) / 1000.0;
            l.SeenAt = now;
            l.HotUntil = hotUntil;
            l.BytesAt = now;
            Lanes.Add(l);
        }
    }

    internal sealed class FlowStatus
    {
        internal bool Running;
        internal string Net = "";
        internal int Hosts;
        internal int Ttl;
        internal int OkTargets = -1;
        internal int Failures;
    }

    /// <summary>Плитка боковой рейки: иконка и короткая подпись.</summary>
    internal sealed class FlowTile : Control
    {
        private static readonly Font FLabel = new Font("Segoe UI", 6.5f);
        private static readonly Color IdleColor = Color.FromArgb(95, 107, 121);
        private static readonly Color HoverColor = Color.FromArgb(155, 165, 178);

        internal string PageKey = "";
        internal string Label = "";
        internal string IconKey = "";
        private bool _selected;
        private bool _hover;

        internal FlowTile(string pageKey, string label, string iconKey, string accessibleName)
        {
            PageKey = pageKey;
            Label = label;
            IconKey = iconKey;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Theme.Sidebar;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = accessibleName;
            AccessibleDescription = label;
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(54, 44);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ClickAccessibleObject(this, "Открыть", delegate { OnClick(EventArgs.Empty); },
                delegate { return Selected ? AccessibleStates.Selected : AccessibleStates.None; });
        }

        internal bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (_selected)
            {
                Rectangle gRect = new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height));
                using (LinearGradientBrush br = new LinearGradientBrush(gRect, Color.FromArgb(29, 23, 16), Color.FromArgb(21, 18, 14), LinearGradientMode.Vertical))
                    Theme.Fill(g, br, r, 10);
                Theme.Stroke(g, Color.FromArgb(58, 44, 24), r, 10, 1f);
            }
            else if (_hover)
            {
                Theme.Fill(g, r, 10, Color.FromArgb(18, 23, 29));
            }
            Color c = _selected ? Theme.Accent : (_hover ? HoverColor : IdleColor);
            int iconSize = 18;
            int ix = (Width - iconSize) / 2;
            Theme.DrawIcon(g, IconKey, new Rectangle(ix, 7, iconSize, iconSize), c);
            Color lc = _selected ? Theme.Accent : IdleColor;
            Theme.DrawText(g, Label, FLabel, lc, new Rectangle(0, 26, Width, 14),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (Focused)
                Theme.Stroke(g, Theme.Alpha(Theme.Accent, 190), new Rectangle(1, 1, Width - 3, Height - 3), 9, 1.5f);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>Круглая кнопка питания в доке «Потока».</summary>
    internal sealed class FlowPowerButton : Control
    {
        private static readonly Color DockColor = Color.FromArgb(12, 15, 19);
        private bool _running;
        private bool _hover;
        private bool _pressed;

        internal FlowPowerButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = DockColor;
            Cursor = Cursors.Hand;
            TabStop = true;
            Size = new Size(50, 50);
            AccessibleName = "Включить или выключить движок";
            AccessibleDescription = "Движок остановлен";
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new FlowPowerAccessibleObject(this);
        }

        // Кнопка питания — последний ребёнок списка «Поток»: её Previous/Up ведёт к последней полосе,
        // иначе цепочка соседей в дереве доступности обрывалась бы на ней.
        private sealed class FlowPowerAccessibleObject : Control.ControlAccessibleObject
        {
            private readonly FlowPowerButton _button;

            internal FlowPowerAccessibleObject(FlowPowerButton button) : base(button)
            {
                _button = button;
            }

            public override string DefaultAction { get { return "Нажать"; } }

            public override void DoDefaultAction()
            {
                if (_button.Enabled) _button.OnClick(EventArgs.Empty);
            }

            public override AccessibleObject Navigate(AccessibleNavigation navdir)
            {
                if (navdir == AccessibleNavigation.Previous || navdir == AccessibleNavigation.Up)
                {
                    FlowView view = _button.Parent as FlowView;
                    if (view == null) return null;
                    AccessibleObject root = view.AccessibilityObject;
                    if (root == null || root.GetChildCount() <= 1) return null;
                    return root.GetChild(root.GetChildCount() - 2);
                }
                return base.Navigate(navdir);
            }
        }

        internal bool Running
        {
            get { return _running; }
            set
            {
                if (_running == value) return;
                _running = value;
                AccessibleDescription = value ? "Движок работает" : "Движок остановлен";
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Math.Min(Width, Height);
            float k = s / 50f;
            float ax = (Width - s) / 2f, ay = (Height - s) / 2f;
            RectangleF area = new RectangleF(ax, ay, s, s);
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(_hover ? 70 : 40, 255, 180, 84)))
                g.FillEllipse(glow, area);
            RectangleF ring = new RectangleF(ax + 1.5f * k, ay + 1.5f * k, s - 3f * k, s - 3f * k);
            using (SolidBrush ringB = new SolidBrush(Color.FromArgb(58, 44, 24))) g.FillEllipse(ringB, ring);
            RectangleF body = new RectangleF(ax + 4f * k, ay + 4f * k, s - 8f * k, s - 8f * k);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(body);
                using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(body.X - k, body.Y - k, body.Width + 2f * k, body.Height + 2f * k),
                    Color.FromArgb(255, 224, 168), Color.FromArgb(185, 106, 18), 55f))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { Color.FromArgb(255, 224, 168), Color.FromArgb(255, 158, 46), Color.FromArgb(185, 106, 18) };
                    cb.Positions = new float[] { 0f, 0.5f, 1f };
                    br.InterpolationColors = cb;
                    g.FillPath(br, p);
                }
            }
            Color gc = _pressed ? Color.FromArgb(70, 46, 16) : Color.FromArgb(26, 18, 6);
            float cx = Width / 2f, cy = Height / 2f;
            using (Pen pen = new Pen(gc, 2.4f * k))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float r = s * 0.20f;
                g.DrawArc(pen, cx - r, cy - r + 0.5f * k, r * 2f, r * 2f, -55f, 290f);
                g.DrawLine(pen, cx, cy - r * 1.25f, cx, cy - r * 0.15f);
            }
            if (Focused)
            {
                using (Pen fp = new Pen(Theme.Alpha(Theme.Accent, 200), 1.6f * k))
                    g.DrawEllipse(fp, ax + 1f, ay + 1f, s - 2f, s - 2f);
            }
            if (!Enabled)
            {
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(150, 12, 15, 19))) g.FillEllipse(dim, area);
            }
        }
    }

    /// <summary>Страница «Поток»: шапка, живые полосы и док с кнопкой питания.</summary>
    internal sealed class FlowView : Control
    {
        private static readonly Color SubColor = Color.FromArgb(92, 104, 118);
        private static readonly Color DimText = Color.FromArgb(124, 136, 150);
        private static readonly Color OldColor = Color.FromArgb(122, 133, 147);
        private static readonly Color TrackColor = Color.FromArgb(24, 32, 42);
        private static readonly Color DashedColor = Color.FromArgb(21, 28, 36);
        private static readonly Color HeaderLine = Color.FromArgb(20, 26, 33);
        private static readonly Color DockBg = Color.FromArgb(12, 15, 19);
        private static readonly Color DockLine = Color.FromArgb(23, 29, 37);
        private static readonly Color StatLabel = Color.FromArgb(95, 107, 121);
        private static readonly Color StatLabelHi = Color.FromArgb(107, 119, 133);
        private static readonly Color StatValue = Color.FromArgb(185, 195, 206);
        private static readonly Color ValueText = Color.FromArgb(201, 210, 220);
        private static readonly Color TickerColor = Color.FromArgb(124, 136, 150);

        private static readonly Font FTitle = new Font("Segoe UI Semibold", 12f, FontStyle.Bold);
        private static readonly Font FDockTitle = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
        private static readonly Font FStat = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold);
        private static readonly Font FStatLabel = new Font("Segoe UI Semibold", 7f, FontStyle.Bold);
        private static readonly Font FTag = new Font("Segoe UI Semibold", 7f, FontStyle.Bold);
        private static readonly Font FHost = new Font("Consolas", 9.5f);
        private static readonly Font FSub = new Font("Consolas", 7.5f);
        private static readonly Font FChip = new Font("Consolas", 8.25f, FontStyle.Bold);
        private static readonly Font FSmall = new Font("Consolas", 8.25f);
        private static readonly Font FVal = new Font("Consolas", 10.5f);
        private static readonly Font FStatVal = new Font("Consolas", 9.5f);

        // Раскладка «Потока»: шапка, полосы, нижняя панель — показатели, история задержек, бегущая строка.
        private const int HeaderH = 56;
        private const int DockH = 160;
        private const int HistoryMax = 240;

        private readonly FlowBoard _board = new FlowBoard();
        private readonly Timer _timer = new Timer();
        private readonly FlowPowerButton _power = new FlowPowerButton();
        private FlowStatus _status = new FlowStatus();
        private DateTime _lastSnap = DateTime.MinValue;
        private readonly DateTime _animOrigin = DateTime.UtcNow;
        private Bitmap _frame;
        private bool _previewMode;
        private string _hoverHost = "";
        private Point _mouseAt;
        private bool _mouseInside;
        private string _keyHost = "";
        private List<HealthSample> _history;

        internal FlowView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Theme.Bg;
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Поток";
            AccessibleDescription = "Живая лента соединений. ↑ ↓ — выбрать строку, Enter — открыть карточку приёма в «Приёмах».";
            Controls.Add(_power);
            _power.Click += delegate { OnClick(EventArgs.Empty); };
            _timer.Interval = 40;
            _timer.Tick += delegate { OnTick(); };
            PlacePower();
        }

        internal FlowBoard Board { get { return _board; } }
        internal FlowPowerButton Power { get { return _power; } }

        /// <summary>Клик по строке потока: (хост, ключ семейства приёма) — открыть карточку в «Приёмах».</summary>
        internal event Action<string, string> LaneActivated;

        private int HoverIndex()
        {
            if (_hoverHost.Length == 0) return -1;
            List<FlowLane> lanes = _board.Lanes;
            for (int i = 0; i < lanes.Count; i++)
                if (string.Equals(lanes[i].Host, _hoverHost, StringComparison.OrdinalIgnoreCase))
                    return LaneClickable(i) ? i : -1;
            return -1;
        }

        private static void LaneMetrics(int count, int region, out int laneH, out int gap)
        {
            laneH = 54;
            if (count * laneH + (count + 1) * 2 > region) laneH = Math.Max(36, (region - (count + 1) * 2) / count);
            gap = (region - count * laneH) / (count + 1);
            if (gap < 2) gap = 2;
        }

        // Та же раскладка полос, что в PaintLanes, в логических пикселях 96 DPI.
        private int LaneAt(int px, int py)
        {
            List<FlowLane> lanes = _board.Lanes;
            int n = lanes.Count;
            if (n == 0) return -1;
            float u = DeviceDpi / 96f;
            if (u < 1f) u = 1f;
            int w = Width, h = Height;
            if (u > 1.01f)
            {
                w = Math.Max(1, (int)Math.Round(w / u));
                h = Math.Max(1, (int)Math.Round(h / u));
                px = (int)(px / u);
                py = (int)(py / u);
            }
            int top = HeaderH + 4;
            int bottom = h - DockH;
            int region = bottom - top;
            if (region <= 0) return -1;
            int laneH, gap;
            LaneMetrics(n, region, out laneH, out gap);
            int y = top + gap;
            for (int i = 0; i < n; i++)
            {
                if (px >= 0 && px < w && py >= y && py < Math.Min(y + laneH, bottom)) return i;
                y += laneH + gap;
            }
            return -1;
        }

        private bool LaneClickable(int idx)
        {
            if (idx < 0 || idx >= _board.Lanes.Count) return false;
            FlowLane lane = _board.Lanes[idx];
            if (lane.Waiting) return false;
            return lane.Family.Length > 0;
        }

        private int KeyIndex()
        {
            if (_keyHost.Length == 0) return -1;
            List<FlowLane> lanes = _board.Lanes;
            for (int i = 0; i < lanes.Count; i++)
                if (string.Equals(lanes[i].Host, _keyHost, StringComparison.OrdinalIgnoreCase))
                    return LaneClickable(i) ? i : -1;
            return -1;
        }

        // Клавиатурный выбор живёт по хосту: полосы переставляются и исчезают, а выбор должен следовать за строкой.
        private void SyncKeySelection()
        {
            if (_keyHost.Length == 0 || KeyIndex() >= 0) return;
            _keyHost = "";
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Selection, -1);
        }

        internal string SelectedHost { get { return _keyHost; } }

        // Экранный диктор и UIA-клиенты узнают о смене выбранной полосы только из WinEvents:
        // SelectionRemove — для снятой строки, Selection — для новой, Focus — для новой, пока список в фокусе.
        // Control.AccessibilityNotifyClients сам прибавляет 1 к childID, поэтому индексы полос передаются как есть.
        private void NotifyLaneChange(int oldIndex, int newIndex)
        {
            if (!IsHandleCreated) return;
            if (oldIndex >= 0 && oldIndex != newIndex)
                AccessibilityNotifyClients(AccessibleEvents.SelectionRemove, oldIndex);
            if (newIndex < 0) return;
            AccessibilityNotifyClients(AccessibleEvents.Selection, newIndex);
            if (Focused) AccessibilityNotifyClients(AccessibleEvents.Focus, newIndex);
        }

        // UIA SelectionItemPattern.RemoveFromSelection: снять выбор, если он стоит на этой полосе.
        internal void ClearLaneSelection(string host)
        {
            if (_keyHost.Length == 0 || !string.Equals(_keyHost, host, StringComparison.OrdinalIgnoreCase)) return;
            int idx = -1;
            List<FlowLane> lanes = _board.Lanes;
            for (int i = 0; i < lanes.Count; i++)
                if (string.Equals(lanes[i].Host, _keyHost, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            _keyHost = "";
            if (idx >= 0 && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.SelectionRemove, idx);
            Invalidate();
        }

        private bool ActivateLane(int idx)
        {
            if (!LaneClickable(idx)) return false;
            FlowLane lane = _board.Lanes[idx];
            Action<string, string> handler = LaneActivated;
            if (handler == null) return false;
            handler(lane.Host, lane.Family);
            return true;
        }

        internal bool ActivateHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            List<FlowLane> lanes = _board.Lanes;
            for (int i = 0; i < lanes.Count; i++)
                if (string.Equals(lanes[i].Host, host, StringComparison.OrdinalIgnoreCase))
                    return ActivateLane(i);
            return false;
        }

        // Enter/Space: без выбранной строки сначала берём первую кликабельную, затем открываем карточку.
        internal bool ActivateSelected()
        {
            int cur = KeyIndex();
            if (cur < 0)
            {
                SelectFirstClickable();
                cur = KeyIndex();
                NotifyLaneChange(-1, cur);
            }
            return ActivateLane(cur);
        }

        // UIA Select(TakeSelection/TakeFocus/AddSelection): тот же выбор, что стрелками, плюс фокус на список.
        internal void FocusLane(string host)
        {
            if (string.IsNullOrEmpty(host)) return;
            List<FlowLane> lanes = _board.Lanes;
            for (int i = 0; i < lanes.Count; i++)
            {
                if (!string.Equals(lanes[i].Host, host, StringComparison.OrdinalIgnoreCase)) continue;
                if (!LaneClickable(i)) return;
                if (!Focused) Focus();
                int prev = KeyIndex();
                _keyHost = lanes[i].Host;
                _mouseInside = false;
                if (_hoverHost.Length > 0) { _hoverHost = ""; Cursor = Cursors.Default; }
                NotifyLaneChange(prev, i);
                Invalidate();
                return;
            }
        }

        internal void MoveSelection(int dir)
        {
            List<FlowLane> lanes = _board.Lanes;
            int n = lanes.Count;
            int cur = KeyIndex();
            int next = -1;
            for (int step = 1; step <= n; step++)
            {
                int i = cur < 0 ? (dir > 0 ? step - 1 : n - step) : ((cur + dir * step) % n + n) % n;
                if (LaneClickable(i)) { next = i; break; }
            }
            if (next < 0) return;
            _keyHost = lanes[next].Host;
            // Клавиатура и мышь не должны подсвечивать две разные строки одновременно.
            _mouseInside = false;
            if (_hoverHost.Length > 0) { _hoverHost = ""; Cursor = Cursors.Default; }
            NotifyLaneChange(cur, next);
            Invalidate();
        }

        private void SelectFirstClickable()
        {
            int hov = HoverIndex();
            if (hov >= 0 && LaneClickable(hov)) { _keyHost = _board.Lanes[hov].Host; return; }
            List<FlowLane> lanes = _board.Lanes;
            for (int i = 0; i < lanes.Count; i++)
                if (LaneClickable(i)) { _keyHost = lanes[i].Host; return; }
        }

        // Прямоугольник полосы в координатах окна — для UIA Bounds и подсветки средствами автоматизации.
        internal Rectangle LaneBounds(int idx)
        {
            List<FlowLane> lanes = _board.Lanes;
            if (idx < 0 || idx >= lanes.Count) return Rectangle.Empty;
            float u = DeviceDpi / 96f;
            if (u < 1f) u = 1f;
            int w = Width, h = Height;
            if (w <= 0 || h <= 0) return Rectangle.Empty;
            int lh = u > 1.01f ? Math.Max(1, (int)Math.Round(h / u)) : h;
            int top = HeaderH + 4;
            int bottom = lh - DockH;
            int region = bottom - top;
            if (region <= 0) return Rectangle.Empty;
            int laneH, gap;
            LaneMetrics(lanes.Count, region, out laneH, out gap);
            int y = top + gap + idx * (laneH + gap);
            int py = u > 1.01f ? (int)Math.Round(y * u) : y;
            int ph = u > 1.01f ? (int)Math.Round(laneH * u) : laneH;
            if (py + ph > h) ph = Math.Max(0, h - py);
            if (ph <= 0) return Rectangle.Empty;
            return new Rectangle(0, py, w, ph);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & (Keys.Control | Keys.Alt)) != 0) return base.IsInputKey(keyData);
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            if ((e.Modifiers & (Keys.Control | Keys.Alt)) != 0) return;
            if (e.KeyCode == Keys.Up) { MoveSelection(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { MoveSelection(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (ActivateSelected()) e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            if (KeyIndex() < 0) SelectFirstClickable();
            NotifyLaneChange(-1, KeyIndex());
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            int i = KeyIndex();
            if (i >= 0 && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, i);
            Invalidate();
        }

        // Наведение пересчитывается по последней позиции курсора: полосы переставляются и исчезают
        // между движениями мыши, а курсор-рука и подсказка должны следовать за строкой под курсором.
        private void UpdateHover()
        {
            int idx = _mouseInside ? LaneAt(_mouseAt.X, _mouseAt.Y) : -1;
            string host = LaneClickable(idx) ? _board.Lanes[idx].Host : "";
            if (host == _hoverHost) return;
            _hoverHost = host;
            Cursor = host.Length > 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mouseAt = e.Location;
            _mouseInside = true;
            UpdateHover();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _mouseInside = false;
            if (_hoverHost.Length == 0) return;
            _hoverHost = "";
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = LaneAt(e.X, e.Y);
            if (!LaneClickable(idx)) return;
            int prev = KeyIndex();
            _keyHost = _board.Lanes[idx].Host;
            NotifyLaneChange(prev, idx);
            ActivateLane(idx);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        private void PlacePower()
        {
            float u = DeviceDpi / 96f;
            if (u < 1f) u = 1f;
            int lh = (int)Math.Round(Height / u);
            int side = (int)Math.Round(50 * u);
            _power.Size = new Size(side, side);
            _power.Location = new Point((int)Math.Round(22 * u), Math.Max(0, (int)Math.Round((lh - DockH + 14) * u)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlacePower();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            PlacePower();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) StartLive(); else StopLive();
        }

        internal void SetStatus(FlowStatus st)
        {
            _status = st ?? new FlowStatus();
            _power.Running = _status.Running;
        }

        /// <summary>Замеры монитора доступности для графика в нижней панели (список не копируется: владелец — форма).</summary>
        internal void SetHistory(List<HealthSample> samples)
        {
            _history = samples;
        }

        internal void RefreshNow(bool preview)
        {
            _previewMode = preview;
            DateTime now = DateTime.UtcNow;
            if (preview)
            {
                if (_board.Lanes.Count == 0) _board.SeedDemo(now);
            }
            else
            {
                string relay = "";
                if (TricksterEngine.HotspotRelayActive)
                {
                    try { relay = TricksterEngine.HotspotRelayLive(); } catch { relay = ""; }
                }
                _board.UpdateRelayLive(relay, now);
                if (TricksterEngine.Running)
                {
                    string direct = "";
                    try { direct = TricksterEngine.HostTrafficSnapshot(); } catch { direct = ""; }
                    _board.UpdateDirectLive(direct, now);
                }
                else
                {
                    _board.ClearDirectSpeed();
                }
            }
            _lastSnap = now;
            SyncKeySelection();
            Invalidate();
        }

        internal void FeedEvent(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_board.Feed(text, DateTime.UtcNow)) Invalidate();
        }

        internal void StartLive()
        {
            if (_previewMode || MainForm.UiPreviewMode) return;
            if (!Visible) return;
            _lastSnap = DateTime.MinValue;
            if (!_timer.Enabled) _timer.Start();
        }

        internal void StopLive()
        {
            if (_timer.Enabled) _timer.Stop();
        }

        private void OnTick()
        {
            if (!Visible || _previewMode || MainForm.UiPreviewMode) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastSnap).TotalMilliseconds >= 300.0)
            {
                _lastSnap = now;
                string relay = "";
                if (TricksterEngine.HotspotRelayActive)
                {
                    try { relay = TricksterEngine.HotspotRelayLive(); } catch { relay = ""; }
                }
                _board.UpdateRelayLive(relay, now);
                if (TricksterEngine.Running)
                {
                    string direct = "";
                    try { direct = TricksterEngine.HostTrafficSnapshot(); } catch { direct = ""; }
                    _board.UpdateDirectLive(direct, now);
                }
                else
                {
                    _board.ClearDirectSpeed();
                }
            }
            _board.Age(now);
            UpdateHover();
            SyncKeySelection();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                if (_frame != null) { _frame.Dispose(); _frame = null; }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int w = Width, h = Height;
            if (w <= 0 || h <= 0) return;
            float u = DeviceDpi / 96f;
            if (u <= 1.01f)
            {
                PaintFlow(e.Graphics, w, h, DateTime.UtcNow);
                return;
            }
            int lw = Math.Max(1, (int)Math.Round(w / u));
            int lh = Math.Max(1, (int)Math.Round(h / u));
            if (_frame == null || _frame.Width != lw || _frame.Height != lh)
            {
                if (_frame != null) _frame.Dispose();
                _frame = new Bitmap(lw, lh);
                _frame.SetResolution(96f, 96f);
            }
            using (Graphics lg = Graphics.FromImage(_frame))
            {
                lg.Clear(Theme.Bg);
                PaintFlow(lg, lw, lh, DateTime.UtcNow);
            }
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(_frame, new Rectangle(0, 0, w, h));
        }

        private static void Txt(Graphics g, string text, Font font, Color color, int x, int y, int w, int h, TextFormatFlags flags)
        {
            Theme.DrawText(g, text, font, color, new Rectangle(x, y, w, h), flags);
        }

        private void PaintFlow(Graphics g, int w, int h, DateTime now)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, 0, 0, w, h);
            PaintHeader(g, w, HeaderH);
            PaintLanes(g, w, HeaderH + 4, h - DockH, now);
            PaintDock(g, w, h, DockH, now);
        }

        private void PaintHeader(Graphics g, int w, int headerH)
        {
            FlowStatus st = _status;
            const TextFormatFlags mid = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            Txt(g, "Поток", FTitle, Theme.Text, 22, 0, 120, headerH, mid);
            int tw = TextRenderer.MeasureText("Поток", FTitle).Width;
            int lx = 22 + tw + 6;
            using (SolidBrush dot = new SolidBrush(st.Running ? Theme.Accent : Theme.Dim))
                g.FillEllipse(dot, lx, headerH / 2f - 3f, 6f, 6f);
            Txt(g, st.Running ? "ДВИЖОК РАБОТАЕТ" : "ДВИЖОК ОСТАНОВЛЕН", FStat, st.Running ? Theme.Accent : Theme.Dim,
                lx + 12, 0, 170, headerH, mid);

            int right = w - 140;
            DrawPairRight(g, "TTL", st.Ttl > 0 ? st.Ttl.ToString() : "TS", ref right, headerH);
            DrawPairRight(g, "ХОСТОВ", st.Hosts.ToString(), ref right, headerH);

            using (Pen p = new Pen(HeaderLine, 1f)) g.DrawLine(p, 0, headerH - 1, w, headerH - 1);
        }

        private static void DrawPairRight(Graphics g, string label, string value, ref int right, int headerH)
        {
            Size lv = TextRenderer.MeasureText(label, FStat);
            Size vv = TextRenderer.MeasureText(value, FStatVal);
            int x = right - lv.Width - 6 - vv.Width;
            Txt(g, label, FStat, StatLabelHi, x, 0, lv.Width + 2, headerH, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Txt(g, value, FStatVal, StatValue, x + lv.Width + 6, 0, vv.Width + 2, headerH, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            right = x - 18;
        }

        private void PaintLanes(Graphics g, int w, int top, int bottom, DateTime now)
        {
            List<FlowLane> lanes = _board.Lanes;
            int n = lanes.Count;
            int key = Focused ? KeyIndex() : -1;
            if (n == 0)
            {
                int cy = (top + bottom) / 2;
                Txt(g, "Потоков пока нет", Theme.Title, Theme.Muted, 0, cy - 34, w, 30,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                Txt(g, "Движок сам подбирает приём для каждого сайта — здесь видно, что он делает прямо сейчас.", Theme.Small, Theme.Dim, 0, cy - 2, w, 22,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                if (Focused && key < 0) PaintListFocus(g, w, top, bottom);
                return;
            }
            int region = bottom - top;
            int laneH, gap;
            LaneMetrics(n, region, out laneH, out gap);
            int y = top + gap;
            int hover = HoverIndex();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) DrawDashed(g, 22, w - 22, y - gap / 2);
                PaintLane(g, w, lanes[i], y, laneH, now, i == hover, i == key);
                y += laneH + gap;
            }
            // Фокус на списке, но выбранной полосы нет (пусто или только «релей»/«напрямую»):
            // рамка вокруг области полос показывает, что клавиатура сейчас здесь.
            if (Focused && key < 0) PaintListFocus(g, w, top, bottom);
        }

        private static void PaintListFocus(Graphics g, int w, int top, int bottom)
        {
            int region = bottom - top;
            if (region <= 8) return;
            Rectangle fr = new Rectangle(2, top + 2, Math.Max(1, w - 4), Math.Max(1, region - 4));
            Theme.Stroke(g, Theme.Alpha(Theme.Accent, 150), fr, 8, 1f);
        }

        private static void DrawDashed(Graphics g, int x1, int x2, int y)
        {
            using (Pen p = new Pen(DashedColor, 1f))
            {
                p.DashStyle = DashStyle.Dash;
                p.DashPattern = new float[] { 4f, 4f };
                g.DrawLine(p, x1, y, x2, y);
            }
        }

        private void PaintLane(Graphics g, int w, FlowLane lane, int y, int h, DateTime now, bool hover, bool focus)
        {
            bool hot = lane.Hot(now);
            bool idle = lane.Idle(now);
            float dimAmt = idle ? 0.45f : 0f;
            if (hover)
            {
                Color hc = Theme.Accent;
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(16, hc.R, hc.G, hc.B))) g.FillRectangle(hb, 0, y, w, h);
            }
            if (focus)
            {
                Color fc = Theme.Accent;
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(12, fc.R, fc.G, fc.B))) g.FillRectangle(fb, 0, y, w, h);
                Rectangle fr = new Rectangle(1, y + 1, Math.Max(1, w - 2), Math.Max(1, h - 2));
                Theme.Stroke(g, Theme.Alpha(fc, 170), fr, 6, 1f);
            }
            if (hot)
            {
                Rectangle bgRect = new Rectangle(0, y, Math.Max(1, (int)(w * 0.62)), h);
                Color ac = Theme.Accent;
                using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(bgRect.X, bgRect.Y, Math.Max(1, bgRect.Width), Math.Max(1, bgRect.Height)),
                    Color.FromArgb(20, ac.R, ac.G, ac.B), Color.FromArgb(0, ac.R, ac.G, ac.B), LinearGradientMode.Horizontal))
                    g.FillRectangle(br, bgRect);
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, y + 8, 2, Math.Max(1, h - 16));
            }
            Color cText = idle ? Theme.Mix(Theme.Text, Theme.Bg, dimAmt) : Theme.Text;
            Color cSub = idle ? Theme.Mix(SubColor, Theme.Bg, dimAmt) : SubColor;

            int cy = y + h / 2;
            int x = 22;
            int hostW = 300;
            int ty = cy - 16;
            const TextFormatFlags ell = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            Txt(g, lane.Host, FHost, cText, x, ty, hostW - 6, 18, ell);
            string sub;
            if (lane.Waiting) sub = "ожидает ответа · 443";
            else if (lane.Relay) sub = "через релей · точка доступа";
            else if (lane.Ip.Length > 0) sub = lane.Ip + " · TLS · 443";
            else sub = "напрямую · TLS · 443";
            Txt(g, sub, FSub, cSub, x, ty + 18, hostW - 6, 14, ell);

            PaintTrick(g, lane, x + hostW + 14, cy, 236, dimAmt);

            int rx = w - 22 - 112;
            int trkX = x + hostW + 14 + 236 + 14;
            int trkW = rx - 14 - trkX;
            if (trkW < 30) trkW = 30;
            PaintTrack(g, lane, trkX, cy, trkW, hot, idle, now);

            Txt(g, FlowFmt.Latency(lane.Ms), FStatVal, idle ? cSub : ValueText, rx, cy - 16, 112, 16,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            string sp = FlowFmt.Speed(lane.SpeedBps);
            if (sp.Length == 0) sp = "—";
            Txt(g, sp, FSub, cSub, rx, cy + 2, 112, 14,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private static Color KindColor(int kind)
        {
            switch (kind)
            {
                case 1: return Theme.Mint;
                case 2: return Theme.Cyan;
                case 3: return Theme.Lavender;
                case 4: return Color.FromArgb(124, 135, 148);
                default: return Theme.Accent;
            }
        }

        private static Size ChipSize(string text)
        {
            Size ts = TextRenderer.MeasureText(text, FChip);
            return new Size(9 + 5 + 5 + ts.Width + 7, 22);
        }

        private void PaintTrick(Graphics g, FlowLane lane, int x, int cy, int width, float dimAmt)
        {
            string trick = lane.Waiting ? "подбираю приём…" : lane.Trick;
            if (trick.Length == 0) trick = "напрямую";
            Color c = KindColor(lane.Kind);
            if (dimAmt > 0f) c = Theme.Mix(c, Theme.Bg, dimAmt);
            string old = lane.Waiting ? "" : lane.OldTrick;
            string tag = lane.Waiting ? "" : lane.Tag;
            Size oldSize = old.Length > 0 ? TextRenderer.MeasureText(old, FSmall) : Size.Empty;
            Size chipSize = ChipSize(trick);
            Size tagSize = tag.Length > 0 ? TextRenderer.MeasureText(tag, FTag) : Size.Empty;
            int arrowW = 14;
            int total = (old.Length > 0 ? oldSize.Width + arrowW : 0) + chipSize.Width + (tag.Length > 0 ? 8 + tagSize.Width : 0);
            if (total > width)
            {
                old = "";
                oldSize = Size.Empty;
            }
            int cx = x;
            if (old.Length > 0)
            {
                int oy = cy - 8;
                Txt(g, old, FSmall, Theme.Mix(OldColor, Theme.Bg, dimAmt), cx, oy, oldSize.Width + 2, 16,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                using (Pen strike = new Pen(Color.FromArgb(255, 122, 122), 1f))
                    g.DrawLine(strike, cx, cy + 1, cx + oldSize.Width - 6, cy + 1);
                Txt(g, "→", FSmall, Theme.Mix(SubColor, Theme.Bg, dimAmt), cx + oldSize.Width, oy, arrowW, 16,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                cx += oldSize.Width + arrowW;
            }
            DrawChip(g, trick, c, cx, cy, chipSize);
            cx += chipSize.Width;
            if (tag.Length > 0)
            {
                Txt(g, tag, FTag, Theme.Mix(Theme.Accent, Theme.Bg, dimAmt), cx + 8, cy - 8, tagSize.Width + 6, 16,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }

        private static void DrawChip(Graphics g, string text, Color c, int x, int cy, Size sz)
        {
            Rectangle r = new Rectangle(x, cy - sz.Height / 2, sz.Width, sz.Height);
            Theme.Fill(g, r, 5, Theme.Alpha(c, 30));
            Theme.Stroke(g, Theme.Alpha(c, 72), r, 5, 1f);
            using (SolidBrush dot = new SolidBrush(c)) g.FillEllipse(dot, r.X + 9, r.Y + sz.Height / 2f - 2.5f, 5f, 5f);
            Txt(g, text, FChip, c, r.X + 18, r.Y, sz.Width - 22, sz.Height,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private void PaintTrack(Graphics g, FlowLane lane, int x, int cy, int w, bool hot, bool idle, DateTime now)
        {
            using (Pen p = new Pen(TrackColor, 1f)) g.DrawLine(p, x, cy, x + w, cy);
            if (idle) return;
            if (lane.SpeedBps < 1024 && !hot) return;
            Color c = KindColor(lane.Kind);
            double period = lane.Period < 1.0 ? 1.0 : lane.Period;
            double t = (now - _animOrigin).TotalSeconds;
            double baseP = (t / period + lane.Phase) % 1.0;
            if (baseP < 0) baseP += 1.0;
            int pulses = hot ? 4 : 3;
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(x - 2, cy - 8, w + 4, 16));
            float thick = hot ? 2f : 1.6f;
            for (int i = 0; i < pulses; i++)
            {
                double p = (baseP + i / (double)pulses) % 1.0;
                int px = x + (int)(p * (w + 110)) - 110;
                int tail = 34;
                int segs = 5;
                int segW = tail / segs;
                for (int k = 0; k < segs; k++)
                {
                    int sx1 = px - tail + k * segW;
                    int sx2 = sx1 + segW;
                    int alpha = 10 + 110 * (k + 1) / segs;
                    using (Pen pen = new Pen(Color.FromArgb(alpha, c), thick)) g.DrawLine(pen, sx1, cy, sx2, cy);
                }
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(50, c))) g.FillEllipse(glow, px - 5f, cy - 5f, 10f, 10f);
                using (SolidBrush head = new SolidBrush(Color.FromArgb(235, c))) g.FillEllipse(head, px - 2.5f, cy - 2.5f, 5f, 5f);
            }
            g.Restore(st);
        }

        private void PaintDock(Graphics g, int w, int h, int dockH, DateTime now)
        {
            int y0 = h - dockH;
            using (SolidBrush b = new SolidBrush(DockBg)) g.FillRectangle(b, 0, y0, w, dockH);
            using (Pen p = new Pen(DockLine, 1f))
            {
                g.DrawLine(p, 0, y0, w, y0);
                g.DrawLine(p, 0, y0 + 78, w, y0 + 78);
                g.DrawLine(p, 0, y0 + 126, w, y0 + 126);
            }
            FlowStatus st = _status;
            // ── строка 1: кнопка питания, состояние движка, показатели ────────────
            int tx = 86;
            int ty = y0 + 24;
            Txt(g, st.Running ? "Движок работает" : "Движок остановлен", FDockTitle, st.Running ? Theme.Text : Theme.Muted,
                tx, ty, 230, 16, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            string sub;
            if (st.Running)
            {
                string net = st.Net ?? "";
                sub = net.Length > 0 ? net + " · " + st.Hosts + " потоков" : "перехват включён · " + st.Hosts + " потоков";
            }
            else sub = "движок не запущен";
            Txt(g, sub, FSub, StatLabelHi, tx, ty + 16, 230, 14,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            using (Pen p = new Pen(Color.FromArgb(26, 33, 42), 1f)) g.DrawLine(p, 340, y0 + 18, 340, y0 + 60);
            int sx = 364;
            string ttlVal = st.Ttl > 0 ? st.Ttl.ToString() : "TS";
            sx = DrawStat(g, sx, y0, "TTL", ttlVal, Theme.Accent);
            string okVal = "—";
            Color okColor = Theme.Muted;
            if (st.OkTargets >= 0)
            {
                okVal = st.OkTargets + "/3";
                okColor = st.OkTargets == 3 ? Theme.Mint : (st.OkTargets == 0 ? Theme.Danger : Theme.Warn);
            }
            sx = DrawStat(g, sx, y0, "ДОСТУПНОСТЬ", okVal, okColor);
            long relaySpeed = 0;
            for (int i = 0; i < _board.Lanes.Count; i++)
                if (_board.Lanes[i].Relay) relaySpeed += _board.Lanes[i].SpeedBps;
            string relayVal = relaySpeed > 0 ? FlowFmt.Speed(relaySpeed) : "—";
            if (relayVal.Length == 0) relayVal = "—";
            sx = DrawStat(g, sx, y0, "ЧЕРЕЗ РЕЛЕЙ", relayVal, Theme.Cyan);
            DrawStat(g, sx, y0, "ОТКАЗЫ", st.Failures.ToString(), st.Failures == 0 ? Theme.Mint : Theme.Danger);

            // ── строка 2: история задержек монитора доступности ──────────────────
            PaintHistory(g, w, y0 + 78);

            // ── строка 3: бегущая строка событий ─────────────────────────────────
            int rowY = y0 + 126;
            string tm = _board.TickerAt == DateTime.MinValue ? "--:--:--" : _board.TickerAt.ToLocalTime().ToString("HH:mm:ss");
            Size tms = TextRenderer.MeasureText(tm, FSmall);
            Txt(g, tm, FSmall, Theme.Accent, 22, rowY, tms.Width + 2, 32,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            int dx = 22 + tms.Width + 6;
            using (SolidBrush dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, dx, rowY + 16 - 2.5f, 5f, 5f);
            string tk = _board.TickerText ?? "";
            if (tk.Length == 0) tk = "ожидание событий движка…";
            Color tkColor = TickerColor;
            int hov = HoverIndex();
            int key = Focused ? KeyIndex() : -1;
            if (key >= 0)
            {
                string fam = _board.Lanes[key].Family;
                if (fam.Length > 0)
                {
                    tk = "↑ ↓ — выбрать строку · Enter — открыть карточку «" + TrickShow.Find(fam).Title + "» в «Приёмах»";
                    tkColor = Theme.Accent;
                }
            }
            else if (hov >= 0)
            {
                string fam = _board.Lanes[hov].Family;
                if (fam.Length > 0)
                {
                    tk = "Клик — открыть карточку «" + TrickShow.Find(fam).Title + "» в «Приёмах»";
                    tkColor = Theme.Accent;
                }
            }
            else if (Focused)
            {
                bool any = false;
                for (int i = 0; i < _board.Lanes.Count; i++)
                    if (LaneClickable(i)) { any = true; break; }
                tk = any ? "↑ ↓ — выбрать строку · Enter — открыть карточку в «Приёмах»"
                         : "строк с приёмом пока нет — подсказки появятся, когда движок подберёт приём";
                tkColor = Theme.Accent;
            }
            int tx2 = dx + 12;
            Txt(g, tk, FSmall, tkColor, tx2, rowY, Math.Max(10, w - tx2 - 22), 32,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        // График истории задержек: dc (янтарный), yt (мятный), go (циан). Отрицательное значение — провал пробы, линия рвётся.
        private void PaintHistory(Graphics g, int w, int top)
        {
            List<HealthSample> all = _history;
            int total = all == null ? 0 : all.Count;
            int from = Math.Max(0, total - HistoryMax);
            int n = total - from;
            Txt(g, "ИСТОРИЯ ЗАДЕРЖЕК (" + n + " проверок)", FStatLabel, StatLabel, 22, top + 5, 290, 14,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (n < 2)
            {
                Txt(g, "пока нет данных — включи мониторинг", FSmall, StatLabelHi, 22, top + 22, 290, 18,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }

            int plotLeft = 320;
            int plotW = w - 22 - plotLeft;
            int plotTop = top + 5;
            int plotH = 38;
            if (plotW < 40) return;
            int plotBottom = plotTop + plotH;
            int maxRaw = 0;
            for (int i = from; i < total; i++)
            {
                HealthSample s = all[i];
                if (s.Dc > maxRaw) maxRaw = s.Dc;
                if (s.Yt > maxRaw) maxRaw = s.Yt;
                if (s.Go > maxRaw) maxRaw = s.Go;
            }
            int maxV = HistoryScaleMs(maxRaw);

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen penDc = new Pen(Theme.Accent, 1.4f))
            using (Pen penYt = new Pen(Theme.Mint, 1.4f))
            using (Pen penGo = new Pen(Theme.Cyan, 1.4f))
            {
                for (int which = 0; which < 3; which++)
                {
                    Pen pen = which == 0 ? penDc : (which == 1 ? penYt : penGo);
                    bool has = false;
                    Point last = Point.Empty;
                    for (int i = from; i < total; i++)
                    {
                        HealthSample s = all[i];
                        int v = which == 0 ? s.Dc : (which == 1 ? s.Yt : s.Go);
                        if (v < 0) { has = false; continue; }
                        int x = plotLeft + (int)((float)plotW * (i - from) / Math.Max(1, n - 1));
                        int y = plotBottom - (int)((float)plotH * Math.Min(v, maxV) / maxV);
                        Point pt = new Point(x, y);
                        if (has) g.DrawLine(pen, last, pt);
                        last = pt; has = true;
                    }
                }
            }
            g.SmoothingMode = old;

            int lx = 22;
            int ly = top + 22;
            lx = DrawLegend(g, lx, ly, "dc", Theme.Accent);
            lx = DrawLegend(g, lx, ly, "yt", Theme.Mint);
            lx = DrawLegend(g, lx, ly, "go", Theme.Cyan);
            Txt(g, "до " + maxV + " мс", FSmall, StatLabelHi, lx + 6, ly, 90, 18,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private static int DrawLegend(Graphics g, int x, int y, string label, Color color)
        {
            using (Pen pen = new Pen(color, 1.6f)) g.DrawLine(pen, x, y + 9, x + 10, y + 9);
            Size sz = TextRenderer.MeasureText(label, FSmall);
            Txt(g, label, FSmall, StatLabelHi, x + 14, y, sz.Width + 2, 18,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            return x + 14 + sz.Width + 10;
        }

        /// <summary>Верхняя граница графика истории задержек: не ниже 180 мс, кратно 60, не выше 3000 мс.</summary>
        internal static int HistoryScaleMs(int maxSampleMs)
        {
            if (maxSampleMs >= 2940) return 3000;
            int m = Math.Max(120, maxSampleMs);
            return Math.Min(3000, ((m / 60) + 1) * 60);
        }

        private static int DrawStat(Graphics g, int x, int y0, string label, string value, Color valueColor)
        {
            Size lv = TextRenderer.MeasureText(label, FStatLabel);
            Size vv = TextRenderer.MeasureText(value, FVal);
            Txt(g, label, FStatLabel, StatLabel, x, y0 + 22, lv.Width + 4, 14,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Txt(g, value, FVal, valueColor, x, y0 + 36, Math.Max(vv.Width, lv.Width) + 6, 20,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            return x + Math.Max(lv.Width, vv.Width) + 28;
        }

        /// <summary>Маскот Trickster: янтарный сквиркл с глазами и улыбкой.</summary>
        internal static void DrawMascot(Graphics g, int x, int y, int s)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(x, y, s, s);
            int rad = (int)Math.Round(s * 0.30);
            using (GraphicsPath p = Theme.Round(r, rad))
            using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(x - 1, y - 1, s + 2, s + 2),
                Color.FromArgb(255, 214, 140), Color.FromArgb(255, 150, 42), 60f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(255, 216, 146), Color.FromArgb(255, 176, 84), Color.FromArgb(255, 148, 40) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                br.InterpolationColors = cb;
                g.FillPath(br, p);
            }
            using (SolidBrush eye = new SolidBrush(Color.FromArgb(26, 18, 6)))
            {
                float ew = s * 0.15f, eh = s * 0.24f;
                g.FillEllipse(eye, x + s * 0.28f - ew / 2f, y + s * 0.40f - eh / 2f, ew, eh);
                g.FillEllipse(eye, x + s * 0.72f - ew / 2f, y + s * 0.40f - eh / 2f, ew, eh);
            }
            using (Pen smile = new Pen(Color.FromArgb(26, 18, 6), Math.Max(1.4f, s * 0.055f)))
            {
                smile.StartCap = LineCap.Round;
                smile.EndCap = LineCap.Round;
                g.DrawArc(smile, x + s * 0.31f, y + s * 0.44f, s * 0.38f, s * 0.34f, 25f, 130f);
            }
            g.SmoothingMode = old;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new FlowAccessibleObject(this);
        }

        // Полосы «Потока» нарисованы вручную, поэтому для средств автоматизации и экранного диктора
        // они отдаются как дочерние элементы списка: имя — хост и приём, действие «Открыть» — карточка в «Приёмах».
        private sealed class FlowAccessibleObject : Control.ControlAccessibleObject
        {
            private readonly FlowView _view;

            internal FlowAccessibleObject(FlowView view) : base(view)
            {
                _view = view;
            }

            private int LaneCount { get { return _view._board.Lanes.Count; } }

            // Полосы виртуальные (рисуются вручную), а кнопка питания — настоящий дочерний контрол.
            // Отдаём и то, и другое: иначе кнопка пропадает из дерева автоматизации.
            public override int GetChildCount()
            {
                return LaneCount + (_view.Power != null ? 1 : 0);
            }

            public override AccessibleObject GetChild(int index)
            {
                if (index >= 0 && index < LaneCount)
                    return new FlowLaneAccessibleObject(_view, this, _view._board.Lanes[index].Host);
                if (_view.Power != null && index == LaneCount) return _view.Power.AccessibilityObject;
                return null;
            }

            public override AccessibleObject Navigate(AccessibleNavigation navdir)
            {
                if (navdir == AccessibleNavigation.FirstChild)
                    return GetChildCount() > 0 ? GetChild(0) : null;
                if (navdir == AccessibleNavigation.LastChild)
                    return GetChildCount() > 0 ? GetChild(GetChildCount() - 1) : null;
                return base.Navigate(navdir);
            }

            public override AccessibleObject GetFocused()
            {
                if (_view.Power != null && _view.Power.Focused) return _view.Power.AccessibilityObject;
                if (!_view.Focused) return null;
                int i = _view.KeyIndex();
                return i >= 0 ? GetChild(i) : null;
            }

            public override AccessibleObject GetSelected()
            {
                int i = _view.KeyIndex();
                return i >= 0 ? GetChild(i) : null;
            }
        }

        private sealed class FlowLaneAccessibleObject : AccessibleObject
        {
            private readonly FlowView _view;
            private readonly AccessibleObject _parent;
            private readonly string _host;

            internal FlowLaneAccessibleObject(FlowView view, AccessibleObject parent, string host)
            {
                _view = view;
                _parent = parent;
                _host = host;
            }

            private int Index()
            {
                List<FlowLane> lanes = _view._board.Lanes;
                for (int i = 0; i < lanes.Count; i++)
                    if (string.Equals(lanes[i].Host, _host, StringComparison.OrdinalIgnoreCase)) return i;
                return -1;
            }

            public override AccessibleObject Parent { get { return _parent; } }
            public override AccessibleRole Role { get { return AccessibleRole.ListItem; } }

            public override string Name
            {
                get
                {
                    int i = Index();
                    if (i < 0) return _host;
                    FlowLane lane = _view._board.Lanes[i];
                    string trick = lane.Waiting ? "подбираю приём…" : lane.Trick;
                    if (trick.Length == 0) trick = "напрямую";
                    return lane.Host + " — " + trick;
                }
            }

            public override string DefaultAction
            {
                get { return _view.LaneClickable(Index()) ? "Открыть" : ""; }
            }

            public override string Help
            {
                get
                {
                    int i = Index();
                    if (i < 0 || !_view.LaneClickable(i)) return "";
                    FlowLane lane = _view._board.Lanes[i];
                    return "Открыть карточку «" + TrickShow.Find(lane.Family).Title + "» в «Приёмах»";
                }
            }

            public override AccessibleStates State
            {
                get
                {
                    int i = Index();
                    if (i < 0) return AccessibleStates.Unavailable;
                    if (!_view.LaneClickable(i)) return AccessibleStates.None;
                    AccessibleStates st = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    bool sel = string.Equals(_view._keyHost, _host, StringComparison.OrdinalIgnoreCase);
                    if (sel) st |= AccessibleStates.Selected;
                    if (sel && _view.Focused) st |= AccessibleStates.Focused;
                    return st;
                }
            }

            public override Rectangle Bounds
            {
                get
                {
                    int i = Index();
                    if (i < 0) return Rectangle.Empty;
                    Rectangle local = _view.LaneBounds(i);
                    if (local.Width <= 0 || local.Height <= 0) return Rectangle.Empty;
                    return _view.IsHandleCreated ? _view.RectangleToScreen(local) : local;
                }
            }

            public override AccessibleObject Navigate(AccessibleNavigation navdir)
            {
                int i = Index();
                if (i < 0) return null;
                int count = _parent.GetChildCount();
                switch (navdir)
                {
                    case AccessibleNavigation.Next:
                    case AccessibleNavigation.Down:
                        return i + 1 < count ? _parent.GetChild(i + 1) : null;
                    case AccessibleNavigation.Previous:
                    case AccessibleNavigation.Up:
                        return i > 0 ? _parent.GetChild(i - 1) : null;
                    case AccessibleNavigation.FirstChild:
                    case AccessibleNavigation.LastChild:
                        return null;
                }
                return base.Navigate(navdir);
            }

            // IAccessible::accSelect: выбор строки и/или перевод фокуса на список.
            public override void Select(AccessibleSelection flags)
            {
                if ((flags & AccessibleSelection.RemoveSelection) != 0
                    && (flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) == 0)
                {
                    _view.ClearLaneSelection(_host);
                    return;
                }
                if ((flags & (AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
                {
                    _view.FocusLane(_host);
                    return;
                }
                base.Select(flags);
            }

            public override void DoDefaultAction()
            {
                _view.ActivateHost(_host);
            }
        }
    }
}

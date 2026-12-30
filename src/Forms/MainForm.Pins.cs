using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        // ------------------------------------------------- закрепление адресов

        /// <summary>Переписать doh-pins.txt. Комментарии-подсказки сохраняем, записи — по порядку доменов.</summary>
        private void SaveDohPins(Dictionary<string, List<string>> pins)
        {
            StringBuilder t = new StringBuilder();
            t.AppendLine("# Запасные адреса для hosts: домен=адрес1,адрес2");
            t.AppendLine("# Нужны, когда провайдер режет по IP единственный адрес из DoH (SNI-трюки тут не помогают).");
            t.AppendLine("# Каждый адрес проверяется TLS-пробой на 443 — мёртвые не применяются, так что список можно держать с запасом.");
            List<string> keys = new List<string>(pins.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string k in keys)
            {
                if (pins[k] == null || pins[k].Count == 0) continue;
                t.AppendLine(k + "=" + string.Join(",", pins[k].ToArray()));
            }
            File.WriteAllText(DohPinsPath, t.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Добавить домен в doh-hosts.txt, если его там нет.</summary>
        private void EnsureDohHost(string domain)
        {
            try
            {
                if (!File.Exists(DohHostsPath)) return;
                foreach (string line in File.ReadAllLines(DohHostsPath, Encoding.UTF8))
                    if (string.Equals(line.Trim(), domain, StringComparison.OrdinalIgnoreCase)) return;
                File.AppendAllText(DohHostsPath, domain + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>Адреса домена: сначала ответы DoH, потом системный резолвер.</summary>
        private List<string> AddressesOf(string domain)
        {
            List<string> list = new List<string>();
            try
            {
                string[] ips = Doh.Resolve(domain);
                if (ips != null) foreach (string ip in ips) if (!list.Contains(ip)) list.Add(ip);
            }
            catch { }
            // системный резолвер добавляем всегда: DoH и обычный DNS отдают разные наборы,
            // и мёртвый набор из DoH — частая причина «ни один адрес не отвечает»
            try
            {
                foreach (IPAddress a in (TricksterEngine.ResolveHostDirect(domain, 3000) ?? new IPAddress[0]))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !list.Contains(a.ToString()))
                        list.Add(a.ToString());
            }
            catch { }
            return list;
        }

        /// <summary>Закрепить за доменом только живые адреса. Возвращает отчёт для журнала.</summary>
        private string PinDomain(string domain, bool appendToPins)
        {
            lock (_dohGate)
            {
            List<string> candidates = AddressesOf(domain);
            if (candidates.Count == 0) return domain + ": адреса не получены (DNS молчит)";
            List<string> alive = Doh.AliveIps(candidates.ToArray(), 443, 1200, 4, domain);
            if (alive.Count == 0) return domain + ": ни один адрес не отвечает по TLS 443 — " + string.Join(", ", candidates.ToArray()) + ". DoH часто отдаёт мёртвый набор; повтори через минуту или проверь, что домен вообще жив.";

            Dictionary<string, List<string>> pins = LoadDohPins();
            pins[domain] = alive;
            SaveDohPins(pins);
            if (appendToPins) EnsureDohHost(domain);
            ApplyDohHosts(DohHostsWanted);

            string dead = "";
            if (alive.Count < candidates.Count)
            {
                List<string> bad = new List<string>();
                foreach (string ip in candidates) if (!alive.Contains(ip)) bad.Add(ip);
                dead = " · мертвы: " + string.Join(", ", bad.ToArray());
            }
            return domain + ": закреплён " + string.Join(", ", alive.ToArray()) + dead;
            }
        }

        /// <summary>Убрать из doh-pins.txt адреса, которые больше не отвечают.
        /// Домен, где ни один адрес не ответил (офлайн, движок не поднялся), не трогаем:
        /// одна неудачная серия проб не должна сносить последние известные рабочие адреса.</summary>
        private string PruneDeadPins(bool applyHosts)
        {
            lock (_dohGate)
            {
            if (applyHosts && !DohHostsWanted) return "DNS выключен — закрепы не трогаю";
            Dictionary<string, List<string>> pins = LoadDohPins();
            if (pins.Count == 0) return "закреплённых адресов нет";
            int removedIps = 0;
            List<string> silent = new List<string>();
            List<string> keys = new List<string>(pins.Keys);
            foreach (string host in keys)
            {
                List<string> alive = Doh.AliveIps(pins[host].ToArray(), 443, 1200, 4, host);
                if (alive.Count == 0)
                {
                    silent.Add(host);
                    continue;
                }
                if (alive.Count != pins[host].Count)
                {
                    removedIps += pins[host].Count - alive.Count;
                    pins[host] = alive;
                }
            }
            if (removedIps == 0 && silent.Count == 0) return "закрепы в порядке: " + pins.Count + " домен(ов)";
            string msg = "закрепы: убрано мёртвых адресов " + removedIps;
            if (silent.Count > 0) msg += ", без ответа (оставлены как есть) " + silent.Count + " (" + string.Join(", ", silent.ToArray()) + ")";
            if (removedIps == 0) return msg;
            SaveDohPins(pins);
            if (applyHosts) ApplyDohHosts(DohHostsWanted);
            return msg;
            }
        }

        /// <summary>Диалог «закрепить рабочий адрес»: домен → проверка → запись в doh-pins.txt.</summary>
        private void ShowPinDialog()
        {
            Form dlg = new Form();
            dlg.Text = "Закрепить рабочий адрес";
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.AutoSize = false;
            dlg.AutoScaleMode = AutoScaleMode.Dpi;
            dlg.AutoScaleDimensions = new SizeF(96f, 96f);   // размеры ниже — в логических пикселях
            dlg.ClientSize = new Size(420, 210);
            dlg.BackColor = Theme.Bg;
            dlg.ForeColor = Theme.Text;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.ShowInTaskbar = false;

            Label head = Ui.Label("Домен (например animeon.cc)", Theme.Muted, Theme.Small, new Point(16, 14), new Size(388, 18));
            dlg.Controls.Add(head);

            DarkInput box = new DarkInput("");
            box.AccessibleName = "Домен для закрепления IP";
            box.Location = new Point(16, 36);
            box.Size = new Size(388, 32);
            dlg.Controls.Add(box);

            Label state = Ui.Label("Проверю все A-записи TLS-пробой на 443 и закреплю только живые.", Theme.Muted, Theme.Small, new Point(16, 80), new Size(388, 52));
            state.AutoSize = false;
            dlg.Controls.Add(state);

            AccentButton run = new AccentButton("Проверить и закрепить") { Primary = true, Location = new Point(16, 150), Size = new Size(220, 32) };
            AccentButton close = new AccentButton("Закрыть") { Location = new Point(250, 150), Size = new Size(100, 32) };
            close.Click += delegate { dlg.Close(); };
            dlg.Controls.Add(run);
            dlg.Controls.Add(close);

            run.Click += delegate
            {
                string host = (box.Value ?? "").Trim().ToLowerInvariant();
                if (host.Length == 0 || host.IndexOf(' ') >= 0 || host.IndexOf('/') >= 0)
                {
                    state.Text = "Нужен домен без http:// и слэшей, например animeon.cc";
                    state.ForeColor = Theme.Warn;
                    return;
                }
                run.Enabled = false;
                state.Text = "Проверяю " + host + "…";
                state.ForeColor = Theme.Muted;
                Task.Factory.StartNew(delegate
                {
                    string report = PinDomain(host, true);
                    MethodInvoker ui = delegate
                    {
                        state.Text = report;
                        state.ForeColor = report.IndexOf("закреплён", StringComparison.Ordinal) >= 0 ? Theme.Ok : Theme.Warn;
                        run.Enabled = true;
                    };
                    try { BeginInvoke(ui); } catch { }
                });
            };
            dlg.ShowDialog(this);
        }
    }
}

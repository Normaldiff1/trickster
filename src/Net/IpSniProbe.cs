using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;

namespace Trickster
{
    // ------------------------------------------------------------ активная проба «IP или SNI»
    //
    // Пассивные счётчики движка не различают блокировку по адресу и блокировку по имени из
    // ClientHello. Разница видна только активным контрольным запросом:
    //   • TCP до адресов хоста вообще не открывается, а до нейтрального адреса открывается
    //     → похоже на блокировку по IP;
    //   • TCP открывается, а TLS рвётся/виснет, тогда как контрольный TLS к другому адресу
    //     проходит → сбой TLS после успешного TCP, и НЕ доказательство блокировки по SNI.
    // Контроль меняет и адрес, и имя сразу, поэтому приписать сбой именно имени нельзя: нужен
    // парный контроль на том же адресе с другим SNI, а его здесь нет. Вердикт поэтому говорит
    // «причина не установлена», а не «блокировка по SNI».
    // Проба НИЧЕГО не меняет: ни настройки, ни списки, ни стратегии. Это только наблюдение,
    // и по одному замеру вердикт остаётся предположением, а не доказательством.
    //
    // Отдельный класс нужен ради офлайн-проверки: Classify — чистая функция от чисел,
    // её гоняет --selftest без сети.

    internal sealed class ProbeHop
    {
        public string Ip = "";
        public bool TcpOk;
        public long TcpMs;
        public string TcpError = "";
        public int TcpFailureKind;       // 0=успех/нет данных, 1=таймаут, 2=RST, 3=прочее
        public bool TlsOk;
        public long TlsMs;
        public string TlsError = "";
        public int TlsFailureKind;       // 0=успех, 1=таймаут, 2=RST, 3=прочее
        public bool TlsCertProblem;
    }

    internal sealed class ProbeResult
    {
        public string Host = "";
        public bool ControlTcpOk;
        public long ControlTcpMs;
        public string ControlTcpError = "";
        public bool ControlTlsOk;
        public string ControlTlsError = "";
        public readonly List<ProbeHop> Hops = new List<ProbeHop>();
        public string Verdict = "";
        public string Detail = "";
    }

    internal static class IpSniProbe
    {
        // Нейтральные адреса: проверяют, что TCP/TLS как класс не заблокированы у провайдера.
        private const string ControlIp = "1.1.1.1";
        private const string ControlSni = "one.one.one.one";
        private const int TcpTimeoutMs = 4000;
        private const int TlsTimeoutMs = 6000;
        private const int MaxHops = 3;

        /// <summary>Один контрольный заход: TCP 443 и, если нужен, TLS с указанным SNI.</summary>
        public static ProbeHop ProbeOne(string ip, string sni, bool tls, CancellationToken ct)
        {
            ProbeHop h = new ProbeHop();
            h.Ip = ip;
            if (ct.IsCancellationRequested) { h.TcpError = "отменено"; h.TcpFailureKind = 4; return h; }
            System.Net.Sockets.TcpClient tcp = new System.Net.Sockets.TcpClient();
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                Task t = tcp.ConnectAsync(ip, 443);
                int state = WaitSlice(t, TcpTimeoutMs, ct);
                sw.Stop();
                h.TcpMs = sw.ElapsedMilliseconds;
                if (state == 2)
                {
                    h.TcpError = "отменено";
                    h.TcpFailureKind = 4;
                    try { tcp.Close(); } catch { }
                    return h;
                }
                if (state == 1)
                {
                    h.TcpError = "таймаут " + h.TcpMs + " мс";
                    h.TcpFailureKind = 1;
                    try { tcp.Close(); } catch { }
                    return h;
                }
                h.TcpOk = true;
            }
            catch (Exception ex)
            {
                sw.Stop();
                h.TcpMs = sw.ElapsedMilliseconds;
                h.TcpError = Describe(ex, h.TcpMs);
                h.TcpFailureKind = FailureKind(ex);
                try { tcp.Close(); } catch { }
                return h;
            }

            if (tls)
            {
                SslStream ssl = null;
                try
                {
                    // Проверку сертификата оставляем включённой: без неё молчаливый MITM
                    // выглядел бы как «TLS проходит», и проба врала бы в сторону «блокировки нет».
                    ssl = new SslStream(tcp.GetStream(), false);
                    SslProtocols protos = SslProtocols.Tls12;
                    try { protos = (SslProtocols)((int)protos | 12288); } catch { }
                    Stopwatch sw2 = Stopwatch.StartNew();
                    Task t2 = ssl.AuthenticateAsClientAsync(sni, null, protos, false);
                    int state2 = WaitSlice(t2, TlsTimeoutMs, ct);
                    sw2.Stop();
                    if (state2 == 2)
                    {
                        h.TlsError = "отменено";
                        h.TlsFailureKind = 4;
                    }
                    else if (state2 == 1)
                    {
                        h.TlsError = "таймаут " + sw2.ElapsedMilliseconds + " мс";
                        h.TlsFailureKind = 1;
                    }
                    else
                    {
                        h.TlsOk = true;
                        h.TlsMs = sw2.ElapsedMilliseconds;
                    }
                }
                catch (Exception ex)
                {
                    h.TlsError = Describe(ex, 0);
                    h.TlsFailureKind = FailureKind(ex);
                    // Ошибку проверки сертификата узнаём независимо от сокетного кода: иначе
                    // TLS-инспекция с RST внутри выглядела бы как «просто сброс» и MITM терялся.
                    if (IsPolicyError(ex)) { h.TlsCertProblem = true; h.TlsFailureKind = 3; }
                }
                finally
                {
                    // После таймаута/сбоя graceful Close ждёт close_notify и может выйти за лимит,
                    // поэтому сначала рвём транспорт, и только потом закрываем SslStream.
                    if (ssl != null) { try { tcp.Client.Close(); } catch { } }
                    if (ssl != null) { try { ssl.Close(); } catch { } }
                }
            }
            try { tcp.Close(); } catch { }
            return h;
        }

        /// <summary>
        /// Ожидание задачи с отменой и таймаутом. Task.Wait(мс) не реагирует на отмену, поэтому
        /// ждём короткими шагами: 0 — задача успешно завершилась, 1 — таймаут, 2 — отменено.
        /// Завершившаяся с ошибкой задача успехом НЕ считается: исключение пробрасывается.
        /// </summary>
        private static int WaitSlice(Task t, int timeoutMs, CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                if (ct.IsCancellationRequested) return 2;
                long left = timeoutMs - sw.ElapsedMilliseconds;
                if (left <= 0)
                {
                    // Задача могла успеть завершиться за последний срез — тогда решает её исход,
                    // а не срок: иначе упавший connect выдал бы «TCP открылся».
                    if (t.IsCompleted) { t.GetAwaiter().GetResult(); return 0; }
                    return 1;
                }
                int slice = (int)Math.Min(200, left);
                if (t.Wait(slice)) return 0;
            }
        }

        /// <summary>Таймаут, сброс и «прочее» — разные вещи; путать их значит врать в вердикте.</summary>
        public static int FailureKind(Exception ex)
        {
            // 1=timeout, 2=ConnectionReset, 3=прочая ошибка. Извлекаем тип из
            // SocketException до построения локализованного текста журнала.
            Exception e = ex;
            while (e != null)
            {
                if (e is TimeoutException) return 1;
                System.Net.Sockets.SocketException se = e as System.Net.Sockets.SocketException;
                if (se != null)
                {
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.TimedOut) return 1;
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionReset) return 2;
                }
                e = e.InnerException;
            }
            return 3;
        }

        /// <summary>Сама проба: активные TCP/TLS-запросы к адресам хоста и к нейтральному адресу.</summary>
        public static ProbeResult Run(string host, string[] ips, CancellationToken ct)
        {
            ProbeResult r = new ProbeResult();
            r.Host = host;

            ProbeHop ctl = ProbeOne(ControlIp, ControlSni, true, ct);
            r.ControlTcpOk = ctl.TcpOk;
            r.ControlTcpMs = ctl.TcpMs;
            r.ControlTcpError = ctl.TcpError;
            r.ControlTlsOk = ctl.TlsOk;
            r.ControlTlsError = ctl.TlsError;
            if (ctl.TcpFailureKind == 4)
            {
                r.Verdict = "проба отменена";
                r.Detail = "проба остановлена до проверки адресов хоста";
                return r;
            }

            int take = 0;
            if (ips != null) take = Math.Min(ips.Length, MaxHops);
            for (int i = 0; i < take; i++)
            {
                if (ct.IsCancellationRequested) break;
                if (string.IsNullOrEmpty(ips[i])) continue;
                r.Hops.Add(ProbeOne(ips[i], host, true, ct));
            }
            if (ct.IsCancellationRequested)
            {
                r.Verdict = "проба отменена";
                r.Detail = "проверено адресов: " + r.Hops.Count + " из " + take + "; результат неполный и вердикта не даёт";
                return r;
            }

            int tcpOk = 0, tcpTimeout = 0, tcpReset = 0, tcpUnknown = 0;
            int tlsOk = 0, tlsTimeout = 0, tlsReset = 0, tlsUnknown = 0, tlsCert = 0;
            foreach (ProbeHop h in r.Hops)
            {
                if (h.TcpOk) tcpOk++;
                else if (h.TcpFailureKind == 1) tcpTimeout++;
                else if (h.TcpFailureKind == 2) tcpReset++;
                else if (h.TcpFailureKind == 3) tcpUnknown++;
                if (!h.TcpOk) continue;
                if (h.TlsOk) tlsOk++;
                else if (h.TlsFailureKind == 1) tlsTimeout++;
                else if (h.TlsFailureKind == 2) tlsReset++;
                else if (h.TlsFailureKind == 3) { if (h.TlsCertProblem) tlsCert++; else tlsUnknown++; }
            }

            ProbeHop[] hops = r.Hops.ToArray();
            r.Verdict = Classify(r.ControlTcpOk, r.ControlTlsOk, hops.Length,
                tcpOk, tcpTimeout, tcpReset, tcpUnknown, tlsOk, tlsTimeout, tlsReset, tlsUnknown, tlsCert);
            r.Detail = "адресов проверено " + hops.Length +
                " · TCP открылся " + tcpOk + " (таймаут " + tcpTimeout + ", сброс " + tcpReset + ", прочее " + tcpUnknown + ")" +
                " · TLS прошёл " + tlsOk + " (таймаут " + tlsTimeout + ", сброс " + tlsReset +
                ", сертификат " + tlsCert + ", прочее " + tlsUnknown + ")";
            return r;
        }

        /// <summary>
        /// Чистая классификация по числам (без сети). Вынесена отдельно, чтобы --selftest
        /// проверял её без единого пакета в сеть. Неизвестные ошибки (отказ соединения, нет
        /// маршрута) НЕ считаются сбросом: иначе вердикт «блокировка» получался бы из мусора.
        /// </summary>
        public static string Classify(bool controlTcpOk, bool controlTlsOk, int hops,
            int tcpOk, int tcpTimeout, int tcpReset, int tcpUnknown,
            int tlsOk, int tlsTimeout, int tlsReset, int tlsUnknown, int tlsCert)
        {
            if (hops <= 0) return "DNS не отдал адресов — пробовать нечего";
            if (!controlTcpOk) return "нет базового TCP к нейтральному адресу — сеть недоступна, вердикт невозможен";
            if (!controlTlsOk) return "контрольный TLS к нейтральному адресу не проходит — вердикт невозможен";
            if (tlsOk > 0)
            {
                // Сначала противоречие: если часть TLS-заходов провалилась, «блокировки не видно»
                // говорить нельзя даже при tlsOk < hops — иначе проверка ниже перехватит случай.
                if (tlsCert > 0 || tlsUnknown > 0 || tlsReset > 0 || tlsTimeout > 0)
                    return "недостаточно данных: TLS прошёл не на всех адресах, результаты противоречивы";
                if (tlsOk < hops) return "недостаточно данных: TLS проходит не на всех проверенных адресах";
                return "блокировки не видно: TCP и TLS проходят по проверенным адресам";
            }
            if ((tcpReset > 0 || tcpTimeout > 0 || tcpUnknown > 0) && tcpOk > 0)
                return "недостаточно данных: TCP до адресов хоста ведёт себя по-разному";
            if (tcpOk <= 0)
            {
                if (tcpUnknown > 0) return "недостаточно данных: TCP падает с ошибкой, не похожей на дроп или сброс";
                if (tcpTimeout > 0 && tcpReset > 0) return "недостаточно данных: TCP частью в таймаут, частью в сброс";
                if (tcpReset > 0) return "похоже на блокировку по IP: TCP сбрасывается до TLS, базовый TCP работает";
                if (tcpTimeout > 0) return "похоже на блокировку по IP: TCP до адресов хоста не открывается (таймаут), базовый TCP работает";
                return "недостаточно данных: нет наблюдений, достаточных для вывода по IP";
            }
            if (tlsCert > 0) return "недостаточно данных: ошибка проверки сертификата; возможны MITM / TLS-инспекция, имя хоста или локальная причина";
            if (tlsUnknown > 0) return "недостаточно данных: TLS падает с ошибкой, не похожей на дроп или сброс";
            if (tlsReset > 0 && tlsTimeout > 0) return "недостаточно данных: TLS частью в таймаут, частью в сброс";
            if (tlsReset > 0) return "TLS рвётся после успешного TCP; причина (включая фильтрацию имени в TLS) не установлена — нужен повтор";
            if (tlsTimeout > 0) return "TLS виснет после успешного TCP; причина (включая фильтрацию имени в TLS) не установлена — нужен повтор";
            return "недостаточно данных: TCP открывается, TLS не завершился по неизвестной причине";
        }

        private static bool IsPolicyError(Exception ex)
        {
            Exception e = ex;
            while (e != null)
            {
                System.Security.Authentication.AuthenticationException ae = e as System.Security.Authentication.AuthenticationException;
                if (ae != null && ae.InnerException is System.IO.IOException) return true;
                e = e.InnerException;
            }
            return false;
        }

        private static string Describe(Exception ex, long ms)
        {
            Exception e = ex;
            while (e != null)
            {
                if (e is TimeoutException) return "таймаут " + ms + " мс";
                System.Net.Sockets.SocketException se = e as System.Net.Sockets.SocketException;
                if (se != null)
                {
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionReset) return "сброс (RST)";
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.TimedOut) return "таймаут";
                    if (se.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionRefused) return "отказ соединения";
                    return se.SocketErrorCode.ToString();
                }
                e = e.InnerException;
            }
            Exception last = ex;
            while (last.InnerException != null) last = last.InnerException;
            string msg = last.Message ?? "";
            if (msg.Length > 60) msg = msg.Substring(0, 60);
            return msg;
        }
    }
}

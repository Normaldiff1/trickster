using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Trickster
{
	// Точка доступа Windows: слой FORWARD не может блокировать оригиналы телефона
	// (NAT не даёт WinDivert'у это делать — HANDOVER §18.42). Поэтому телефон
	// заворачивается на ноутбук:
	//  1) DNS-запросы телефона к 192.168.137.1:53 ловим на layer-0 inbound;
	//     для целевых доменов отвечаем сами (A = 192.168.137.1), запрос не
	//     пропускаем; остальные запросы пропускаем как есть;
	//  2) TCP-релей на :443 принимает соединение телефона, читает SNI из
	//     ClientHello, соединяется с настоящим сервером от имени ноутбука (тут
	//     работает обычный Трикстер — приём применяется к потоку ноутбука) и
	//     переливает байты в обе стороны. TLS остаётся сквозным (сертификат
	//     настоящего сервера), QUIC на 192.168.137.1:443 не отвечает и
	//     приложение откатывается на TCP.
	internal static partial class TricksterEngine
	{
		private const string RelayDnsFilter = "inbound and not loopback and udp and udp.DstPort == 53 and ip.DstAddr == 192.168.137.1 and ip.SrcAddr >= 192.168.137.2 and ip.SrcAddr <= 192.168.137.254";

		private const string RelayFirewallRule = "Trickster hotspot relay";

		private const int RelayPort = 443;

		// Подъём точки доступа Windows (Mobile Hotspot / Wi-Fi Direct) через WinRT:
		// в .NET Framework 4.8 проще вызвать Windows PowerShell 5.1, чем тащить
		// WinMD-ссылки в csc. Скрипт без двойных кавычек — безопасно для -Command.
		private const string HotspotStartScript = "$ErrorActionPreference='Stop'; try { [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]::DisableNoConnectionsTimeout() } catch {}; $p=[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]::GetInternetConnectionProfile(); if($null -eq $p){ exit 2 }; $m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]::CreateFromConnectionProfile($p); if($null -eq $m){ exit 3 }; if(([int]$m.TetheringOperationalState) -eq 1){ exit 5 }; $null=$m.StartTetheringAsync(); for($i=0;$i -lt 20;$i++){ Start-Sleep -Milliseconds 500; if(([int]$m.TetheringOperationalState) -eq 1){ exit 0 } }; exit 4";

		private static volatile bool RelayOn;

		private static IntPtr _relayDnsHandle = IntPtr.Zero;

		private static TcpListener _relayListener;

		private static Thread _relayDnsThread;

		private static Thread _relayAcceptThread;

		private static Thread _relayWatchThread;

		private static readonly object RelayLock = new object();

		// Переключение приёма по хосту из релея: проверка «приём тот же» и Failover — под одним замком,
		// чтобы два параллельных соединения одного хоста не продвинули приём дважды.
		private static readonly object RelayFailLock = new object();

		// Локальные порты исходящих соединений релея: по ним StreamConfirm/AckWatch узнают поток релея
		// и не пишут его исход в рейтинг второй раз (владелец учёта — HandleRelayClient).
		private static readonly object RelayPortLock = new object();

		private static readonly Dictionary<int, int> RelayLocalPorts = new Dictionary<int, int>();

		private static void RelayMarkLocalPort(int port)
		{
			lock (RelayPortLock)
			{
				int c;
				RelayLocalPorts.TryGetValue(port, out c);
				RelayLocalPorts[port] = c + 1;
			}
		}

		private static void RelayUnmarkLocalPort(int port)
		{
			lock (RelayPortLock)
			{
				int c;
				if (!RelayLocalPorts.TryGetValue(port, out c)) return;
				if (c <= 1) RelayLocalPorts.Remove(port);
				else RelayLocalPorts[port] = c - 1;
			}
		}

		internal static bool IsRelayLocalPort(int port)
		{
			if (port <= 0) return false;
			lock (RelayPortLock)
			{
				return RelayLocalPorts.ContainsKey(port);
			}
		}

		// Снять отметку порта у соединения (порт обнуляется, чтобы finally не снял его повторно).
		private static void RelayDropLocalPort(ref int port)
		{
			if (port <= 0) return;
			RelayUnmarkLocalPort(port);
			port = -1;
		}

		private static volatile string _relayLastError;

		private static long _relayDnsRedirected;

		private static long _relayAccepted;

		private static long _relayConnected;

		private static long _relayRetries;

		private static long _relayTtfbSum;

		private static long _relayTtfbCount;

		private static long _relayHotspotStarted;

		private static DateTime _relayHotspotNextTry;

		private static int _relayHotspotFailLogged = -999;

		// Активный дочерний PowerShell автоподъёма точки доступа: Stop гасит его, чтобы точка
		// доступа не включилась уже после остановки движка.
		private static Process _relayHotspotProc;
		private static int _relayHotspotGen;

		private static readonly Dictionary<string, RelayCacheEntry> RelayHosts = new Dictionary<string, RelayCacheEntry>(StringComparer.OrdinalIgnoreCase);

		private static readonly HashSet<string> RelayLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		// 2.31.11: кэш альтернативных адресов хоста на 300 с: гонка IP стартует сразу, без DNS на каждом соединении.
		private static readonly Dictionary<string, RelayAltEntry> RelayAltCache = new Dictionary<string, RelayAltEntry>(StringComparer.OrdinalIgnoreCase);

		private static readonly List<TcpClient> RelayClients = new List<TcpClient>();

		// 2.31.13: отдельный пул сокетов локального релея (пилот LocalRelay) — его остановка не рвёт соединения точки доступа и наоборот.
		private static readonly List<TcpClient> LocalRelayClients = new List<TcpClient>();

		// Установленные соединения релея для живой панели «Поток» (меняется под тем же замком RelayClients).
		private static readonly List<RelayConn> RelayLive = new List<RelayConn>();
		// Список живых соединений общий для релея точки доступа и локального релея: один замок на всех.
		private static readonly object RelayLiveLock = new object();

		private static void RelayLiveAdd(RelayConn conn)
		{
			lock (RelayLiveLock)
			{
				RelayLive.Add(conn);
			}
		}

		private static void RelayLiveRemove(RelayConn conn)
		{
			lock (RelayLiveLock)
			{
				RelayLive.Remove(conn);
			}
		}

		private static int _relayActive;

		private static long _relayToClient;

		// Владелец выключил точку доступа тумблером: сторож релея её не поднимает и релей не запускает,
		// пока он не включит точку снова. Сбрасывается включением тумблера, быстрой настройкой или
		// обнаружением, что точка уже включена (её подняли в обход тумблера, например в параметрах Windows).
		internal static volatile bool HotspotUserOff;

		private static int _hotspotUserOffSeen;

		private sealed class RelayCacheEntry
		{
			public IPAddress Ip;

			public DateTime At;
		}

		// Статистика одного соединения релея (для журнала: connect, ответ сервера, объём в обе стороны).
		private sealed class RelayConn
		{
			public string Host;

			public string Ip;

			public long StartTicks;

			public long HelloTicks;

			public long ConnectMs;

			public long FirstServerTicks;

			public long LastServerTicks;

			public long ToClient;

			public long FromClient;
		}

		private sealed class RelayAltEntry
		{
			public List<IPAddress> Ips;
			public DateTime At;
		}

		public static bool HotspotRelayActive
		{
			get
			{
				return RelayOn;
			}
		}

		public static long HotspotRelayAccepted
		{
			get
			{
				return Interlocked.Read(ref _relayAccepted);
			}
		}

		public static long HotspotRelayDns
		{
			get
			{
				return Interlocked.Read(ref _relayDnsRedirected);
			}
		}

		/// <summary>Сколько раз релей переключался на другой адрес сервера (мёртвый IP / отказ connect).</summary>
		public static long HotspotRelayRetries
		{
			get
			{
				return Interlocked.Read(ref _relayRetries);
			}
		}

		/// <summary>Среднее время до первого байта ответа сервера, мс (-1 — ответов ещё не было).</summary>
		public static int HotspotRelayAvgTtfbMs
		{
			get
			{
				for (int i = 0; i < 4; i++)
				{
					long sum1 = Interlocked.Read(ref _relayTtfbSum);
					long count1 = Interlocked.Read(ref _relayTtfbCount);
					long sum2 = Interlocked.Read(ref _relayTtfbSum);
					long count2 = Interlocked.Read(ref _relayTtfbCount);
					if (sum1 == sum2 && count1 == count2)
					{
						return count1 <= 0 ? -1 : (int)(sum1 / count1);
					}
				}
				return -1;
			}
		}

		public static string HotspotRelayError
		{
			get
			{
				return _relayLastError;
			}
		}

		/// <summary>Сколько байт релей отдал телефону за всё время (для счётчика скорости в интерфейсе).</summary>
		public static long HotspotRelayBytesToClient
		{
			get
			{
				return Interlocked.Read(ref _relayToClient);
			}
		}

		/// <summary>Снимок живых соединений релея для панели «Поток»: host, ip, байты клиенту, ответ мс (ttfb).</summary>
		internal static string HotspotRelayLive()
		{
			StringBuilder sb = new StringBuilder();
			lock (RelayLiveLock)
			{
				foreach (RelayConn c in RelayLive)
				{
					if (c.Host == null)
					{
						continue;
					}
					long first = Interlocked.Read(ref c.FirstServerTicks);
					long hello = Interlocked.Read(ref c.HelloTicks);
					int ttfb = (first == 0 || hello == 0) ? -1 : (int)((first - hello) / 10000);
					sb.Append(c.Host).Append('\t').Append(c.Ip ?? "").Append('\t').Append(Interlocked.Read(ref c.ToClient)).Append('\t').Append(ttfb).Append('\n');
				}
			}
			return sb.ToString();
		}

		/// <summary>Домен, который заворачивается на релей (цели Трикстера, кроме голоса и исключений).</summary>
		internal static bool RelayTargetHost(string host)
		{
			if (string.IsNullOrEmpty(host))
			{
				return false;
			}
			if (IsExcludedHost(host) || IsVoiceMediaHost(host))
			{
				return false;
			}
			return IsTarget(host);
		}

		// 2.31.13: локальный релей и точка доступа используют один обработчик соединений, но разные пулы сокетов и флаги.
		private static List<TcpClient> RelayPool(bool local)
		{
			return local ? LocalRelayClients : RelayClients;
		}

		private static bool RelayIsOn(bool local)
		{
			return local ? LocalRelayOn : RelayOn;
		}

		private static string RelayLogPrefix(bool local)
		{
			return local ? "Трикстер: локальный релей: " : "Трикстер: точка доступа — релей: ";
		}

		private sealed class RelayJob
		{
			public TcpClient Client;
			public bool Local;
			public long RedirKey;
			public long RedirToken;
			public uint RedirOrigIp;
		}

		internal static bool StartHotspotRelay()
		{
			lock (RelayLock)
			{
				if (RelayOn)
				{
					return true;
				}
				// Сторож мог вызвать старт в окне, когда движок уже остановлен.
				if (!Running || !HotspotForwardEnabled || HotspotUserOff)
				{
					return false;
				}
				_relayLastError = null;
				IntPtr h = IntPtr.Zero;
				TcpListener listener = null;
				try
				{
					h = WinDivertOpen(RelayDnsFilter, LayerNetwork, 0, 0uL);
					if (h == IntPtr.Zero || h == new IntPtr(-1))
					{
						_relayLastError = "WinDivertOpen DNS: код " + Marshal.GetLastWin32Error();
						h = IntPtr.Zero;
						return false;
					}
					// Правило брандмауэра — до приёма соединений (в accept-потоке его больше нет).
					EnsureRelayFirewall();
					listener = new TcpListener(IPAddress.Parse("192.168.137.1"), RelayPort);
					listener.Start();
				}
				catch (Exception ex)
				{
					_relayLastError = ex.Message;
					if (h != IntPtr.Zero)
					{
						try
						{
							WinDivertClose(h);
						}
						catch
						{
						}
					}
					if (listener != null)
					{
						try
						{
							listener.Stop();
						}
						catch
						{
						}
					}
					DeleteRelayFirewallRule();
					return false;
				}
				_relayDnsHandle = h;
				_relayListener = listener;
				RelayOn = true;
				IntPtr dh = h;
				TcpListener lsn = listener;
				bool dnsStarted = false;
				try
				{
					Thread dnsThread = new Thread(new ThreadStart(delegate
					{
						LoopRelayDns(dh);
					}));
					dnsThread.IsBackground = true;
					dnsThread.Name = "Trickster-relay-dns";
					_relayDnsThread = dnsThread;
					dnsThread.Start();
					dnsStarted = true;
					Thread acceptThread = new Thread(new ThreadStart(delegate
					{
						LoopRelayAccept(lsn);
					}));
					acceptThread.IsBackground = true;
					acceptThread.Name = "Trickster-relay";
					_relayAcceptThread = acceptThread;
					acceptThread.Start();
				}
				catch (Exception ex2)
				{
					_relayLastError = "поток релея: " + ex2.Message;
					RelayOn = false;
					_relayAcceptThread = null;
					try
					{
						listener.Stop();
					}
					catch
					{
					}
					if (dnsStarted)
					{
						// Хендл закроет сам DNS-поток (ReleaseRelayDnsHandle) — здесь только будим его.
						try
						{
							WinDivertShutdown(h, 3);
						}
						catch
						{
						}
					}
					else
					{
						_relayDnsHandle = IntPtr.Zero;
						_relayListener = null;
						_relayDnsThread = null;
						try
						{
							WinDivertClose(h);
						}
						catch
						{
						}
					}
					DeleteRelayFirewallRule();
					return false;
				}
				if (Log != null)
				{
					Log("Трикстер: точка доступа — релей включён (DNS + TCP " + RelayPort + ")");
				}
				return true;
			}
		}

		/// <summary>
		/// Релей поднимается только при наличии адреса точки доступа (192.168.137.1):
		/// если точка доступа включена позже движка, сторож пробует снова раз в 3 с.
		/// </summary>
		internal static bool EnsureHotspotRelay()
		{
			if (RelayOn)
			{
				return true;
			}
			if (!HotspotForwardEnabled || !Running || HotspotUserOff)
			{
				return false;
			}
			if (!HotspotAddressPresent())
			{
				return false;
			}
			return StartHotspotRelay();
		}

		/// <summary>Есть ли поднятый адрес точки доступа 192.168.137.1 (адаптер Wi-Fi Direct / ICS).</summary>
		internal static bool HotspotAddressPresent()
		{
			bool present = false;
			try
			{
				IPAddress want = IPAddress.Parse("192.168.137.1");
				foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
				{
					if (ni.OperationalStatus != OperationalStatus.Up)
					{
						continue;
					}
					foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
					{
						if (u.Address.Equals(want))
						{
							present = true;
							break;
						}
					}
					if (present)
					{
						break;
					}
				}
			}
			catch
			{
			}
			return present;
		}

		public static long HotspotAutoStarted
		{
			get
			{
				return Interlocked.Read(ref _relayHotspotStarted);
			}
		}

		/// <summary>
		/// Включить точку доступа Windows (Mobile Hotspot / Wi-Fi Direct), если она выключена.
		/// Вызывается сторожем релея, только когда HotspotForwardEnabled && Running && !RelayOn
		/// и адреса 192.168.137.1 нет. Повторные попытки — не чаще раза в 20 с.
		/// </summary>
		internal static bool TryStartHotspotTethering()
		{
			if (!HotspotForwardEnabled || !Running || HotspotUserOff)
			{
				return false;
			}
			int gen;
			lock (RelayLock)
			{
				if (HotspotUserOff)
				{
					return false;
				}
				if (DateTime.UtcNow < _relayHotspotNextTry)
				{
					return false;
				}
				_relayHotspotNextTry = DateTime.UtcNow.AddSeconds(20.0);
				gen = _relayHotspotGen;
			}
			int code = -1;
			bool cancelled = false;
			try
			{
				string exe = Environment.SystemDirectory + "\\WindowsPowerShell\\v1.0\\powershell.exe";
				ProcessStartInfo psi = new ProcessStartInfo(exe, "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -Command \"" + HotspotStartScript + "\"");
				psi.UseShellExecute = false;
				psi.CreateNoWindow = true;
				using (Process process = Process.Start(psi))
				{
					if (process == null)
					{
						code = -1;
					}
					else
					{
						lock (RelayLock)
						{
							if (!Running || !HotspotForwardEnabled || HotspotUserOff || gen != _relayHotspotGen)
							{
								cancelled = true;
							}
							else
							{
								_relayHotspotProc = process;
							}
						}
						if (cancelled)
						{
							// Движок остановлен, пока мы запускали PowerShell: не оставляем точку доступа включённой «в пустоту».
							try
							{
								if (!process.HasExited)
								{
									process.Kill();
								}
							}
							catch
							{
							}
							return false;
						}
						try
						{
							if (!process.WaitForExit(20000))
							{
								try
								{
									process.Kill();
								}
								catch
								{
								}
								code = -2;
							}
							else
							{
								code = process.ExitCode;
							}
						}
						finally
						{
							lock (RelayLock)
							{
								if (_relayHotspotProc == process)
								{
									_relayHotspotProc = null;
								}
							}
						}
					}
				}
			}
			catch
			{
				code = -1;
			}
			// Останов движка во время ожидания: код выхода (в т.ч. от Kill) — не ошибка автоподъёма.
			if (!Running || !HotspotForwardEnabled || HotspotUserOff || gen != _relayHotspotGen)
			{
				return false;
			}
			if (code == 0 || code == 5)
			{
				// 5 — точка доступа уже была включена (её поднял пользователь или Windows), это не наш автозапуск.
				if (code == 0)
				{
					Interlocked.Increment(ref _relayHotspotStarted);
					LogRelayOnce("Трикстер: точка доступа — включена автоматически (Wi-Fi Direct)");
				}
				_relayHotspotFailLogged = -999;
				return true;
			}
			if (_relayHotspotFailLogged != code)
			{
				_relayHotspotFailLogged = code;
				LogRelayOnce("Трикстер: точка доступа — автоподъём не удался, код " + code);
			}
			return false;
		}

		internal static void StartRelayWatch()
		{
			if (_relayWatchThread != null)
			{
				return;
			}
			_relayWatchThread = new Thread(new ThreadStart(delegate
			{
				while (true)
				{
					Thread.Sleep(3000);
					try
					{
						if (!HotspotForwardEnabled || !Running)
						{
							_hotspotUserOffSeen = 0;
							continue;
						}
						if (HotspotUserOff)
						{
							if (RelayOn)
							{
								StopHotspotRelay();
							}
							// Точку включили в обход тумблера (например, в параметрах Windows): адрес точки есть
							// три тика подряд — снимаем запрет, чтобы обход заработал без открытия страницы.
							// Пока идёт переключение из интерфейса, счётчик не трогаем.
							if (!HotspotPowerSwitching && HotspotAddressPresent())
							{
								if (++_hotspotUserOffSeen >= 3)
								{
									_hotspotUserOffSeen = 0;
									HotspotUserOff = false;
								}
							}
							else
							{
								_hotspotUserOffSeen = 0;
							}
							continue;
						}
						_hotspotUserOffSeen = 0;
						bool present = HotspotAddressPresent();
						if (RelayOn && !present)
						{
							// Точка доступа пропала (Windows выключила её без клиентов или пользователь выключил вручную):
							// гасим релей, чтобы сторож поднял точку доступа заново и всё вернул.
							StopHotspotRelay();
							present = false;
						}
						if (!RelayOn)
						{
							if (!EnsureHotspotRelay() && !present)
							{
								TryStartHotspotTethering();
							}
						}
					}
					catch
					{
					}
				}
			}));
			_relayWatchThread.IsBackground = true;
			_relayWatchThread.Name = "Trickster-relay-watch";
			_relayWatchThread.Start();
		}

		/// <summary>Тумблер «Точка доступа»: выключение гасит релей и запрещает сторожу поднимать точку обратно.</summary>
		internal static void SetHotspotUserOff(bool off)
		{
			HotspotUserOff = off;
			if (off)
			{
				StopHotspotRelay();
			}
		}

		internal static void StopHotspotRelay()
		{
			IntPtr h;
			TcpListener lsn;
			Thread t1;
			Thread t2;
			Process hotProc;
			bool hasRelay;
			// RelayOn=false и проверка «RelayOn && Running» в HandleRelayClient — под одним замком:
			// остановка релея не даст запоздалому Failover сработать уже после остановки.
			lock (RelayFailLock)
			{
			lock (RelayLock)
			{
				// Отменяем незавершённый автоподъём точки доступа: движок остановлен — точка доступа
				// не должна включиться «в пустоту» после WaitForExit в TryStartHotspotTethering.
				hotProc = _relayHotspotProc;
				_relayHotspotProc = null;
				_relayHotspotNextTry = DateTime.MinValue;
				_relayHotspotGen++;
				hasRelay = !(_relayDnsHandle == IntPtr.Zero && _relayListener == null && _relayDnsThread == null && _relayAcceptThread == null);
				if (!hasRelay)
				{
					RelayOn = false;
					h = IntPtr.Zero;
					lsn = null;
					t1 = null;
					t2 = null;
				}
				else
				{
					RelayOn = false;
					h = _relayDnsHandle;
					// Shutdown — под тем же замком и до обнуления поля: DNS-поток не успеет
					// закрыть хендл раньше, чем мы его разбудим (нет shutdown-after-close).
					if (h != IntPtr.Zero)
					{
						try
						{
							WinDivertShutdown(h, 3);
						}
						catch
						{
						}
					}
					_relayDnsHandle = IntPtr.Zero;
					lsn = _relayListener;
					_relayListener = null;
					t1 = _relayDnsThread;
					_relayDnsThread = null;
					t2 = _relayAcceptThread;
					_relayAcceptThread = null;
				}
			}
			}
			if (hotProc != null)
			{
				try
				{
					if (!hotProc.HasExited)
					{
						hotProc.Kill();
					}
				}
				catch
				{
				}
			}
			if (!hasRelay)
			{
				return;
			}
			try
			{
				if (lsn != null)
				{
					lsn.Stop();
				}
			}
			catch
			{
			}
			try
			{
				if (t1 != null)
				{
					t1.Join(3000);
				}
			}
			catch
			{
			}
			// Хендл закрывает сам DNS-поток в своём finally (ReleaseRelayDnsHandle):
			// даже если Join не дождался, хендл не теряется и не закрывается дважды.
			try
			{
				if (t2 != null)
				{
					t2.Join(2000);
				}
			}
			catch
			{
			}
			// Закрываем уже принятые соединения: воркеры не должны жить после остановки релея.
			List<TcpClient> open;
			lock (RelayClients)
			{
				open = new List<TcpClient>(RelayClients);
				RelayClients.Clear();
			}
			foreach (TcpClient c in open)
			{
				try
				{
					c.Close();
				}
				catch
				{
				}
			}
			try
			{
				int code = RunHidden("netsh", "advfirewall firewall delete rule name=\"" + RelayFirewallRule + "\"");
				if (code != 0)
				{
					LogRelayOnce("Трикстер: точка доступа — релей: правило брандмауэра не удалено, код " + code);
				}
			}
			catch
			{
			}
		}

		/// <summary>Правило брандмауэра: входящий TCP 443 только с 192.168.137.0/24. Пересоздаём — путь к exe мог измениться.</summary>
		private static void DeleteRelayFirewallRule()
		{
			try
			{
				RunHidden("netsh", "advfirewall firewall delete rule name=\"" + RelayFirewallRule + "\"");
			}
			catch
			{
			}
		}

		private static void EnsureRelayFirewall()
		{
			try
			{
				string exe = Process.GetCurrentProcess().MainModule.FileName;
				RunHidden("netsh", "advfirewall firewall delete rule name=\"" + RelayFirewallRule + "\"");
				int code = RunHidden("netsh", "advfirewall firewall add rule name=\"" + RelayFirewallRule + "\" dir=in action=allow protocol=TCP localport=" + RelayPort + " localip=192.168.137.1 remoteip=192.168.137.0/24 profile=any enable=yes program=\"" + exe + "\"");
				if (code != 0)
				{
					_relayLastError = "брандмауэр не добавил правило, код " + code;
					LogRelayOnce("Трикстер: точка доступа — релей: брандмауэр не добавил правило, код " + code);
				}
			}
			catch (Exception ex)
			{
				_relayLastError = "брандмауэр: " + ex.Message;
			}
		}

		private static int RunHidden(string file, string args)
		{
			try
			{
				ProcessStartInfo info = new ProcessStartInfo(file, args);
				info.CreateNoWindow = true;
				info.UseShellExecute = false;
				info.WindowStyle = ProcessWindowStyle.Hidden;
				info.RedirectStandardOutput = true;
				info.RedirectStandardError = true;
				using (Process process = Process.Start(info))
				{
					if (!process.WaitForExit(4000))
					{
						try
						{
							process.Kill();
						}
						catch
						{
						}
						return -1;
					}
					return process.ExitCode;
				}
			}
			catch
			{
				return -1;
			}
		}

		private static void LoopRelayDns(IntPtr handle)
		{
			byte[] packet = new byte[65535];
			byte[] addr = new byte[AddrSize];
			int failCount = 0;
			try
			{
				while (Running && RelayOn && handle == _relayDnsHandle)
				{
					uint readLen;
					if (!WinDivertRecv(handle, packet, (uint)packet.Length, out readLen, addr))
					{
						if (!Running || !RelayOn || handle != _relayDnsHandle)
						{
							break;
						}
						failCount++;
						if (failCount == 1)
						{
							_relayLastError = "WinDivertRecv DNS: код " + Marshal.GetLastWin32Error();
							LogRelayOnce("Трикстер: точка доступа — релей: ошибка приёма DNS, код " + Marshal.GetLastWin32Error());
						}
						if (failCount >= 10)
						{
							// Устойчивая ошибка приёма: поток выходит, ReleaseRelayDnsHandle снимает RelayOn и listener.
							break;
						}
						Thread.Sleep(50);
						continue;
					}
					failCount = 0;
					bool handled = false;
					try
					{
						handled = HandleRelayDnsPacket(packet, (int)readLen, handle);
					}
					catch
					{
						handled = false;
					}
					if (!handled)
					{
						try
						{
							uint written;
							WinDivertSend(handle, packet, readLen, out written, addr);
						}
						catch
						{
						}
					}
				}
			}
			catch
			{
			}
			finally
			{
				ReleaseRelayDnsHandle(handle);
			}
		}

		// Хендл DNS принадлежит потоку, который его читает: поток всегда закрывает его сам в finally.
		// Если в поле всё ещё лежит наш хендл — снимаем RelayOn и гасим listener (compare-and-set под RelayLock).
		private static void ReleaseRelayDnsHandle(IntPtr handle)
		{
			bool owner = false;
			TcpListener lsn = null;
			lock (RelayLock)
			{
				if (_relayDnsHandle == handle)
				{
					_relayDnsHandle = IntPtr.Zero;
					RelayOn = false;
					owner = true;
					lsn = _relayListener;
					_relayListener = null;
					if (_relayLastError == null && Running)
					{
						_relayLastError = "DNS-поток релея завершился";
					}
				}
			}
			if (lsn != null)
			{
				try
				{
					lsn.Stop();
				}
				catch
				{
				}
			}
			if (owner)
			{
				try
				{
					WinDivertClose(handle);
				}
				catch
				{
				}
			}
			else if (handle != IntPtr.Zero)
			{
				// StopHotspotRelay уже обнулил поле — хендл всё равно закрывает поток-читатель.
				try
				{
					WinDivertClose(handle);
				}
				catch
				{
				}
			}
		}

		/// <summary>Полный IP/UDP-пакет DNS-ответа телефону: src 192.168.137.1:53 → dst = адрес телефона (src запроса).</summary>
		internal static byte[] BuildRelayDnsPacket(byte[] packet, int len, out int outLen, out string host)
		{
			outLen = 0;
			host = null;
			int respLen;
			byte[] resp = BuildRelayDnsResponse(packet, len, out respLen, out host);
			if (resp == null || respLen <= 0)
			{
				return null;
			}
			int ihl = (packet[0] & 0xF) * 4;
			int udp = ihl;
			int phonePort = (packet[udp] << 8) | packet[udp + 1];
			int ipLen = 20 + 8 + respLen;
			byte[] outPkt = new byte[ipLen];
			outPkt[0] = 0x45;
			outPkt[2] = (byte)(ipLen >> 8);
			outPkt[3] = (byte)(ipLen & 0xFF);
			outPkt[6] = 0x40;
			outPkt[8] = 64;
			outPkt[9] = 17;
			outPkt[12] = 192;
			outPkt[13] = 168;
			outPkt[14] = 137;
			outPkt[15] = 1;
			Buffer.BlockCopy(packet, 12, outPkt, 16, 4);
			outPkt[20] = 0;
			outPkt[21] = 53;
			outPkt[22] = (byte)(phonePort >> 8);
			outPkt[23] = (byte)(phonePort & 0xFF);
			int ulen = 8 + respLen;
			outPkt[24] = (byte)(ulen >> 8);
			outPkt[25] = (byte)(ulen & 0xFF);
			Buffer.BlockCopy(resp, 0, outPkt, 28, respLen);
			outLen = ipLen;
			return outPkt;
		}

		/// <summary>Разбор DNS-запроса телефона. true — ответили сами (запрос не пропускаем).</summary>
		private static bool HandleRelayDnsPacket(byte[] packet, int len, IntPtr handle)
		{
			int ipLen;
			string host;
			byte[] outPkt = BuildRelayDnsPacket(packet, len, out ipLen, out host);
			if (outPkt == null || ipLen <= 0)
			{
				return false;
			}
			byte[] addr = new byte[AddrSize];
			addr[8] = (byte)LayerNetwork;
			addr[10] = (byte)(FlagOutbound | 0x20 | 0x80);
			if (!WinDivertHelperCalcChecksums(outPkt, (uint)ipLen, addr, 0uL))
			{
				LogRelayOnce("Трикстер: точка доступа — релей: DNS-ответ — контрольные суммы не посчитаны");
				return false;
			}
			uint written;
			if (!WinDivertSend(handle, outPkt, (uint)ipLen, out written, addr))
			{
				LogRelayOnce("Трикстер: точка доступа — релей: DNS-ответ не ушёл, код " + Marshal.GetLastWin32Error());
				return false;
			}
			Interlocked.Increment(ref _relayDnsRedirected);
			LogRelayOnce("Трикстер: точка доступа — релей: DNS " + host + " → 192.168.137.1 (ответ " + ipLen + " Б отправлен)");
			return true;
		}

		/// <summary>
		/// DNS-ответ для запроса телефона: для целевого домена A → 192.168.137.1,
		/// AAAA/прочие типы → пустой ответ (NODATA, чтобы клиент не ждал и шёл по IPv4).
		/// Возвращает null, если запрос не наш (пропустить как есть).
		/// </summary>
		internal static byte[] BuildRelayDnsResponse(byte[] packet, int len, out int respLen, out string host)
		{
			return BuildDnsRedirect(packet, len, new byte[] { 192, 168, 137, 1 }, out respLen, out host);
		}

		/// <summary>DNS-ответ-перенаправление: A → answer (4 байта), прочие типы → NODATA. null — не наш запрос.</summary>
		internal static byte[] BuildDnsRedirect(byte[] packet, int len, byte[] answer, out int respLen, out string host)
		{
			respLen = 0;
			host = null;
			if (packet == null || len < 20 + 8 + 12)
			{
				return null;
			}
			int ihl = (packet[0] & 0xF) * 4;
			if (ihl < 20 || ihl + 8 + 12 > len || packet[9] != 17)
			{
				return null;
			}
			int udp = ihl;
			int dport = (packet[udp + 2] << 8) | packet[udp + 3];
			if (dport != 53)
			{
				return null;
			}
			int dns = udp + 8;
			if (dns + 12 > len)
			{
				return null;
			}
			int qd = (packet[dns + 4] << 8) | packet[dns + 5];
			int flags = (packet[dns + 2] << 8) | packet[dns + 3];
			// Только обычный запрос: QR=0, opcode=0. Ответы/чужие opcode не перехватываем.
			if (qd != 1 || (flags & 0x8000) != 0 || ((flags >> 11) & 0xF) != 0)
			{
				return null;
			}
			int p = dns + 12;
			StringBuilder sb = new StringBuilder();
			bool end = false;
			while (p < len)
			{
				int l = packet[p];
				if (l == 0)
				{
					p++;
					end = true;
					break;
				}
				if (l > 63 || p + 1 + l > len)
				{
					return null;
				}
				if (sb.Length > 0)
				{
					sb.Append('.');
				}
				sb.Append(Encoding.ASCII.GetString(packet, p + 1, l));
				p += 1 + l;
				if (sb.Length > 253)
				{
					return null;
				}
			}
			if (!end || p + 4 > len)
			{
				return null;
			}
			int qtype = (packet[p] << 8) | packet[p + 1];
			int qclass = (packet[p + 2] << 8) | packet[p + 3];
			if (qclass != 1)
			{
				return null;
			}
			string text = sb.ToString();
			if (text.Length == 0 || !RelayTargetHost(text))
			{
				return null;
			}
			host = text;
			int qLen = p + 4 - (dns + 12);
			bool isA = (qtype == 1);
			int total = 12 + qLen + (isA ? 16 : 0);
			byte[] resp = new byte[total];
			resp[0] = packet[dns];
			resp[1] = packet[dns + 1];
			resp[2] = (byte)(0x80 | (packet[dns + 2] & 0x79));
			resp[3] = 0x80;
			resp[5] = 1;
			resp[7] = (byte)(isA ? 1 : 0);
			Buffer.BlockCopy(packet, dns + 12, resp, 12, qLen);
			if (isA)
			{
				int a = 12 + qLen;
				resp[a] = 0xC0;
				resp[a + 1] = 0x0C;
				resp[a + 3] = 1;
				resp[a + 5] = 1;
				resp[a + 9] = 30;
				resp[a + 11] = 4;
				resp[a + 12] = answer[0];
				resp[a + 13] = answer[1];
				resp[a + 14] = answer[2];
				resp[a + 15] = answer[3];
			}
			respLen = total;
			return resp;
		}

		private static void LoopRelayAccept(TcpListener listener)
		{
			while (Running && RelayOn && listener == _relayListener)
			{
				TcpClient client;
				try
				{
					client = listener.AcceptTcpClient();
				}
				catch
				{
					if (!Running || !RelayOn || listener != _relayListener)
					{
						break;
					}
					continue;
				}
				if (!Running || !RelayOn || listener != _relayListener)
				{
					try
					{
						client.Close();
					}
					catch
					{
					}
					break;
				}
				// Только клиенты точки доступа 192.168.137.0/24 — даже если брандмауэр пропустил кого-то ещё.
				bool fromHotspot = false;
				try
				{
					IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
					if (ep != null && ep.Address.AddressFamily == AddressFamily.InterNetwork)
					{
						byte[] ab = ep.Address.GetAddressBytes();
						fromHotspot = ab[0] == 192 && ab[1] == 168 && ab[2] == 137 && ab[3] >= 2 && ab[3] <= 254;
					}
				}
				catch
				{
				}
				bool accepted = fromHotspot;
				if (accepted && Interlocked.Increment(ref _relayActive) > 256)
				{
					Interlocked.Decrement(ref _relayActive);
					accepted = false;
				}
				if (!accepted)
				{
					try
					{
						client.Close();
					}
					catch
					{
					}
					continue;
				}
				Interlocked.Increment(ref _relayAccepted);
				lock (RelayClients)
				{
					RelayClients.Add(client);
				}
				try
				{
					LogRelayOnce("Трикстер: точка доступа — релей: соединение " + client.Client.RemoteEndPoint);
				}
				catch
				{
				}
				try
				{
					Thread worker = new Thread(new ParameterizedThreadStart(HandleRelayClient));
					worker.IsBackground = true;
					worker.Name = "Trickster-relay-conn";
					worker.Start(new RelayJob { Client = client, Local = false });
				}
				catch
				{
					lock (RelayClients)
					{
						RelayClients.Remove(client);
					}
					Interlocked.Decrement(ref _relayActive);
					try
					{
						client.Close();
					}
					catch
					{
					}
				}
			}
		}

		private static void HandleRelayClient(object state)
		{
			RelayJob job = state as RelayJob;
			if (job == null || job.Client == null)
			{
				return;
			}
			TcpClient client = job.Client;
			bool local = job.Local;
			List<TcpClient> pool = RelayPool(local);
			string prefix = RelayLogPrefix(local);
			TcpClient remote = null;
			RelayConn conn = new RelayConn();
			int relayTrick = -1;
			int relayLocalPort = -1;
			conn.StartTicks = DateTime.UtcNow.Ticks;
			try
			{
				if (!RelayIsOn(local))
				{
					return;
				}
				client.NoDelay = true;
				client.SendTimeout = 8000;
				EnableRelayKeepAlive(client);
				NetworkStream cs = client.GetStream();
				// 4 TLS-записи максимум (5 + 16384 каждая) + запас: запись 16384 байт должна влезать целиком.
				byte[] buf = new byte[65556];
				int have = 0;
				int pos = 0;
				int recs = 0;
				string host = null;
				// Абсолютный дедлайн на приём ClientHello (а не 8 с на каждый Read).
				DateTime deadline = DateTime.UtcNow.AddSeconds(20);
				while (recs < 4)
				{
					while (have < pos + 5)
					{
						int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
						if (left < 1)
						{
							return;
						}
						client.ReceiveTimeout = left;
						int n = cs.Read(buf, have, buf.Length - have);
						if (n <= 0)
						{
							return;
						}
						have += n;
					}
					if (buf[pos] != 0x16 || buf[pos + 1] != 0x03)
					{
						// 2.31.14: не-TLS на 443, завёрнутый TCP-редиректом (например, HTTP/1 на 443) — напрямую
						// к исходному адресу, без обхода и без закрытия соединения.
						if (local)
						{
							uint origPlain = (job.RedirKey == 0L) ? 0u : job.RedirOrigIp;
							if (origPlain != 0u)
							{
								conn.Host = "ip " + LocalRelayIpText(origPlain);
								conn.Ip = LocalRelayIpText(origPlain);
								RelayLocalPassThrough(client, cs, buf, have, prefix, conn, origPlain, ref remote, ref relayLocalPort);
								return;
							}
						}
						return;
					}
					int recLen = (buf[pos + 3] << 8) | buf[pos + 4];
					if (recLen <= 0 || pos + 5 + recLen > buf.Length)
					{
						return;
					}
					while (have < pos + 5 + recLen)
					{
						int left2 = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
						if (left2 < 1)
						{
							return;
						}
						client.ReceiveTimeout = left2;
						int n2 = cs.Read(buf, have, buf.Length - have);
						if (n2 <= 0)
						{
							return;
						}
						have += n2;
					}
					recs++;
					pos += 5 + recLen;
					host = ParseSniFromRecords(buf, pos);
					if (host != null)
					{
						break;
					}
				}
				if (!RelayIsOn(local))
				{
					return;
				}
				LogRelayOnce(prefix + "SNI " + (host ?? "<нет>"));
				bool isTarget = host != null && RelayTargetHost(host.ToLowerInvariant());
				if (!isTarget && local)
				{
					// Соединение с этого ПК, завёрнутое TCP-редиректом: не цель (или без SNI) — напрямую к
					// исходному адресу, без обхода и без подмены сертификата.
					uint orig = (job.RedirKey == 0L) ? 0u : job.RedirOrigIp;
					if (orig != 0u)
					{
						conn.Host = host ?? ("ip " + LocalRelayIpText(orig));
						conn.Ip = LocalRelayIpText(orig);
						RelayLocalPassThrough(client, cs, buf, have, prefix, conn, orig, ref remote, ref relayLocalPort);
						return;
					}
				}
				if (host == null)
				{
					return;
				}
				host = host.ToLowerInvariant();
				conn.Host = host;
				if (!RelayTargetHost(host))
				{
					return;
				}
				IPAddress ip = RelayResolve(host);
				if (ip == null)
				{
					LogRelayOnce(prefix + "не удалось разрешить " + host);
					return;
				}
				// 2.31.11: гонка IP. Кандидаты (основной адрес + альтернативы из кэша или дозапрошенные в фоне)
				// подключаются одновременно; побеждает первый, кто ответил на ClientHello. Мёртвый IP больше не
				// платит RelayReplyTimeoutMs перед следующим — все кандидаты ждут ответа параллельно.
				List<IPAddress> candidates = new List<IPAddress>();
				candidates.Add(ip);
				bool alternatesLoaded = false;
				System.Threading.Tasks.Task<List<IPAddress>> altTask = null;
				List<IPAddress> cachedAlts = RelayAlternatesCached(host);
				if (cachedAlts != null)
				{
					alternatesLoaded = true;
					AddRelayCandidates(candidates, cachedAlts);
				}
				else
				{
					altTask = System.Threading.Tasks.Task.Factory.StartNew<List<IPAddress>>(delegate
					{
						List<IPAddress> resolved = RelayAlternatesResolve(host);
						RelayAlternatesStore(host, resolved);
						return resolved;
					}, System.Threading.Tasks.TaskCreationOptions.LongRunning);
				}
				NetworkStream rs = null;
				byte[] firstBuf = null;
				int firstN = 0;
				IPAddress used = null;
				DateTime retryDeadline = DateTime.UtcNow.AddSeconds(10);
				int ci = 0;
				int attempts = 0;
				bool keepWaiting = false;
				RelayRaceAttempt winnerAttempt = null;
				RelayRaceAttempt fallbackWinner = null;
				int trickAtSend = 0;
				int raceMs = 0;
				int raceCount = 0;
				while (true)
				{
					if (!RelayIsOn(local))
					{
						return;
					}
					if (ci >= candidates.Count)
					{
						if (alternatesLoaded)
						{
							break;
						}
						alternatesLoaded = true;
						AddRelayCandidates(candidates, WaitRelayAlternates(altTask, retryDeadline));
						if (ci >= candidates.Count)
						{
							break;
						}
					}
					List<IPAddress> round = new List<IPAddress>();
					while (ci < candidates.Count && round.Count < RelayRaceMax)
					{
						round.Add(candidates[ci++]);
					}
					attempts += round.Count;
					// Гонка кандидатов раунда: keepOnTimeout всегда — если ответа нет и адресов больше нет,
					// подключившееся соединение остаётся ждать сервер без таймаута; если адреса ещё есть,
					// keepWaiting-соединение закрываем и пробуем следующие.
					trickAtSend = TrickOrDefault(host, LocalNet);
					relayTrick = trickAtSend;
					DateTime roundStart = DateTime.UtcNow;
					int replyWait = RelayReplyTimeoutMs;
					int remainMs = (int)(retryDeadline - roundStart).TotalMilliseconds;
					if (remainMs < 300)
					{
						remainMs = 300;
					}
					if (replyWait > remainMs)
					{
						replyWait = remainMs;
					}
					RelayRaceAttempt roundWinner = RelayRaceRound(round, buf, have, replyWait, retryDeadline, true, local);
					if (roundWinner != null && !roundWinner.KeepWaiting)
					{
						// 2.31.18: нашли ответивший адрес — отложенный ранее keepWaiting-сокет закрываем
						if (fallbackWinner != null)
						{
							RelayRaceClose(fallbackWinner);
							fallbackWinner = null;
						}
						winnerAttempt = roundWinner;
						long raceEnd = roundWinner.FirstTicks > 0 ? roundWinner.FirstTicks : DateTime.UtcNow.Ticks;
						raceMs = (int)((raceEnd - roundStart.Ticks) / 10000);
						raceCount = round.Count;
						break;
					}
					// 2.31.18: keepWaiting-соединение этого раунда оставляем открытым как запасной вариант:
					// если следующие адреса не ответят, используем его (медленный, но живой IP не теряем).
					if (roundWinner != null)
					{
						if (fallbackWinner == null)
						{
							fallbackWinner = roundWinner;
						}
						else
						{
							RelayRaceClose(roundWinner);
						}
					}
					// Ответа на ClientHello нет: узнать, есть ли ещё кандидаты (альтернативы могли ещё не загрузиться).
					if (!alternatesLoaded)
					{
						alternatesLoaded = true;
						AddRelayCandidates(candidates, WaitRelayAlternates(altTask, retryDeadline));
					}
					if (ci >= candidates.Count || attempts >= RelayRaceMaxAttempts)
					{
						// Больше адресов нет или лимит попыток исчерпан: лучшее из подключившихся keepWaiting-соединений
						// остаётся открытым и ждёт сервер без таймаута (сервер может быть просто медленным).
						RelayRaceAttempt last = fallbackWinner ?? roundWinner;
						if (last != null)
						{
							winnerAttempt = last;
							keepWaiting = true;
						}
						break;
					}
					// Есть куда повторять, но общий дедлайн уже истёк: живое keepWaiting-соединение не закрываем.
					if (DateTime.UtcNow >= retryDeadline)
					{
						RelayRaceAttempt last = fallbackWinner ?? roundWinner;
						if (last != null)
						{
							winnerAttempt = last;
							keepWaiting = true;
						}
						break;
					}
					// Есть куда повторять: переходим к следующим адресам; отложенный keepWaiting-сокет остаётся открытым до конца гонки.
					Interlocked.Add(ref _relayRetries, round.Count);
					LogRelayOnce(prefix + host + " (" + round[0] + ") не ответил на ClientHello — пробую другой адрес");
				}
				if (winnerAttempt == null && fallbackWinner != null)
				{
					// 2.31.18: раунд завершился без нового ответа, но раньше был живой keepWaiting-сокет — используем его
					winnerAttempt = fallbackWinner;
					keepWaiting = true;
				}
				if (winnerAttempt == null || keepWaiting)
				{
					// 2.31.19: все адреса и попытки исчерпаны, а ответа на ClientHello так и нет — просим движок
					// переключить приём для хоста (один раз на соединение, под замком и только если приём не сменился с отправки)
					lock (RelayFailLock)
					{
						if (RelayIsOn(local) && Running && TrickOrDefault(host, LocalNet) == trickAtSend)
						{
							try
							{
								Failover(host);
							}
							catch
							{
							}
						}
					}
				}
				if (winnerAttempt == null)
				{
					// 2.31.18: ни один адрес не подключился — забываем кэш хоста, следующий запрос переспросит DNS
					RelayForgetHost(host);
					return;
				}
				remote = winnerAttempt.Tcp;
				rs = winnerAttempt.Stream;
				used = winnerAttempt.Ip;
				firstBuf = winnerAttempt.FirstBuf;
				firstN = winnerAttempt.FirstN;
				if (winnerAttempt.LocalPort > 0)
				{
					relayLocalPort = winnerAttempt.LocalPort;
					// 2.31.19: порт кандидата уже отмечен при подключении (RelayRaceRun); отметка переходит к relayLocalPort
					if (Interlocked.Exchange(ref winnerAttempt.PortMarked, 0) == 0)
					{
						RelayMarkLocalPort(relayLocalPort);
					}
				}
				conn.Ip = used.ToString();
				conn.ConnectMs = (winnerAttempt.ConnectTicks - conn.StartTicks) / 10000;
				conn.HelloTicks = winnerAttempt.HelloTicks;
				if (!RelayIsOn(local) || remote == null || rs == null || (firstN <= 0 && !keepWaiting))
				{
					return;
				}
				// Поток может молчать сколько угодно (видео качается, телефон только шлёт ACK) —
				// таймаутов на насосах нет; мёртвые потоки закрываются по FIN/RST, keepalive или при остановке релея.
				client.ReceiveTimeout = 0;
				client.SendTimeout = 0;
				remote.ReceiveTimeout = 0;
				remote.SendTimeout = 0;
				Interlocked.Increment(ref _relayConnected);
				RelayLiveAdd(conn);
				LogRelayOnce(prefix + host + " → " + (used != null ? used.ToString() : "?"));
				if (raceCount > 1 && firstN > 0)
				{
					LogRelayOnce((local ? "lrace|" : "race|") + host + "|" + used, prefix + host + " → " + used + " (гонка " + raceCount + " кандидатов, победил за " + raceMs + " мс)");
				}
				if (firstN > 0 && used != null)
				{
					lock (RelayHosts)
					{
						RelayCacheEntry learned = new RelayCacheEntry();
						learned.Ip = used;
						learned.At = DateTime.UtcNow;
						RelayHosts[host] = learned;
					}
				}
				Thread up = new Thread(new ThreadStart(delegate
				{
					RelayPump(cs, rs, client, remote, conn, false);
				}));
				up.IsBackground = true;
				up.Start();
				if (firstN > 0)
				{
					try
					{
						cs.Write(firstBuf, 0, firstN);
						// первый ответ сервера учитываем только после того, как он реально ушёл клиенту
						long firstSent = DateTime.UtcNow.Ticks;
						Interlocked.Exchange(ref conn.FirstServerTicks, firstSent);
						Interlocked.Exchange(ref conn.LastServerTicks, firstSent);
						Interlocked.Add(ref conn.ToClient, firstN);
						Interlocked.Add(ref _relayToClient, firstN);
					}
					catch
					{
					}
				}
				RelayPump(rs, cs, remote, client, conn, true);
				try
				{
					up.Join(5000);
				}
				catch
				{
				}
			}
			catch
			{
			}
			finally
			{
				RelayLiveRemove(conn);
				if (job.RedirKey != 0L)
				{
					LocalRelayReleaseRedir(job.RedirKey, job.RedirToken);
				}
				lock (pool)
				{
					pool.Remove(client);
					if (remote != null)
					{
						pool.Remove(remote);
					}
				}
				if (local)
				{
					Interlocked.Decrement(ref _localRelayActive);
				}
				else
				{
					Interlocked.Decrement(ref _relayActive);
				}
				try
				{
					if (conn.Host != null)
					{
						long toC = Interlocked.Read(ref conn.ToClient);
						long fromC = Interlocked.Read(ref conn.FromClient);
						long first = Interlocked.Read(ref conn.FirstServerTicks);
						long last = Interlocked.Read(ref conn.LastServerTicks);
						long helloTicks = Interlocked.Read(ref conn.HelloTicks);
						int ttfb = (first == 0 || helloTicks == 0) ? -1 : (int)((first - helloTicks) / 10000);
						int total = (int)((DateTime.UtcNow.Ticks - conn.StartTicks) / 10000);
						int xferMs = (first == 0 || last <= first) ? 0 : (int)((last - first) / 10000);
						string xfer = "";
						if (xferMs >= 50 && toC > 0)
						{
							xfer = ", качало " + xferMs + " мс (" + (toC * 1000L / xferMs / 1024L) + " КБ/с)";
						}
						// 2.31.10: пассивный исход релея для рейтинга приёмов (успех — сервер ответил и байты дошли до клиента)
						if (relayTrick >= 0)
						{
							try
							{
								bool relOk = toC > 0;
								double relTtfb = (relOk && ttfb >= 0) ? (double)ttfb : 0.0;
								double relBps = (relOk && xferMs >= 50) ? (toC * 1000.0 / xferMs) : 0.0;
								StrategyMetrics.NoteOutcome(LocalNet ?? "", conn.Host, relayTrick, relOk, relTtfb, relBps, relOk ? (double)total : 0.0);
							}
							catch
							{
							}
						}
						if (ttfb >= 0)
						{
							Interlocked.Add(ref _relayTtfbSum, ttfb);
							Interlocked.Increment(ref _relayTtfbCount);
						}
						if (Log != null)
						{
							Log(prefix + "итог " + conn.Host + " (" + conn.Ip + ") — connect " + conn.ConnectMs + " мс, ответ " + ttfb + " мс, клиенту " + (toC / 1024) + " КБ, от клиента " + (fromC / 1024) + " КБ, " + total + " мс" + xfer);
						}
					}
				}
				catch
				{
				}
				try
				{
					client.Close();
				}
				catch
				{
				}
				try
				{
					if (remote != null)
					{
						remote.Close();
					}
				}
				catch
				{
				}
				RelayDropLocalPort(ref relayLocalPort);
			}
		}

		// 2.31.14: локальное соединение этого ПК не к цели (или без SNI) — просто пробрасываем байты
		// к исходному адресу, который приложение и просило (до TCP-редиректа).
		private static void RelayLocalPassThrough(TcpClient client, NetworkStream cs, byte[] buf, int have, string prefix, RelayConn conn, uint origIp, ref TcpClient remote, ref int relayLocalPort)
		{
			try
			{
				IPAddress ip = new IPAddress(new byte[] { (byte)(origIp >> 24), (byte)(origIp >> 16), (byte)(origIp >> 8), (byte)origIp });
				TcpClient t = new TcpClient();
				t.NoDelay = true;
				t.SendTimeout = 8000;
				EnableRelayKeepAlive(t);
				remote = t;
				conn.Ip = ip.ToString();
				RelayLiveAdd(conn);
				LogRelayOnce(prefix + "напрямую " + conn.Host + " (" + ip + ") — не цель, без обхода");
				// 2.31.18: не блокируем поток релея на 5 с — ждём connect короткими шагами и следим за остановкой локального релея
				System.Threading.Tasks.Task connectTask = t.ConnectAsync(ip, RelayPort);
				DateTime ptDeadline = DateTime.UtcNow.AddSeconds(5);
				bool connected = false;
				while (DateTime.UtcNow < ptDeadline)
				{
					if (!RelayIsOn(true) || !Running)
					{
						return;
					}
					if (connectTask.Wait(150))
					{
						connected = true;
						break;
					}
				}
				if (!connected)
				{
					return;
				}
				try
				{
					int ptPort = ((IPEndPoint)t.Client.LocalEndPoint).Port;
					if (ptPort > 0)
					{
						relayLocalPort = ptPort;
						RelayMarkLocalPort(ptPort);
					}
				}
				catch
				{
				}
				NetworkStream rs = t.GetStream();
				rs.Write(buf, 0, have);
				conn.HelloTicks = DateTime.UtcNow.Ticks;
				Thread up = new Thread(new ThreadStart(delegate
				{
					RelayPump(cs, rs, client, t, conn, false);
				}));
				up.IsBackground = true;
				up.Start();
				RelayPump(rs, cs, t, client, conn, true);
				try
				{
					up.Join(5000);
				}
				catch
				{
				}
			}
			catch
			{
			}
		}

		// 2.31.11: одна попытка гонки IP в релее (connect → ClientHello → первый байт сервера).
		private sealed class RelayRaceAttempt
		{
			public IPAddress Ip;
			public TcpClient Tcp;
			public NetworkStream Stream;
			public byte[] Hello;
			public int HelloLen;
			public int ReplyWait;
			public DateTime RetryDeadline;
			public bool KeepOnTimeout;
			public bool Local;
			public byte[] FirstBuf;
			public int FirstN;
			public long ConnectTicks;
			public long HelloTicks;
			public int LocalPort;
			public int PortMarked;
			public volatile bool TimedOut;
			public long FirstTicks;
			public bool KeepWaiting;
			public volatile bool Cancelled;
			public System.Threading.Tasks.Task Task;
		}

		// Один раунд гонки: все кандидаты раунда подключаются одновременно. Побеждает первый, кто прислал байты
		// после ClientHello; проигравшие закрываются. keepOnTimeout: если ответа нет ни у кого, оставить открытым
		// последнее подключившееся соединение (KeepWaiting = true) — сервер может просто ответить позже.
		private static RelayRaceAttempt RelayRaceRound(List<IPAddress> round, byte[] hello, int helloLen, int replyWaitMs, DateTime deadline, bool keepOnTimeout, bool local)
		{
			if (round == null || round.Count == 0)
			{
				return null;
			}
			List<RelayRaceAttempt> attempts = new List<RelayRaceAttempt>();
			foreach (IPAddress cand in round)
			{
				RelayRaceAttempt at = new RelayRaceAttempt();
				at.Ip = cand;
				at.Hello = hello;
				at.HelloLen = helloLen;
				at.ReplyWait = replyWaitMs;
				at.RetryDeadline = deadline;
				at.KeepOnTimeout = keepOnTimeout;
				at.Local = local;
				at.Task = System.Threading.Tasks.Task.Factory.StartNew(delegate
				{
					RelayRaceRun(at);
				}, System.Threading.Tasks.TaskCreationOptions.LongRunning);
				attempts.Add(at);
			}
			RelayRaceAttempt winner = null;
			List<RelayRaceAttempt> pending = new List<RelayRaceAttempt>(attempts);
			while (pending.Count > 0)
			{
				System.Threading.Tasks.Task[] tasks = new System.Threading.Tasks.Task[pending.Count];
				for (int i = 0; i < pending.Count; i++)
				{
					tasks[i] = pending[i].Task;
				}
				int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
				if (left <= 0)
				{
					break;
				}
				int idx;
				try
				{
					idx = System.Threading.Tasks.Task.WaitAny(tasks, left);
				}
				catch
				{
					idx = -1;
				}
				if (idx < 0)
				{
					break;
				}
				RelayRaceAttempt done = pending[idx];
				pending.RemoveAt(idx);
				if (done.FirstN > 0)
				{
					winner = done;
					break;
				}
			}
			if (winner == null && keepOnTimeout)
			{
				// 2.31.19: не закрываем остальные подключившиеся, но молчащие сокеты сразу: пока позволяет время
				// (ещё один интервал replyWait, не дальше дедлайна), опрашиваем их и берём тот, что ответил первым —
				// медленный адрес может ответить позже таймаута чтения, а быстрый молчун — не ответить вовсе.
				List<RelayRaceAttempt> fallbacks = new List<RelayRaceAttempt>();
				foreach (RelayRaceAttempt a in attempts)
				{
					if (a.TimedOut && a.Tcp != null && a.Stream != null)
					{
						fallbacks.Add(a);
					}
				}
				DateTime pollEnd = DateTime.UtcNow.AddMilliseconds(replyWaitMs);
				if (pollEnd > deadline)
				{
					pollEnd = deadline;
				}
				while (winner == null && fallbacks.Count > 0 && DateTime.UtcNow < pollEnd)
				{
					for (int i = fallbacks.Count - 1; i >= 0; i--)
					{
						RelayRaceAttempt a = fallbacks[i];
						bool avail;
						try
						{
							avail = a.Tcp.Client != null && a.Tcp.Client.Available > 0;
						}
						catch
						{
							avail = false;
						}
						if (!avail)
						{
							continue;
						}
						try
						{
							byte[] fb = a.FirstBuf;
							if (fb == null)
							{
								fb = new byte[16384];
								a.FirstBuf = fb;
							}
							int n = a.Stream.Read(fb, 0, fb.Length);
							if (n > 0)
							{
								a.FirstN = n;
								a.FirstTicks = DateTime.UtcNow.Ticks;
								winner = a;
								break;
							}
						}
						catch
						{
						}
						fallbacks.RemoveAt(i);
					}
					if (winner == null)
					{
						System.Threading.Thread.Sleep(15);
					}
				}
				if (winner == null && fallbacks.Count > 0)
				{
					// никто не ответил и за дополнительный интервал — оставляем самое быстрое подключившееся
					// соединение ждать сервер без таймаута (оно может ответить позже)
					RelayRaceAttempt best = null;
					foreach (RelayRaceAttempt a in fallbacks)
					{
						if (best == null || (a.ConnectTicks > 0 && (best.ConnectTicks == 0 || a.ConnectTicks < best.ConnectTicks)))
						{
							best = a;
						}
					}
					if (best != null)
					{
						winner = best;
						winner.KeepWaiting = true;
					}
				}
			}
				foreach (RelayRaceAttempt a in attempts)
				{
					if (a != winner)
					{
						RelayRaceClose(a);
					}
				}
				return winner;
			}

		private static void RelayRaceRun(RelayRaceAttempt at)
		{
			bool keep = false;
			try
			{
				if (at.Cancelled)
				{
					return;
				}
				TcpClient tcp = new TcpClient();
				at.Tcp = tcp;
				tcp.NoDelay = true;
				tcp.SendTimeout = 8000;
				EnableRelayKeepAlive(tcp);
				// В список — ДО подключения: иначе Stop/закрытие релея не закроет сокет,
				// пока ConnectAsync висит на SYN-ретрансмитах. Проверка RelayOn — под тем же
				// замком, что и снимок/очистка списка в StopHotspotRelay.
				List<TcpClient> pool = RelayPool(at.Local);
				lock (pool)
				{
					if (!RelayIsOn(at.Local) || at.Cancelled)
					{
						try
						{
							tcp.Close();
						}
						catch
						{
						}
						return;
					}
					pool.Add(tcp);
				}
				int port = RelayPortForTest > 0 ? RelayPortForTest : RelayPort;
				System.Threading.Tasks.Task connectTask = tcp.ConnectAsync(at.Ip, port);
				int connectWait = (int)(at.RetryDeadline - DateTime.UtcNow).TotalMilliseconds;
				if (connectWait > 6000)
				{
					connectWait = 6000;
				}
				if (connectWait < 500)
				{
					connectWait = 500;
				}
				bool connected = false;
				try
				{
					connected = connectTask.Wait(connectWait);
					if (!connected)
					{
						connectTask.ContinueWith(delegate(System.Threading.Tasks.Task tt) { Exception ignored = tt.Exception; });
					}
				}
				catch
				{
					connected = false;
				}
				if (!connected || at.Cancelled)
				{
					return;
				}
				at.ConnectTicks = DateTime.UtcNow.Ticks;
				NetworkStream stream = tcp.GetStream();
				at.Stream = stream;
				try
				{
					IPEndPoint lep = tcp.Client.LocalEndPoint as IPEndPoint;
					if (lep != null && lep.Port > 0)
					{
						at.LocalPort = lep.Port;
						// 2.31.19: отмечаем порт кандидата до отправки ClientHello, чтобы поток релея не считался
						// потоком приложения (метрики/детекторы), пока идёт гонка
						RelayMarkLocalPort(at.LocalPort);
						at.PortMarked = 1;
					}
				}
				catch
				{
				}
				try
				{
					stream.Write(at.Hello, 0, at.HelloLen);
				}
				catch
				{
					return;
				}
				at.HelloTicks = DateTime.UtcNow.Ticks;
				tcp.ReceiveTimeout = at.ReplyWait;
				byte[] fb = new byte[16384];
				at.FirstBuf = fb;
				int n = 0;
				bool readTimeout = false;
				try
				{
					n = stream.Read(fb, 0, fb.Length);
				}
				catch (System.IO.IOException ex)
				{
					// Таймаут чтения — сервер подключился, но молчит; RST/обрыв сюда не подходят.
					SocketException se = ex.InnerException as SocketException;
					readTimeout = se == null || se.SocketErrorCode == SocketError.TimedOut;
				}
				catch
				{
				}
				if (at.Cancelled)
				{
					return;
				}
				if (n > 0)
				{
					at.FirstN = n;
					at.FirstTicks = DateTime.UtcNow.Ticks;
					keep = true;
					return;
				}
				if (readTimeout && at.KeepOnTimeout)
				{
					at.TimedOut = true;
					keep = true;
				}
			}
			catch
			{
			}
			finally
			{
				if (!keep)
				{
					if (Interlocked.Exchange(ref at.PortMarked, 0) == 1)
					{
						RelayUnmarkLocalPort(at.LocalPort);
					}
					// Неудачная или отменённая попытка сама убирает за собой сокет.
					try
					{
						TcpClient t = at.Tcp;
						if (t != null)
						{
							lock (RelayPool(at.Local))
							{
								RelayPool(at.Local).Remove(t);
							}
							t.Close();
						}
					}
					catch
					{
					}
				}
			}
		}

		// Закрывает попытку, которая не стала победителем (в т.ч. ещё висящую в connect/чтении), и ждёт её поток.
		private static void RelayRaceClose(RelayRaceAttempt at)
		{
			if (at == null)
			{
				return;
			}
			at.Cancelled = true;
			try
			{
				TcpClient t = at.Tcp;
				if (t != null)
				{
					t.Close();
				}
			}
			catch
			{
			}
			try
			{
				if (at.Task != null)
				{
					// 2.31.18: не ждём поток 2.5 с — сокет уже закрыт, поток завершится сам; ждём коротко и закрываем повторно.
					at.Task.Wait(200);
				}
			}
			catch
			{
			}
			// Поток мог создать сокет уже после первого Close — закрываем ещё раз и убираем из списка.
			try
			{
				TcpClient t2 = at.Tcp;
				if (t2 != null)
				{
					lock (RelayPool(at.Local))
					{
						RelayPool(at.Local).Remove(t2);
					}
					t2.Close();
				}
			}
			catch
			{
			}
			// 2.31.19: если поток попытки не успел снять отметку порта (не завершился за 200 мс) — снимаем здесь
			if (Interlocked.Exchange(ref at.PortMarked, 0) == 1)
			{
				RelayUnmarkLocalPort(at.LocalPort);
			}
		}
		private static void RelayPump(NetworkStream from, NetworkStream to, TcpClient fromClient, TcpClient toClient, RelayConn conn, bool fromServer)
		{
			try
			{
				byte[] buf = new byte[65536];
				while (true)
				{
					int n = from.Read(buf, 0, buf.Length);
					if (n <= 0)
					{
						break;
					}
					if (fromServer)
					{
						// считаем только то, что реально принял клиент: to.Write может бросить исключение
						to.Write(buf, 0, n);
						Interlocked.Add(ref conn.ToClient, n);
						Interlocked.Add(ref _relayToClient, n);
						Interlocked.Exchange(ref conn.LastServerTicks, DateTime.UtcNow.Ticks);
						if (Interlocked.Read(ref conn.FirstServerTicks) == 0)
						{
							Interlocked.Exchange(ref conn.FirstServerTicks, DateTime.UtcNow.Ticks);
						}
					}
					else
					{
						to.Write(buf, 0, n);
						Interlocked.Add(ref conn.FromClient, n);
					}
				}
				// Полузакрытие: одна сторона закончила — даём второй дочитать своё (FIN в одну сторону).
				try
				{
					toClient.Client.Shutdown(SocketShutdown.Send);
				}
				catch
				{
				}
			}
			catch
			{
				try
				{
					fromClient.Close();
				}
				catch
				{
				}
				try
				{
					toClient.Close();
				}
				catch
				{
				}
			}
		}

		private static void LogRelayOnce(string text)
		{
			LogRelayOnce(text, text);
		}

		// 2.31.11: ключ дедупликации отдельно от текста — чтобы строка с меняющимися числами (мс гонки)
		// попадала в журнал один раз на ключ.
		private static void LogRelayOnce(string key, string text)
		{
			if (Log == null)
			{
				return;
			}
			lock (RelayLogged)
			{
				if (RelayLogged.Count > 300)
				{
					RelayLogged.Clear();
				}
				if (!RelayLogged.Add(key))
				{
					return;
				}
			}
			try
			{
				Log(text);
			}
			catch
			{
			}
		}

		// TCP keepalive: мёртвое соединение (телефон пропал без FIN/RST) освобождает место в лимите 256.
		// SIO_KEEPALIVE_VALS: включить, простой 60 с, интервал 15 с.
		private static void EnableRelayKeepAlive(TcpClient c)
		{
			try
			{
				byte[] vals = new byte[12];
				vals[0] = 1;
				Buffer.BlockCopy(BitConverter.GetBytes(60000), 0, vals, 4, 4);
				Buffer.BlockCopy(BitConverter.GetBytes(15000), 0, vals, 8, 4);
				c.Client.IOControl(unchecked((IOControlCode)0x98000004), vals, null);
				c.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
			}
			catch
			{
			}
		}

		private const int RelayReplyTimeoutMs = 800;

		// 2.31.11: максимум кандидатов в одном раунде гонки IP.
		private const int RelayRaceMax = 3;
		// Общий лимит попыток за одно соединение (раньше было 4 последовательных; теперь раунды по 3 — два раунда).
		private const int RelayRaceMaxAttempts = 6;

		// 2.31.11: кэш альтернативных адресов хоста, секунды.
		private const int RelayAltTtlSec = 300;

		private const int RelayAltCacheMax = 256;

		// 2.31.11: порт для самотеста гонки (0 — боевой 443).
		internal static int RelayPortForTest;

		// 2.31.11: число сокетов в списке релея — для самотеста гонки (не должно течь).
		internal static int RelayClientsForTest
		{
			get
			{
				lock (RelayClients)
				{
					return RelayClients.Count;
				}
			}
		}

		private static List<IPAddress> RelayResolveAll(string host)
		{
			List<IPAddress> list = new List<IPAddress>();
			IPAddress[] addrs = ResolveHostDirect(host, 4000);
			if (addrs != null)
			{
				foreach (IPAddress a in addrs)
				{
					if (RelayUsableIp(a) && !list.Contains(a))
					{
						list.Add(a);
					}
				}
			}
			return list;
		}

		// Адрес, к которому релею есть смысл подключаться: IPv4, не loopback и не 0.0.0.0.
		// Loopback в ответе — признак того, что резолв перехватил собственный DNS-фильтр локального релея.
		internal static bool RelayUsableIp(IPAddress a)
		{
			return a != null && a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.Equals(IPAddress.Any);
		}

		// Альтернативные адреса хоста (полный список, включая основной IP): для *.googlevideo.com первыми идут
		// адреса redirector.googlevideo.com — сертификат общий wildcard (CN=*.googlevideo.com), поэтому подходит
		// любой узел googlevideo; остальные A-записи имени часто лежат в заблокированной подсети.
		private static List<IPAddress> RelayAlternatesResolve(string host)
		{
			List<IPAddress> list = new List<IPAddress>();
			if (host.EndsWith(".googlevideo.com", StringComparison.OrdinalIgnoreCase))
			{
				foreach (IPAddress a in RelayResolveAll("redirector.googlevideo.com"))
				{
					if (!list.Contains(a))
					{
						list.Add(a);
					}
				}
			}
			foreach (IPAddress a in RelayResolveAll(host))
			{
				if (!list.Contains(a))
				{
					list.Add(a);
				}
			}
			return list;
		}

		private static void AddRelayCandidates(List<IPAddress> candidates, List<IPAddress> more)
		{
			if (more == null)
			{
				return;
			}
			foreach (IPAddress a in more)
			{
				if (a != null && !candidates.Contains(a))
				{
					candidates.Add(a);
				}
			}
		}

		private static List<IPAddress> WaitRelayAlternates(System.Threading.Tasks.Task<List<IPAddress>> altTask, DateTime retryDeadline)
		{
			if (altTask == null)
			{
				return null;
			}
			try
			{
				int wait = (int)(retryDeadline - DateTime.UtcNow).TotalMilliseconds;
				if (wait > 4000)
				{
					wait = 4000;
				}
				if (wait < 1)
				{
					return null;
				}
				if (altTask.Wait(wait))
				{
					return altTask.Result;
				}
			}
			catch
			{
			}
			return null;
		}

		private static List<IPAddress> RelayAlternatesCached(string host)
		{
			lock (RelayAltCache)
			{
				RelayAltEntry e;
				if (RelayAltCache.TryGetValue(host, out e) && (DateTime.UtcNow - e.At).TotalSeconds < (double)RelayAltTtlSec)
				{
					return new List<IPAddress>(e.Ips);
				}
			}
			return null;
		}

		private static void RelayAlternatesStore(string host, List<IPAddress> list)
		{
			if (list == null || list.Count == 0)
			{
				return;
			}
			lock (RelayAltCache)
			{
				if (RelayAltCache.Count >= RelayAltCacheMax)
				{
					DateTime now = DateTime.UtcNow;
					List<string> stale = new List<string>();
					foreach (KeyValuePair<string, RelayAltEntry> kv in RelayAltCache)
					{
						if ((now - kv.Value.At).TotalSeconds >= (double)RelayAltTtlSec)
						{
							stale.Add(kv.Key);
						}
					}
					foreach (string k in stale)
					{
						RelayAltCache.Remove(k);
					}
					if (RelayAltCache.Count >= RelayAltCacheMax)
					{
						RelayAltCache.Clear();
					}
				}
				RelayAltEntry e = new RelayAltEntry();
				e.Ips = new List<IPAddress>(list);
				e.At = DateTime.UtcNow;
				RelayAltCache[host] = e;
			}
		}
		// 2.31.18: все кандидаты не подключились — забываем кэш адресов хоста, следующий запрос переспросит DNS.
		private static void RelayForgetHost(string host)
		{
			if (host == null) return;
			lock (RelayHosts)
			{
				RelayHosts.Remove(host);
			}
			lock (RelayAltCache)
			{
				RelayAltCache.Remove(host);
			}
		}
		private static IPAddress RelayResolve(string host)
		{
			lock (RelayHosts)
			{
				RelayCacheEntry entry;
				if (RelayHosts.TryGetValue(host, out entry) && (DateTime.UtcNow - entry.At).TotalSeconds < 300.0)
				{
					return entry.Ip;
				}
			}
			IPAddress result = null;
			// 2.31.13: при включённом локальном релее обычный резолв перехватывался бы собственным DNS-фильтром
			// и получал бы 127.0.0.1 — ResolveHostDirect в этом случае спрашивает DNS сам с помеченного порта.
			IPAddress[] addrs = ResolveHostDirect(host, 4000);
			if (addrs != null)
			{
				foreach (IPAddress a in addrs)
				{
					if (RelayUsableIp(a))
					{
						result = a;
						break;
					}
				}
			}
			if (result == null)
			{
				return null;
			}
			lock (RelayHosts)
			{
				if (RelayHosts.Count > 512)
				{
					DateTime now = DateTime.UtcNow;
					List<string> stale = new List<string>();
					foreach (KeyValuePair<string, RelayCacheEntry> kv in RelayHosts)
					{
						if ((now - kv.Value.At).TotalSeconds >= 300.0)
						{
							stale.Add(kv.Key);
						}
					}
					foreach (string k in stale)
					{
						RelayHosts.Remove(k);
					}
					if (RelayHosts.Count > 1024)
					{
						RelayHosts.Clear();
					}
				}
				RelayCacheEntry entry2 = new RelayCacheEntry();
				entry2.Ip = result;
				entry2.At = DateTime.UtcNow;
				RelayHosts[host] = entry2;
			}
			return result;
		}

		/// <summary>SNI из ClientHello (TLS-запись в начале буфера). null — не разобрали.</summary>
		// ClientHello может быть разбит на несколько TLS-записей (телефон шлёт по MSS).
		// Склеиваем полезную нагрузку записей и отдаём разбору как одну запись.
		internal static string ParseSniFromRecords(byte[] recs, int len)
		{
			if (recs == null || len < 5 + 4)
			{
				return null;
			}
			byte[] hs = new byte[len];
			int n = 0;
			int p = 0;
			while (p + 5 <= len)
			{
				int rl = (recs[p + 3] << 8) | recs[p + 4];
				if (recs[p] != 0x16 || recs[p + 1] != 0x03 || rl <= 0 || p + 5 + rl > len)
				{
					break;
				}
				Buffer.BlockCopy(recs, p + 5, hs, n, rl);
				n += rl;
				p += 5 + rl;
			}
			if (n < 4)
			{
				return null;
			}
			byte[] tmp = new byte[5 + n];
			tmp[0] = 0x16;
			tmp[1] = 0x03;
			tmp[2] = 0x03;
			tmp[3] = (byte)(n >> 8);
			tmp[4] = (byte)n;
			Buffer.BlockCopy(hs, 0, tmp, 5, n);
			return ParseSniFromClientHello(tmp, tmp.Length);
		}

		internal static string ParseSniFromClientHello(byte[] b, int len)
		{
			if (b == null || len < 5 + 4 + 2 + 32 + 1 + 2 + 2 + 1 + 1 + 2)
			{
				return null;
			}
			int p = 5;
			if (b[p] != 1)
			{
				return null;
			}
			p += 4;
			p += 2 + 32;
			if (p >= len)
			{
				return null;
			}
			int sidLen = b[p];
			p += 1 + sidLen;
			if (p + 2 > len)
			{
				return null;
			}
			int csLen = (b[p] << 8) | b[p + 1];
			p += 2 + csLen;
			if (p + 1 > len)
			{
				return null;
			}
			int compLen = b[p];
			p += 1 + compLen;
			if (p + 2 > len)
			{
				return null;
			}
			int extLen = (b[p] << 8) | b[p + 1];
			p += 2;
			int end = Math.Min(len, p + extLen);
			while (p + 4 <= end)
			{
				int type = (b[p] << 8) | b[p + 1];
				int elen = (b[p + 2] << 8) | b[p + 3];
				p += 4;
				if (p + elen > end)
				{
					break;
				}
				if (type == 0 && elen >= 5)
				{
					int q = p;
					int listLen = (b[q] << 8) | b[q + 1];
					q += 2;
					int listEnd = Math.Min(p + elen, q + listLen);
					while (q + 3 <= listEnd)
					{
						int ntype = b[q];
						int nlen = (b[q + 1] << 8) | b[q + 2];
						q += 3;
						if (q + nlen > listEnd)
						{
							break;
						}
						if (ntype == 0 && nlen > 0)
						{
							return Encoding.ASCII.GetString(b, q, nlen);
						}
						q += nlen;
					}
				}
				p += elen;
			}
			return null;
		}
	}
}

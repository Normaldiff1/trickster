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

		private static readonly List<TcpClient> RelayClients = new List<TcpClient>();

		// Установленные соединения релея для живой панели «Поток» (меняется под тем же замком RelayClients).
		private static readonly List<RelayConn> RelayLive = new List<RelayConn>();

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
			lock (RelayClients)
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
				resp[a + 12] = 192;
				resp[a + 13] = 168;
				resp[a + 14] = 137;
				resp[a + 15] = 1;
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
					worker.Start(client);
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
			TcpClient client = (TcpClient)state;
			TcpClient remote = null;
			RelayConn conn = new RelayConn();
			conn.StartTicks = DateTime.UtcNow.Ticks;
			try
			{
				if (!RelayOn)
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
				if (!RelayOn)
				{
					return;
				}
				LogRelayOnce("Трикстер: точка доступа — релей: SNI " + (host ?? "<нет>"));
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
					LogRelayOnce("Трикстер: точка доступа — релей: не удалось разрешить " + host);
					return;
				}
				// Если сервер молчит после ClientHello (мёртвый/заблокированный IP), пробуем другой адрес:
				// другие A-записи имени и (для *.googlevideo.com) узлы redirector.googlevideo.com —
				// у них общий wildcard-сертификат, SNI остаётся клиентским. Альтернативы резолвим лениво,
				// только когда основной адрес не ответил: иначе каждое соединение платило бы лишним DNS.
				List<IPAddress> candidates = new List<IPAddress>();
				candidates.Add(ip);
				bool alternatesLoaded = false;
				NetworkStream rs = null;
				byte[] firstBuf = new byte[16384];
				int firstN = 0;
				IPAddress used = null;
				DateTime retryDeadline = DateTime.UtcNow.AddSeconds(10);
				int ci = 0;
				int attempts = 0;
				bool keepWaiting = false;
				while (ci < candidates.Count && attempts < 4 && DateTime.UtcNow < retryDeadline)
				{
					IPAddress cur = candidates[ci++];
					attempts++;
					if (!RelayOn)
					{
						return;
					}
					remote = new TcpClient();
					remote.NoDelay = true;
					remote.SendTimeout = 8000;
					EnableRelayKeepAlive(remote);
					// В список — ДО подключения: иначе Stop/закрытие релея не закроет сокет,
					// пока ConnectAsync висит на SYN-ретрансмитах. Проверка RelayOn — под тем же
					// замком, что и снимок/очистка списка в StopHotspotRelay.
					lock (RelayClients)
					{
						if (!RelayOn)
						{
							try
							{
								remote.Close();
							}
							catch
							{
							}
							remote = null;
							return;
						}
						RelayClients.Add(remote);
					}
					System.Threading.Tasks.Task connectTask = remote.ConnectAsync(cur, RelayPort);
					bool connected = false;
					try
					{
						int connectWait = (int)(retryDeadline - DateTime.UtcNow).TotalMilliseconds;
						if (connectWait > 6000)
						{
							connectWait = 6000;
						}
						if (connectWait < 500)
						{
							connectWait = 500;
						}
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
					if (!connected)
					{
						LogRelayOnce("Трикстер: точка доступа — релей: сервер " + host + " (" + cur + ") не ответил");
						lock (RelayClients)
						{
							RelayClients.Remove(remote);
						}
						try
						{
							remote.Close();
						}
						catch
						{
						}
						remote = null;
						if (!alternatesLoaded)
						{
							alternatesLoaded = true;
							candidates.AddRange(RelayAlternates(host, ip));
						}
						Interlocked.Increment(ref _relayRetries);
						continue;
					}
					used = cur;
					conn.Ip = cur.ToString();
					conn.ConnectMs = (DateTime.UtcNow.Ticks - conn.StartTicks) / 10000;
					rs = remote.GetStream();
					int trickAtSend = TrickOrDefault(host, LocalNet);
					rs.Write(buf, 0, have);
					Interlocked.Exchange(ref conn.HelloTicks, DateTime.UtcNow.Ticks);
					// Ждём первый байт ответа: мёртвый IP (TCP открыт, TLS молчит) отсеивается за RelayReplyTimeoutMs.
					// Последняя попытка (когда альтернативы уже перебраны) ждёт дольше — на случай медленного, но живого сервера.
					bool lastChance = alternatesLoaded && ci >= candidates.Count;
					int replyWait = lastChance ? 4000 : RelayReplyTimeoutMs;
					int remainMs = (int)(retryDeadline - DateTime.UtcNow).TotalMilliseconds;
					if (remainMs < 300)
					{
						remainMs = 300;
					}
					if (replyWait > remainMs)
					{
						replyWait = remainMs;
					}
					remote.ReceiveTimeout = replyWait;
					try
					{
						firstN = rs.Read(firstBuf, 0, firstBuf.Length);
					}
					catch
					{
						firstN = 0;
					}
					if (firstN > 0)
					{
						break;
					}
					if (!alternatesLoaded)
					{
						alternatesLoaded = true;
						candidates.AddRange(RelayAlternates(host, ip));
					}
					if (ci < candidates.Count && attempts < 4 && DateTime.UtcNow < retryDeadline)
					{
						// Сервер не ответил на ClientHello, а другой адрес есть — приём для хоста не сработал: просим движок
						// сразу переключить его на следующий, не дожидаясь RST/ретрансмит, иначе релей платит таймаутом
						// за каждую новую попытку. Только когда есть куда повторять: хост с одним IP мог просто не успеть
						// ответить за RelayReplyTimeoutMs, его не штрафуем. RelayOn/Running — чтобы остановка релея
						// (закрытие сокета) не считалась сбоем сервера.
						lock (RelayFailLock)
						{
							// RelayOn/Running перепроверяем под замком: StopHotspotRelay мог погасить релей между проверкой и сюда.
							if (RelayOn && Running && TrickOrDefault(host, LocalNet) == trickAtSend)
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
						LogRelayOnce("Трикстер: точка доступа — релей: " + host + " (" + cur + ") не ответил на ClientHello — пробую другой адрес");
						lock (RelayClients)
						{
							RelayClients.Remove(remote);
						}
						try
						{
							remote.Close();
						}
						catch
						{
						}
						remote = null;
						rs = null;
						Interlocked.Increment(ref _relayRetries);
						continue;
					}
					// Больше кандидатов нет: не рвём соединение по таймауту первого байта — сервер может быть
					// просто медленным. Снимаем таймаут и продолжаем качать, как в исходном поведении.
					keepWaiting = true;
					break;
				}
				if (remote == null || rs == null || (firstN <= 0 && !keepWaiting))
				{
					return;
				}
				if (!RelayOn)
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
				lock (RelayClients)
				{
					RelayLive.Add(conn);
				}
				LogRelayOnce("Трикстер: точка доступа — релей: " + host + " → " + (used != null ? used.ToString() : "?"));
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
				lock (RelayClients)
				{
					RelayLive.Remove(conn);
					RelayClients.Remove(client);
					if (remote != null)
					{
						RelayClients.Remove(remote);
					}
				}
				Interlocked.Decrement(ref _relayActive);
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
						if (ttfb >= 0)
						{
							Interlocked.Add(ref _relayTtfbSum, ttfb);
							Interlocked.Increment(ref _relayTtfbCount);
						}
						if (Log != null)
						{
							Log("Трикстер: точка доступа — релей: итог " + conn.Host + " (" + conn.Ip + ") — connect " + conn.ConnectMs + " мс, ответ " + ttfb + " мс, клиенту " + (toC / 1024) + " КБ, от клиента " + (fromC / 1024) + " КБ, " + total + " мс" + xfer);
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
				if (!RelayLogged.Add(text))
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

		private static List<IPAddress> RelayResolveAll(string host)
		{
			List<IPAddress> list = new List<IPAddress>();
			try
			{
				System.Threading.Tasks.Task<IPAddress[]> task = Dns.GetHostAddressesAsync(host);
				if (!task.Wait(4000))
				{
					task.ContinueWith(delegate(System.Threading.Tasks.Task<IPAddress[]> tt) { Exception ignored = tt.Exception; });
					return list;
				}
				foreach (IPAddress a in task.Result)
				{
					if (a.AddressFamily == AddressFamily.InterNetwork && !list.Contains(a))
					{
						list.Add(a);
					}
				}
			}
			catch
			{
			}
			return list;
		}

		// Альтернативные адреса для повторной попытки, если основной IP молчит после ClientHello.
		// *.googlevideo.com: сертификат общий wildcard (CN=*.googlevideo.com), поэтому подходит
		// любой узел googlevideo — берём адреса redirector.googlevideo.com.
		private static List<IPAddress> RelayAlternates(string host, IPAddress primary)
		{
			List<IPAddress> list = new List<IPAddress>();
			// Для *.googlevideo.com адреса redirector.googlevideo.com — первыми: остальные A-записи
			// имени часто лежат в заблокированной подсети, а лимит попыток невелик.
			if (host.EndsWith(".googlevideo.com", StringComparison.OrdinalIgnoreCase))
			{
				foreach (IPAddress a in RelayResolveAll("redirector.googlevideo.com"))
				{
					if (!a.Equals(primary) && !list.Contains(a))
					{
						list.Add(a);
					}
				}
			}
			foreach (IPAddress a in RelayResolveAll(host))
			{
				if (!a.Equals(primary) && !list.Contains(a))
				{
					list.Add(a);
				}
			}
			return list;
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
			try
			{
				// Асинхронный резолв с общим таймаутом: синхронный Dns.GetHostAddresses мог
				// задержать воркер после остановки релея на десятки секунд.
				System.Threading.Tasks.Task<IPAddress[]> task = Dns.GetHostAddressesAsync(host);
				if (!task.Wait(4000))
				{
					task.ContinueWith(delegate(System.Threading.Tasks.Task<IPAddress[]> tt) { Exception ignored = tt.Exception; });
					return null;
				}
				IPAddress[] addrs = task.Result;
				foreach (IPAddress a in addrs)
				{
					if (a.AddressFamily == AddressFamily.InterNetwork)
					{
						result = a;
						break;
					}
				}
			}
			catch
			{
				result = null;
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

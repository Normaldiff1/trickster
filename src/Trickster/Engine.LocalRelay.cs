using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace Trickster
{
	// 2.31.13: прозрачный локальный TCP-релей (флаг реестра LocalRelay; с 2.31.17 включён по умолчанию).
	// Соединения этого компьютера на 443 к целевым хостам заворачиваются так же, как телефон в точке доступа:
	//  1) DNS-запросы приложений (outbound UDP 53) перехватываются на layer-0; для целевых доменов отвечаем
	//     A = 127.0.0.1 (AAAA/прочие — NODATA), запрос не пропускаем; остальные пропускаем как есть;
	//  2) слушатель 127.0.0.1:443 читает SNI и отдаёт соединение тому же HandleRelayClient, что и у точки доступа
	//     (гонка IP, приёмы движка на исходящем соединении релея, телеметрия);
	//  3) собственный резолвер релея спрашивает DNS сам, с помеченного порта — его запросы перехват не трогает.
	// Ограничение (пилот): приложения, которые ходят по IP или через DoH/DoT, минуют перехват DNS и идут NAT-путём.
	// DNS-подмена действует на весь хост, а слушается только TCP 443: HTTP/80 и прочие TCP-порты целевого хоста
	// после подмены получат 127.0.0.1 и отказ; QUIC (UDP 443) на 127.0.0.1 не обслуживается — приложение откатится на TCP 443.
	// Перехват DNS — только IPv4 (UDP/53): IPv6-DNS-запросы приложений идут мимо (как и при IPv6-only DNS).
	// Свой резолвер спрашивает IPv6-DNS-серверы по UDP/53, а локальный stub 127.0.0.1 — по TCP/53; stub, пересылающий
	// upstream по UDP/53, пилотом не поддержан (его upstream-запрос будет перехвачен).
	internal static partial class TricksterEngine
	{
		private const string LocalRelayDnsFilter = "outbound and not loopback and udp and udp.DstPort == 53";

		internal static volatile bool LocalRelayEnabled;
		internal static volatile bool LocalRelayOn;
		private static IntPtr _localRelayDnsHandle;
		private static TcpListener _localRelayListener;
		private static Thread _localRelayDnsThread;
		private static Thread _localRelayAcceptThread;
		private static int _localRelayActive;
		private static long _localRelayAccepted;
		private static long _localRelayDnsRedirected;
		private static volatile string _localRelayLastError;
		// Start/Stop сериализованы до завершения старых потоков: новый запуск не пересекается со старым.
		private static readonly object LocalRelayLifecycleLock = new object();
		private static readonly object LocalRelayResolveLock = new object();
		private static readonly Dictionary<int, bool> LocalRelayResolvePorts = new Dictionary<int, bool>();
		// Тестовый шов: вызывается после снятия метки порта и до закрытия сокета (selftest проверяет порядок).
		internal static Action LocalRelayResolveBeforeCloseForTest;

		// 2.31.14: перехват исходящих TCP 443 этого ПК и перенаправление в слушатель 127.0.0.1:443
		// (приложения с DoH/жёстко заданным IP не идут через DNS-подмену, но их TCP 443 заворачивается сюда).
		// Исходящие пакеты потока (src = LocalIp:P, dst = OrigIp:443) переписываются в dst = 127.0.0.1:443
		// (порт P сохраняется); ответы слушателя (127.0.0.1:443 → LocalIp:P) — обратно в src = OrigIp:443.
		// Ключ потока — (LocalIp, P). Свои сокеты процесса (релей, пробы), трафик клиентов точки доступа
		// (192.168.137.0/24) и уже loopback-пакеты не трогаются.
		private const string LocalRelayRedirOutFilter = "outbound and not loopback and not impostor and tcp and tcp.DstPort == 443";
		// WinDivert считает loopback-пакеты только исходящими (outbound); impostor и не-outbound отсекаем от дублей/петель.
		private const string LocalRelayRedirInFilter = "outbound and loopback and not impostor and tcp and tcp.SrcPort == 443";
		// Запись живёт, пока по ней идёт трафик (LastTicks обновляется в обе стороны); 30 мин — только для чистки мёртвых.
		private const long LocalRelayRedirTtlMs = 1800000;
		private const int LocalRelayRedirMax = 2048;
		private static IntPtr _localRelayRedirHandle;
		private static IntPtr _localRelayRedirInHandle;
		private static Thread _localRelayRedirThread;
		private static Thread _localRelayRedirInThread;
		private static volatile bool LocalRelayRedirectOn;
		private static readonly object LocalRelayRedirLock = new object();
		private static readonly Dictionary<long, LocalRelayRedirEntry> LocalRelayRedirFlows = new Dictionary<long, LocalRelayRedirEntry>();
		// 2.31.15: порт клиента → ключ записи (нужен для ответов слушателя: у них dst = 127.0.0.1, LocalIp не узнать).
		private static readonly Dictionary<int, long> LocalRelayRedirPorts = new Dictionary<int, long>();
		// 2.31.15: поколение записи TCP-редиректа — Release старого обработчика не снимает индекс нового SYN.
		private static long _localRelayRedirTokenSeq;
		// 2.31.17: чистка истёкших записей не чаще раза в секунду (раньше O(N) на каждом SYN).
		private static long _localRelayLastPruneTicks;
		private static long _localRelayRedirected;
		// Тестовый шов: «порт принадлежит нашему процессу» без обращения к таблице TCP.
		internal static Func<int, bool> LocalRelayOwnPortForTest;

		private sealed class LocalRelayRedirEntry
		{
			public uint OrigIp;
			public uint LocalIp;
			// Интерфейс исходного SYN: ответ слушателя надо вводить именно в него (не в loopback IfIdx=1).
			public uint IfIdx;
			public uint SubIfIdx;
			public long LastTicks;
			public bool Claimed;
			public long Token;
		}

		public static long LocalRelayRedirected
		{
			get
			{
				return Interlocked.Read(ref _localRelayRedirected);
			}
		}

		public static bool LocalRelayActive
		{
			get
			{
				return LocalRelayOn;
			}
		}

		public static string LocalRelayError
		{
			get
			{
				return _localRelayLastError;
			}
		}

		public static long LocalRelayAccepted
		{
			get
			{
				return Interlocked.Read(ref _localRelayAccepted);
			}
		}

		public static long LocalRelayDns
		{
			get
			{
				return Interlocked.Read(ref _localRelayDnsRedirected);
			}
		}

		/// <summary>Включение/выключение из настроек: при работающем движке сразу поднимает или гасит релей.</summary>
		internal static void SetLocalRelay(bool on)
		{
			LocalRelayEnabled = on;
			if (!Running)
			{
				return;
			}
			if (on)
			{
				StartLocalRelay();
			}
			else
			{
				StopLocalRelay();
			}
		}

		internal static bool StartLocalRelay()
		{
			lock (LocalRelayLifecycleLock)
			{
			lock (RelayLock)
			{
				if (LocalRelayOn)
				{
					return true;
				}
				if (!Running || !LocalRelayEnabled)
				{
					return false;
				}
				_localRelayLastError = null;
				IntPtr h = IntPtr.Zero;
				IntPtr hrOut = IntPtr.Zero;
				IntPtr hrIn = IntPtr.Zero;
				TcpListener listener = null;
				bool listenerStarted = false;
				try
				{
					h = WinDivertOpen(LocalRelayDnsFilter, LayerNetwork, 0, 0uL);
					if (h == IntPtr.Zero || h == new IntPtr(-1))
					{
						_localRelayLastError = "WinDivertOpen DNS: код " + Marshal.GetLastWin32Error();
						h = IntPtr.Zero;
					}
					else
					{
						hrOut = WinDivertOpen(LocalRelayRedirOutFilter, LayerNetwork, 0, 0uL);
						if (hrOut == IntPtr.Zero || hrOut == new IntPtr(-1))
						{
							_localRelayLastError = "WinDivertOpen TCP-редирект: код " + Marshal.GetLastWin32Error();
							hrOut = IntPtr.Zero;
						}
						else
						{
							hrIn = WinDivertOpen(LocalRelayRedirInFilter, LayerNetwork, 0, 0uL);
							if (hrIn == IntPtr.Zero || hrIn == new IntPtr(-1))
							{
								_localRelayLastError = "WinDivertOpen TCP-редирект (ответы): код " + Marshal.GetLastWin32Error();
								hrIn = IntPtr.Zero;
							}
							else
							{
								listener = new TcpListener(IPAddress.Loopback, RelayPort);
								listener.Start();
								listenerStarted = true;
							}
						}
					}
				}
				catch (Exception ex)
				{
					_localRelayLastError = ex.Message;
				}
				if (h == IntPtr.Zero || hrOut == IntPtr.Zero || hrIn == IntPtr.Zero || listener == null || !listenerStarted)
				{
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
					if (hrOut != IntPtr.Zero)
					{
						try
						{
							WinDivertClose(hrOut);
						}
						catch
						{
						}
					}
					if (hrIn != IntPtr.Zero)
					{
						try
						{
							WinDivertClose(hrIn);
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
					return false;
				}
				_localRelayDnsHandle = h;
				_localRelayListener = listener;
				LocalRelayOn = true;
				// Ставим до запуска потоков: основной Loop уже не должен отправлять исходный SYN, пока
				// редирект-хендл его не обработал (пакеты, попавшие в его очередь, поток разберёт при старте).
				LocalRelayRedirectOn = true;
				_localRelayRedirHandle = hrOut;
				_localRelayRedirInHandle = hrIn;
				bool dnsStarted = false;
				bool redirStarted = false;
				bool redirInStarted = false;
				try
				{
					Thread dnsThread = new Thread(new ParameterizedThreadStart(LoopLocalRelayDns));
					dnsThread.IsBackground = true;
					dnsThread.Name = "Trickster-localrelay-dns";
					_localRelayDnsThread = dnsThread;
					dnsThread.Start(h);
					dnsStarted = true;
					Thread acceptThread = new Thread(new ParameterizedThreadStart(LoopLocalRelayAccept));
					acceptThread.IsBackground = true;
					acceptThread.Name = "Trickster-localrelay";
					_localRelayAcceptThread = acceptThread;
					acceptThread.Start(listener);
					Thread redirThread = new Thread(new ParameterizedThreadStart(LoopLocalRelayRedir));
					redirThread.IsBackground = true;
					redirThread.Name = "Trickster-localrelay-redir";
					_localRelayRedirThread = redirThread;
					redirThread.Start(hrOut);
					redirStarted = true;
					Thread redirInThread = new Thread(new ParameterizedThreadStart(LoopLocalRelayRedirIn));
					redirInThread.IsBackground = true;
					redirInThread.Name = "Trickster-localrelay-redir-in";
					_localRelayRedirInThread = redirInThread;
					redirInThread.Start(hrIn);
					redirInStarted = true;
				}
				catch (Exception ex2)
				{
					_localRelayLastError = "поток локального релея: " + ex2.Message;
					LocalRelayRedirectOn = false;
					LocalRelayOn = false;
					_localRelayAcceptThread = null;
					_localRelayDnsThread = null;
					_localRelayListener = null;
					_localRelayRedirThread = null;
					_localRelayRedirInThread = null;
					// Поле обнуляем после shutdown: поток (если стартовал) сам закроет хендл в finally.
					if (dnsStarted)
					{
						try
						{
							WinDivertShutdown(h, 3);
						}
						catch
						{
						}
					}
					_localRelayDnsHandle = IntPtr.Zero;
					if (redirStarted)
					{
						try
						{
							WinDivertShutdown(hrOut, 3);
						}
						catch
						{
						}
					}
					_localRelayRedirHandle = IntPtr.Zero;
					if (redirInStarted)
					{
						try
						{
							WinDivertShutdown(hrIn, 3);
						}
						catch
						{
						}
					}
					_localRelayRedirInHandle = IntPtr.Zero;
					try
					{
						listener.Stop();
					}
					catch
					{
					}
					if (!dnsStarted)
					{
						try
						{
							WinDivertClose(h);
						}
						catch
						{
						}
					}
					if (!redirStarted)
					{
						try
						{
							WinDivertClose(hrOut);
						}
						catch
						{
						}
					}
					if (!redirInStarted)
					{
						try
						{
							WinDivertClose(hrIn);
						}
						catch
						{
						}
					}
					return false;
				}
				if (Log != null)
				{
					Log("Трикстер: локальный релей включён (DNS + TCP " + RelayPort + " на 127.0.0.1, перехват TCP 443)");
				}
				return true;
			}
			}
		}

		internal static void StopLocalRelay()
		{
			lock (LocalRelayLifecycleLock)
			{
				IntPtr h;
				IntPtr hrOut;
				IntPtr hrIn;
				TcpListener lsn;
				Thread t1;
				Thread t2;
				Thread t3;
				Thread t4;
				lock (RelayFailLock)
				{
					lock (RelayLock)
					{
						LocalRelayRedirectOn = false;
						LocalRelayOn = false;
						h = _localRelayDnsHandle;
						hrOut = _localRelayRedirHandle;
						hrIn = _localRelayRedirInHandle;
						// Shutdown — под тем же замком и до обнуления поля: поток не успеет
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
						if (hrOut != IntPtr.Zero)
						{
							try
							{
								WinDivertShutdown(hrOut, 3);
							}
							catch
							{
							}
						}
						if (hrIn != IntPtr.Zero)
						{
							try
							{
								WinDivertShutdown(hrIn, 3);
							}
							catch
							{
							}
						}
						_localRelayDnsHandle = IntPtr.Zero;
						_localRelayRedirHandle = IntPtr.Zero;
						_localRelayRedirInHandle = IntPtr.Zero;
						lock (LocalRelayRedirLock)
						{
							LocalRelayRedirFlows.Clear();
							LocalRelayRedirPorts.Clear();
							_localRelayLastPruneTicks = 0L;
						}
						lsn = _localRelayListener;
						_localRelayListener = null;
						t1 = _localRelayDnsThread;
						_localRelayDnsThread = null;
						t2 = _localRelayAcceptThread;
						_localRelayAcceptThread = null;
						t3 = _localRelayRedirThread;
						_localRelayRedirThread = null;
						t4 = _localRelayRedirInThread;
						_localRelayRedirInThread = null;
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
				if (t1 != null)
				{
					try
					{
						t1.Join(3000);
					}
					catch
					{
					}
				}
				if (t2 != null)
				{
					try
					{
						t2.Join(2000);
					}
					catch
					{
					}
				}
				if (t3 != null)
				{
					try
					{
						t3.Join(2000);
					}
					catch
					{
					}
				}
				if (t4 != null)
				{
					try
					{
						t4.Join(2000);
					}
					catch
					{
					}
				}
				List<TcpClient> open;
				lock (LocalRelayClients)
				{
					open = new List<TcpClient>(LocalRelayClients);
					LocalRelayClients.Clear();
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
			}
		}

		internal static void ReleaseLocalRelayRedirHandle(IntPtr handle)
		{
			if (handle == IntPtr.Zero)
			{
				return;
			}
			lock (RelayLock)
			{
				bool wasRedir = handle == _localRelayRedirHandle || handle == _localRelayRedirInHandle;
				if (wasRedir)
				{
					bool wasOut = handle == _localRelayRedirHandle;
					IntPtr other = wasOut ? _localRelayRedirInHandle : _localRelayRedirHandle;
					if (wasOut)
					{
						_localRelayRedirHandle = IntPtr.Zero;
					}
					else
					{
						_localRelayRedirInHandle = IntPtr.Zero;
					}
					// 2.31.14: аварийный выход потока редиректа — перестаём заворачивать TCP 443 (иначе основной
					// Loop отбрасывал бы пакеты в никуда) и гасим локальный релей: будим DNS-поток и второй
					// redir-поток (их WinDivertRecv иначе остались бы заблокированными до следующего пакета,
					// а слушатель 127.0.0.1:443 — занятым); DNS-поток сам освободит слушатель и соединения.
					LocalRelayRedirectOn = false;
					LocalRelayOn = false;
					if (_localRelayLastError == null && Running)
					{
						_localRelayLastError = "TCP-редирект локального релея завершился";
					}
					IntPtr hDns = _localRelayDnsHandle;
					LocalRelayShutdown(hDns);
					LocalRelayShutdown(other);
				}
				try
				{
					WinDivertClose(handle);
				}
				catch
				{
				}
			}
		}

		// Тестовый шов: подменить хендл редиректа (selftest проверяет аварийный выход потока).
		internal static IntPtr LocalRelayRedirHandleForTest
		{
			get
			{
				return _localRelayRedirHandle;
			}
			set
			{
				lock (RelayLock)
				{
					_localRelayRedirHandle = value;
				}
			}
		}

		// Тестовые швы: подменить DNS-хендл и хендл ответов редиректа (selftest проверяет их пробуждение).
		internal static IntPtr LocalRelayDnsHandleForTest
		{
			get
			{
				return _localRelayDnsHandle;
			}
			set
			{
				lock (RelayLock)
				{
					_localRelayDnsHandle = value;
				}
			}
		}

		internal static IntPtr LocalRelayRedirInHandleForTest
		{
			get
			{
				return _localRelayRedirInHandle;
			}
			set
			{
				lock (RelayLock)
				{
					_localRelayRedirInHandle = value;
				}
			}
		}

		// Тестовый шов: подменить WinDivertShutdown при аварийном выходе redir-потока.
		internal static Action<IntPtr> LocalRelayShutdownForTest;

		private static void LocalRelayShutdown(IntPtr h)
		{
			if (h == IntPtr.Zero)
			{
				return;
			}
			Action<IntPtr> hook = LocalRelayShutdownForTest;
			if (hook != null)
			{
				hook(h);
				return;
			}
			try
			{
				WinDivertShutdown(h, 3);
			}
			catch
			{
			}
		}

		private static void LoopLocalRelayDns(object arg)
		{
			IntPtr handle = (IntPtr)arg;
			byte[] packet = new byte[65535];
			byte[] addr = new byte[AddrSize];
			int failCount = 0;
			try
			{
				while (Running && LocalRelayOn && handle == _localRelayDnsHandle)
				{
					uint readLen;
					if (!WinDivertRecv(handle, packet, (uint)packet.Length, out readLen, addr))
					{
						if (!Running || !LocalRelayOn || handle != _localRelayDnsHandle)
						{
							break;
						}
						failCount++;
						if (failCount == 1)
						{
							_localRelayLastError = "WinDivertRecv DNS: код " + Marshal.GetLastWin32Error();
							LogRelayOnce("Трикстер: локальный релей: ошибка приёма DNS, код " + Marshal.GetLastWin32Error());
						}
						if (failCount >= 10)
						{
							break;
						}
						Thread.Sleep(50);
						continue;
					}
					failCount = 0;
					bool handled = false;
					try
					{
						handled = HandleLocalRelayDnsPacket(packet, (int)readLen, handle, addr);
					}
					catch
					{
						handled = false;
					}
					if (!handled)
					{
						uint written;
						try
						{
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
				ReleaseLocalRelayDnsHandle(handle);
			}
		}

		private static void ReleaseLocalRelayDnsHandle(IntPtr handle)
		{
			TcpListener lsn = null;
			List<TcpClient> open = null;
			lock (RelayLock)
			{
				if (handle != IntPtr.Zero && _localRelayDnsHandle == handle)
				{
					_localRelayDnsHandle = IntPtr.Zero;
					LocalRelayRedirectOn = false;
					LocalRelayOn = false;
					lsn = _localRelayListener;
					_localRelayListener = null;
					_localRelayDnsThread = null;
					_localRelayAcceptThread = null;
					if (_localRelayLastError == null && Running)
					{
						_localRelayLastError = "DNS-поток локального релея завершился";
					}
					lock (LocalRelayClients)
					{
						open = new List<TcpClient>(LocalRelayClients);
						LocalRelayClients.Clear();
					}
				}
				// Хендл закрываем под тем же замком, под которым StopLocalRelay делает WinDivertShutdown:
				// shutdown не может прийти на уже закрытый хендл.
				try
				{
					WinDivertClose(handle);
				}
				catch
				{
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
			if (open != null)
			{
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
			}
		}

		private static void LoopLocalRelayAccept(object arg)
		{
			TcpListener listener = (TcpListener)arg;
			while (Running && LocalRelayOn && listener == _localRelayListener)
			{
				TcpClient client;
				try
				{
					client = listener.AcceptTcpClient();
				}
				catch
				{
					if (!Running || !LocalRelayOn || listener != _localRelayListener)
					{
						break;
					}
					Thread.Sleep(50);
					continue;
				}
				if (!Running || !LocalRelayOn || listener != _localRelayListener)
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
				bool accepted = false;
				long redirKey = 0L;
				long redirToken = 0L;
				uint redirOrig = 0u;
				try
				{
					IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
					accepted = ep != null && LocalRelayPeerAllowed(ep);
					if (accepted && ep != null)
					{
						redirKey = LocalRelayTakeRedir(ep.Port, out redirToken, out redirOrig);
					}
				}
				catch
				{
				}
				if (accepted && Interlocked.Increment(ref _localRelayActive) > 256)
				{
					Interlocked.Decrement(ref _localRelayActive);
					accepted = false;
				}
				if (!accepted)
				{
					if (redirKey != 0L)
					{
						LocalRelayReleaseRedir(redirKey, redirToken);
					}
					try
					{
						client.Close();
					}
					catch
					{
					}
					continue;
				}
				Interlocked.Increment(ref _localRelayAccepted);
				lock (LocalRelayClients)
				{
					LocalRelayClients.Add(client);
				}
				try
				{
					LogRelayOnce("Трикстер: локальный релей: соединение " + client.Client.RemoteEndPoint);
				}
				catch
				{
				}
				try
				{
					Thread worker = new Thread(new ParameterizedThreadStart(HandleRelayClient));
					worker.IsBackground = true;
					worker.Name = "Trickster-localrelay-conn";
					worker.Start(new RelayJob { Client = client, Local = true, RedirKey = redirKey, RedirToken = redirToken, RedirOrigIp = redirOrig });
				}
				catch
				{
					if (redirKey != 0L)
					{
						LocalRelayReleaseRedir(redirKey, redirToken);
					}
					lock (LocalRelayClients)
					{
						LocalRelayClients.Remove(client);
					}
					Interlocked.Decrement(ref _localRelayActive);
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

		private static bool HandleLocalRelayDnsPacket(byte[] packet, int len, IntPtr handle, byte[] queryAddr)
		{
			if (packet == null || len < 20 + 8 + 12)
			{
				return false;
			}
			int ihl = (packet[0] & 0xF) * 4;
			if (ihl < 20 || ihl + 8 + 12 > len || packet[9] != 17)
			{
				return false;
			}
			int udp = ihl;
			int sport = (packet[udp] << 8) | packet[udp + 1];
			lock (LocalRelayResolveLock)
			{
				if (LocalRelayResolvePorts.ContainsKey(sport))
				{
					return false;
				}
			}
			int ipLen;
			string host;
			byte[] outPkt = BuildLocalRelayDnsPacket(packet, len, out ipLen, out host);
			if (outPkt == null || ipLen <= 0)
			{
				return false;
			}
			byte[] addr = LocalRelayDnsResponseAddr(queryAddr);
			if (!WinDivertHelperCalcChecksums(outPkt, (uint)ipLen, addr, 0uL))
			{
				LogRelayOnce("Трикстер: локальный релей: DNS-ответ — контрольные суммы не посчитаны");
				return false;
			}
			uint written;
			if (!WinDivertSend(handle, outPkt, (uint)ipLen, out written, addr))
			{
				LogRelayOnce("Трикстер: локальный релей: DNS-ответ не ушёл, код " + Marshal.GetLastWin32Error());
				return false;
			}
			Interlocked.Increment(ref _localRelayDnsRedirected);
			LogRelayOnce("Трикстер: локальный релей: DNS " + host + " → 127.0.0.1 (ответ " + ipLen + " Б отправлен)");
			return true;
		}

		/// <summary>
		/// Адрес для ответа приложению этого ПК: копия адреса запроса (IfIdx/SubIfIdx нужны входящей инъекции WinDivert),
		/// без Outbound и прочих флагов, с контрольными суммами IP и UDP.
		/// </summary>
		internal static byte[] LocalRelayDnsResponseAddr(byte[] queryAddr)
		{
			byte[] addr = new byte[AddrSize];
			if (queryAddr != null)
			{
				Buffer.BlockCopy(queryAddr, 0, addr, 0, Math.Min(queryAddr.Length, AddrSize));
			}
			addr[8] = (byte)LayerNetwork;
			addr[10] = (byte)(0x20 | 0x80);
			return addr;
		}

		/// <summary>Полный IP/UDP-пакет DNS-ответа приложению ПК: src = DNS-сервер из запроса, dst = адрес ПК; A → 127.0.0.1.</summary>
		internal static byte[] BuildLocalRelayDnsPacket(byte[] packet, int len, out int outLen, out string host)
		{
			outLen = 0;
			host = null;
			int respLen;
			byte[] resp = BuildDnsRedirect(packet, len, new byte[] { 127, 0, 0, 1 }, out respLen, out host);
			if (resp == null || respLen <= 0)
			{
				return null;
			}
			int ihl = (packet[0] & 0xF) * 4;
			int udp = ihl;
			int appPort = (packet[udp] << 8) | packet[udp + 1];
			int ipLen = 20 + 8 + respLen;
			byte[] outPkt = new byte[ipLen];
			outPkt[0] = 0x45;
			outPkt[2] = (byte)(ipLen >> 8);
			outPkt[3] = (byte)(ipLen & 0xFF);
			outPkt[6] = 0x40;
			outPkt[8] = 64;
			outPkt[9] = 17;
			Buffer.BlockCopy(packet, 16, outPkt, 12, 4);
			Buffer.BlockCopy(packet, 12, outPkt, 16, 4);
			outPkt[20] = 0;
			outPkt[21] = 53;
			outPkt[22] = (byte)(appPort >> 8);
			outPkt[23] = (byte)(appPort & 0xFF);
			int ulen = 8 + respLen;
			outPkt[24] = (byte)(ulen >> 8);
			outPkt[25] = (byte)(ulen & 0xFF);
			Buffer.BlockCopy(resp, 0, outPkt, 28, respLen);
			outLen = ipLen;
			return outPkt;
		}

		/// <summary>Резолв в обход перехвата DNS локального релея (помеченные порты): обычный Dns.GetHostAddressesAsync
		/// при включённом локальном релее вернул бы 127.0.0.1. Нужен релею, пробам движка и автопоиску IP.</summary>
		internal static IPAddress[] ResolveHostDirect(string host, int timeoutMs)
		{
			IPAddress literal;
			if (!string.IsNullOrEmpty(host) && IPAddress.TryParse(host, out literal))
			{
				return new IPAddress[1] { literal };
			}
			// Перехват DNS отвечает 127.0.0.1 только целевым хостам (RelayTargetHost); для остальных
			// системный резолвер безопасен и учитывает hosts-файл, NRPT и DoH-политики.
			if (LocalRelayOn && RelayTargetHost(host.TrimEnd('.').ToLowerInvariant()))
			{
				return LocalRelayDnsResolve(host, timeoutMs);
			}
			try
			{
				System.Threading.Tasks.Task<IPAddress[]> task = Dns.GetHostAddressesAsync(host);
				if (!task.Wait(timeoutMs))
				{
					task.ContinueWith(delegate(System.Threading.Tasks.Task<IPAddress[]> tt) { Exception ignored = tt.Exception; });
					return null;
				}
				return task.Result;
			}
			catch
			{
				return null;
			}
		}

		private static List<IPAddress> LocalRelayDnsServers()
		{
			List<IPAddress> list = new List<IPAddress>();
			try
			{
				foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
				{
					if (ni.OperationalStatus != OperationalStatus.Up)
					{
						continue;
					}
					IPInterfaceProperties props = ni.GetIPProperties();
					foreach (IPAddress dns in props.DnsAddresses)
					{
						// Loopback-DNS (локальный stub 127.0.0.1) спрашиваем напрямую: фильтр перехвата исключает loopback,
						// поэтому наш запрос не заворачивается. IPv6-DNS поддерживаем, если резолвер настроен только на него.
						if ((dns.AddressFamily == AddressFamily.InterNetwork || dns.AddressFamily == AddressFamily.InterNetworkV6)
							&& !dns.Equals(IPAddress.Any) && !dns.Equals(IPAddress.IPv6Any) && !list.Contains(dns))
						{
							list.Add(dns);
						}
					}
				}
			}
			catch
			{
			}
			return list;
		}

		// Свой DNS-запрос с помеченного порта: его пакеты перехват DNS пропускает как есть (см. LocalRelayResolvePorts).
		private static IPAddress[] LocalRelayDnsResolve(string host, int timeoutMs)
		{
			List<IPAddress> result = new List<IPAddress>();
			if (string.IsNullOrEmpty(host))
			{
				return result.ToArray();
			}
			List<IPAddress> servers = LocalRelayDnsServers();
			if (servers.Count == 0)
			{
				return result.ToArray();
			}
			DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
			ushort id = (ushort)((DateTime.UtcNow.Ticks ^ (long)(host.GetHashCode() & 0x7FFFFFFF)) & 0xFFFF);
			byte[] query = BuildDnsQuery(host, id);
			if (query == null)
			{
				return result.ToArray();
			}
			foreach (IPAddress server in servers)
			{
				int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
				if (left < 100)
				{
					break;
				}
				UdpClient udp = null;
				int port = 0;
				try
				{
					bool v6 = server.AddressFamily == AddressFamily.InterNetworkV6;
					int waitMs = Math.Min(left, 1500);
					if (IPAddress.IsLoopback(server))
					{
						// Локальный stub-DNS спрашиваем по TCP/53: фильтр перехвата ловит только UDP/53,
						// поэтому наш запрос не заворачивается (upstream самого stub по UDP/53 пилотом не поддержан).
						byte[] tcpResp = QueryDnsTcp(server, query, waitMs);
						if (tcpResp != null)
						{
							List<IPAddress> got = new List<IPAddress>();
							ParseDnsAnswers(tcpResp, tcpResp.Length, got);
							foreach (IPAddress a in got)
							{
								if (RelayUsableIp(a) && !result.Contains(a))
								{
									result.Add(a);
								}
							}
						}
						if (result.Count > 0)
						{
							break;
						}
						continue;
					}
					udp = new UdpClient(v6 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
					udp.Client.Bind(new IPEndPoint(v6 ? IPAddress.IPv6Any : IPAddress.Any, 0));
					port = ((IPEndPoint)udp.Client.LocalEndPoint).Port;
					lock (LocalRelayResolveLock)
					{
						LocalRelayResolvePorts[port] = true;
					}
					udp.Connect(server, 53);
					udp.Send(query, query.Length);
					DateTime serverDeadline = DateTime.UtcNow.AddMilliseconds(waitMs);
					while (DateTime.UtcNow < serverDeadline)
					{
						int wait = (int)(serverDeadline - DateTime.UtcNow).TotalMilliseconds;
						if (wait < 1)
						{
							break;
						}
						udp.Client.ReceiveTimeout = wait;
						IPEndPoint from = null;
						byte[] resp = udp.Receive(ref from);
						if (resp == null || resp.Length < 12 || resp[0] != query[0] || resp[1] != query[1])
						{
							continue;
						}
						List<IPAddress> got = new List<IPAddress>();
						ParseDnsAnswers(resp, resp.Length, got);
						foreach (IPAddress a in got)
						{
							if (RelayUsableIp(a) && !result.Contains(a))
							{
								result.Add(a);
							}
						}
						if (result.Count > 0)
						{
							break;
						}
						break;
					}
				}
				catch
				{
				}
				finally
				{
					LocalRelayResolveDone(udp, port);
				}
				if (result.Count == 0)
				{
					// 2.31.19: UDP/53 для части доменов молчит (провайдерский DPI) — тот же вопрос по TCP/53.
					int leftTcp = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
					if (leftTcp >= 100)
					{
						byte[] tcpResp = QueryDnsTcp(server, query, Math.Min(leftTcp, 1500));
						if (tcpResp != null)
						{
							List<IPAddress> gotTcp = new List<IPAddress>();
							ParseDnsAnswers(tcpResp, tcpResp.Length, gotTcp);
							foreach (IPAddress a in gotTcp)
							{
								if (RelayUsableIp(a) && !result.Contains(a))
								{
									result.Add(a);
								}
							}
						}
					}
				}
				if (result.Count > 0)
				{
					break;
				}
			}
			return result.ToArray();
		}

		// Сначала снимаем метку порта, потом закрываем сокет: другой резолвер не успеет занять тот же порт
		// и добавить метку, которую потом удалил бы наш finally (иначе его DNS-запрос перехватится).
		internal static void LocalRelayResolveDone(UdpClient udp, int port)
		{
			if (port > 0)
			{
				lock (LocalRelayResolveLock)
				{
					LocalRelayResolvePorts.Remove(port);
				}
			}
			Action beforeClose = LocalRelayResolveBeforeCloseForTest;
			if (beforeClose != null)
			{
				beforeClose();
			}
			if (udp != null)
			{
				try
				{
					udp.Close();
				}
				catch
				{
				}
			}
		}

		// DNS-запрос по TCP/53 (для локального stub-DNS): 2 байта длины запроса, затем ответ с префиксом длины.
		private static byte[] QueryDnsTcp(IPAddress server, byte[] query, int waitMs)
		{
			TcpClient tcp = null;
			try
			{
				DateTime deadline = DateTime.UtcNow.AddMilliseconds(waitMs);
				tcp = new TcpClient(server.AddressFamily);
				IAsyncResult ar = tcp.BeginConnect(server, 53, null, null);
				if (!ar.AsyncWaitHandle.WaitOne(waitMs))
				{
					return null;
				}
				tcp.EndConnect(ar);
				NetworkStream ns = tcp.GetStream();
				int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
				if (left < 1)
				{
					return null;
				}
				ns.WriteTimeout = left;
				byte[] req = new byte[2 + query.Length];
				req[0] = (byte)(query.Length >> 8);
				req[1] = (byte)(query.Length & 0xFF);
				Buffer.BlockCopy(query, 0, req, 2, query.Length);
				ns.Write(req, 0, req.Length);
				byte[] head = new byte[2];
				int got = 0;
				while (got < 2)
				{
					left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
					if (left < 1)
					{
						return null;
					}
					ns.ReadTimeout = left;
					int n = ns.Read(head, got, 2 - got);
					if (n <= 0)
					{
						return null;
					}
					got += n;
				}
				int len = (head[0] << 8) | head[1];
				if (len < 12 || len > 4096)
				{
					return null;
				}
				byte[] resp = new byte[len];
				got = 0;
				while (got < len)
				{
					left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
					if (left < 1)
					{
						return null;
					}
					ns.ReadTimeout = left;
					int n = ns.Read(resp, got, len - got);
					if (n <= 0)
					{
						return null;
					}
					got += n;
				}
				if (resp[0] != query[0] || resp[1] != query[1])
				{
					return null;
				}
				return resp;
			}
			catch
			{
				return null;
			}
			finally
			{
				if (tcp != null)
				{
					try
					{
						tcp.Close();
					}
					catch
					{
					}
				}
			}
		}

		internal static byte[] BuildDnsQuery(string host, ushort id)
		{
			string trimmed = host.TrimEnd('.');
			if (trimmed.Length == 0 || trimmed.Length > 253)
			{
				return null;
			}
			string[] parts = trimmed.Split('.');
			List<byte> name = new List<byte>();
			foreach (string part in parts)
			{
				if (part.Length == 0 || part.Length > 63)
				{
					return null;
				}
				name.Add((byte)part.Length);
				foreach (char ch in part)
				{
					if (ch > 0x7F)
					{
						return null;
					}
					name.Add((byte)ch);
				}
			}
			name.Add(0);
			byte[] q = new byte[12 + name.Count + 4];
			q[0] = (byte)(id >> 8);
			q[1] = (byte)(id & 0xFF);
			q[2] = 0x01;
			q[5] = 1;
			name.CopyTo(q, 12);
			int p = 12 + name.Count;
			q[p + 1] = 1;
			q[p + 3] = 1;
			return q;
		}

		internal static void ParseDnsAnswers(byte[] resp, int len, List<IPAddress> result)
		{
			try
			{
				int qd = (resp[4] << 8) | resp[5];
				int an = (resp[6] << 8) | resp[7];
				int p = 12;
				for (int i = 0; i < qd; i++)
				{
					p = SkipDnsName(resp, len, p);
					if (p < 0 || p + 4 > len)
					{
						return;
					}
					p += 4;
				}
				for (int i = 0; i < an; i++)
				{
					p = SkipDnsName(resp, len, p);
					if (p < 0 || p + 10 > len)
					{
						return;
					}
					int type = (resp[p] << 8) | resp[p + 1];
					int cls = (resp[p + 2] << 8) | resp[p + 3];
					int rdlen = (resp[p + 8] << 8) | resp[p + 9];
					p += 10;
					if (p + rdlen > len)
					{
						return;
					}
					if (type == 1 && cls == 1 && rdlen == 4)
					{
						IPAddress a = new IPAddress(new byte[] { resp[p], resp[p + 1], resp[p + 2], resp[p + 3] });
						if (!result.Contains(a))
						{
							result.Add(a);
						}
					}
					p += rdlen;
				}
			}
			catch
			{
			}
		}

		private static int SkipDnsName(byte[] buf, int len, int p)
		{
			int guard = 0;
			while (p < len && guard++ < 128)
			{
				int l = buf[p];
				if (l == 0)
				{
					return p + 1;
				}
				if ((l & 0xC0) == 0xC0)
				{
					return p + 2;
				}
				if ((l & 0xC0) != 0)
				{
					return -1;
				}
				p += 1 + l;
			}
			return -1;
		}

		private static uint IpToUint(byte[] b, int o)
		{
			return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
		}

		private static void UintToIp(uint v, byte[] b, int o)
		{
			b[o] = (byte)(v >> 24);
			b[o + 1] = (byte)(v >> 16);
			b[o + 2] = (byte)(v >> 8);
			b[o + 3] = (byte)v;
		}

		internal static uint LocalRelayIpToUint(IPAddress ip)
		{
			if (ip == null)
			{
				return 0u;
			}
			byte[] b = ip.GetAddressBytes();
			if (b.Length != 4)
			{
				return 0u;
			}
			return IpToUint(b, 0);
		}

		internal static string LocalRelayIpText(uint v)
		{
			return ((v >> 24) & 0xFF) + "." + ((v >> 16) & 0xFF) + "." + ((v >> 8) & 0xFF) + "." + (v & 0xFF);
		}

		private static bool LocalRelayIsHotspotAddr(uint ip)
		{
			return (ip & 0xFFFFFF00u) == 0xC0A88900u;
		}

		// 2.31.15: запись убирается вместе с индексом порта клиента (индекс ведёт к записи, пока она жива).
		private static void RemoveRedirLocked(long key)
		{
			LocalRelayRedirFlows.Remove(key);
			int port = (int)(key & 0xFFFF);
			long k;
			if (LocalRelayRedirPorts.TryGetValue(port, out k) && k == key)
			{
				LocalRelayRedirPorts.Remove(port);
			}
		}

		private static void PruneRedirLocked(long nowTicks)
		{
			List<long> gone = null;
			foreach (KeyValuePair<long, LocalRelayRedirEntry> kv in LocalRelayRedirFlows)
			{
				// 2.31.19: активные (Claimed) записи не удаляем по TTL — их снимает finally после конца обработки
				if (kv.Value.Claimed)
				{
					continue;
				}
				if ((nowTicks - kv.Value.LastTicks) / 10000L > LocalRelayRedirTtlMs)
				{
					if (gone == null)
					{
						gone = new List<long>();
					}
					gone.Add(kv.Key);
				}
			}
			if (gone != null)
			{
				foreach (long k in gone)
				{
					RemoveRedirLocked(k);
				}
			}
			// 2.31.14: лимит соблюдается и при активных записях — вытесняем самые старые (LastTicks).
			while (LocalRelayRedirFlows.Count > LocalRelayRedirMax)
			{
				long oldestKey = 0;
				long oldestTicks = long.MaxValue;
				bool found = false;
				foreach (KeyValuePair<long, LocalRelayRedirEntry> kv2 in LocalRelayRedirFlows)
				{
					// 2.31.18: активные (Claimed) записи не вытесняем, пока есть неактивные
					if (kv2.Value.Claimed)
					{
						continue;
					}
					if (kv2.Value.LastTicks < oldestTicks)
					{
						oldestTicks = kv2.Value.LastTicks;
						oldestKey = kv2.Key;
						found = true;
					}
				}
				if (!found)
				{
					// 2.31.19: все записи активны — лимит временно превышаем (новые SYN не заворачиваются до освобождения),
					// активные соединения не рвём
					break;
				}
				RemoveRedirLocked(oldestKey);
			}
		}

		internal static bool LocalRelayPeerAllowed(IPEndPoint ep)
		{
			if (ep == null)
			{
				return false;
			}
			if (IPAddress.IsLoopback(ep.Address))
			{
				return true;
			}
			long key = ((long)LocalRelayIpToUint(ep.Address) << 16) | (uint)ep.Port;
			lock (LocalRelayRedirLock)
			{
				LocalRelayRedirEntry e;
				if (!LocalRelayRedirFlows.TryGetValue(key, out e))
				{
					return false;
				}
				// 2.31.19: активная (Claimed) запись не истекает — её снимает finally обработчика
				return e.Claimed || (DateTime.UtcNow.Ticks - e.LastTicks) / 10000L <= LocalRelayRedirTtlMs;
			}
		}

		// 2.31.15: слушатель принял соединение с портом клиента clientPort — забираем запись TCP-редиректа
		// (одна запись — одно принятое соединение; индекс порта живёт до конца обработки в релее).
		// Токен записи: Release старого обработчика не должен снять индекс нового SYN на тот же (LocalIp, порт).
		internal static long LocalRelayTakeRedir(int clientPort, out long token, out uint origIp)
		{
			token = 0L;
			origIp = 0u;
			long nowTicks = DateTime.UtcNow.Ticks;
			lock (LocalRelayRedirLock)
			{
				long key;
				if (!LocalRelayRedirPorts.TryGetValue(clientPort, out key))
				{
					return 0L;
				}
				LocalRelayRedirEntry e;
				if (!LocalRelayRedirFlows.TryGetValue(key, out e) || e.Claimed || (nowTicks - e.LastTicks) / 10000L > 15000L)
				{
					return 0L;
				}
				e.Claimed = true;
				token = e.Token;
				origIp = e.OrigIp;
				return key;
			}
		}

		/// <summary>Исходный адрес сервера для соединения, завёрнутого TCP-редиректом (0 — не найдено).</summary>
		internal static uint LocalRelayRedirOrigByKey(long key)
		{
			long nowTicks = DateTime.UtcNow.Ticks;
			lock (LocalRelayRedirLock)
			{
				LocalRelayRedirEntry e;
				if (!LocalRelayRedirFlows.TryGetValue(key, out e))
				{
					return 0u;
				}
				// 2.31.19: активная (Claimed) запись лениво не истекает
				if (!e.Claimed && (nowTicks - e.LastTicks) / 10000L > LocalRelayRedirTtlMs)
				{
					RemoveRedirLocked(key);
					return 0u;
				}
				return e.OrigIp;
			}
		}

		// 2.31.15: обработчик соединения закончил — индекс порта больше не нужен; сама запись остаётся для
		// исходящих пакетов этого потока (не-SYN идут по ключу LocalIp:порт) до TTL/вытеснения.
		// Снимаем индекс только если он всё ещё указывает на нашу запись (тот же токен): старый finally
		// не должен убирать индекс нового SYN, пришедшего на тот же (LocalIp, порт).
		internal static void LocalRelayReleaseRedir(long key, long token)
		{
			lock (LocalRelayRedirLock)
			{
				LocalRelayRedirEntry e;
				if (LocalRelayRedirFlows.TryGetValue(key, out e))
				{
					if (e.Token != token)
					{
						return;
					}
					// 2.31.19: обработчик соединения закончил — запись снова неактивна: её можно удалить по TTL
					// или вытеснить; сама запись остаётся для не-SYN пакетов этого потока до TTL.
					e.Claimed = false;
				}
				int port = (int)(key & 0xFFFF);
				long k;
				if (LocalRelayRedirPorts.TryGetValue(port, out k) && k == key)
				{
					LocalRelayRedirPorts.Remove(port);
				}
			}
		}

		[DllImport("iphlpapi.dll")]
		private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved);

		private static readonly int LocalRelaySelfPid = Process.GetCurrentProcess().Id;

		private static int LocalRelayPortOwnerPid(int port)
		{
			try
			{
				int size = 0;
				GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 5, 0u);
				if (size <= 0)
				{
					return -1;
				}
				// 2.31.14: таблица может вырасти между запросами — повторяем с фактическим размером.
				for (int attempt = 0; attempt < 3; attempt++)
				{
					int sz = size + 4096;
					IntPtr buf = Marshal.AllocHGlobal(sz);
					try
					{
						uint rc = GetExtendedTcpTable(buf, ref sz, false, 2, 5, 0u);
						if (rc == 122u)
						{
							// ERROR_INSUFFICIENT_BUFFER: sz — нужный размер, пробуем ещё раз
							size = sz;
							continue;
						}
						if (rc != 0u)
						{
							return -1;
						}
						int n = Marshal.ReadInt32(buf);
						long p = buf.ToInt64() + 4;
						for (int i = 0; i < n; i++, p += 24)
						{
							// 2.31.16: строки LISTEN(2) и TIME_WAIT(11) — не клиентские сокеты; без этого фильтра
							// первое попавшееся совпадение порта (bOrder=false) могло вернуть чужой PID.
							int st = Marshal.ReadInt32(new IntPtr(p), 0);
							if (st == 2 || st == 11)
							{
								continue;
							}
							int raw = Marshal.ReadInt32(new IntPtr(p), 8) & 0xFFFF;
							int lp = ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);
							if (lp == port)
							{
								return Marshal.ReadInt32(new IntPtr(p), 20);
							}
						}
						return 0;
					}
					finally
					{
						Marshal.FreeHGlobal(buf);
					}
				}
			}
			catch
			{
			}
			return -1;
		}

		/// <summary>Порт принадлежит нашему процессу (релей, пробы) — такие соединения не заворачиваем.</summary>
		internal static bool LocalRelayOwnPort(int port)
		{
			if (LocalRelayOwnPortForTest != null)
			{
				return LocalRelayOwnPortForTest(port);
			}
			if (IsRelayLocalPort(port))
			{
				return true;
			}
			int pid = LocalRelayPortOwnerPid(port);
			if (pid < 0)
			{
				// таблица TCP недоступна — не заворачиваем (лучше пропустить пакет, чем зациклить свой)
				return true;
			}
			return pid == LocalRelaySelfPid;
		}

		// 2.31.16: LAN/служебные/мультикаст-назначения не заворачиваем — только внешний TCP 443.
		internal static bool LocalRelaySkipDst(uint dst)
		{
			uint o1 = (dst >> 24) & 0xFFu;
			uint o2 = (dst >> 16) & 0xFFu;
			return o1 == 10u || o1 == 127u || o1 >= 224u
				|| (o1 == 172u && o2 >= 16u && o2 <= 31u)
				|| (o1 == 192u && o2 == 168u)
				|| (o1 == 169u && o2 == 254u);
		}

		/// <summary>
		/// Решение и переписывание исходящего пакета (без отправки): src и dst → 127.0.0.1 (порт назначения 443,
		/// порт клиента P сохраняется, направление остаётся outbound — рецепт WinDivert issue #82 для прокси на
		/// 127.0.0.1); на SYN создаётся запись потока (LocalIp, P) → OrigIp. true — пакет переписан.
		/// </summary>
		internal static bool LocalRelayRedirOutbound(byte[] packet, int len, long nowTicks)
		{
			return LocalRelayRedirOutbound(packet, len, nowTicks, null);
		}

		internal static bool LocalRelayRedirOutbound(byte[] packet, int len, long nowTicks, byte[] addr)
		{
			if (packet == null || len < 40 || (packet[0] >> 4) != 4)
			{
				return false;
			}
			int ihl = (packet[0] & 0xF) * 4;
			if (ihl < 20 || len < ihl + 20 || packet[9] != 6)
			{
				return false;
			}
			int tcp = ihl;
			int sport = (packet[tcp] << 8) | packet[tcp + 1];
			int dport = (packet[tcp + 2] << 8) | packet[tcp + 3];
			if (dport != RelayPort)
			{
				return false;
			}
			uint src = IpToUint(packet, 12);
			uint dst = IpToUint(packet, 16);
			if (LocalRelaySkipDst(dst) || LocalRelayIsHotspotAddr(src))
			{
				return false;
			}
			int flags = packet[tcp + 13];
			bool syn = (flags & 0x02) != 0 && (flags & 0x10) == 0;
			if (syn && LocalRelayOwnPort(sport))
			{
				return false;
			}
			long key = ((long)src << 16) | (uint)sport;
			lock (LocalRelayRedirLock)
			{
				LocalRelayRedirEntry e;
				if (syn)
				{
					// 2.31.17: чистка истёкших записей не чаще раза в секунду (иначе O(N) на каждом SYN);
					// истёкшие записи всё равно отсекаются лениво при каждом обращении.
					if (_localRelayLastPruneTicks == 0L || nowTicks < _localRelayLastPruneTicks
						|| nowTicks - _localRelayLastPruneTicks >= TimeSpan.TicksPerSecond)
					{
						_localRelayLastPruneTicks = nowTicks;
						PruneRedirLocked(nowTicks);
					}
					// Индекс ответов (127.0.0.1:443 → 127.0.0.1:P) знает только порт клиента, поэтому порт
					// принадлежит одной записи: SYN с другого локального адреса на тот же порт не заворачиваем
					// (пойдёт напрямую), пока жива чужая запись.
					long otherKey;
					if (LocalRelayRedirPorts.TryGetValue(sport, out otherKey) && otherKey != key)
					{
						LocalRelayRedirEntry oe;
						if (LocalRelayRedirFlows.TryGetValue(otherKey, out oe)
							&& (nowTicks - oe.LastTicks) / 10000L <= LocalRelayRedirTtlMs)
						{
							return false;
						}
						LocalRelayRedirPorts.Remove(sport);
					}
					LocalRelayRedirEntry cur;
					if (LocalRelayRedirFlows.TryGetValue(key, out cur) && !cur.Claimed && cur.OrigIp == dst
						&& (nowTicks - cur.LastTicks) / 10000L <= LocalRelayRedirTtlMs)
					{
						// повтор SYN того же соединения до accept — запись и токен сохраняются;
						// 2.31.17: интерфейс мог смениться (ретрансмит пошёл через другую сеть) — берём свежий.
						cur.LastTicks = nowTicks;
						if (addr != null && addr.Length >= 24)
						{
							cur.IfIdx = BitConverter.ToUInt32(addr, 16);
							cur.SubIfIdx = BitConverter.ToUInt32(addr, 20);
						}
					}
					else
					{
						// 2.31.19: при заполненном лимите освобождаем самую старую неактивную запись; активные
						// (Claimed) не вытесняем — если все активны, новый SYN идёт напрямую
						if (LocalRelayRedirFlows.Count >= LocalRelayRedirMax)
						{
							long oldestKey = 0;
							long oldestTicks = long.MaxValue;
							bool foundFree = false;
							foreach (KeyValuePair<long, LocalRelayRedirEntry> kv in LocalRelayRedirFlows)
							{
								if (kv.Value.Claimed)
								{
									continue;
								}
								if (kv.Value.LastTicks < oldestTicks)
								{
									oldestTicks = kv.Value.LastTicks;
									oldestKey = kv.Key;
									foundFree = true;
								}
							}
							if (!foundFree)
							{
								return false;
							}
							RemoveRedirLocked(oldestKey);
						}
						// новый SYN на тот же (LocalIp, порт): новое поколение (токен), старый finally его не тронет
						e = new LocalRelayRedirEntry();
						e.OrigIp = dst;
						e.LocalIp = src;
						if (addr != null && addr.Length >= 24)
						{
							e.IfIdx = BitConverter.ToUInt32(addr, 16);
							e.SubIfIdx = BitConverter.ToUInt32(addr, 20);
						}
						e.LastTicks = nowTicks;
						e.Token = Interlocked.Increment(ref _localRelayRedirTokenSeq);
						LocalRelayRedirFlows[key] = e;
					}
					LocalRelayRedirPorts[sport] = key;
				}
				else
				{
					if (!LocalRelayRedirFlows.TryGetValue(key, out e) || e.OrigIp != dst)
					{
						return false;
					}
					// 2.31.19: активная (Claimed) запись лениво не истекает — только обновляем LastTicks
					if (!e.Claimed && (nowTicks - e.LastTicks) / 10000L > LocalRelayRedirTtlMs)
					{
						RemoveRedirLocked(key);
						return false;
					}
					// 2.31.14: пока по записи идёт трафик, она не истекает (чистит только PruneRedirLocked).
					e.LastTicks = nowTicks;
				}
				if (LocalRelayRedirFlows.Count > LocalRelayRedirMax)
				{
					_localRelayLastPruneTicks = nowTicks;
					PruneRedirLocked(nowTicks);
				}
			}
			UintToIp(0x7F000001u, packet, 12);
			UintToIp(0x7F000001u, packet, 16);
			packet[10] = 0;
			packet[11] = 0;
			packet[tcp + 16] = 0;
			packet[tcp + 17] = 0;
			return true;
		}

		/// <summary>
		/// Ответ слушателя 127.0.0.1:443 → приложению: src = OrigIp:443, dst = исходный локальный адрес
		/// приложения (LocalIp), порт назначения P сохраняется; запись ищется по порту клиента P.
		/// </summary>
		internal static bool LocalRelayRedirReply(byte[] packet, int len, long nowTicks)
		{
			uint ifIdxDummy, subIfIdxDummy;
			return LocalRelayRedirReply(packet, len, nowTicks, out ifIdxDummy, out subIfIdxDummy);
		}

		internal static bool LocalRelayRedirReply(byte[] packet, int len, long nowTicks, out uint ifIdx, out uint subIfIdx)
		{
			ifIdx = 0u;
			subIfIdx = 0u;
			if (packet == null || len < 40 || (packet[0] >> 4) != 4)
			{
				return false;
			}
			int ihl = (packet[0] & 0xF) * 4;
			if (ihl < 20 || len < ihl + 20 || packet[9] != 6)
			{
				return false;
			}
			int tcp = ihl;
			int sport = (packet[tcp] << 8) | packet[tcp + 1];
			int dport = (packet[tcp + 2] << 8) | packet[tcp + 3];
			if (sport != RelayPort)
			{
				return false;
			}
			uint src = IpToUint(packet, 12);
			uint dst = IpToUint(packet, 16);
			if (src != 0x7F000001u)
			{
				return false;
			}
			long key;
			uint orig;
			uint localIp;
			lock (LocalRelayRedirLock)
			{
				if (!LocalRelayRedirPorts.TryGetValue(dport, out key))
				{
					return false;
				}
				LocalRelayRedirEntry e;
				if (!LocalRelayRedirFlows.TryGetValue(key, out e))
				{
					return false;
				}
				// 2.31.19: активная (Claimed) запись лениво не истекает
				if (!e.Claimed && (nowTicks - e.LastTicks) / 10000L > LocalRelayRedirTtlMs)
				{
					RemoveRedirLocked(key);
					return false;
				}
				orig = e.OrigIp;
				localIp = e.LocalIp;
				ifIdx = e.IfIdx;
				subIfIdx = e.SubIfIdx;
				e.LastTicks = nowTicks;
			}
			UintToIp(orig, packet, 12);
			UintToIp(localIp, packet, 16);
			packet[10] = 0;
			packet[11] = 0;
			packet[tcp + 16] = 0;
			packet[tcp + 17] = 0;
			return true;
		}

		/// <summary>
		/// Основной Loop уже получил исходящий пакет этого потока — его обработает редирект-хендл;
		/// основной Loop должен такой пакет отбросить, иначе исходный SYN/данные уйдут к настоящему серверу.
		/// </summary>
		internal static bool LocalRelayShouldDrop(byte[] packet)
		{
			if (!LocalRelayRedirectOn || packet == null || (packet[0] >> 4) != 4 || packet[9] != 6)
			{
				return false;
			}
			int ihl = (packet[0] & 0xF) * 4;
			if (ihl < 20)
			{
				return false;
			}
			int tcp = ihl;
			int sport = (packet[tcp] << 8) | packet[tcp + 1];
			int dport = (packet[tcp + 2] << 8) | packet[tcp + 3];
			if (dport != RelayPort)
			{
				return false;
			}
			uint src = IpToUint(packet, 12);
			uint dst = IpToUint(packet, 16);
			if (LocalRelaySkipDst(dst) || LocalRelayIsHotspotAddr(src))
			{
				return false;
			}
			int flags = packet[tcp + 13];
			bool syn = (flags & 0x02) != 0 && (flags & 0x10) == 0;
			if (syn)
			{
				return !LocalRelayOwnPort(sport);
			}
			long key = ((long)src << 16) | (uint)sport;
			long nowTicks = DateTime.UtcNow.Ticks;
			lock (LocalRelayRedirLock)
			{
				LocalRelayRedirEntry e;
				if (!LocalRelayRedirFlows.TryGetValue(key, out e) || e.OrigIp != dst)
				{
					return false;
				}
				// 2.31.19: активная (Claimed) запись лениво не истекает
				if (!e.Claimed && (nowTicks - e.LastTicks) / 10000L > LocalRelayRedirTtlMs)
				{
					RemoveRedirLocked(key);
					return false;
				}
				return true;
			}
		}

		// 2.31.16: рецепт Tallow/TqkLibrary — Loopback=1, IfIdx=1, SubIfIdx=0, Outbound=1 (иначе WFP не отдаёт SYN слушателю loopback).
		// 2.31.17: вынесено в чистую функцию, чтобы самотест проверял итоговые байты WINDIVERT_ADDRESS.
		internal static void LocalRelayPrepareRedirAddr(byte[] addr)
		{
			addr[10] = (byte)(0x02 | 0x04 | 0x20 | 0x40);
			addr[16] = 1; addr[17] = 0; addr[18] = 0; addr[19] = 0;
			addr[20] = 0; addr[21] = 0; addr[22] = 0; addr[23] = 0;
		}

		// 2.31.16: ответ слушателя вводим как inbound на реальном интерфейсе клиента (IfIdx/SubIfIdx из SYN), не на loopback.
		internal static byte[] LocalRelayBuildReplyAddr(uint ifIdx, uint subIfIdx)
		{
			byte[] outAddr = new byte[AddrSize];
			outAddr[8] = (byte)LayerNetwork;
			outAddr[10] = (byte)(0x20 | 0x40);
			outAddr[16] = (byte)ifIdx; outAddr[17] = (byte)(ifIdx >> 8); outAddr[18] = (byte)(ifIdx >> 16); outAddr[19] = (byte)(ifIdx >> 24);
			outAddr[20] = (byte)subIfIdx; outAddr[21] = (byte)(subIfIdx >> 8); outAddr[22] = (byte)(subIfIdx >> 16); outAddr[23] = (byte)(subIfIdx >> 24);
			return outAddr;
		}

		private static bool RedirectLocalRelayPacket(byte[] packet, int len, byte[] addr, IntPtr handle)
		{
			if (!LocalRelayRedirOutbound(packet, len, DateTime.UtcNow.Ticks, addr))
			{
				return false;
			}
			LocalRelayPrepareRedirAddr(addr);
			if (!WinDivertHelperCalcChecksums(packet, (uint)len, addr, 0uL))
			{
				return true;
			}
			uint written;
			if (!WinDivertSend(handle, packet, (uint)len, out written, addr))
			{
				LogRelayOnce("Трикстер: локальный релей: TCP-редирект не отправлен, код " + Marshal.GetLastWin32Error());
			}
			else
			{
				Interlocked.Increment(ref _localRelayRedirected);
				LogRelayOnce("Трикстер: локальный релей: TCP 443 этого ПК завёрнут на 127.0.0.1 (перехват исходящих)");
			}
			return true;
		}

		private static bool RedirectLocalRelayReply(byte[] packet, int len, byte[] addr, IntPtr handle)
		{
			uint ifIdx, subIfIdx;
			if (!LocalRelayRedirReply(packet, len, DateTime.UtcNow.Ticks, out ifIdx, out subIfIdx))
			{
				return false;
			}
			// Пакет слушателя уже переписан — любой его дубль (например, не-outbound копия loopback) не пропускаем наружу.
			if ((addr[10] & 0x02) == 0)
			{
				return true;
			}
			// 2.31.16: вводим ответ как inbound на РЕАЛЬНОМ интерфейсе клиента (IfIdx/SubIfIdx из SYN), а не на loopback.
			byte[] outAddr = LocalRelayBuildReplyAddr(ifIdx, subIfIdx);
			if (!WinDivertHelperCalcChecksums(packet, (uint)len, outAddr, 0uL))
			{
				return true;
			}
			uint written;
			if (!WinDivertSend(handle, packet, (uint)len, out written, outAddr))
			{
				LogRelayOnce("Трикстер: локальный релей: ответ TCP-редиректа не отправлен, код " + Marshal.GetLastWin32Error());
			}
			return true;
		}

		private static void LoopLocalRelayRedir(object arg)
		{
			IntPtr handle = (IntPtr)arg;
			byte[] packet = new byte[65575];
			byte[] addr = new byte[AddrSize];
			int failCount = 0;
			try
			{
				while (Running && LocalRelayOn && handle == _localRelayRedirHandle)
				{
					uint readLen;
					if (!WinDivertRecv(handle, packet, (uint)packet.Length, out readLen, addr))
					{
						if (!Running || !LocalRelayOn || handle != _localRelayRedirHandle)
						{
							break;
						}
						failCount++;
						if (failCount == 1)
						{
							_localRelayLastError = "WinDivertRecv TCP-редирект: код " + Marshal.GetLastWin32Error();
							LogRelayOnce("Трикстер: локальный релей: ошибка приёма TCP-редиректа, код " + Marshal.GetLastWin32Error());
						}
						if (failCount >= 10)
						{
							break;
						}
						Thread.Sleep(50);
						continue;
					}
					failCount = 0;
					bool taken = false;
					try
					{
						taken = RedirectLocalRelayPacket(packet, (int)readLen, addr, handle);
					}
					catch
					{
						taken = false;
					}
					if (!taken)
					{
						uint written;
						try
						{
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
				ReleaseLocalRelayRedirHandle(handle);
			}
		}

		private static void LoopLocalRelayRedirIn(object arg)
		{
			IntPtr handle = (IntPtr)arg;
			byte[] packet = new byte[65575];
			byte[] addr = new byte[AddrSize];
			int failCount = 0;
			try
			{
				while (Running && LocalRelayOn && handle == _localRelayRedirInHandle)
				{
					uint readLen;
					if (!WinDivertRecv(handle, packet, (uint)packet.Length, out readLen, addr))
					{
						if (!Running || !LocalRelayOn || handle != _localRelayRedirInHandle)
						{
							break;
						}
						failCount++;
						if (failCount == 1)
						{
							_localRelayLastError = "WinDivertRecv TCP-редирект (ответы): код " + Marshal.GetLastWin32Error();
							LogRelayOnce("Трикстер: локальный релей: ошибка приёма ответов TCP-редиректа, код " + Marshal.GetLastWin32Error());
						}
						if (failCount >= 10)
						{
							break;
						}
						Thread.Sleep(50);
						continue;
					}
					failCount = 0;
					bool taken = false;
					try
					{
						taken = RedirectLocalRelayReply(packet, (int)readLen, addr, handle);
					}
					catch
					{
						taken = false;
					}
					if (!taken)
					{
						uint written;
						try
						{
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
				ReleaseLocalRelayRedirHandle(handle);
			}
		}
	}
}

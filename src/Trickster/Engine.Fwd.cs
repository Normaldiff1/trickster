using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Trickster
{
	// Раздача интернета с ноутбука (точка доступа Windows): телефон шлёт пакеты
	// в 192.168.137.0/24, Windows их форвардит на Wi-Fi и NAT-ит. Слушаем слой
	// FORWARD (исходящие от телефона), а подмены шлём через обычный исходящий
	// хендл _handle с NAT-парой «внешний адрес ноутбука : порт NAT» — эту пару
	// узнаём из SYN-ACK сервера (он приходит на внешний адрес ноутбука:порт).
	// Подробности и живые пробы — HANDOVER §18.40.
	internal static partial class TricksterEngine
	{
		private const int LayerNetworkForward = 1;

		private const string FwdPorts = "tcp.DstPort == 80 or tcp.DstPort == 443 or tcp.DstPort == 2053 or tcp.DstPort == 2083 or tcp.DstPort == 2087 or tcp.DstPort == 2096 or tcp.DstPort == 4443 or tcp.DstPort == 8443 or tcp.DstPort == 9443";

		private const string FwdLearnPorts = "tcp.SrcPort == 80 or tcp.SrcPort == 443 or tcp.SrcPort == 2053 or tcp.SrcPort == 2083 or tcp.SrcPort == 2087 or tcp.SrcPort == 2096 or tcp.SrcPort == 4443 or tcp.SrcPort == 8443 or tcp.SrcPort == 9443";

		private const string FwdFilter = "ip and tcp and ip.SrcAddr >= 192.168.137.1 and ip.SrcAddr <= 192.168.137.254 and (" + FwdPorts + " or (tcp.Syn and not tcp.Ack))";

		private const string FwdLearnFilter = "inbound and tcp.Syn and tcp.Ack and not loopback and (" + FwdLearnPorts + ")";

		// UDP/443 (QUIC) от клиентов точки доступа: если адрес назначения — цель
		// (выученный IP цели или ipset), пакет не возвращаем в пересылку, а клиенту
		// шлём ICMP «порт недоступен» — приложение быстрее уходит на TCP через релей.
		private const string FwdUdpFilter = "ip and udp and ip.SrcAddr >= 192.168.137.2 and ip.SrcAddr <= 192.168.137.254 and udp.DstPort == 443";

		internal static volatile bool HotspotForwardEnabled;

		// Резать QUIC (UDP/443) клиентов точки доступа к целям, чтобы приложения уходили на TCP через релей.
		// Выключено — такие пакеты пересылаются как есть (напрямую, без обхода).
		internal static volatile bool HotspotCutQuicEnabled = true;

		private static volatile bool HotspotForwardOn;

		private static IntPtr _fwdHandle = IntPtr.Zero;

		private static IntPtr _fwdLearnHandle = IntPtr.Zero;

		private static IntPtr _fwdUdpHandle = IntPtr.Zero;

		private static Thread _fwdThread;

		private static Thread _fwdLearnThread;

		private static Thread _fwdUdpThread;

		private static readonly object FwdLock = new object();

		private static readonly Dictionary<string, FwdFlow> FwdFlows = new Dictionary<string, FwdFlow>(StringComparer.Ordinal);

		private static long _fwdPackets;

		private static long _fwdClones;

		private static long _fwdNat;

		private static long _fwdUdpDropped;

		private static volatile string _fwdLastError;

		private sealed class FwdFlow
		{
			public string Key;

			public uint PhoneIp;

			public int PhonePort;

			public uint DstIp;

			public int DstPort;

			public uint IsnPlus1;

			public bool HasNat;

			public uint NatIp;

			public int NatPort;

			public DateTime Created;

			public DateTime Last;
		}

		[ThreadStatic]
		private static bool _fwdCtx;

		[ThreadStatic]
		private static uint _fwdCtxIp;

		[ThreadStatic]
		private static int _fwdCtxPort;

		[ThreadStatic]
		private static bool _fwdThreadCtx;

		public static bool HotspotForwardActive
		{
			get
			{
				return HotspotForwardOn;
			}
		}

		public static long HotspotForwardPackets
		{
			get
			{
				return Interlocked.Read(ref _fwdPackets);
			}
		}

		public static long HotspotForwardClones
		{
			get
			{
				return Interlocked.Read(ref _fwdClones);
			}
		}

		public static long HotspotForwardNat
		{
			get
			{
				return Interlocked.Read(ref _fwdNat);
			}
		}

		public static long HotspotForwardQuicDropped
		{
			get
			{
				return Interlocked.Read(ref _fwdUdpDropped);
			}
		}

		public static string HotspotForwardError
		{
			get
			{
				return _fwdLastError ?? _relayLastError;
			}
		}

		/// <summary>Строка состояния для карточки в сайдбаре.</summary>
		public static string HotspotForwardText()
		{
			if (!HotspotForwardEnabled)
			{
				return HotspotForwardOn ? "выключится после перезапуска движка" : "выключено";
			}
			if (HotspotUserOff)
			{
				return "точка доступа выключена тумблером — релей не запускается";
			}
			if (RelayOn)
			{
				string text = "релей: TCP " + Interlocked.Read(ref _relayConnected) + " · DNS " + Interlocked.Read(ref _relayDnsRedirected);
				long retries = Interlocked.Read(ref _relayRetries);
				if (retries > 0)
				{
					text += " · ретраев " + retries;
				}
				int avg = HotspotRelayAvgTtfbMs;
				if (avg >= 0)
				{
					text += " · отклик " + avg + " мс";
				}
				long quic = Interlocked.Read(ref _fwdUdpDropped);
				if (quic > 0)
				{
					text += " · QUIC " + quic;
				}
				if (_relayLastError != null)
				{
					text += " · ошибка: " + _relayLastError;
				}
				return text;
			}
			if (HotspotForwardOn)
			{
				string text2 = "пакетов " + Interlocked.Read(ref _fwdPackets) + " · NAT " + Interlocked.Read(ref _fwdNat) + " · подмен " + Interlocked.Read(ref _fwdClones);
				long quic2 = Interlocked.Read(ref _fwdUdpDropped);
				if (quic2 > 0)
				{
					text2 += " · QUIC " + quic2;
				}
				if (_relayLastError != null)
				{
					text2 += HotspotAddressPresent() ? (" · релей не запустился: " + _relayLastError) : " · точка доступа выключена — поднимаю…";
				}
				return text2;
			}
			if (_fwdLastError != null)
			{
				return "ошибка: " + _fwdLastError;
			}
			return Running ? "включится после перезапуска движка" : "движок не запущен";
		}

		/// <summary>Короткий статус для карточки в сайдбаре: полная строка в 184 px не помещается.</summary>
		public static string HotspotForwardShort()
		{
			if (!HotspotForwardEnabled)
			{
				return HotspotForwardOn ? "выключится после перезапуска движка" : "выключено";
			}
			if (HotspotUserOff)
			{
				return "точка доступа выключена тумблером";
			}
			if (RelayOn)
			{
				string text = "релей · TCP " + Interlocked.Read(ref _relayConnected) + " · DNS " + Interlocked.Read(ref _relayDnsRedirected);
				if (_relayLastError != null)
				{
					return text + "\nошибка: " + _relayLastError;
				}
				long retries = Interlocked.Read(ref _relayRetries);
				int avg = HotspotRelayAvgTtfbMs;
				string line2 = "";
				if (avg >= 0)
				{
					line2 = "отклик " + avg + " мс";
				}
				if (retries > 0)
				{
					line2 += (line2.Length > 0 ? " · " : "") + "ретраев " + retries;
				}
				long quic = Interlocked.Read(ref _fwdUdpDropped);
				if (quic > 0)
				{
					line2 += (line2.Length > 0 ? " · " : "") + "QUIC " + quic;
				}
				if (line2.Length > 0)
				{
					text += "\n" + line2;
				}
				return text;
			}
			if (HotspotForwardOn)
			{
				if (_relayLastError != null)
				{
					return HotspotAddressPresent() ? "релей не запустился\n" + _relayLastError : "точка доступа выключена — поднимаю…";
				}
				return "перехват · пакетов " + Interlocked.Read(ref _fwdPackets) + " · NAT " + Interlocked.Read(ref _fwdNat);
			}
			if (_fwdLastError != null)
			{
				return "ошибка: " + _fwdLastError;
			}
			return Running ? "включится после перезапуска движка" : "движок не запущен";
		}

		/// <summary>Настройка применяется при следующем запуске движка (Start-only, см. TASK §6).</summary>
		public static void SetHotspotForward(bool on)
		{
			bool changed = HotspotForwardEnabled != on;
			HotspotForwardEnabled = on;
			if (changed && Running && Log != null)
			{
				Log("Трикстер: точка доступа — настройка применится после перезапуска движка");
			}
		}

		internal static bool IsHotspotClient(uint ip)
		{
			return (ip & 0xFFFFFF00u) == 0xC0A88900u;
		}

		/// <summary>Переписать адрес отправителя в собранном пакете на NAT-пару (только в контексте forward-потока).</summary>
		internal static void PatchFwdNat(byte[] array, int ipHdr)
		{
			if (!_fwdCtx || array == null || ipHdr < 20 || array.Length < ipHdr + 2)
			{
				return;
			}
			array[12] = (byte)(_fwdCtxIp >> 24);
			array[13] = (byte)(_fwdCtxIp >> 16);
			array[14] = (byte)(_fwdCtxIp >> 8);
			array[15] = (byte)_fwdCtxIp;
			array[ipHdr] = (byte)(_fwdCtxPort >> 8);
			array[ipHdr + 1] = (byte)_fwdCtxPort;
		}

		/// <summary>Адрес для отправки подмены через layer-0 исходящий путь (не FORWARD).</summary>
		internal static void ApplyFwdAddr(byte[] addr)
		{
			if (addr == null || addr.Length < AddrSize)
			{
				return;
			}
			for (int i = 8; i < addr.Length; i++)
			{
				addr[i] = 0;
			}
			addr[10] = (byte)(FlagOutbound | 0x20 | 0x40);
		}

		/// <summary>Запомнить NAT-пару потока по SYN-ACK сервера (ack = ISN клиента + 1).</summary>
		internal static bool FwdLearnNat(uint serverIp, int serverPort, uint hostIp, int hostPort, uint ack)
		{
			bool found = false;
			lock (FwdFlows)
			{
				foreach (FwdFlow value in FwdFlows.Values)
				{
					if (!value.HasNat && value.DstIp == serverIp && value.DstPort == serverPort && value.IsnPlus1 == ack)
					{
						value.NatIp = hostIp;
						value.NatPort = hostPort;
						value.HasNat = true;
						found = true;
						break;
					}
				}
			}
			return found;
		}

		internal static bool StartHotspotForward()
		{
			lock (FwdLock)
			{
				if (HotspotForwardOn)
				{
					return true;
				}
				_fwdLastError = null;
				IntPtr h = IntPtr.Zero;
				IntPtr lh = IntPtr.Zero;
				IntPtr uh = IntPtr.Zero;
				IntPtr sh = IntPtr.Zero;
				try
				{
					h = WinDivertOpen(FwdFilter, LayerNetworkForward, 0, 0uL);
					if (h == IntPtr.Zero || h == new IntPtr(-1))
					{
						_fwdLastError = "WinDivertOpen forward: код " + Marshal.GetLastWin32Error();
						h = IntPtr.Zero;
						return false;
					}
					lh = WinDivertOpen(FwdLearnFilter, LayerNetwork, 0, 0uL);
					if (lh == IntPtr.Zero || lh == new IntPtr(-1))
					{
						_fwdLastError = "WinDivertOpen learn: код " + Marshal.GetLastWin32Error();
						lh = IntPtr.Zero;
						WinDivertClose(h);
						return false;
					}
					// QUIC-часть необязательна: если её хендл не открылся, TCP-перехват и релей работают дальше.
					uh = WinDivertOpen(FwdUdpFilter, LayerNetworkForward, 0, 0uL);
					if (uh == IntPtr.Zero || uh == new IntPtr(-1))
					{
						int udpErr = Marshal.GetLastWin32Error();
						uh = IntPtr.Zero;
						if (Log != null)
						{
							Log("Трикстер: точка доступа — QUIC-перехват не открылся: код " + udpErr);
						}
					}
					else
					{
						sh = WinDivertOpen("false", LayerNetwork, 0, 0uL);
						if (sh == IntPtr.Zero || sh == new IntPtr(-1))
						{
							sh = IntPtr.Zero;
							WinDivertClose(uh);
							uh = IntPtr.Zero;
						}
					}
				}
				catch (Exception ex)
				{
					_fwdLastError = ex.Message;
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
					if (lh != IntPtr.Zero)
					{
						try
						{
							WinDivertClose(lh);
						}
						catch
						{
						}
					}
					if (uh != IntPtr.Zero)
					{
						try
						{
							WinDivertClose(uh);
						}
						catch
						{
						}
					}
					if (sh != IntPtr.Zero)
					{
						try
						{
							WinDivertClose(sh);
						}
						catch
						{
						}
					}
					return false;
				}
				_fwdHandle = h;
				_fwdLearnHandle = lh;
				_fwdUdpHandle = uh;
				Interlocked.Exchange(ref _fwdPackets, 0L);
				Interlocked.Exchange(ref _fwdClones, 0L);
				Interlocked.Exchange(ref _fwdNat, 0L);
				Interlocked.Exchange(ref _fwdUdpDropped, 0L);
				lock (FwdFlows)
				{
					FwdFlows.Clear();
				}
				HotspotForwardOn = true;
				IntPtr fh = h;
				IntPtr lh2 = lh;
				try
				{
					_fwdThread = new Thread(new ThreadStart(delegate
					{
						LoopFwd(fh);
					}));
					_fwdThread.IsBackground = true;
					_fwdThread.Name = "Trickster-fwd";
					_fwdThread.Start();
					_fwdLearnThread = new Thread(new ThreadStart(delegate
					{
						LoopFwdLearn(lh2);
					}));
					_fwdLearnThread.IsBackground = true;
					_fwdLearnThread.Name = "Trickster-fwd-learn";
					_fwdLearnThread.Start();
					if (uh != IntPtr.Zero)
					{
						IntPtr uh2 = uh;
						IntPtr sh2 = sh;
						_fwdUdpThread = new Thread(new ThreadStart(delegate
						{
							LoopFwdUdp(uh2, sh2);
						}));
						_fwdUdpThread.IsBackground = true;
						_fwdUdpThread.Name = "Trickster-fwd-udp";
						_fwdUdpThread.Start();
					}
				}
				catch (Exception ex3)
				{
					_fwdLastError = "поток forward: " + ex3.Message;
					HotspotForwardOn = false;
					bool fwdStarted = _fwdThread != null && _fwdThread.IsAlive;
					bool learnStarted = _fwdLearnThread != null && _fwdLearnThread.IsAlive;
					bool udpStarted = _fwdUdpThread != null && _fwdUdpThread.IsAlive;
					if (!fwdStarted)
					{
						_fwdThread = null;
						_fwdHandle = IntPtr.Zero;
						try
						{
							WinDivertClose(h);
						}
						catch
						{
						}
					}
					if (!learnStarted)
					{
						_fwdLearnThread = null;
						_fwdLearnHandle = IntPtr.Zero;
						try
						{
							WinDivertClose(lh);
						}
						catch
						{
						}
					}
					if (fwdStarted)
					{
						try
						{
							WinDivertShutdown(h, 3);
						}
						catch
						{
						}
					}
					if (learnStarted)
					{
						try
						{
							WinDivertShutdown(lh, 3);
						}
						catch
						{
						}
					}
					if (!udpStarted && uh != IntPtr.Zero)
					{
						_fwdUdpThread = null;
						_fwdUdpHandle = IntPtr.Zero;
						try
						{
							WinDivertClose(uh);
						}
						catch
						{
						}
						try
						{
							WinDivertClose(sh);
						}
						catch
						{
						}
					}
					if (udpStarted)
					{
						try
						{
							WinDivertShutdown(uh, 3);
						}
						catch
						{
						}
					}
					return false;
				}
				if (Log != null)
				{
					Log("Трикстер: точка доступа — перехват включён (192.168.137.0/24)");
				}
				return true;
			}
		}

		internal static void StopHotspotForward()
		{
			IntPtr h;
			IntPtr lh;
			IntPtr uh;
			Thread t;
			Thread lt;
			Thread ut;
			lock (FwdLock)
			{
				HotspotForwardOn = false;
				h = _fwdHandle;
				lh = _fwdLearnHandle;
				uh = _fwdUdpHandle;
				t = _fwdThread;
				lt = _fwdLearnThread;
				ut = _fwdUdpThread;
				// Shutdown — под тем же замком, что и Release*: поток не успеет закрыть хендл
				// раньше, чем мы его разбудим (нет shutdown-after-close и задержки QUIC).
				try
				{
					if (h != IntPtr.Zero)
					{
						WinDivertShutdown(h, 3);
					}
				}
				catch
				{
				}
				try
				{
					if (lh != IntPtr.Zero)
					{
						WinDivertShutdown(lh, 3);
					}
				}
				catch
				{
				}
				try
				{
					if (uh != IntPtr.Zero)
					{
						WinDivertShutdown(uh, 3);
					}
				}
				catch
				{
				}
			}
			try
			{
				if (t != null)
				{
					t.Join(3000);
				}
			}
			catch
			{
			}
			try
			{
				if (lt != null)
				{
					lt.Join(3000);
				}
			}
			catch
			{
			}
			try
			{
				if (ut != null)
				{
					ut.Join(3000);
				}
			}
			catch
			{
			}
			lock (FwdFlows)
			{
				FwdFlows.Clear();
			}
		}

		// Хендл принадлежит потоку, который его читает: поток закрывает его в finally.
		// StopHotspotForward только будит поток через Shutdown и ждёт Join; поле
		// обнуляется под FwdLock, если в нём всё ещё лежит наш хендл (compare-and-set).
		private static void ReleaseFwdHandle(IntPtr handle, bool forward)
		{
			lock (FwdLock)
			{
				IntPtr other = IntPtr.Zero;
				IntPtr other2 = IntPtr.Zero;
				if (forward)
				{
					if (_fwdHandle == handle)
					{
						_fwdHandle = IntPtr.Zero;
						HotspotForwardOn = false;
						other = _fwdLearnHandle;
						other2 = _fwdUdpHandle;
					}
				}
				else if (_fwdLearnHandle == handle)
				{
					_fwdLearnHandle = IntPtr.Zero;
					HotspotForwardOn = false;
					other = _fwdHandle;
					other2 = _fwdUdpHandle;
				}
				// Будим парные хендлы (включая QUIC) под тем же замком: пока мы держим FwdLock,
				// их потоки не успеют закрыть их в Release* — нет shutdown-after-close.
				if (other != IntPtr.Zero)
				{
					try
					{
						WinDivertShutdown(other, 3);
					}
					catch
					{
					}
				}
				if (other2 != IntPtr.Zero)
				{
					try
					{
						WinDivertShutdown(other2, 3);
					}
					catch
					{
					}
				}
			}
			try
			{
				WinDivertClose(handle);
			}
			catch
			{
			}
		}

		// То же для QUIC-хендла: его закрывает поток LoopFwdUdp, а Stop только будит и ждёт.
		private static void ReleaseFwdUdpHandle(IntPtr handle)
		{
			lock (FwdLock)
			{
				if (_fwdUdpHandle == handle)
				{
					_fwdUdpHandle = IntPtr.Zero;
					HotspotForwardOn = false;
					IntPtr other = _fwdHandle;
					IntPtr other2 = _fwdLearnHandle;
					if (other != IntPtr.Zero)
					{
						try
						{
							WinDivertShutdown(other, 3);
						}
						catch
						{
						}
					}
					if (other2 != IntPtr.Zero)
					{
						try
						{
							WinDivertShutdown(other2, 3);
						}
						catch
						{
						}
					}
				}
			}
			try
			{
				WinDivertClose(handle);
			}
			catch
			{
			}
		}

		private static void SweepFwdFlowsLocked()
		{
			if (FwdFlows.Count < 1024)
			{
				return;
			}
			DateTime utcNow = DateTime.UtcNow;
			List<KeyValuePair<string, FwdFlow>> unlearned = new List<KeyValuePair<string, FwdFlow>>();
			List<KeyValuePair<string, FwdFlow>> learned = new List<KeyValuePair<string, FwdFlow>>();
			foreach (KeyValuePair<string, FwdFlow> item in FwdFlows)
			{
				if (item.Value.HasNat)
				{
					learned.Add(item);
				}
				else
				{
					unlearned.Add(item);
				}
			}
			Comparison<KeyValuePair<string, FwdFlow>> comparison = delegate(KeyValuePair<string, FwdFlow> a, KeyValuePair<string, FwdFlow> b)
			{
				return a.Value.Last.CompareTo(b.Value.Last);
			};
			unlearned.Sort(comparison);
			learned.Sort(comparison);
			int target = 768;
			foreach (KeyValuePair<string, FwdFlow> item2 in unlearned)
			{
				if (FwdFlows.Count <= target)
				{
					break;
				}
				if ((utcNow - item2.Value.Created).TotalSeconds < 30.0)
				{
					continue;
				}
				FwdFlows.Remove(item2.Key);
			}
			foreach (KeyValuePair<string, FwdFlow> item3 in learned)
			{
				if (FwdFlows.Count <= target)
				{
					break;
				}
				FwdFlows.Remove(item3.Key);
			}
		}

		private static void LoopFwd(IntPtr handle)
		{
			byte[] array = new byte[65575];
			byte[] array2 = new byte[AddrSize];
			_fwdThreadCtx = true;
			try
			{
				while (Running && HotspotForwardOn)
				{
					uint readLen;
					if (!WinDivertRecv(handle, array, (uint)array.Length, out readLen, array2))
					{
						if (!Running || !HotspotForwardOn)
						{
							break;
						}
						int lastWin32Error = Marshal.GetLastWin32Error();
						if (lastWin32Error == 232)
						{
							break;
						}
						if (lastWin32Error == 122)
						{
							continue;
						}
						_fwdLastError = "WinDivertRecv forward: код " + lastWin32Error;
						if (Log != null)
						{
							Log("Трикстер: точка доступа — перехват остановлен: " + _fwdLastError);
						}
						break;
					}
					try
					{
						ProcessFwd(handle, array, readLen, array2);
					}
					catch (Exception ex)
					{
						_fwdLastError = "обработка: " + ex.Message;
						try
						{
							if (Log != null)
							{
								Log("Трикстер: точка доступа — сбой обработки: " + ex);
							}
						}
						catch
						{
						}
						try
						{
							Send(handle, array, readLen, array2);
						}
						catch
						{
						}
					}
				}
			}
			catch (Exception ex2)
			{
				_fwdLastError = "поток forward: " + ex2.Message;
			}
			finally
			{
				_fwdThreadCtx = false;
				ReleaseFwdHandle(handle, true);
			}
		}

		private static void ProcessFwd(IntPtr handle, byte[] array, uint readLen, byte[] addr)
		{
			if ((array[0] >> 4) != 4 || readLen < 20)
			{
				Send(handle, array, readLen, addr);
				return;
			}
			if ((array[6] & 0x3F) != 0 || array[7] != 0)
			{
				Send(handle, array, readLen, addr);
				return;
			}
			int num = (array[0] & 0xF) * 4;
			if (num < 20 || readLen < (uint)(num + 20) || array[9] != 6)
			{
				Send(handle, array, readLen, addr);
				return;
			}
			int num2 = ((array[num + 12] >> 4) & 0xF) * 4;
			if (num2 < 20 || readLen < (uint)(num + num2))
			{
				Send(handle, array, readLen, addr);
				return;
			}
			uint srcIp = (uint)((array[12] << 24) | (array[13] << 16) | (array[14] << 8) | array[15]);
			if (!IsHotspotClient(srcIp))
			{
				Send(handle, array, readLen, addr);
				return;
			}
			uint dstIp = (uint)((array[16] << 24) | (array[17] << 16) | (array[18] << 8) | array[19]);
			int sport = (array[num] << 8) | array[num + 1];
			int dport = (array[num + 2] << 8) | array[num + 3];
			int flags = array[num + 13];
			bool syn = (flags & 2) != 0;
			bool ack = (flags & 0x10) != 0;
			int payloadLen = (int)readLen - num - num2;
			Interlocked.Increment(ref _fwdPackets);
			string key = FlowKey(array, num);
			if (syn && !ack)
			{
				uint seq = ((uint)array[num + 4] << 24) | ((uint)array[num + 5] << 16) | ((uint)array[num + 6] << 8) | array[num + 7];
				lock (FwdFlows)
				{
					SweepFwdFlowsLocked();
					FwdFlow existing;
					if (FwdFlows.TryGetValue(key, out existing) && existing.IsnPlus1 == unchecked(seq + 1))
					{
						// повторный SYN того же соединения: не теряем уже выученную NAT-пару
						existing.Last = DateTime.UtcNow;
					}
					else
					{
						FwdFlow fwdFlow = new FwdFlow();
						fwdFlow.Key = key;
						fwdFlow.PhoneIp = srcIp;
						fwdFlow.PhonePort = sport;
						fwdFlow.DstIp = dstIp;
						fwdFlow.DstPort = dport;
						fwdFlow.IsnPlus1 = unchecked(seq + 1);
						fwdFlow.Created = DateTime.UtcNow;
						fwdFlow.Last = fwdFlow.Created;
						FwdFlows[key] = fwdFlow;
					}
				}
				lock (Sync)
				{
					MaybeApplyWssize(array, readLen, addr, num, num2);
				}
				Send(handle, array, readLen, addr);
				return;
			}
			bool hasNat = false;
			uint natIp = 0u;
			int natPort = 0;
			lock (FwdFlows)
			{
				FwdFlow value;
				if (FwdFlows.TryGetValue(key, out value))
				{
					value.Last = DateTime.UtcNow;
					if (value.HasNat)
					{
						hasNat = true;
						natIp = value.NatIp;
						natPort = value.NatPort;
					}
				}
			}
			if (!hasNat || payloadLen <= 0)
			{
				Send(handle, array, readLen, addr);
				return;
			}
			lock (Sync)
			{
				_fwdCtx = true;
				_fwdCtxIp = natIp;
				_fwdCtxPort = natPort;
				try
				{
					MaybeApplyWssize(array, readLen, addr, num, num2);
					// syn_data в режиме точки доступа не применяется: на первом SYN NAT-пары ещё нет.
					bool tp = TryPayload(array, readLen, addr, num, num2);
					if (!tp)
					{
						Send(handle, array, readLen, addr);
					}
					else
					{
						Interlocked.Increment(ref _fwdClones);
					}
				}
				finally
				{
					_fwdCtx = false;
				}
			}
		}

		private static void LoopFwdLearn(IntPtr handle)
		{
			byte[] array = new byte[65575];
			byte[] array2 = new byte[AddrSize];
			_fwdThreadCtx = true;
			try
			{
				while (Running && HotspotForwardOn)
				{
					uint readLen;
					if (!WinDivertRecv(handle, array, (uint)array.Length, out readLen, array2))
					{
						if (!Running || !HotspotForwardOn)
						{
							break;
						}
						int lastWin32Error = Marshal.GetLastWin32Error();
						if (lastWin32Error == 122)
						{
							continue;
						}
						if (lastWin32Error != 232)
						{
							_fwdLastError = "WinDivertRecv learn: код " + lastWin32Error;
							if (Log != null)
							{
								Log("Трикстер: точка доступа — перехват остановлен: " + _fwdLastError);
							}
						}
						break;
					}
					try
					{
						if ((array[0] >> 4) == 4 && readLen >= 40 && array[9] == 6)
						{
							int num = (array[0] & 0xF) * 4;
							if (num >= 20 && readLen >= (uint)(num + 20))
							{
								uint serverIp = (uint)((array[12] << 24) | (array[13] << 16) | (array[14] << 8) | array[15]);
								uint hostIp = (uint)((array[16] << 24) | (array[17] << 16) | (array[18] << 8) | array[19]);
								int serverPort = (array[num] << 8) | array[num + 1];
								int hostPort = (array[num + 2] << 8) | array[num + 3];
								uint ack = ((uint)array[num + 8] << 24) | ((uint)array[num + 9] << 16) | ((uint)array[num + 10] << 8) | array[num + 11];
								if (FwdLearnNat(serverIp, serverPort, hostIp, hostPort, ack))
								{
									Interlocked.Increment(ref _fwdNat);
								}
							}
						}
					}
					catch
					{
					}
					try
					{
						Send(handle, array, readLen, array2);
					}
					catch
					{
					}
				}
			}
			catch (Exception ex)
			{
				_fwdLastError = "поток learn: " + ex.Message;
			}
			finally
			{
				_fwdThreadCtx = false;
				ReleaseFwdHandle(handle, false);
			}
		}

		private static void LoopFwdUdp(IntPtr handle, IntPtr sendHandle)
		{
			byte[] array = new byte[65575];
			byte[] array2 = new byte[AddrSize];
			_fwdThreadCtx = true;
			try
			{
				while (Running && HotspotForwardOn)
				{
					uint readLen;
					if (!WinDivertRecv(handle, array, (uint)array.Length, out readLen, array2))
					{
						if (!Running || !HotspotForwardOn)
						{
							break;
						}
						int lastWin32Error = Marshal.GetLastWin32Error();
						if (lastWin32Error == 232)
						{
							break;
						}
						if (lastWin32Error == 122)
						{
							continue;
						}
						_fwdLastError = "WinDivertRecv forward udp: код " + lastWin32Error;
						if (Log != null)
						{
							Log("Трикстер: точка доступа — перехват QUIC остановлен: " + _fwdLastError);
						}
						break;
					}
					bool consumed = false;
					try
					{
						consumed = ProcessFwdUdp(sendHandle, array, readLen, array2);
					}
					catch (Exception ex)
					{
						_fwdLastError = "обработка udp: " + ex.Message;
					}
					if (!consumed)
					{
						try
						{
							Send(handle, array, readLen, array2);
						}
						catch
						{
						}
					}
				}
			}
			catch (Exception ex2)
			{
				_fwdLastError = "поток forward udp: " + ex2.Message;
			}
			finally
			{
				_fwdThreadCtx = false;
				ReleaseFwdUdpHandle(handle);
				try
				{
					WinDivertClose(sendHandle);
				}
				catch
				{
				}
			}
		}

		/// <summary>UDP/443 от клиента точки доступа к цели: не пересылаем, клиенту — ICMP «порт недоступен».</summary>
		internal static bool ProcessFwdUdp(IntPtr sendHandle, byte[] packet, uint readLen, byte[] addr)
		{
			if (packet == null || readLen < 28 || (packet[0] >> 4) != 4)
			{
				return false;
			}
			int num = (packet[0] & 0xF) * 4;
			if (num < 20 || readLen < (uint)(num + 8) || (packet[6] & 0x3F) != 0 || packet[7] != 0 || packet[9] != 17)
			{
				return false;
			}
			int dport = (packet[num + 2] << 8) | packet[num + 3];
			if (dport != 443)
			{
				return false;
			}
			uint srcIp = (uint)((packet[12] << 24) | (packet[13] << 16) | (packet[14] << 8) | packet[15]);
			if (!IsHotspotClient(srcIp) || srcIp == 0xC0A88901u)
			{
				return false;
			}
			if (!HotspotCutQuicEnabled)
			{
				return false;
			}
			uint dstIp = (uint)((packet[16] << 24) | (packet[17] << 16) | (packet[18] << 8) | packet[19]);
			if (!IsFwdQuicTarget(dstIp))
			{
				return false;
			}
			Interlocked.Increment(ref _fwdUdpDropped);
			bool icmpOk = false;
			string icmpWhy = "хендл отправки не открыт";
			if (sendHandle != IntPtr.Zero)
			{
				int icmpLen;
				byte[] icmp = BuildFwdIcmpUnreachable(packet, (int)readLen, num, out icmpLen);
				if (icmp != null)
				{
					byte[] iaddr = new byte[AddrSize];
					iaddr[8] = LayerNetwork;
					iaddr[10] = (byte)(FlagOutbound | 0x20);
					bool sumOk = WinDivertHelperCalcChecksums(icmp, (uint)icmpLen, iaddr, 0uL);
					if (!sumOk)
					{
						// Суммы не посчитаны — такой ICMP клиент отбросит, не отправляем и не выдаём за успех.
						icmpWhy = "сумма не посчитана";
					}
					else
					{
						uint written;
						bool sent = WinDivertSend(sendHandle, icmp, (uint)icmpLen, out written, iaddr);
						if (sent && written == (uint)icmpLen)
						{
							icmpOk = true;
						}
						else
						{
							icmpWhy = "код " + Marshal.GetLastWin32Error();
						}
					}
				}
				else
				{
					icmpWhy = "пакет не помещается в ICMP";
				}
			}
			if (Log != null)
			{
				string text = "Трикстер: точка доступа — QUIC " + IpText(dstIp) + ":443 в обход релея — отсекаю";
				LogRelayOnce(icmpOk ? (text + ", клиенту ICMP «порт недоступен»") : (text + ", ICMP не отправлен (" + icmpWhy + ")"));
			}
			return true;
		}

		internal static bool IsFwdQuicTarget(uint dstIp)
		{
			if (dstIp == 0xC0A88901u)
			{
				return false;
			}
			bool flag;
			lock (Sync)
			{
				flag = TargetIps.Contains(dstIp);
			}
			if (!flag)
			{
				flag = IsBlockedIp(dstIp);
			}
			return flag;
		}

		/// <summary>ICMP type 3 code 3 «порт недоступен»: от адреса назначения исходной дейтаграммы к её отправителю.</summary>
		internal static byte[] BuildFwdIcmpUnreachable(byte[] packet, int len, int ipHdr, out int icmpLen)
		{
			icmpLen = 0;
			if (packet == null || ipHdr < 20 || len < ipHdr + 8)
			{
				return null;
			}
			int copy = ipHdr + 8;
			if (copy > 68)
			{
				copy = 68;
			}
			if (len < copy)
			{
				return null;
			}
			int total = 20 + 8 + copy;
			byte[] array = new byte[total];
			array[0] = 69;
			array[2] = (byte)(total >> 8);
			array[3] = (byte)total;
			array[6] = 64;
			array[8] = 64;
			array[9] = 1;
			Buffer.BlockCopy(packet, 16, array, 12, 4);
			Buffer.BlockCopy(packet, 12, array, 16, 4);
			array[20] = 3;
			array[21] = 3;
			Buffer.BlockCopy(packet, 0, array, 28, copy);
			icmpLen = total;
			return array;
		}

		internal static string IpText(uint ip)
		{
			return ((ip >> 24) & 0xFF) + "." + ((ip >> 16) & 0xFF) + "." + ((ip >> 8) & 0xFF) + "." + (ip & 0xFF);
		}

		// ---- хуки для selftest (сеть и WinDivert не нужны)

		internal static void FwdResetForTest()
		{
			lock (FwdFlows)
			{
				FwdFlows.Clear();
			}
		}

		internal static void FwdAddFlowForTest(string key, uint dstIp, int dstPort, uint isnPlus1)
		{
			FwdFlow fwdFlow = new FwdFlow();
			fwdFlow.Key = key;
			fwdFlow.DstIp = dstIp;
			fwdFlow.DstPort = dstPort;
			fwdFlow.IsnPlus1 = isnPlus1;
			fwdFlow.Created = DateTime.UtcNow;
			fwdFlow.Last = fwdFlow.Created;
			lock (FwdFlows)
			{
				FwdFlows[key] = fwdFlow;
			}
		}

		internal static bool FwdHasNatForTest(string key)
		{
			lock (FwdFlows)
			{
				FwdFlow value;
				return FwdFlows.TryGetValue(key, out value) && value.HasNat;
			}
		}

		internal static bool FwdNatForTest(string key, out uint natIp, out int natPort)
		{
			natIp = 0u;
			natPort = 0;
			lock (FwdFlows)
			{
				FwdFlow value;
				if (!FwdFlows.TryGetValue(key, out value) || !value.HasNat)
				{
					return false;
				}
				natIp = value.NatIp;
				natPort = value.NatPort;
				return true;
			}
		}

		internal static int FwdCountForTest()
		{
			lock (FwdFlows)
			{
				return FwdFlows.Count;
			}
		}

		internal static void FwdSweepForTest()
		{
			lock (FwdFlows)
			{
				SweepFwdFlowsLocked();
			}
		}

		internal static void FwdSetFlowForTest(string key, uint dstIp, int dstPort, uint isnPlus1, bool hasNat, uint natIp, int natPort, DateTime created)
		{
			FwdFlow fwdFlow = new FwdFlow();
			fwdFlow.Key = key;
			fwdFlow.DstIp = dstIp;
			fwdFlow.DstPort = dstPort;
			fwdFlow.IsnPlus1 = isnPlus1;
			fwdFlow.HasNat = hasNat;
			fwdFlow.NatIp = natIp;
			fwdFlow.NatPort = natPort;
			fwdFlow.Created = created;
			fwdFlow.Last = created;
			lock (FwdFlows)
			{
				FwdFlows[key] = fwdFlow;
			}
		}

		internal static void FwdCtxSetForTest(bool on, uint ip, int port)
		{
			_fwdCtx = on;
			_fwdCtxIp = ip;
			_fwdCtxPort = port;
		}
	}
}

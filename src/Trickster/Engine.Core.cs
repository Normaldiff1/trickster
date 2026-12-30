using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{
	internal static partial class TricksterEngine
    {

		internal sealed class TestSeg
		{
			public uint Seq;

			public byte[] Payload;

			public int Ttl;

			public bool IpSumOk;

			public uint TsVal;

			public int BuiltLen;

			public bool TsBroken;

			public bool Md5;

			public bool BadSum;

			public bool TcpSumOk;

			public int TcpHeaderLen;

			public byte[] Raw;

			public int IpTotalLen;
		}

		private const int LayerNetwork = 0;

		private const int AddrSize = 80;

		private const byte FlagOutbound = 2;

		private const byte FlagImpostor = 8;

		private const byte FlagIPv6 = 16;

		private const int TrickHfs = 0;

		private const int TrickFake = 1;

		private const int TrickOff = 2;

		private const int TrickMulti = 3;

		private const int TrickAlt6 = 4;

		private const int TrickMultiDis = 5;

		private const int TrickFakeDs = 6;

		private const int TrickFakeDis = 7;

		private const int TrickSdMulti = 8;

		private const int TrickFakeDsMod = 9;

		private const int TrickHfsMod = 10;

		private const int TrickSplitPos = 11;

		private const int TrickSabotage = 12;

		private const int TrickLongDis = 13;

		private const int TrickFakeGoogle = 14;

		private const int TrickFakeGoogleSplit = 15;

		private const int TrickHfsMid = 16;

		internal const int TrickMaxBuilt = 16;

		private const int BadSeqIncrement = -10000;

		public static volatile bool Running;

		private static int _calibrating;

		public static Action<string> Log;

		public static long Fakes;

		public static string LastError;

		public static DateTime StartedAt;

		private static IntPtr _handle = IntPtr.Zero;

		private static int _runId;

		private static string _lastHistRow = "";

		private static Thread _thread;

		private static byte[] _pattern;

		private static volatile int _defaultTtl = 0;

		private static readonly Dictionary<string, int> BySubnet = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

		private static readonly object Sync = new object();

		private static readonly object PrefetchLock = new object();

		internal static bool AllModesEnabled = false;

		internal static bool SabotageAllowed = false;

		private static List<TestSeg> _testSink;

		internal static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Trickster");

		/// <summary>Единый каталог состояния (StrategyState.DirOverride): сюда смотрят и свои
		/// стратегии, и приёмы, и кандидаты; StoreDir ниже — он же.</summary>
		internal static string StoreDirOverride
		{
			get
			{
				return StrategyState.DirOverride;
			}
			set
			{
				StrategyState.DirOverride = value;
			}
		}

		private static readonly Random Rnd = new Random();

		public static bool Calibrating
		{
			get
			{
				return Volatile.Read(ref _calibrating) > 0;
			}
			set
			{
				if (value)
				{
					Interlocked.Increment(ref _calibrating);
				}
				else if (Interlocked.Decrement(ref _calibrating) < 0)
				{
					Interlocked.Exchange(ref _calibrating, 0);
				}
			}
		}

		public static int FakeCount
		{
			get
			{
				return (int)Interlocked.Read(ref Fakes);
			}
		}

		private static string StoreDir
		{
			get
			{
				return StrategyState.DirOverride ?? DataDir;
			}
		}

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]

		private static extern bool SetDllDirectory(string path);

		[DllImport("WinDivert.dll", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]

		private static extern IntPtr WinDivertOpen(string filter, int layer, short priority, ulong flags);

		[DllImport("WinDivert.dll", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]

		private static extern bool WinDivertRecv(IntPtr handle, byte[] packet, uint packetLen, out uint readLen, byte[] addr);

		[DllImport("WinDivert.dll", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]

		private static extern bool WinDivertSend(IntPtr handle, byte[] packet, uint packetLen, out uint writeLen, byte[] addr);

		[DllImport("WinDivert.dll", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]

		private static extern bool WinDivertClose(IntPtr handle);

		[DllImport("WinDivert.dll", CallingConvention = CallingConvention.Cdecl)]

		private static extern bool WinDivertHelperCalcChecksums(byte[] packet, uint packetLen, byte[] addr, ulong flags);

		[DllImport("WinDivert.dll", CallingConvention = CallingConvention.Cdecl)]

		private static extern bool WinDivertShutdown(IntPtr handle, int how);

		public static bool Start(string[] targets, byte[] pattern, int defaultTtl, string binDir, string ipsetPath, out string error)
		{
			error = null;
			if (Running)
			{
				return true;
			}
			if (pattern == null || pattern.Length == 0)
			{
				error = "нет pattern-файла для подделки";
				return false;
			}
			_pattern = pattern;
			if (FakeBlob == 2 && Blobs.TlsGoogle2 != null && Blobs.TlsGoogle2.Length > 0)
			{
				_pattern = Blobs.TlsGoogle2;
			}
			else if (FakeBlob == 3 && Blobs.TlsGoogle3 != null && Blobs.TlsGoogle3.Length > 0)
			{
				_pattern = Blobs.TlsGoogle3;
			}
			_multiPattern = null;
			_googlePattern = null;
			try
			{
				string path = Path.Combine(binDir, "tls_clienthello_www_sferum_ru.bin");
				if (binDir != null && File.Exists(path))
				{
					_multiPattern = File.ReadAllBytes(path);
				}
			}
			catch
			{
				_multiPattern = null;
			}
			try
			{
				string path2 = Path.Combine(binDir, "tls_clienthello_www_google_com.bin");
				if (binDir != null && File.Exists(path2))
				{
					_googlePattern = File.ReadAllBytes(path2);
				}
			}
			catch
			{
				_googlePattern = null;
			}
			_targets = targets ?? new string[0];
			_defaultTtl = defaultTtl;
			StrategyState.FlushAndLoad();
			StrategyState.MigrateLegacy();
			StrategyState.ClearSession();
			lock (Sync)
			{
				ChSeen.Clear();
				SynDataFlows.Clear();
			}
			int num = ClearOffRecords();
			if (Log != null && num > 0)
			{
				Log("Трикстер: сброшены записи «без обхода» (" + num + ") — хостам снова даю шанс");
			}
			Interlocked.Exchange(ref _failures, 0L);
			LastFailure = "";
			try
			{
				int num2 = StrategyState.CountTricks();
				if (Log != null && num2 > 0)
				{
					Log("Трикстер: помню выбранные приёмы для " + num2 + " целей");
				}
			}
			catch
			{
			}
			try
			{
				if (!string.IsNullOrEmpty(binDir))
				{
					SetDllDirectory(binDir);
				}
			}
			catch
			{
			}
			try
			{
				string path3 = Path.Combine(binDir ?? "", "quic_initial_www_google_com.bin");
				_quicTemplate = (File.Exists(path3) ? File.ReadAllBytes(path3) : null);
			}
			catch
			{
				_quicTemplate = null;
			}
			if (Log != null)
			{
				Log("Трикстер: QUIC-подделка " + ((_quicTemplate == null) ? "выключена (нет quic_initial_www_google_com.bin)" : ("включена, шаблон " + _quicTemplate.Length + " б")));
			}
			lock (Sync)
			{
				TargetIps.Clear();
			}
			Interlocked.Exchange(ref _quicFakes, 0L);
			Interlocked.Exchange(ref _prefetchedIps, 0L);
			Interlocked.Exchange(ref _ipv6Seen, 0L);
			ResetSsidCache();
			PublishNetKey(NetworkKey());
			if (Log != null)
			{
				Log("Трикстер: сеть " + _netKey);
			}
			if (_thread != null && _thread.IsAlive)
			{
				error = "предыдущий поток движка ещё останавливается";
				return false;
			}
			try
			{
				// 2.31.14: приоритет 1 — основной Loop получает исходящие пакеты раньше TCP-редиректа локального
				// релея (приоритет 0). Перенаправляемый пакет Loop возвращает в WinDivert (Send), и он достаётся
				// редиректу; пакеты, которые редирект не берёт, он переотправляет дальше без изменений.
				_handle = WinDivertOpen("outbound and tcp and (tcp.PayloadLength > 0 or (tcp.Syn and not tcp.Ack)) and (tcp.DstPort == 80 or tcp.DstPort == 443 or tcp.DstPort == 2053 or tcp.DstPort == 2083 or tcp.DstPort == 2087 or tcp.DstPort == 2096 or tcp.DstPort == 4443 or tcp.DstPort == 8443 or tcp.DstPort == 9443) and not loopback", 0, 1, 0uL);
				if (_handle == IntPtr.Zero || _handle == new IntPtr(-1))
				{
					int lastWin32Error = Marshal.GetLastWin32Error();
					_handle = IntPtr.Zero;
					error = "WinDivertOpen: код " + lastWin32Error;
					if (lastWin32Error == 1058)
					{
						error += " — служба WinDivert отключена (sc config WinDivert start= demand)";
					}
					if (lastWin32Error == 5)
					{
						error += " — нужны права администратора";
					}
					return false;
				}
			}
			catch (Exception ex)
			{
				error = ex.Message;
				return false;
			}
			lock (LoggedSni)
			{
				LoggedSni.Clear();
			}
			lock (LoggedRst)
			{
				LoggedRst.Clear();
			}
			Flows.Clear();
			lock (VoiceFlowLock)
			{
				VoiceFlowCount.Clear();
			}
			Interlocked.Exchange(ref Fakes, 0L);
			Interlocked.Exchange(ref _diagClientHelloSeen, 0L);
			Interlocked.Exchange(ref _diagClientHelloRetries, 0L);
			Interlocked.Exchange(ref _diagHandledStreams, 0L);
			Interlocked.Exchange(ref _diagMatchedRst, 0L);
			Interlocked.Exchange(ref _diagInboundTcpPayload, 0L);
			Interlocked.Exchange(ref _diagHttpStalls, 0L);
			StartedAt = DateTime.Now;
			Running = true;
			_thread = new Thread(Loop);
			_thread.IsBackground = true;
			_thread.Start();
			if (HotspotForwardEnabled)
			{
				StartHotspotForward();
				if (!StartHotspotRelay() && Log != null)
				{
					Log("Трикстер: точка доступа — релей не запустился: " + (_relayLastError ?? "причина неизвестна"));
				}
				StartRelayWatch();
			}
			if (LocalRelayEnabled)
			{
				if (!StartLocalRelay() && Log != null)
				{
					Log("Трикстер: локальный релей не запустился: " + (_localRelayLastError ?? "причина неизвестна"));
				}
			}
			int runId = Interlocked.Increment(ref _runId);
			_prefetchThread = new Thread(() =>
			{
				PrefetchTargetIps(runId);
			});
			_prefetchThread.IsBackground = true;
			_prefetchThread.Start();
			if (_quicTemplate != null)
			{
				LoadIpset(ipsetPath);
				LoadExcludeHosts(ipsetPath);
				ShutdownQuic();
				try
				{
					IntPtr intPtr = WinDivertOpen("outbound and udp and udp.DstPort == 443 and not loopback", 0, 0, 0uL);
					if (Log != null)
					{
						Log("Трикстер: UDP-хендл " + ((intPtr == IntPtr.Zero || intPtr == new IntPtr(-1)) ? ("не открылся, код " + Marshal.GetLastWin32Error()) : "открыт"));
					}
					if (intPtr != IntPtr.Zero && intPtr != new IntPtr(-1))
					{
						UdpSession session = new UdpSession(intPtr);
						bool flag = false;
						lock (QuicLock)
						{
							_quic = session;
							flag = true;
							session.Thread = new Thread(() =>
							{
								UdpLoop(session);
							});
							session.Thread.IsBackground = true;
							session.Thread.Name = "Trickster-quic";
							session.Thread.Start();
							session.Started = true;
						}
						if (!flag)
						{
							try
							{
								WinDivertClose(intPtr);
							}
							catch
							{
							}
						}
					}
				}
				catch (Exception ex2)
				{
					if (Log != null)
					{
						Log("Трикстер: QUIC-цикл не запущен: " + ex2.Message);
					}
				}
			}
			try
			{
				string path4 = Path.Combine(binDir ?? "", "ACTIVE_DISCORD_UDP.bin");
				// блоб ACTIVE_DISCORD из zapret 2.0.0, файл пакета — запасной вариант
				_voiceTemplate = Blobs.ActiveDiscord;
				if (_voiceTemplate == null && File.Exists(path4))
				{
					_voiceTemplate = File.ReadAllBytes(path4);
				}
			}
			catch
			{
				_voiceTemplate = null;
			}
			Interlocked.Exchange(ref _voiceFakes, 0L);
			if (Log != null)
			{
				Log("Трикстер: голос Discord (UDP 19294-19344, 50000-50100) " + ((!VoiceFakeSetting) ? "выключен (тумблер)" : ("включён, fake на любой вид, " + 4 + " подделки на поток" + ((_voiceTemplate == null) ? ", общий шаблон не загружен (не нужен)" : ""))));
			}
			Thread voiceThread = _voiceThread;
			_voiceThread = null;
			Interlocked.Increment(ref _voiceGen);
			if (_voiceHandle != IntPtr.Zero)
			{
				try
				{
					WinDivertShutdown(_voiceHandle, 3);
				}
				catch
				{
				}
			}
			if (voiceThread != null)
			{
				try
				{
					voiceThread.Join(600);
				}
				catch
				{
				}
			}
			if (_voiceHandle != IntPtr.Zero)
			{
				try
				{
					WinDivertClose(_voiceHandle);
				}
				catch
				{
				}
				_voiceHandle = IntPtr.Zero;
			}
			if (VoiceFakeSetting)
			{
				try
				{
					_voiceHandle = WinDivertOpen(VoicePortFilter, 0, 0, 0uL);
					if (_voiceHandle != IntPtr.Zero && _voiceHandle != new IntPtr(-1))
					{
						int voiceGen = Volatile.Read(ref _voiceGen);
						IntPtr voiceH = _voiceHandle;
						_voiceThread = new Thread(() => VoiceLoop(voiceGen, voiceH));
						_voiceThread.IsBackground = true;
						_voiceThread.Start();
					}
					else
					{
						_voiceHandle = IntPtr.Zero;
						if (Log != null)
						{
							Log("Трикстер: голос не открылся: код " + Marshal.GetLastWin32Error());
						}
					}
				}
				catch
				{
					if (_voiceHandle != IntPtr.Zero && _voiceHandle != new IntPtr(-1))
					{
						try
						{
							WinDivertClose(_voiceHandle);
						}
						catch
						{
						}
					}
					_voiceHandle = IntPtr.Zero;
					if (Log != null)
					{
					Log("Трикстер: голос не запустился: ошибка запуска");
					}
				}
			}
			Interlocked.Exchange(ref _gameFakes, 0L);
			ShutdownGame();
			if (UdpUnknownSetting)
			{
				IntPtr intPtr2 = IntPtr.Zero;
				GameSession session2 = null;
				bool flag2 = false;
				try
				{
					intPtr2 = WinDivertOpen("outbound and udp and not loopback and udp.DstPort >= 1024 and udp.DstPort != 443 and udp.DstPort != 3478 and udp.DstPort != 5349 and (udp.DstPort < 19294 or udp.DstPort > 19344) and (udp.DstPort < 50000 or udp.DstPort > 50100) and (udp.DstPort < 19302 or udp.DstPort > 19309)", 0, 0, 0uL);
					if (intPtr2 != IntPtr.Zero && intPtr2 != new IntPtr(-1))
					{
						session2 = new GameSession(intPtr2);
						session2.Thread = new Thread(() =>
						{
							GameLoop(session2);
						});
						session2.Thread.IsBackground = true;
						session2.Thread.Name = "Trickster-udp-unknown";
						lock (GameLock)
						{
							_game = session2;
							flag2 = true;
							session2.Thread.Start();
							session2.Started = true;
						}
						if (Log != null)
						{
							Log("Трикстер: UDP неизвестных/игр включён (подделка только по целям)");
						}
					}
					else if (Log != null)
					{
						Log("Трикстер: UDP неизвестных не открылся: код " + Marshal.GetLastWin32Error());
					}
				}
				catch
				{
					bool flag3 = false;
					if (session2 != null)
					{
						lock (GameLock)
						{
							if (object.ReferenceEquals(_game, session2))
							{
								_game = null;
								flag3 = true;
							}
						}
					}
					if (session2 != null && flag3)
					{
						ShutdownGameSession(session2);
					}
					else if (!flag2)
					{
						try
						{
							if (intPtr2 != IntPtr.Zero)
							{
								WinDivertShutdown(intPtr2, 3);
								WinDivertClose(intPtr2);
							}
						}
						catch
						{
						}
					}
				}
			}
			else if (Log != null)
			{
				Log("Трикстер: UDP неизвестных/игр выключен (тумблер)");
			}
			lock (Sync)
			{
				RstCount.Clear();
				RstAt.Clear();
				HandledHosts.Clear();
				HandledAt.Clear();
				HandledTrick.Clear();
				RstSuppCount.Clear();
				VoiceFlowHosts.Clear();
				StreamReset();
			}
			Interlocked.Exchange(ref _rstSuppressed, 0L);
			Interlocked.Exchange(ref _rstSendFails, 0L);
			Interlocked.Exchange(ref _badsumFakes, 0L);
			_rstDropMode = RstSuppressSetting;
			_rstOpenFailed = false;
			if (Log != null)
			{
				Log("Трикстер: старт — RST " + (_rstDropMode ? "подавляю" : "наблюдаю") + ", badsum " + (BadsumFoolingSetting ? "вкл" : "выкл") + ", md5sig " + (Md5SigFoolingSetting ? "вкл" : "выкл") + ", syndata " + (SynDataEnabled ? "вкл" : "выкл"));
			}
			IntPtr intPtr3 = TakeRstHandle();
			try
			{
				if (intPtr3 != IntPtr.Zero)
				{
					WinDivertShutdown(intPtr3, 3);
					WinDivertClose(intPtr3);
				}
			}
			catch
			{
			}
			_rstThread = null;
			try
			{
				_rstHandle = WinDivertOpen("inbound and tcp.Rst and not loopback and (tcp.SrcPort == 443 or tcp.SrcPort == 80 or tcp.SrcPort == 2053 or tcp.SrcPort == 2083 or tcp.SrcPort == 2087 or tcp.SrcPort == 2096 or tcp.SrcPort == 4443 or tcp.SrcPort == 8443 or tcp.SrcPort == 9443)", 0, 0, (ulong)(_rstDropMode ? 0 : 5));
				if (_rstHandle != IntPtr.Zero && _rstHandle != new IntPtr(-1))
				{
					_rstThread = new Thread(RstLoop);
					_rstThread.IsBackground = true;
					_rstThread.Start();
					if (Log != null)
					{
						Log(_rstDropMode ? "Трикстер: подавляю подброшенные RST — только свои потоки к целям, окно 30 с, лимит 3 на поток; для голосовых Discord-хостов — пока сервер шлёт данные (до 120 с), без лимита" : "Трикстер: слежу за RST — приём будет меняться, если соединение рвут");
					}
				}
				else
				{
					_rstOpenFailed = true;
					LastError = "RST-наблюдатель не открылся: код " + Marshal.GetLastWin32Error();
					if (Log != null)
					{
						Log("Трикстер: " + LastError);
					}
					_rstHandle = IntPtr.Zero;
					if (_rstDropMode)
					{
						_rstDropMode = false;
						if (Log != null)
						{
							Log("Трикстер: подавление RST недоступно — остаюсь в режиме наблюдения");
						}
					}
				}
			}
			catch (Exception ex3)
			{
				_rstOpenFailed = true;
				LastError = "RST-наблюдатель: " + ex3.Message;
				CloseRst("RST-наблюдатель не запустился — подавление выключено");
			}
			lock (Sync)
			{
				RespBytes.Clear();
				RespLast.Clear();
				StallCount.Clear();
				StallAt.Clear();
				StreamReset();
			}
			try
			{
				_respHandle = WinDivertOpen("inbound and (tcp.PayloadLength > 0 or tcp.Fin) and not loopback and (tcp.SrcPort == 443 or tcp.SrcPort == 80 or tcp.SrcPort == 2053 or tcp.SrcPort == 2083 or tcp.SrcPort == 2087 or tcp.SrcPort == 2096 or tcp.SrcPort == 4443 or tcp.SrcPort == 8443 or tcp.SrcPort == 9443)", 0, 0, 5uL);
				if (_respHandle != IntPtr.Zero && _respHandle != new IntPtr(-1))
				{
					_respThread = new Thread(RespLoop);
					_respThread.IsBackground = true;
					_respThread.Start();
					_stallThread = new Thread(StallLoop);
					_stallThread.IsBackground = true;
					_stallThread.Start();
					if (Log != null)
					{
						Log("Трикстер: слежу за ответами — приём будет меняться, если ответ встал");
					}
				}
				else
				{
					LastError = "наблюдатель ответов не открылся: код " + Marshal.GetLastWin32Error();
					if (Log != null)
					{
						Log("Трикстер: " + LastError);
					}
				}
			}
			catch
			{
				_respHandle = IntPtr.Zero;
			}
			// Этап 4 (2.31.8): отдельный наблюдатель ACK-пакетов сервера (без данных) — быстрый сигнал отказа.
			// Не открылся — движок работает как раньше, подтверждение по потоку и RST-наблюдатель остаются.
			try
			{
				_ackHandle = WinDivertOpen("inbound and tcp.Ack and tcp.PayloadLength == 0 and not tcp.Syn and not tcp.Fin and not tcp.Rst and not loopback and (tcp.SrcPort == 443 or tcp.SrcPort == 80 or tcp.SrcPort == 2053 or tcp.SrcPort == 2083 or tcp.SrcPort == 2087 or tcp.SrcPort == 2096 or tcp.SrcPort == 4443 or tcp.SrcPort == 8443 or tcp.SrcPort == 9443)", 0, 0, 5uL);
				if (_ackHandle != IntPtr.Zero && _ackHandle != new IntPtr(-1))
				{
					// доступность выставляем до старта потока: если AckLoop выйдет сразу (ошибка recv/закрытие
					// хендла), его finally сбросит флаг и не будет перезаписан обратно в true
					AckWatchAvailable = true;
					_ackThread = new Thread(AckLoop);
					_ackThread.IsBackground = true;
					_ackThread.Start();
				}
				else
				{
					_ackHandle = IntPtr.Zero;
					AckWatchAvailable = false;
					LastError = "наблюдатель ACK не открылся: код " + Marshal.GetLastWin32Error();
					if (Log != null)
					{
						Log("Трикстер: " + LastError);
					}
				}
			}
			catch
			{
				_ackHandle = IntPtr.Zero;
				AckWatchAvailable = false;
			}
			return true;
		}

		public static void WriteReport()
		{
			try
			{
				FlushTricksIfDirty();
				Directory.CreateDirectory(StoreDir);
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.AppendLine("# движок «Трикстер» — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
				stringBuilder.AppendLine("сеть: " + _netKey);
				stringBuilder.AppendLine("подделок TCP: " + FakeCount + " (badsum " + BadsumFakeCount + "), QUIC: " + QuicFakeCount + ", голос: " + VoiceFakeCount + " (STUN " + Interlocked.Read(ref _vkind[1]) + "/ответы " + Interlocked.Read(ref _vkind[3]) + "/RTP " + Interlocked.Read(ref _vkind[2]) + "/Discovery " + Interlocked.Read(ref _vkind[4]) + "/DTLS " + Interlocked.Read(ref _vkind[5]) + "/QUIC " + Interlocked.Read(ref _vkind[6]) + "/чужой " + Interlocked.Read(ref _vkind[0]) + "), UDP неизвестных: " + GameFakeCount + ", хостов: " + _targets.Length + ", адресов целей: " + TargetIps.Count);
				string localNet = LocalNet;
				stringBuilder.AppendLine("матрица сеть+хост (все сети): " + NetHostCount + " записей; сейчас сеть: " + ((localNet.Length == 0) ? "неизвестная" : localNet));
				stringBuilder.AppendLine("syndata (SYN с данными): " + SynDataCount + " — " + (SynDataEnabled ? "включено" : "выключено") + ", HTTP-заявок обработано: " + Interlocked.Read(ref _httpTricks));
				stringBuilder.AppendLine("IPv6-пакетов пропущено без вмешательства: " + Interlocked.Read(ref _ipv6Seen));
				stringBuilder.AppendLine("своих стратегий: " + CustomStrategies.Count + ", кандидатов фонового обучения: " + ShadowLearn.Count());
				stringBuilder.AppendLine("RST: связано " + Interlocked.Read(ref _diagMatchedRst) + ", подавлено " + RstSuppressedCount + ", ошибок возврата " + RstSendFailures + (_rstDropMode ? " (режим подавления включён)" : (RstObserverOpen ? " (режим наблюдения)" : " (наблюдатель RST закрыт)")));
				stringBuilder.AppendLine("пассивные сигналы (не диагноз причины блокировки): целевых потоков, помеченных обработанными " + Interlocked.Read(ref _diagHandledStreams) + ", ClientHello " + Interlocked.Read(ref _diagClientHelloSeen) + ", повторы ClientHello " + Interlocked.Read(ref _diagClientHelloRetries) + ", связанных RST " + Interlocked.Read(ref _diagMatchedRst) + ", входящих TCP-пакетов с данными " + Interlocked.Read(ref _diagInboundTcpPayload) + ", HTTP-пауз " + Interlocked.Read(ref _diagHttpStalls) + ", поток подтверждён " + DiagStreamOk + ", встал " + DiagStreamStalled + ", закрыт без подтверждения " + DiagStreamShort);
				stringBuilder.AppendLine("по этим счётчикам нельзя установить блокировку по IP или SNI; отсутствие входящих данных само по себе не доказывает дроп");
				stringBuilder.AppendLine("отказов движка (приём не подошёл): " + HardFailures + (string.IsNullOrEmpty(LastFailure) ? "" : (" (" + LastFailure + ")")));
				stringBuilder.AppendLine();
				string[] array = TrickSnapshot();
				stringBuilder.AppendLine("выученные приёмы: " + ((array.Length == 0) ? "по умолчанию hostfakesplit" : ""));
				string[] array2 = array;
				foreach (string text in array2)
				{
					stringBuilder.AppendLine("  " + text);
				}
				try
				{
					string[] arrayMet = StrategyMetrics.Snapshot(12);
					if (arrayMet.Length > 0)
					{
						stringBuilder.AppendLine();
						stringBuilder.AppendLine("рейтинг приёмов по реальным потокам (успехи/обрывы с затуханием 72 ч, TTFB/скорость — EWMA):");
						foreach (string textMet in arrayMet) stringBuilder.AppendLine("  " + textMet);
					}
				}
				catch
				{
				}
				try
				{
					StringBuilder stringBuilder2 = new StringBuilder();
					stringBuilder2.AppendLine("# матрица «сеть + хост»: network|host|приём|дата — выучено в этой сети");
					string[] array3 = StrategyState.MatrixLines();
					for (int i = 0; i < array3.Length; i++)
					{
						stringBuilder2.AppendLine(array3[i]);
					}
					File.WriteAllText(Path.Combine(StoreDir, "engine-matrix.txt"), stringBuilder2.ToString(), new UTF8Encoding(false));
				}
				catch
				{
				}
				File.WriteAllText(Path.Combine(StoreDir, "engine-report.txt"), stringBuilder.ToString(), new UTF8Encoding(false));
				string path = Path.Combine(StoreDir, "engine-history.csv");
				if (!File.Exists(path))
				{
					File.WriteAllText(path, "date;net;fakes;quic;ipv6;failures;hosts;tricks" + Environment.NewLine, new UTF8Encoding(false));
				}
				string text2 = _netKey + ";" + FakeCount + ";" + QuicFakeCount + ";" + Interlocked.Read(ref _ipv6Seen) + ";" + HardFailures + ";" + _targets.Length + ";" + TrickSnapshot().Length;
				if (text2 != _lastHistRow)
				{
					_lastHistRow = text2;
					File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ";" + text2 + Environment.NewLine, new UTF8Encoding(false));
				}
			}
			catch
			{
			}
		}

		public static void Stop()
		{
			WriteReport();
			Running = false;
			AckWatchAvailable = false;
			StopHotspotForward();
			StopHotspotRelay();
			StopLocalRelay();
			Interlocked.Increment(ref _voiceGen);
			lock (PrefetchLock)
			{
				Interlocked.Increment(ref _runId);
			}
			try
			{
				if (_prefetchThread != null)
				{
					_prefetchThread.Join(1500);
				}
			}
			catch
			{
			}
			_prefetchThread = null;
			try
			{
				if (_handle != IntPtr.Zero)
				{
					WinDivertShutdown(_handle, 3);
				}
			}
			catch
			{
			}
			bool flag = true;
			try
			{
				if (_thread != null)
				{
					flag = _thread.Join(3000);
				}
			}
			catch
			{
			}
			IntPtr voiceH = _voiceHandle;
			Thread voiceT = _voiceThread;
			_voiceThread = null;
			if (voiceH != IntPtr.Zero)
			{
				try
				{
					WinDivertShutdown(voiceH, 3);
				}
				catch
				{
				}
			}
			bool flag2 = true;
			try
			{
				if (voiceT != null)
				{
					flag2 = voiceT.Join(600);
				}
			}
			catch
			{
			}
			if (voiceH != IntPtr.Zero)
			{
				if (flag2)
				{
					try
					{
						WinDivertClose(voiceH);
					}
					catch
					{
					}
				}
				else
				{
					Thread thread = new Thread(() =>
					{
						try
						{
							voiceT.Join(5000);
						}
						catch
						{
						}
						try
						{
							WinDivertClose(voiceH);
						}
						catch
						{
						}
					});
					thread.IsBackground = true;
					thread.Name = "Trickster-voice-close";
					thread.Start();
				}
				_voiceHandle = IntPtr.Zero;
			}
			ShutdownGame();
			try
			{
				if (_rstHandle != IntPtr.Zero)
				{
					WinDivertShutdown(_rstHandle, 3);
				}
			}
			catch
			{
			}
			try
			{
				if (_respHandle != IntPtr.Zero)
				{
					WinDivertShutdown(_respHandle, 3);
				}
			}
			catch
			{
			}
			try
			{
				if (_ackHandle != IntPtr.Zero)
				{
					WinDivertShutdown(_ackHandle, 3);
				}
			}
			catch
			{
			}
			try
			{
				if (_respThread != null)
				{
					_respThread.Join(1500);
				}
			}
			catch
			{
			}
			try
			{
				if (_stallThread != null)
				{
					_stallThread.Join(1500);
				}
			}
			catch
			{
			}
			try
			{
				if (_ackThread != null)
				{
					_ackThread.Join(1500);
				}
			}
			catch
			{
			}
			_respThread = null;
			_stallThread = null;
			_ackThread = null;
			try
			{
				if (_respHandle != IntPtr.Zero)
				{
					WinDivertClose(_respHandle);
					_respHandle = IntPtr.Zero;
				}
			}
			catch
			{
			}
			try
			{
				if (_ackHandle != IntPtr.Zero)
				{
					WinDivertClose(_ackHandle);
					_ackHandle = IntPtr.Zero;
				}
			}
			catch
			{
			}
			try
			{
				if (_rstThread != null)
				{
					_rstThread.Join(1500);
				}
			}
			catch
			{
			}
			_rstThread = null;
			_rstDropMode = false;
			IntPtr intPtr = TakeRstHandle();
			try
			{
				if (intPtr != IntPtr.Zero)
				{
					WinDivertClose(intPtr);
				}
			}
			catch
			{
			}
			if (flag)
			{
				_thread = null;
				Flows.Clear();
			}
			else
			{
				if (Log != null)
				{
					Log("Трикстер: поток приёма не завершился за 3 с — оставляю как есть");
				}
				MarkTricksDirty();
				if (Log != null)
				{
					Log("Трикстер: изменения приёмов могли не сохраниться (поток не завершился)");
				}
				Thread late = _thread;
				if (late != null)
				{
					Thread thread2 = new Thread(() =>
					{
						try
						{
							late.Join(15000);
						}
						catch
						{
						}
						try
						{
							FlushTricksIfDirty();
						}
						catch
						{
						}
					});
					thread2.IsBackground = true;
					thread2.Name = "Trickster-tricks-flush";
					thread2.Start();
				}
			}
			Thread.Sleep(80);
			try
			{
				if (_handle != IntPtr.Zero)
				{
					WinDivertClose(_handle);
					_handle = IntPtr.Zero;
				}
			}
			catch
			{
			}
			FlushTricksIfDirty();
		}

		/// <summary>Публичные DoH-резолверы: их QUIC нельзя трогать подделками — сломается разрешение имён.</summary>
		private static bool IsDnsResolver(byte[] pkt, int ipHdr)
		{
			if (pkt == null || pkt.Length < ipHdr + 20) return false;
			int a = pkt[ipHdr + 16], b = pkt[ipHdr + 17], c = pkt[ipHdr + 18], d = pkt[ipHdr + 19];
			if (a == 8 && b == 8) return d == 8 || d == 4;
			if (a == 1 && b == 1 && c == 1) return d == 1;
			if (a == 1 && b == 0 && c == 0) return d == 1;
			if (a == 9 && b == 9 && c == 9) return d == 9;
			if (a == 149 && b == 112) return c == 112;
			if (a == 77 && b == 88 && c == 8) return d == 8 || d == 7;
			return false;
		}

		private static bool IsClosed(Socket s)
		{
			try
			{
				return s.Poll(0, SelectMode.SelectRead) && s.Available == 0;
			}
			catch
			{
				return true;
			}
		}

		private static void Loop()
		{
			try
			{
				byte[] array = new byte[65575];
				byte[] array2 = new byte[80];
				while (Running)
				{
					uint readLen;
					if (!WinDivertRecv(_handle, array, (uint)array.Length, out readLen, array2))
					{
						if (!Running)
						{
							break;
						}
						int lastWin32Error = Marshal.GetLastWin32Error();
						switch (lastWin32Error)
						{
						case 232:
							return;
						case 122:
							continue;
						}
						LastError = "WinDivertRecv: код " + lastWin32Error;
						if (Log != null)
						{
							Log("движок остановлен: " + LastError);
						}
						Running = false;
						return;
					}
					try
					{
						lock (Sync)
						{
							byte b = (byte)(array2[10] & 2);
							byte b2 = (byte)(array2[10] & 8);
							byte b3 = (byte)(array2[10] & 0x10);
							if (b2 != 0 || b == 0 || b3 != 0)
							{
								if (b3 != 0 && b2 == 0)
								{
									Interlocked.Increment(ref _ipv6Seen);
								}
								Send(_handle, array, readLen, array2);
								continue;
							}
							if ((array[6] & 0x3F) != 0 || array[7] != 0)
							{
								Send(_handle, array, readLen, array2);
								continue;
							}
							int num = (array[0] & 0xF) * 4;
							if (num < 20 || readLen < num + 20)
							{
								Send(_handle, array, readLen, array2);
								continue;
							}
							int num2 = ((array[num + 12] >> 4) & 0xF) * 4;
							int num3 = num + num2;
							if (readLen < num3)
							{
								Send(_handle, array, readLen, array2);
								continue;
							}
							// 2.31.14: пакеты, которые заворачивает TCP-редирект локального релея, обрабатывает его хендл
							// (приоритет 0): возвращаем пакет в WinDivert, не отправляя оригинал в сеть.
							if (LocalRelayShouldDrop(array))
							{
								Send(_handle, array, readLen, array2);
								continue;
							}
							MaybeApplyWssize(array, readLen, array2, num, num2);
							if (MaybeSendSynData(array, readLen, array2, num, num2))
							{
								Send(_handle, array, readLen, array2);
							}
							else if (!TryPayload(array, readLen, array2, num, num2))
							{
								Send(_handle, array, readLen, array2);
							}
						}
					}
					catch
					{
						try
						{
							Send(_handle, array, readLen, array2);
						}
						catch
						{
						}
					}
				}
			}
			finally
			{
				Running = false;
			AckWatchAvailable = false;
			StopHotspotForward();
			StopHotspotRelay();
			StopLocalRelay();
			try
				{
					if (_handle != IntPtr.Zero)
					{
						WinDivertShutdown(_handle, 3);
					}
				}
				catch
				{
				}
				IntPtr intPtr = TakeRstHandle();
				try
				{
					if (intPtr != IntPtr.Zero)
					{
						WinDivertShutdown(intPtr, 3);
						WinDivertClose(intPtr);
					}
				}
				catch
				{
				}
				try
				{
					if (_respHandle != IntPtr.Zero)
					{
						WinDivertShutdown(_respHandle, 3);
						WinDivertClose(_respHandle);
						_respHandle = IntPtr.Zero;
					}
				}
				catch
				{
				}
				try
				{
					if (_ackHandle != IntPtr.Zero)
					{
						WinDivertShutdown(_ackHandle, 3);
						WinDivertClose(_ackHandle);
						_ackHandle = IntPtr.Zero;
					}
				}
				catch
				{
				}
				_rstDropMode = false;
				_rstOpenFailed = false;
				_rstThread = null;
				try
				{
					if (_handle != IntPtr.Zero)
					{
						WinDivertClose(_handle);
						_handle = IntPtr.Zero;
					}
				}
				catch
				{
				}
				ShutdownGame();
				ShutdownQuic();
				if (Log != null && !string.IsNullOrEmpty(LastError))
				{
					Log("Трикстер: движок остановлен — " + LastError);
				}
			}
		}
    }
}

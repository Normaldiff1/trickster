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

		private const int RstSuppressLimit = 3;

		private const int RstSuppressSeconds = 30;

		private static readonly HashSet<string> LoggedRst = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static IntPtr _rstHandle = IntPtr.Zero;

		private static Thread _rstThread;

		private static readonly Dictionary<string, int> RstCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, DateTime> RstAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

		private static long _diagMatchedRst;

		internal static bool RstSuppressSetting = false;

		private static bool _rstDropMode;

		private static bool _rstOpenFailed;

		private static readonly object RstGate = new object();

		private static volatile int _rstTestMode;

		private static string _rstTestHost;

		private static int _rstTestHits;

		private static long _rstSendFails;

		private static readonly Dictionary<string, int> RstSuppCount = new Dictionary<string, int>(StringComparer.Ordinal);

		private static long _rstSuppressed;

		// Голосовые потоки, чей SNI распознан по ClientHello (в т.ч. gateway.discord.gg, который не цель
		// и в HandledHosts не попадает): ключ потока → хост и время записи. Нужны RstLoop, чтобы подавлять
		// подброшенные RST на голосовом потоке, пока наблюдатель ответов видит данные сервера.
		private sealed class VoiceFlowNote
		{
			public string Host;
			public DateTime At;
		}

		private static readonly Dictionary<string, VoiceFlowNote> VoiceFlowHosts = new Dictionary<string, VoiceFlowNote>(StringComparer.Ordinal);

		private static void NoteVoiceFlow(string key, string host)
		{
			lock (Sync)
			{
				VoiceFlowHosts[key] = new VoiceFlowNote { Host = host, At = DateTime.UtcNow };
				if (VoiceFlowHosts.Count > 2048)
				{
					VoiceFlowHosts.Clear();
				}
			}
		}

		// Хост потока для RstLoop: обработанные потоки (HandledHosts), иначе голосовые без приёма (gateway.discord.gg).
		internal static string RstFlowHost(string key)
		{
			lock (Sync)
			{
				string value;
				if (HandledHosts.TryGetValue(key, out value))
				{
					return value;
				}
				VoiceFlowNote note;
				if (VoiceFlowHosts.TryGetValue(key, out note))
				{
					return note.Host;
				}
				return null;
			}
		}

		public static long DiagMatchedRst
		{
			get
			{
				return Interlocked.Read(ref _diagMatchedRst);
			}
		}

		public static bool RstObserverOpen
		{
			get
			{
				if (_rstHandle != IntPtr.Zero)
				{
					return _rstHandle != new IntPtr(-1);
				}
				return false;
			}
		}

		public static bool RstObserverAlive
		{
			get
			{
				Thread rstThread = _rstThread;
				if (rstThread != null)
				{
					return rstThread.IsAlive;
				}
				return false;
			}
		}

		public static long RstSuppressedCount
		{
			get
			{
				return Interlocked.Read(ref _rstSuppressed);
			}
		}

		public static long RstSendFailures
		{
			get
			{
				return Interlocked.Read(ref _rstSendFails);
			}
		}

		public static bool RstActive
		{
			get
			{
				return _rstDropMode;
			}
		}

		public static bool RstOpenFailed
		{
			get
			{
				return _rstOpenFailed;
			}
		}

		// Ключ дедупа «первой строки»: у служебных ключей голоса, QUIC, UDP, подделок и матрицы (voice:*, quic:*,
		// udp-unknown:*, udp-frag2:*, fake:*, matrix:*, trick:*) в тексте бывают меняющиеся числа (размер пакета, счётчики, коды),
		// поэтому ключ у них — только сам ключ; у хостов и rst-строк — ключ + текст, чтобы разные сообщения не склеивались.
		internal static string LogFirstKey(string sni, string what)
		{
			if (sni == null) return sni + what;
			if (sni.StartsWith("voice:", StringComparison.Ordinal) || sni.StartsWith("quic:", StringComparison.Ordinal) ||
				sni.StartsWith("udp-unknown:", StringComparison.Ordinal) || sni.StartsWith("udp-frag2:", StringComparison.Ordinal) ||
				sni.StartsWith("fake:", StringComparison.Ordinal) ||
				sni.StartsWith("matrix:", StringComparison.Ordinal) || sni.StartsWith("trick:", StringComparison.Ordinal))
				return sni;
			return sni + what;
		}

		private static void LogFirst(string sni, string what)
		{
			string item = LogFirstKey(sni, what);
			bool flag;
			if (sni == null || !sni.StartsWith("rst:", StringComparison.Ordinal))
			{
				lock (LoggedSni)
				{
					flag = LoggedSni.Count < 1000 && LoggedSni.Add(item);
				}
			}
			else
			{
				lock (LoggedRst)
				{
					flag = LoggedRst.Count < 200 && LoggedRst.Add(item);
				}
			}
			if (flag && Log != null)
			{
				Log("Трикстер: " + sni + what);
			}
		}

		private static void CloseRst(string why)
		{
			bool rstDropMode = _rstDropMode;
			_rstDropMode = false;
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
				if (_rstThread != null && _rstThread != Thread.CurrentThread && _rstThread.IsAlive)
				{
					_rstThread.Join(500);
				}
			}
			catch
			{
			}
			_rstThread = null;
			if (rstDropMode && Log != null)
			{
				Log("Трикстер: " + why);
			}
		}

		private static IntPtr TakeRstHandle()
		{
			lock (RstGate)
			{
				IntPtr rstHandle = _rstHandle;
				_rstHandle = IntPtr.Zero;
				return rstHandle;
			}
		}

		internal static void DisarmRstSuppression()
		{
			if (_rstDropMode)
			{
				CloseRst("подавление RST выключено на ходу — наблюдатель закрыт, RST не отслеживаются до перезапуска движка");
			}
		}

		internal static bool ShouldSuppressRst(bool enabled, bool calibrating, bool ourFlow, bool isTarget, bool trickFresh, int suppressedSoFar)
		{
			return ShouldSuppressRst(enabled, calibrating, ourFlow, isTarget, trickFresh, suppressedSoFar, RstSuppressLimit);
		}

		internal static bool ShouldSuppressRst(bool enabled, bool calibrating, bool ourFlow, bool isTarget, bool trickFresh, int suppressedSoFar, int limit)
		{
			if (!enabled || calibrating)
			{
				return false;
			}
			if (!ourFlow || !isTarget)
			{
				return false;
			}
			if (!trickFresh)
			{
				return false;
			}
			if (suppressedSoFar >= limit)
			{
				return false;
			}
			return true;
		}

		// Голосовой сокет Discord (*.discord.media, gateway.discord.gg) живёт долго, а RST от DPI
		// прилетает и через минуты после приёма, и серией больше трёх. Пока наблюдатель ответов видит
		// данные сервера, поток жив: считаем приём свежим и лимит на поток не применяем.
		internal static bool RstFreshForVoice(bool voiceHost, bool trickFresh, bool serverDataFresh)
		{
			return trickFresh || (voiceHost && serverDataFresh);
		}

		internal static int RstSuppressLimitFor(bool voiceHost)
		{
			return voiceHost ? int.MaxValue : 3;
		}

		private static void RstLoop()
		{
			IntPtr rstHandle = _rstHandle;
			if (rstHandle == IntPtr.Zero)
			{
				return;
			}
			byte[] array = new byte[65575];
			byte[] addr = new byte[80];
			while (Running && !(_rstHandle != rstHandle))
			{
				uint readLen;
				if (!WinDivertRecv(rstHandle, array, (uint)array.Length, out readLen, addr))
				{
					if (!Running)
					{
						break;
					}
					int lastWin32Error = Marshal.GetLastWin32Error();
					switch (lastWin32Error)
					{
					case 232:
						if (Log != null)
						{
							Log("Трикстер: наблюдатель RST завершился (хендл закрыт)");
						}
						return;
					case 122:
						continue;
					}
					if (Log != null)
					{
						Log("Трикстер: наблюдатель RST, ошибка приёма " + lastWin32Error + (_rstDropMode ? " — подавление выключено, хендл закрыт" : ""));
					}
					if (!_rstDropMode || !(_rstHandle == rstHandle))
					{
						return;
					}
					LastError = "RST-наблюдатель: ошибка приёма " + lastWin32Error;
					_rstDropMode = false;
					IntPtr intPtr = TakeRstHandle();
					try
					{
						if (intPtr != IntPtr.Zero)
						{
							WinDivertShutdown(intPtr, 3);
							WinDivertClose(intPtr);
						}
						return;
					}
					catch
					{
						return;
					}
				}
				bool flag = false;
				string text = null;
				string flowKey = null;
				int srcPort = 0;
				try
				{
					if (array[0] >> 4 == 4 && !Calibrating)
					{
						int num = (array[0] & 0xF) * 4;
						if (num >= 20 && readLen >= num + 20)
						{
							int num2 = ((array[num + 12] >> 4) & 0xF) * 4;
							if (num2 >= 20 && readLen >= num + num2)
							{
								string text2 = ReverseFlowKey(array, (int)readLen);
								flowKey = text2;
								string value = (text2 != null) ? RstFlowHost(text2) : null;
								if (value != null)
								{
									Interlocked.Increment(ref _diagMatchedRst);
									text = value;
									srcPort = (array[num + 2] << 8) | array[num + 3];
									flag = TrySuppressRst(text2, value);
								}
							}
						}
					}
				}
				catch
				{
				}
				if (!_rstDropMode || flag)
				{
					if (!flag && text != null && !IsProbeFlow(text, srcPort) && !_rstDropMode)
					{
						try
						{
							NoteReturnedRst(text, flowKey);
						}
						catch
						{
						}
					}
					continue;
				}
				uint writeLen;
				if (!WinDivertSend(rstHandle, array, readLen, out writeLen, addr))
				{
					int lastWin32Error2 = Marshal.GetLastWin32Error();
					Interlocked.Increment(ref _rstSendFails);
					if (!_rstDropMode || !(_rstHandle == rstHandle))
					{
						break;
					}
					if (Log != null)
					{
						Log("Трикстер: входящий RST не удалось вернуть в стек (код " + lastWin32Error2 + ") — подавление выключено, наблюдатель закрыт");
					}
					_rstDropMode = false;
					IntPtr intPtr2 = TakeRstHandle();
					try
					{
						if (intPtr2 != IntPtr.Zero)
						{
							WinDivertShutdown(intPtr2, 3);
							WinDivertClose(intPtr2);
						}
						break;
					}
					catch
					{
						break;
					}
				}
				if (text != null && !IsProbeFlow(text, srcPort))
				{
					try
					{
						NoteReturnedRst(text, flowKey);
					}
					catch
					{
					}
				}
			}
		}

		private static bool TrySuppressRst(string key, string host)
		{
			bool flag;
			bool trickFresh;
			int value2;
			bool flag2 = IsVoiceHost(host);
			lock (Sync)
			{
				DateTime value;
				trickFresh = HandledAt.TryGetValue(key, out value) && (DateTime.UtcNow - value).TotalSeconds <= 30.0;
				DateTime last;
				bool serverDataFresh = RespLast.TryGetValue(key, out last) && (DateTime.UtcNow - last).TotalSeconds <= 120.0;
				flag = RstFreshForVoice(flag2, trickFresh, serverDataFresh);
				if (!RstSuppCount.TryGetValue(key, out value2))
				{
					value2 = 0;
				}
				else if (!flag)
				{
					RstSuppCount.Remove(key);
				}
			}
			bool flag3 = _rstTestMode != 0 && _rstDropMode && !Calibrating && (IsTarget(host) || flag2) && flag;
			if (!flag3 && !ShouldSuppressRst(_rstDropMode, Calibrating, true, IsTarget(host) || flag2, flag, value2, RstSuppressLimitFor(flag2)))
			{
				string text;
				if (_rstDropMode)
				{
					if (Calibrating)
					{
						text = "идёт калибровка";
					}
					else if (!IsTarget(host) && !flag2)
					{
						text = "хост не цель";
					}
					else
					{
						text = ((!flag) ? "приём старше окна" : "лимит на поток");
					}
				}
				else
				{
					text = "режим наблюдения";
				}
				LogFirst("rst:pass:" + host + ":" + text, " RST не подавлен (" + text + "), возвращаю в стек");
				return false;
			}
			lock (Sync)
			{
				RstSuppCount[key] = value2 + 1;
				if (RstSuppCount.Count > 1024)
				{
					RstSuppCount.Clear();
				}
			}
			Interlocked.Increment(ref _rstSuppressed);
			if (_rstTestMode != 0 && _rstTestHost != null && string.Equals(host, _rstTestHost, StringComparison.OrdinalIgnoreCase))
			{
				Interlocked.Increment(ref _rstTestHits);
			}
			string supText;
			if (flag3)
			{
				supText = " RST нашего потока к цели отброшен (идёт проверка)";
			}
			else if (flag2 && !trickFresh)
			{
				supText = " RST голосового потока отброшен (пока идут данные сервера, без лимита)";
			}
			else
			{
				supText = " RST нашего потока к цели отброшен (свежий приём, лимит не исчерпан)";
			}
			LogFirst("rst:sup:" + host, supText);
			return true;
		}

		// Сервер уже присылал данные в этот поток: RST — штатное закрытие соединения,
		// а не признак блокировки; приём из-за него не переключаем.
		internal static bool RstAfterServerData(string flowKey)
		{
			if (string.IsNullOrEmpty(flowKey))
			{
				return false;
			}
			lock (Sync)
			{
				long value;
				return RespBytes.TryGetValue(flowKey, out value) && value > 0;
			}
		}

		private static void NoteReturnedRst(string host, string flowKey)
		{
			if (!IsTarget(host) || (_rstTestMode != 0 && _rstTestHost != null && string.Equals(host, _rstTestHost, StringComparison.OrdinalIgnoreCase)))
			{
				return;
			}
			if (RstAfterServerData(flowKey))
			{
				return;
			}
			bool flag;
			lock (Sync)
			{
				DateTime value;
				int value2;
				if (!RstAt.TryGetValue(host, out value) || (DateTime.UtcNow - value).TotalSeconds > 300.0)
				{
					value2 = 0;
					RstAt[host] = DateTime.UtcNow;
				}
				else if (!RstCount.TryGetValue(host, out value2))
				{
					value2 = 0;
				}
				value2++;
				RstCount[host] = value2;
				if (RstCount.Count > 1024)
				{
					RstCount.Clear();
					RstAt.Clear();
				}
				flag = value2 >= 2;
				if (flag)
				{
					RstCount.Remove(host);
					RstAt.Remove(host);
				}
			}
			if (flag)
			{
				if (IsVoiceMediaHost(host))
				{
					LogFirst("rst:" + host, " RST на голосовом медиа — приём не меняю (его задаёт VoiceTrick/автоподбор)");
				}
				else
				{
					LogFirst("rst:" + host, " RST на соединении нашего потока (источник не проверяется), переключаю приём");
				}
				Failover(host);
			}
		}

		internal static string RunRstLiveTest(string host, out int suppressed, out bool socketClosed)
		{
			suppressed = 0;
			socketClosed = false;
			if (!Running)
			{
				return "движок не запущен — проверять нечего";
			}
			if (Calibrating)
			{
				return "идёт калибровка приёмов — подавление в это время выключено, повтори через полминуты";
			}
			if (!_rstDropMode)
			{
				if (!_rstOpenFailed)
				{
					if (!RstSuppressSetting)
					{
						return "движок в режиме наблюдения: включи «Подавлять RST» и перезапусти движок";
					}
					return "тумблер включён, но подавление ждёт перезапуска движка — перезапусти и повтори";
				}
				return "режим подавления не поднялся: WinDivertOpen не удался — смотри журнал";
			}
			IPAddress iPAddress = null;
			try
			{
				IPAddress[] hostAddresses = ResolveHostDirect(host, 3000);
				if (hostAddresses == null)
				{
					throw new Exception("DNS не ответил");
				}
				for (int i = 0; i < hostAddresses.Length; i++)
				{
					if (hostAddresses[i].AddressFamily == AddressFamily.InterNetwork)
					{
						iPAddress = hostAddresses[i];
						break;
					}
				}
			}
			catch (Exception ex)
			{
				return "DNS: " + ex.Message;
			}
			if (iPAddress == null)
			{
				return "DNS не вернул IPv4 для " + host;
			}
			Socket socket = null;
			SslStream sslStream = null;
			_rstTestHost = host;
			_rstTestHits = 0;
			_rstTestMode = 1;
			try
			{
				socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
				socket.NoDelay = true;
				socket.ReceiveTimeout = 4000;
				socket.SendTimeout = 4000;
				IAsyncResult asyncResult = socket.BeginConnect(new IPEndPoint(iPAddress, 443), null, null);
				if (!asyncResult.AsyncWaitHandle.WaitOne(6000))
				{
					socket.Close();
					return string.Concat("таймаут подключения к ", iPAddress, ":443");
				}
				socket.EndConnect(asyncResult);
				sslStream = new SslStream(new NetworkStream(socket, false), false);
				sslStream.AuthenticateAsClient(host, null, SslProtocols.Tls11 | SslProtocols.Tls12, false);
				Thread.Sleep(400);
				byte[] array = new byte[9000];
				for (int j = 0; j < array.Length; j++)
				{
					array[j] = (byte)(j * 31 + 7);
				}
				for (int k = 0; k < 6; k++)
				{
					try
					{
						sslStream.Write(array, 0, array.Length);
					}
					catch
					{
						break;
					}
					Thread.Sleep(250);
				}
				Thread.Sleep(600);
				socketClosed = IsClosed(socket);
			}
			catch (Exception ex2)
			{
				return "проверка сорвалась: " + ex2.GetType().Name + " " + ex2.Message;
			}
			finally
			{
				_rstTestMode = 0;
				_rstTestHost = null;
				try
				{
					if (sslStream != null)
					{
						sslStream.Dispose();
					}
				}
				catch
				{
				}
				try
				{
					if (socket != null)
					{
						socket.Close();
					}
				}
				catch
				{
				}
			}
			suppressed = Volatile.Read(ref _rstTestHits);
			if (suppressed <= 0)
			{
				if (!Calibrating)
				{
					return "ответных RST не было — сервер не ответил сбросом, повтори";
				}
				return "во время проверки началась калибровка приёмов — повтори через полминуты";
			}
			if (socketClosed)
			{
				return "подавление работает: отброшено " + suppressed + " RST, но соединение закрылось (сервер мог закрыть сам)";
			}
			return "подавление работает: отброшено " + suppressed + " RST, соединение не закрылось";
		}
    }
}

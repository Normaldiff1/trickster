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

		private static long _httpTricks;

		private static IntPtr _respHandle = IntPtr.Zero;

		private static Thread _respThread;

		private static Thread _stallThread;

		private static readonly Dictionary<string, long> RespBytes = new Dictionary<string, long>(StringComparer.Ordinal);

		private static readonly Dictionary<string, byte[]> RespHead = new Dictionary<string, byte[]>(StringComparer.Ordinal);

		private static readonly Dictionary<string, long> RespWant = new Dictionary<string, long>(StringComparer.Ordinal);

		private static readonly Dictionary<string, DateTime> RespLast = new Dictionary<string, DateTime>(StringComparer.Ordinal);

		private static readonly Dictionary<string, int> StallCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, DateTime> StallAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

		private static long _diagClientHelloSeen;

		private static long _diagClientHelloRetries;

		private static long _diagHandledStreams;

		private static long _diagInboundTcpPayload;

		private static long _diagHttpStalls;

		public static long DiagClientHelloSeen
		{
			get
			{
				return Interlocked.Read(ref _diagClientHelloSeen);
			}
		}

		public static long DiagClientHelloRetries
		{
			get
			{
				return Interlocked.Read(ref _diagClientHelloRetries);
			}
		}

		public static long DiagHandledStreams
		{
			get
			{
				return Interlocked.Read(ref _diagHandledStreams);
			}
		}

		public static long DiagInboundTcpPayload
		{
			get
			{
				return Interlocked.Read(ref _diagInboundTcpPayload);
			}
		}

		public static long DiagHttpStalls
		{
			get
			{
				return Interlocked.Read(ref _diagHttpStalls);
			}
		}

		public static bool ResponseObserverOpen
		{
			get
			{
				if (_respHandle != IntPtr.Zero)
				{
					return _respHandle != new IntPtr(-1);
				}
				return false;
			}
		}

		public static bool ResponseObserverAlive
		{
			get
			{
				Thread respThread = _respThread;
				if (respThread != null)
				{
					return respThread.IsAlive;
				}
				return false;
			}
		}

		public static int HardFailures
		{
			get
			{
				return (int)Interlocked.Read(ref _failures);
			}
		}

		/// <summary>
		/// Снимок трафика по хостам для живой панели «Поток»: строки «host\tip\tбайты ответов\tтики последнего ответа».
		/// Байты — то, что наблюдатель ответов увидел от сервера по обработанным потокам (HandledHosts → RespBytes).
		/// </summary>
		internal static string HostTrafficSnapshot()
		{
			StringBuilder sb = new StringBuilder();
			lock (Sync)
			{
				foreach (KeyValuePair<string, string> kv in HandledHosts)
				{
					long bytes;
					if (!RespBytes.TryGetValue(kv.Key, out bytes))
					{
						continue;
					}
					string host = kv.Value;
					if (string.IsNullOrEmpty(host))
					{
						continue;
					}
					// ключ потока: srcip:srcport:dstip:dstport
					string ip = "";
					int a = kv.Key.IndexOf(':');
					int b = (a > 0) ? kv.Key.IndexOf(':', a + 1) : -1;
					int c = kv.Key.LastIndexOf(':');
					if (a > 0 && b > a && c > b)
					{
						ip = kv.Key.Substring(b + 1, c - b - 1);
					}
					DateTime last;
					if (!RespLast.TryGetValue(kv.Key, out last))
					{
						last = DateTime.MinValue;
					}
					sb.Append(host).Append('\t').Append(ip).Append('\t').Append(bytes).Append('\t').Append(last == DateTime.MinValue ? 0L : last.Ticks).Append('\n');
				}
			}
			return sb.ToString();
		}

		private static void RespLoop()
		{
			byte[] array = new byte[65575];
			byte[] addr = new byte[80];
			while (Running)
			{
				uint readLen;
				if (!WinDivertRecv(_respHandle, array, (uint)array.Length, out readLen, addr))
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
							Log("Трикстер: наблюдатель ответов завершился");
						}
						return;
					default:
						if (Log != null)
						{
							Log("Трикстер: наблюдатель ответов, ошибка " + lastWin32Error);
						}
						return;
					case 122:
						break;
					}
					continue;
				}
				try
				{
					if (array[0] >> 4 != 4 || array[9] != 6)
					{
						continue;
					}
					int num = (array[0] & 0xF) * 4;
					if (num < 20 || readLen < num + 20)
					{
						continue;
					}
					int num2 = ((array[num + 12] >> 4) & 0xF) * 4;
					int num3 = num + num2;
					if (num2 < 20 || num3 < num + 20 || readLen < num3)
					{
						continue;
					}
					uint num4 = (uint)((array[2] << 8) | array[3]);
					if (num4 < (uint)num3)
					{
						continue;
					}
					int num5 = (int)readLen - num3;
					if (num5 > 0)
					{
						Interlocked.Increment(ref _diagInboundTcpPayload);
					}
					string text = ReverseFlowKey(array, (int)readLen);
					if (text == null)
					{
						continue;
					}
					lock (Sync)
					{
						long value;
						if (!RespBytes.TryGetValue(text, out value))
						{
							value = 0L;
						}
						RespBytes[text] = value + num5;
						RespLast[text] = DateTime.UtcNow;
						if (num5 > 0)
						{
							// сервер ответил по обработанному потоку — приём сработал, цепочка отказов хоста начинается заново
							string okHost;
							if (HandledHosts.TryGetValue(text, out okHost) && okHost != null && okHost.Length > 0)
							{
								FailChain.Remove(okHost);
							}
						}
						if (!RespWant.ContainsKey(text))
						{
							byte[] value2;
							if (!RespHead.TryGetValue(text, out value2))
							{
								value2 = new byte[2048];
								RespHead[text] = value2;
							}
							int num6 = (int)((value < 2048) ? value : 2048);
							int num7 = 2048 - num6;
							if (num7 > 0)
							{
								int count = ((num5 < num7) ? num5 : num7);
								Buffer.BlockCopy(array, num3, value2, num6, count);
							}
							long want;
							if (TryParseContentLength(value2, Math.Min(2048, (int)(value + num5)), out want) && want > 0)
							{
								RespWant[text] = want;
							}
						}
					}
				}
				catch
				{
				}
			}
		}

		private static bool TryParseContentLength(byte[] head, int len, out long want)
		{
			want = 0L;
			if (head == null || len <= 0)
			{
				return false;
			}
			string text = Encoding.ASCII.GetString(head, 0, len);
			int num = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
			if (num <= 0)
			{
				return false;
			}
			string text2 = text.Substring(0, num).ToLowerInvariant();
			int num2 = text2.IndexOf("\r\ncontent-length:", StringComparison.Ordinal);
			if (num2 < 0)
			{
				return false;
			}
			int num3 = num2 + "\r\ncontent-length:".Length;
			int num4 = text2.IndexOf("\r\n", num3);
			if (num4 < 0)
			{
				num4 = text2.Length;
			}
			string s = text2.Substring(num3, num4 - num3).Trim();
			long result;
			if (!long.TryParse(s, out result) || result <= 0)
			{
				return false;
			}
			want = result;
			return true;
		}

		public static void ClearFailures()
		{
			lock (Sync)
			{
				ChSeen.Clear();
				ChSeenAt.Clear();
				RstCount.Clear();
				RstAt.Clear();
				StallCount.Clear();
				StallAt.Clear();
			}
			Interlocked.Exchange(ref _failures, 0L);
			LastFailure = "";
		}

		private static void StallLoop()
		{
			while (Running)
			{
				Thread.Sleep(900);
				try
				{
					if (Calibrating)
					{
						continue;
					}
					DateTime utcNow = DateTime.UtcNow;
					List<string> list = null;
					lock (Sync)
					{
						foreach (KeyValuePair<string, string> handledHost in HandledHosts)
						{
							DateTime value;
							long value2;
							long value3;
							DateTime value4;
							if (HandledAt.TryGetValue(handledHost.Key, out value) && !((utcNow - value).TotalSeconds > 8.0) && RespWant.TryGetValue(handledHost.Key, out value2) && value2 > 0 && RespBytes.TryGetValue(handledHost.Key, out value3) && value3 < value2 && RespLast.TryGetValue(handledHost.Key, out value4) && !((utcNow - value4).TotalSeconds < 2.5) && TrickOrDefault(handledHost.Value) == 0)
							{
								if (list == null)
								{
									list = new List<string>();
								}
								list.Add(handledHost.Value);
							}
						}
					}
					if (list == null)
					{
						continue;
					}
					foreach (string item in list)
					{
						bool flag;
						lock (Sync)
						{
							DateTime value5;
							int value6;
							if (!StallAt.TryGetValue(item, out value5) || (DateTime.UtcNow - value5).TotalSeconds > 600.0)
							{
								value6 = 0;
							}
							else if (!StallCount.TryGetValue(item, out value6))
							{
								value6 = 0;
							}
							value6++;
							StallCount[item] = value6;
							StallAt[item] = DateTime.UtcNow;
							if (StallCount.Count > 512)
							{
								StallCount.Clear();
								StallAt.Clear();
							}
							flag = value6 >= 2;
							if (flag)
							{
								StallCount.Remove(item);
								StallAt.Remove(item);
							}
						}
						if (flag)
						{
							Interlocked.Increment(ref _diagHttpStalls);
							if (Log != null)
							{
								Log("Трикстер: " + item + " — похоже, ответ встал после приёма (проверь приём вручную)");
							}
						}
					}
				}
				catch
				{
				}
			}
		}
    }
}

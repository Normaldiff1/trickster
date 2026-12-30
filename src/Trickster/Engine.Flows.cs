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

		private sealed class Flow
		{
			public uint BaseSeq;

			public byte[] Buf;

			public int Len;

			public int Packets;

			public int Mss = 1400;

			public bool Done;

			public bool Http;

			public bool Handled;

			public uint HandledSeq;

			public string Host;

			public DateTime LastSeen = DateTime.UtcNow;
		}

		private const int FlowBufSize = 4096;

		private const int FlowMaxPackets = 3;

		private const int FlowMaxCount = 4096;

		private static readonly Dictionary<string, Flow> Flows = new Dictionary<string, Flow>(StringComparer.Ordinal);

		private static DateTime _flowsSweep = DateTime.UtcNow;

		internal static bool WssizeOn = false;

		internal static int WssizeWindow = 65535;

		internal static int WssizeScale = 6;

		private static long _wsApplied;

		private static readonly HashSet<string> WsFlows = new HashSet<string>(StringComparer.Ordinal);

		internal static int WssizeApplied
		{
			get
			{
				return (int)Interlocked.Read(ref _wsApplied);
			}
		}

		private static string FlowKey(byte[] packet, int ipHdr)
		{
			int num = (packet[ipHdr] << 8) | packet[ipHdr + 1];
			int num2 = (packet[ipHdr + 2] << 8) | packet[ipHdr + 3];
			return string.Format("{0}.{1}.{2}.{3}:{4}:{5}.{6}.{7}.{8}:{9}", packet[12], packet[13], packet[14], packet[15], num, packet[16], packet[17], packet[18], packet[19], num2);
		}

		private static string ReverseFlowKey(byte[] packet, int len)
		{
			if (packet == null || len < 40 || len > packet.Length || packet[0] >> 4 != 4)
			{
				return null;
			}
			int num = (packet[0] & 0xF) * 4;
			if (num < 20 || len < num + 20 || packet[9] != 6)
			{
				return null;
			}
			int num2 = ((packet[num + 12] >> 4) & 0xF) * 4;
			if (num2 < 20 || len < num + num2)
			{
				return null;
			}
			int num3 = (packet[num] << 8) | packet[num + 1];
			int num4 = (packet[num + 2] << 8) | packet[num + 3];
			return string.Format("{0}.{1}.{2}.{3}:{4}:{5}.{6}.{7}.{8}:{9}", packet[16], packet[17], packet[18], packet[19], num4, packet[12], packet[13], packet[14], packet[15], num3);
		}

		private static bool IsWssizeHost(string h)
		{
			if (string.IsNullOrEmpty(h))
			{
				return false;
			}
			if (h.Equals("googlevideo.com", StringComparison.OrdinalIgnoreCase) || h.EndsWith(".googlevideo.com", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (h.Equals("youtube.com", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			return h.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase);
		}

		private static void RememberWssizeFlow(byte[] packet, int ipHdr)
		{
			if (packet == null || ipHdr < 20)
			{
				return;
			}
			string item = FlowKey(packet, ipHdr);
			lock (WsFlows)
			{
				if (WsFlows.Count > 4096)
				{
					WsFlows.Clear();
				}
				WsFlows.Add(item);
			}
		}

		private static bool MaybeApplyWssize(byte[] packet, uint readLen, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!WssizeOn || packet == null)
			{
				return false;
			}
			if (tcpHdr < 20 || ipHdr + tcpHdr > packet.Length || readLen < ipHdr + tcpHdr)
			{
				return false;
			}
			bool flag = (packet[ipHdr + 13] & 2) != 0;
			bool flag2;
			lock (WsFlows)
			{
				flag2 = WsFlows.Contains(FlowKey(packet, ipHdr));
			}
			if (!flag2 && (!flag || !IsTcpTarget(null, packet, ipHdr)))
			{
				return false;
			}
			byte b = packet[ipHdr + 14];
			byte b2 = packet[ipHdr + 15];
			int num = WindowScaleOffset(packet, ipHdr, tcpHdr);
			byte b3 = (byte)((num > 0) ? packet[num] : 0);
			int num2 = WssizeWindow;
			if (num2 < 0)
			{
				num2 = 0;
			}
			if (num2 > 65535)
			{
				num2 = 65535;
			}
			packet[ipHdr + 14] = (byte)(num2 >> 8);
			packet[ipHdr + 15] = (byte)num2;
			if (flag && !SetWindowScale(packet, ipHdr, tcpHdr))
			{
				packet[ipHdr + 14] = b;
				packet[ipHdr + 15] = b2;
				if (num > 0)
				{
					packet[num] = b3;
				}
				return false;
			}
			try
			{
				if (!WinDivertHelperCalcChecksums(packet, readLen, addr, 0uL))
				{
					packet[ipHdr + 14] = b;
					packet[ipHdr + 15] = b2;
					if (num > 0)
					{
						packet[num] = b3;
					}
					return false;
				}
			}
			catch
			{
				packet[ipHdr + 14] = b;
				packet[ipHdr + 15] = b2;
				if (num > 0)
				{
					packet[num] = b3;
				}
				return false;
			}
			Interlocked.Increment(ref _wsApplied);
			return true;
		}

		private static int WindowScaleOffset(byte[] packet, int tcp, int tcpHdr)
		{
			int num = tcp + tcpHdr;
			int num2 = tcp + 20;
			while (num2 + 1 < num)
			{
				int num3 = packet[num2];
				switch (num3)
				{
				case 0:
					return -1;
				case 1:
					num2++;
					continue;
				}
				if (num2 + 2 > num)
				{
					return -1;
				}
				int num4 = packet[num2 + 1];
				if (num4 < 2 || num2 + num4 > num)
				{
					return -1;
				}
				if (num3 == 3 && num4 == 3)
				{
					return num2 + 2;
				}
				num2 += num4;
			}
			return -1;
		}

		private static bool SetWindowScale(byte[] packet, int tcp, int tcpHdr)
		{
			int num = tcp + tcpHdr;
			int num2 = tcp + 20;
			while (num2 + 1 < num)
			{
				int num3 = packet[num2];
				switch (num3)
				{
				case 0:
					return false;
				case 1:
					num2++;
					continue;
				}
				if (num2 + 2 > num)
				{
					return false;
				}
				int num4 = packet[num2 + 1];
				if (num4 < 2 || num2 + num4 > num)
				{
					return false;
				}
				if (num3 == 3 && num4 == 3)
				{
					int num5 = WssizeScale;
					if (num5 < 0)
					{
						num5 = 0;
					}
					if (num5 > 14)
					{
						num5 = 14;
					}
					packet[num2 + 2] = (byte)num5;
					return true;
				}
				num2 += num4;
			}
			return false;
		}

		private static byte[] ParseIpv4(string text, out bool ok)
		{
			ok = false;
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			string[] array = text.Split('.');
			if (array.Length != 4)
			{
				return null;
			}
			byte[] array2 = new byte[4];
			for (int i = 0; i < 4; i++)
			{
				int result;
				if (!int.TryParse(array[i], out result) || result < 0 || result > 255)
				{
					return null;
				}
				array2[i] = (byte)result;
			}
			ok = true;
			return array2;
		}

		private static string ReverseFlowKeyOf(string key)
		{
			if (string.IsNullOrEmpty(key))
			{
				return null;
			}
			int num = key.IndexOf(':');
			if (num <= 0)
			{
				return null;
			}
			int num2 = key.IndexOf(':', num + 1);
			if (num2 <= num)
			{
				return null;
			}
			int num3 = key.IndexOf(':', num2 + 1);
			if (num3 <= num2)
			{
				return null;
			}
			bool ok;
			byte[] array = ParseIpv4(key.Substring(0, num), out ok);
			if (!ok)
			{
				return null;
			}
			bool ok2;
			byte[] array2 = ParseIpv4(key.Substring(num2 + 1, num3 - num2 - 1), out ok2);
			if (!ok2)
			{
				return null;
			}
			int result;
			if (!int.TryParse(key.Substring(num + 1, num2 - num - 1), out result))
			{
				return null;
			}
			int result2;
			if (!int.TryParse(key.Substring(num3 + 1), out result2))
			{
				return null;
			}
			return string.Format("{0}.{1}.{2}.{3}:{4}:{5}.{6}.{7}.{8}:{9}", array2[0], array2[1], array2[2], array2[3], result2, array[0], array[1], array[2], array[3], result);
		}

		private static void SweepFlows()
		{
			DateTime utcNow = DateTime.UtcNow;
			if (!((utcNow - _flowsSweep).TotalSeconds < 10.0))
			{
				_flowsSweep = utcNow;
				SweepFlowsCore(utcNow);
			}
		}

		private static void SweepFlowsCore(DateTime now)
		{
			List<string> list = null;
			List<string> list2 = null;
			List<string> list3 = null;
			lock (Sync)
			{
				foreach (KeyValuePair<string, DateTime> item in HandledAt)
				{
					if ((now - item.Value).TotalSeconds > 120.0)
					{
						if (list2 == null)
						{
							list2 = new List<string>();
						}
						list2.Add(item.Key);
					}
				}
				if (list2 != null)
				{
					foreach (string item2 in list2)
					{
						HandledAt.Remove(item2);
					}
				}
				// HandledHosts чистим отдельно: прямой ключ без HandledAt ещё жив, пока наблюдатель
				// ответов видит трафик (RespLast), а обратный ключ жив только при живом прямом.
				List<string> listGone = null;
				foreach (string item6 in HandledHosts.Keys)
				{
					if (HandledAt.ContainsKey(item6) || RespAlive(item6, now))
					{
						continue;
					}
					string rev = ReverseFlowKeyOf(item6);
					if (rev != null && (HandledAt.ContainsKey(rev) || RespAlive(rev, now)))
					{
						continue;
					}
					if (listGone == null)
					{
						listGone = new List<string>();
					}
					listGone.Add(item6);
				}
				if (listGone != null)
				{
					foreach (string item7 in listGone)
					{
						HandledHosts.Remove(item7);
						HandledTrick.Remove(item7);
					}
				}
				// Голосовые потоки без приёма (gateway.discord.gg): запись живёт, пока сервер шлёт данные,
				// и не меньше 120 с с момента записи.
				List<string> listVoiceGone = null;
				foreach (KeyValuePair<string, VoiceFlowNote> itemV in VoiceFlowHosts)
				{
					if ((now - itemV.Value.At).TotalSeconds > 120.0 && !RespAlive(itemV.Key, now))
					{
						if (listVoiceGone == null)
						{
							listVoiceGone = new List<string>();
						}
						listVoiceGone.Add(itemV.Key);
					}
				}
				if (listVoiceGone != null)
				{
					foreach (string itemV2 in listVoiceGone)
					{
						VoiceFlowHosts.Remove(itemV2);
					}
				}
				foreach (KeyValuePair<string, DateTime> item3 in RespLast)
				{
					if ((now - item3.Value).TotalSeconds > 120.0)
					{
						if (list3 == null)
						{
							list3 = new List<string>();
						}
						list3.Add(item3.Key);
					}
				}
				if (list3 != null)
				{
					foreach (string item4 in list3)
					{
						RespLast.Remove(item4);
						RespBytes.Remove(item4);
					}
				}
			}
			foreach (KeyValuePair<string, Flow> flow in Flows)
			{
				if ((now - flow.Value.LastSeen).TotalSeconds > 60.0)
				{
					if (list == null)
					{
						list = new List<string>();
					}
					list.Add(flow.Key);
				}
			}
			if (list == null)
			{
				return;
			}
			foreach (string item5 in list)
			{
				Flows.Remove(item5);
			}
		}

		private static bool RespAlive(string key, DateTime now)
		{
			DateTime last;
			return RespLast.TryGetValue(key, out last) && (now - last).TotalSeconds <= 120.0;
		}

		private static void MarkDone(string key, Flow fl, bool handled, uint seq, string host)
		{
			if (Flows.Count > 4096)
			{
				Flows.Clear();
				fl = null;
			}
			if (fl == null)
			{
				fl = new Flow();
				Flows[key] = fl;
			}
			fl.Done = true;
			fl.Len = 0;
			fl.Handled = handled;
			fl.HandledSeq = seq;
			fl.Host = host;
			fl.LastSeen = DateTime.UtcNow;
			lock (Sync)
			{
				if (handled && !string.IsNullOrEmpty(host))
				{
					HandledHosts[key] = host;
					HandledAt[key] = DateTime.UtcNow;
					HandledTrick[key] = TrickOrDefault(host);
					AckWatchOnHandled(key);
					Interlocked.Increment(ref _diagHandledStreams);
					string text = ReverseFlowKeyOf(key);
					if (text != null)
					{
						HandledHosts[text] = host;
						HandledAt.Remove(text);
					}
				}
				else
				{
					HandledHosts.Remove(key);
					HandledTrick.Remove(key);
					HandledAt.Remove(key);
					AckWatchOnHandled(key);
				}
			}
		}

		private static bool FlushFlow(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (fl.Len <= 0)
			{
				return true;
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, fl.Len, fl.BaseSeq, addr, false, fl.Mss);
		}

		private static bool EmitPart(byte[] packet, int ipHdr, int hdrLen, byte[] src, int off, int count, uint seq, byte[] addr, bool breakTs, int maxChunk)
		{
			if (maxChunk < 200)
			{
				maxChunk = 200;
			}
			if (maxChunk > 1400)
			{
				maxChunk = 1400;
			}
			while (count > 0)
			{
				int num = ((count > maxChunk) ? maxChunk : count);
				byte[] array = new byte[num];
				Buffer.BlockCopy(src, off, array, 0, num);
				if (!EmitRaw(packet, ipHdr, hdrLen, array, seq, addr, breakTs))
				{
					return false;
				}
				off += num;
				count -= num;
				seq += (uint)num;
			}
			return true;
		}

		// сколько сегментов реально ушло — по нему ApplySni понимает, что приём уже начал отправку
		private static long _emitCount;

		private static long _payloadEmits;
    }
}

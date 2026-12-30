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

		private static readonly HashSet<string> LoggedSni = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, string> HandledHosts = new Dictionary<string, string>(StringComparer.Ordinal);

		private static readonly Dictionary<string, DateTime> HandledAt = new Dictionary<string, DateTime>(StringComparer.Ordinal);

		// приём, под которым соединение обработано (MarkDone): ACK-детектор судит отказ именно по нему,
		// даже если хост успел переключиться на другой приём, пока шло это соединение
		private static readonly Dictionary<string, int> HandledTrick = new Dictionary<string, int>(StringComparer.Ordinal);

		private static bool ApplySni(byte[] packet, uint readLen, byte[] addr, int ipHdr, int tcpHdr, uint seq, string sni, bool learn, out bool applied)
		{
			applied = false;
			// start/cutoff потока (--dpi-desync-start/--dpi-desync-cutoff): по умолчанию выключено
			if (!CutoffAllows(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			if (IsWssizeHost(sni))
			{
				RememberWssizeFlow(packet, ipHdr);
			}
			if (learn && !IsVoiceMediaHost(sni))
			{
				NoteTargetIp(packet, ipHdr);
			}
			int num = ProbeTrickFor(sni, SrcPort(packet, ipHdr));
			int num2 = ((num >= 0) ? num : TrickFor(sni, packet, ipHdr));
			bool pinned = num >= 0;
			int trick;
			if (num < 0 && VoiceForcedValue(out trick) && IsVoiceMediaHost(sni))
			{
				num2 = trick;
					pinned = true;
			}
			int attempts = 0;
			TryTrick:
			long emitBefore = _emitCount;
			long payloadBefore = _payloadEmits;
			switch (num2)
			{
			case 2:
				LogFirst(sni, " → без обхода");
				NoteApplied(sni, 2, SrcPort(packet, ipHdr));
				return false;
			case 0:
				if (HasTcpTimestamp(packet, ipHdr, tcpHdr) && SendHostFakeSplit(packet, readLen, addr, ipHdr, tcpHdr))
				{
					LogFirst(sni, " → hostfakesplit (www.google.com)");
					NoteApplied(sni, num2, SrcPort(packet, ipHdr));
					if (learn)
					{
						NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
					}
					applied = true;
					return true;
				}
				break;
			}
			if (num2 == 4 && SendAlt6Split(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → multisplit+seqovl (681)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 3 && SendMultiSplit(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fake+multisplit (seqovl)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 5 && SendMultiDisorder(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fake+multidisorder (1, midsld, badseq)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 6 && SendFakeDSplit(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fake+fakedsplit");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 8 && SendSdMultiDisorder(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → multidisorder (1, midsld)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 9 && SendFakeDsMod(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fakedsplit (tls mod)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 10 && SendHfsMod(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → hostfakesplit (обратный)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 11 && SendSplitPos(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → split-pos 1, midsld, midsld+2");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 12 && SabotageAllowed && SendSabotage(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → sabotage (эксперимент)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 13 && SendLongDisorder(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fake+multidisorder (длинный сплит)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 14 && SendFakeGoogleDisorder(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fake (www.google.com) + multidisorder");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 15 && SendFakeGoogleSplit(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → fake (www.google.com) + multisplit (seqovl)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 == 16 && SendHfsMid(packet, readLen, addr, ipHdr, tcpHdr))
			{
				LogFirst(sni, " → hostfakesplit (середина хоста)");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				applied = true;
				return true;
			}
			if (num2 >= 100)
			{
				CustomStrategy customStrategy = CustomStrategies.Get(num2);
				if (customStrategy != null)
				{
					int num3 = ipHdr + tcpHdr;
					int num4 = (int)readLen - num3;
					if (num4 > 0)
					{
						Flow flow = new Flow();
						flow.BaseSeq = seq;
						flow.Buf = new byte[num4];
						Buffer.BlockCopy(packet, num3, flow.Buf, 0, num4);
						flow.Len = num4;
						flow.Mss = ((num4 <= 0) ? 1 : num4);
						if (SendCustomFromBuffer(flow, packet, addr, ipHdr, num3, customStrategy))
						{
							LogFirst(sni, " → своя #" + num2);
							NoteApplied(sni, num2, SrcPort(packet, ipHdr));
							if (learn)
							{
								NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
							}
							applied = true;
							return true;
						}
					}
				}
				if (num >= 0)
				{
					return false;
				}
			}
			attempts++;
			if (!pinned && num2 != 1 && num2 != 2 && attempts < 16 && _emitCount == emitBefore)
			{
				int num8 = NextTrickAfterFail(num2, false, _multiPattern != null && _multiPattern.Length > 0, _googlePattern != null && _googlePattern.Length > 0);
				if (num8 != num2 && num8 != 2)
				{
					num2 = num8;
					goto TryTrick;
				}
			}

			if (_emitCount != emitBefore && _payloadEmits != payloadBefore)
			{
				LogFirst(sni, " → приём не подтвердился, но часть сегментов ушла");
				NoteApplied(sni, num2, SrcPort(packet, ipHdr));
				applied = true;
				return true;
			}
			bool sent;
			SendFake(packet, readLen, addr, ipHdr, tcpHdr, TtlFor(packet, ipHdr), -1L, out sent);
			if (sent)
			{
				if (learn)
				{
					NoteClientHello(sni, packet, ipHdr, tcpHdr, seq);
				}
				NoteApplied(sni, 1, SrcPort(packet, ipHdr));
			}
			LogFirst(sni, sent ? " → fake" : " — подделка не ушла (суммы/отправка)");
			applied = sent;
			return false;
		}

		private static bool TryPayload(byte[] packet, uint readLen, byte[] addr, int ipHdr, int tcpHdr)
		{
			SweepFlows();
			int num = ipHdr + tcpHdr;
			int num2 = (int)readLen - num;
			if (num2 <= 0)
			{
				return false;
			}
			// Этап 2 (2.31.5): исходящий сегмент клиента по уже обработанному потоку — признак жизни,
			// если сервер уже что-то прислал, а поток всё ещё не подтверждён (вызывается под lock (Sync)).
			string flowKey = FlowKey(packet, ipHdr);
			uint seq = SeqOf(packet, ipHdr);
			long nowTicks = DateTime.UtcNow.Ticks;
			StreamClient(flowKey, num2, seq, nowTicks);
			// Этап 4 (2.31.8): данные клиента ждут ACK сервера — по нему видно, что поток встал, раньше ретрансмитов
			AckWatchClient(flowKey, num2, seq, SrcPort(packet, ipHdr), nowTicks);
			byte b = packet[num];
			if (b == 22)
			{
				return TryTls(packet, readLen, addr, ipHdr, tcpHdr);
			}
			if (LooksLikeHttp(packet, num, num2))
			{
				return TryHttp(packet, readLen, addr, ipHdr, tcpHdr);
			}
			Flow value;
			if (Flows.TryGetValue(flowKey, out value) && !value.Done && value.Len > 0)
			{
				if (!value.Http)
				{
					return TryTls(packet, readLen, addr, ipHdr, tcpHdr);
				}
				return TryHttp(packet, readLen, addr, ipHdr, tcpHdr);
			}
			return false;
		}

		private static bool StartsWith(byte[] p, int at, int len, string s)
		{
			if (len < s.Length)
			{
				return false;
			}
			for (int i = 0; i < s.Length; i++)
			{
				if (p[at + i] != s[i])
				{
					return false;
				}
			}
			return true;
		}

		private static bool LooksLikeHttp(byte[] p, int at, int len)
		{
			if (!StartsWith(p, at, len, "GET ") && !StartsWith(p, at, len, "POST ") && !StartsWith(p, at, len, "HEAD ") && !StartsWith(p, at, len, "PUT ") && !StartsWith(p, at, len, "DELETE ") && !StartsWith(p, at, len, "OPTIONS ") && !StartsWith(p, at, len, "CONNECT ") && !StartsWith(p, at, len, "PATCH "))
			{
				return StartsWith(p, at, len, "TRACE ");
			}
			return true;
		}

		private static int IndexOf(byte[] p, int from, int end, byte value)
		{
			for (int i = from; i < end; i++)
			{
				if (p[i] == value)
				{
					return i;
				}
			}
			return -1;
		}

		private static bool FindHostHeader(byte[] p, int at, int len, out int lineOff, out int valOff, out int valLen)
		{
			lineOff = 0;
			valOff = 0;
			valLen = 0;
			int num = at + len;
			int num2 = IndexOf(p, at, num, 10);
			if (num2 < 0)
			{
				return false;
			}
			for (int num3 = num2 + 1; num3 < num; num3 = num2 + 1)
			{
				num2 = IndexOf(p, num3, num, 10);
				if (num2 < 0)
				{
					return false;
				}
				int num4 = num2;
				int num5 = num4;
				while (num5 > num3 && p[num5 - 1] == 13)
				{
					num5--;
				}
				if (num5 - num3 >= 5 && (p[num3] | 0x20) == 104 && (p[num3 + 1] | 0x20) == 111 && (p[num3 + 2] | 0x20) == 115 && (p[num3 + 3] | 0x20) == 116 && p[num3 + 4] == 58)
				{
					int i;
					for (i = num3 + 5; i < num5 && (p[i] == 32 || p[i] == 9); i++)
					{
					}
					int num6 = num5;
					while (num6 > i && (p[num6 - 1] == 32 || p[num6 - 1] == 9))
					{
						num6--;
					}
					if (num6 <= i)
					{
						return false;
					}
					lineOff = num3 - at;
					valOff = i - at;
					valLen = num6 - i;
					return true;
				}
				if (num2 < 0 || num2 + 1 >= num)
				{
					break;
				}
			}
			return false;
		}

		private static bool TryHttp(byte[] packet, uint readLen, byte[] addr, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + tcpHdr;
			int num2 = (int)readLen - num;
			if (num2 < 16)
			{
				return false;
			}
			string key = FlowKey(packet, ipHdr);
			Flow value;
			bool flag = Flows.TryGetValue(key, out value);
			if (flag && value.Done)
			{
				return false;
			}
			uint num3 = SeqOf(packet, ipHdr);
			if (!flag)
			{
				if (!LooksLikeHttp(packet, num, num2))
				{
					return false;
				}
				if (Flows.Count > 4096)
				{
					Flows.Clear();
				}
				value = new Flow();
				value.BaseSeq = num3;
				value.Http = true;
				Flows[key] = value;
			}
			value.LastSeen = DateTime.UtcNow;
			if (value.Len == 0)
			{
				value.BaseSeq = num3;
			}
			if (num3 != (uint)((int)value.BaseSeq + value.Len) || value.Len + num2 > 4096)
			{
				if (!FlushFlow(value, packet, addr, ipHdr, num))
				{
					Flows.Remove(key);
					return false;
				}
				Flows.Remove(key);
				return false;
			}
			if (value.Buf == null)
			{
				value.Buf = new byte[4096];
			}
			Buffer.BlockCopy(packet, num, value.Buf, value.Len, num2);
			value.Len += num2;
			int lineOff;
			int valOff;
			int valLen;
			if (!FindHostHeader(value.Buf, 0, value.Len, out lineOff, out valOff, out valLen))
			{
				if (value.Len >= 4096 || value.Len >= 8192)
				{
					if (!FlushFlow(value, packet, addr, ipHdr, num))
					{
						Flows.Remove(key);
						return false;
					}
					Flows.Remove(key);
					return true;
				}
				return true;
			}
			string text = Encoding.ASCII.GetString(value.Buf, valOff, valLen);
			int num4 = text.IndexOf(':');
			string text2 = ((num4 > 0) ? text.Substring(0, num4) : text);
			if (!IsTcpTarget(text2, packet, ipHdr))
			{
				if (!FlushFlow(value, packet, addr, ipHdr, num))
				{
					Flows.Remove(key);
					return false;
				}
				Flows.Remove(key);
				return true;
			}
			for (int i = 0; i < valLen; i++)
			{
				byte b = value.Buf[valOff + i];
				if (b >= 97 && b <= 122)
				{
					value.Buf[valOff + i] = (byte)(b - 32);
				}
			}
			if (!EmitPart(packet, ipHdr, num, value.Buf, 0, lineOff, value.BaseSeq, addr, false, value.Len) || !EmitPart(packet, ipHdr, num, value.Buf, lineOff, value.Len - lineOff, value.BaseSeq + (uint)lineOff, addr, false, value.Len))
			{
				Flows.Remove(key);
				return false;
			}
			Interlocked.Increment(ref _httpTricks);
			LogFirst(text2, " → HTTP: Host в верхнем регистре + разрез перед Host:" + ((value.Len > num2) ? " (склейка заголовков)" : ""));
			int httpLen = value.Len;
			MarkDone(key, value, true, value.BaseSeq, text2);
			// первый запрос: HandledHosts появляется только в MarkDone — учитываем его сразу, не дожидаясь keep-alive
			AckWatchClient(key, httpLen, value.BaseSeq, SrcPort(packet, ipHdr), DateTime.UtcNow.Ticks);
			Flows.Remove(key);
			return true;
		}

		private static bool TryTls(byte[] packet, uint readLen, byte[] addr, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + tcpHdr;
			int num2 = num;
			int num3 = (int)readLen - num;
			if (num3 <= 0)
			{
				return false;
			}
			string key = FlowKey(packet, ipHdr);
			Flow value;
			bool flag = Flows.TryGetValue(key, out value);
			uint num4 = SeqOf(packet, ipHdr);
			bool flag2 = num3 >= 6 && packet[num2] == 22 && packet[num2 + 5] == 1;
			if (flag && value.Done)
			{
				if (value.Handled && flag2 && num4 == value.HandledSeq && value.Host != null)
				{
					value.LastSeen = DateTime.UtcNow;
					bool applied;
					return ApplySni(packet, readLen, addr, ipHdr, tcpHdr, num4, value.Host, IsTarget(value.Host), out applied);
				}
				return false;
			}
			string text = (flag2 ? ParseSni(packet, num2, num3) : null);
			if (text != null)
			{
				if (IsVoiceHost(text))
				{
					NoteVoiceFlow(key, text);
				}
				if (!IsTcpTarget(text, packet, ipHdr))
				{
					MarkDone(key, null, false, num4, null);
					return false;
				}
				bool learn = IsTarget(text);
				bool applied2;
				bool result = ApplySni(packet, readLen, addr, ipHdr, tcpHdr, num4, text, learn, out applied2);
				MarkDone(key, null, applied2, num4, applied2 ? text : null);
				if (applied2)
				{
					AckWatchClient(key, num3, num4, SrcPort(packet, ipHdr), DateTime.UtcNow.Ticks);
				}
				return result;
			}
			if (!flag2 && (!flag || value.Len <= 0))
			{
				return false;
			}
			if (!flag)
			{
				if (Flows.Count > 4096)
				{
					Flows.Clear();
				}
				value = new Flow();
				Flows[key] = value;
			}
			value.LastSeen = DateTime.UtcNow;
			if (num3 > value.Mss)
			{
				value.Mss = num3;
			}
			if (value.Len == 0)
			{
				value.BaseSeq = num4;
			}
			if (num4 != (uint)((int)value.BaseSeq + value.Len))
			{
				if (!FlushFlow(value, packet, addr, ipHdr, num))
				{
					Flows.Remove(key);
					return false;
				}
				Flows.Remove(key);
				return false;
			}
			if (value.Len + num3 > 4096)
			{
				if (!FlushFlow(value, packet, addr, ipHdr, num))
				{
					Flows.Remove(key);
					return false;
				}
				Flows.Remove(key);
				return false;
			}
			if (value.Buf == null)
			{
				value.Buf = new byte[4096];
			}
			Buffer.BlockCopy(packet, num2, value.Buf, value.Len, num3);
			value.Len += num3;
			value.Packets++;
			int off;
			int nlen;
			if (!FindSniPos(value.Buf, 0, value.Len, out off, out nlen))
			{
				if (value.Packets >= 3 || value.Len >= 4096)
				{
					if (!FlushFlow(value, packet, addr, ipHdr, num))
					{
						Flows.Remove(key);
						return false;
					}
					Flows.Remove(key);
					return true;
				}
				return true;
			}
			string text2 = Encoding.ASCII.GetString(value.Buf, off, nlen);
			if (IsVoiceHost(text2))
			{
				NoteVoiceFlow(key, text2);
			}
			if (!IsTcpTarget(text2, packet, ipHdr))
			{
				if (!FlushFlow(value, packet, addr, ipHdr, num))
				{
					Flows.Remove(key);
					return false;
				}
				Flows.Remove(key);
				return true;
			}
			bool flag3 = IsTarget(text2);
			if (flag3 && !IsVoiceMediaHost(text2))
			{
				NoteTargetIp(packet, ipHdr);
			}
			int num5 = ProbeTrickFor(text2, SrcPort(packet, ipHdr));
			int num6 = ((num5 >= 0) ? num5 : TrickFor(text2, packet, ipHdr));
			int trick;
			if (num5 < 0 && VoiceForcedValue(out trick) && IsVoiceMediaHost(text2))
			{
				num6 = trick;
			}
			if (num6 == 0 && HasTcpTimestamp(packet, ipHdr, tcpHdr) && SendHostFakeSplitFromBuffer(value, off, nlen, packet, addr, ipHdr, num))
			{
				LogFirst(text2, " → hostfakesplit (склейка ClientHello)");
				if (flag3)
				{
					NoteClientHello(text2, packet, ipHdr, tcpHdr, value.BaseSeq);
				}
				NoteApplied(text2, 0, SrcPort(packet, ipHdr));
				int tlsLenA = value.Len;
				MarkDone(key, value, true, value.BaseSeq, text2);
				AckWatchClient(key, tlsLenA, value.BaseSeq, SrcPort(packet, ipHdr), DateTime.UtcNow.Ticks);
				return true;
			}
			bool flag4 = false;
			switch (num6)
			{
			case 4:
				flag4 = SendSplitPatternFromBuffer(value, packet, addr, ipHdr, num, _googlePattern, 0, 0, 1);
				break;
			case 3:
				flag4 = SendSplitPatternFromBuffer(value, packet, addr, ipHdr, num, _multiPattern, 8, 664, 1);
				break;
			case 8:
				flag4 = SendSdMultiDisorderFromBuffer(value, packet, addr, ipHdr, num);
				break;
			case 9:
				flag4 = SendFakeDsModFromBuffer(value, packet, addr, ipHdr, num);
				break;
			case 10:
				flag4 = SendHfsModFromBuffer(value, packet, addr, ipHdr, num);
				break;
			case 11:
				flag4 = SendSplitPosFromBuffer(value, packet, addr, ipHdr, num);
				break;
			case 13:
				flag4 = SendLongDisorderFromBuffer(value, packet, addr, ipHdr, num);
				break;
			case 14:
				flag4 = SendFakeGoogleDisorderFromBuffer(value, packet, addr, ipHdr, num);
				break;
			case 15:
				flag4 = SendSplitPatternFromBuffer(value, packet, addr, ipHdr, num, _googlePattern, 8, 664, 1);
				break;
			case 16:
				flag4 = SendHfsMidFromBuffer(value, packet, addr, ipHdr, num);
				break;
			}
			if (!flag4 && num6 == 5)
			{
				flag4 = SendMultiDisorderFromBuffer(value, packet, addr, ipHdr, num);
			}
			else if (!flag4 && num6 == 6)
			{
				flag4 = SendFakeDSplitFromBuffer(value, packet, addr, ipHdr, num);
			}
			else if (!flag4 && num6 >= 100)
			{
				flag4 = SendCustomFromBuffer(value, packet, addr, ipHdr, num, CustomStrategies.Get(num6));
			}
			if (flag4)
			{
				LogFirst(text2, " → multisplit (" + TrickName(num6) + ", склейка ClientHello)");
				if (flag3)
				{
					NoteClientHello(text2, packet, ipHdr, tcpHdr, value.BaseSeq);
				}
				NoteApplied(text2, num6, SrcPort(packet, ipHdr));
				int tlsLenB = value.Len;
				MarkDone(key, value, true, value.BaseSeq, text2);
				AckWatchClient(key, tlsLenB, value.BaseSeq, SrcPort(packet, ipHdr), DateTime.UtcNow.Ticks);
				return true;
			}
			bool sent = false;
			if (num6 != 2)
			{
				SendFake(packet, readLen, addr, ipHdr, tcpHdr, TtlFor(packet, ipHdr), value.BaseSeq, out sent);
				if (sent)
				{
					if (flag3)
					{
						NoteClientHello(text2, packet, ipHdr, tcpHdr, value.BaseSeq);
					}
					NoteApplied(text2, 1, SrcPort(packet, ipHdr));
				}
				LogFirst(text2, sent ? " → fake" : " — подделка не ушла (суммы/отправка)");
			}
			else
			{
				NoteApplied(text2, 2, SrcPort(packet, ipHdr));
			}
			if (!FlushFlow(value, packet, addr, ipHdr, num))
			{
				Flows.Remove(key);
				return false;
			}
			int tlsLenC = value.Len;
			MarkDone(key, value, sent, value.BaseSeq, sent ? text2 : null);
			if (sent)
			{
				AckWatchClient(key, tlsLenC, value.BaseSeq, SrcPort(packet, ipHdr), DateTime.UtcNow.Ticks);
			}
			return true;
		}

		private static bool HasTcpTimestamp(byte[] packet, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + tcpHdr;
			int num2 = ipHdr + 20;
			while (num2 < num)
			{
				byte b = packet[num2];
				switch (b)
				{
				case 1:
					num2++;
					continue;
				default:
				{
					if (num2 + 1 >= num)
					{
						break;
					}
					int num3 = packet[num2 + 1];
					if (num3 >= 2 && num2 + num3 <= num)
					{
						if (b == 8 && num3 == 10)
						{
							return true;
						}
						num2 += num3;
						continue;
					}
					break;
				}
				case 0:
					break;
				}
				break;
			}
			return false;
		}

		private static bool FindSniPos(byte[] p, int at, int len, out int off, out int nlen)
		{
			off = 0;
			nlen = 0;
			try
			{
				if (len < 43 || p[at] != 22)
				{
					return false;
				}
				int num = at + len;
				int num2 = at + 43;
				if (num2 >= num)
				{
					return false;
				}
				num2 += 1 + p[num2];
				if (num2 + 2 > num)
				{
					return false;
				}
				num2 += 2 + ((p[num2] << 8) | p[num2 + 1]);
				if (num2 >= num)
				{
					return false;
				}
				num2 += 1 + p[num2];
				if (num2 + 2 > num)
				{
					return false;
				}
				int num3 = Math.Min(num, num2 + 2 + ((p[num2] << 8) | p[num2 + 1]));
				for (num2 += 2; num2 + 4 <= num3; num2 += 4 + ((p[num2 + 2] << 8) | p[num2 + 3]))
				{
					if (((p[num2] << 8) | p[num2 + 1]) == 0)
					{
						int num4 = num2 + 4 + 2 + 1;
						if (num4 + 2 > num)
						{
							return false;
						}
						int num5 = (p[num4] << 8) | p[num4 + 1];
						if (num5 > 0 && num4 + 2 + num5 <= num)
						{
							off = num4 + 2 - at;
							nlen = num5;
							return true;
						}
					}
				}
			}
			catch
			{
			}
			return false;
		}

		private static string ParseSni(byte[] packet, int payloadAt, int payloadLen)
		{
			try
			{
				int num = payloadAt + payloadLen;
				int num2 = payloadAt + 5;
				if (num2 + 4 > num)
				{
					return null;
				}
				num2 += 4;
				if (num2 + 34 > num)
				{
					return null;
				}
				num2 += 34;
				if (num2 >= num)
				{
					return null;
				}
				num2 += 1 + packet[num2];
				if (num2 + 2 > num)
				{
					return null;
				}
				num2 += 2 + ((packet[num2] << 8) | packet[num2 + 1]);
				if (num2 >= num)
				{
					return null;
				}
				num2 += 1 + packet[num2];
				if (num2 + 2 > num)
				{
					return null;
				}
				int num3 = (packet[num2] << 8) | packet[num2 + 1];
				num2 += 2;
				int num4 = Math.Min(num, num2 + num3);
				while (num2 + 4 <= num4)
				{
					int num5 = (packet[num2] << 8) | packet[num2 + 1];
					int num6 = (packet[num2 + 2] << 8) | packet[num2 + 3];
					num2 += 4;
					if (num2 + num6 > num4)
					{
						return null;
					}
					if (num5 == 0 && num6 > 5)
					{
						int num7 = num2 + 2;
						if (num7 + 3 <= num2 + num6)
						{
							int num8 = (packet[num7 + 1] << 8) | packet[num7 + 2];
							if (num8 > 0 && num7 + 3 + num8 <= num)
							{
								return Encoding.ASCII.GetString(packet, num7 + 3, num8);
							}
						}
					}
					num2 += num6;
				}
			}
			catch
			{
			}
			return null;
		}
    }
}

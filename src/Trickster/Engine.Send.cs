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

		private const int TsFoolDelta = -600000;

		internal static bool BadsumFoolingSetting = false;

		/// <summary>Сдвиг TCP-ack в подделке (аналог tcp_ack из zapret). 0 — не трогать.</summary>
		internal static int FakeAckDrop = 0;

		/// <summary>Ставить в подделке максимальный TSval (аналог tcp_ts_up).</summary>
		internal static bool FakeTsUp = false;

		/// <summary>Заготовка подделки: 0 — своя, 2 — tls_google2, 3 — tls_google3.</summary>
		internal static int FakeBlob = 0;

		internal static bool Md5SigFoolingSetting = false;

		private static readonly byte[] Md5SigMagic = new byte[16]
		{
			77, 68, 53, 83, 73, 71, 45, 90, 80, 82,
			69, 84, 79, 78, 69, 49
		};

		private static long _badsumFakes;

		internal static int FakeRepeats = 2;

		public static long BadsumFakeCount
		{
			get
			{
				return Interlocked.Read(ref _badsumFakes);
			}
		}

		private static void Send(IntPtr handle, byte[] packet, uint len, byte[] addr)
		{
			uint writeLen;
			if (WinDivertSend(handle, packet, len, out writeLen, addr) && writeLen == len)
			{
				if (!_fwdThreadCtx)
				{
					LastError = null;
				}
			}
			else if (_fwdThreadCtx)
			{
				_fwdLastError = "WinDivertSend: код " + Marshal.GetLastWin32Error();
			}
			else
			{
				LastError = "WinDivertSend: код " + Marshal.GetLastWin32Error();
			}
		}

		// Ошибки отправки из forward-потока не должны попадать в LastError основного движка.
		private static void SetSendError(string message)
		{
			if (_fwdThreadCtx)
			{
				_fwdLastError = message;
			}
			else
			{
				LastError = message;
			}
		}

		private static void SendFake(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr, int ttl, long seqOverride, out bool sent)
		{
			sent = false;
			int num = ipHdr + tcpHdr;
			int num2 = num + _pattern.Length;
			if (num2 > 65535)
			{
				return;
			}
			byte[] array = new byte[num2];
			Buffer.BlockCopy(packet, 0, array, 0, num);
			Buffer.BlockCopy(_pattern, 0, array, num, _pattern.Length);
			if (_fwdCtx)
			{
				PatchFwdNat(array, ipHdr);
			}
			if (seqOverride >= 0)
			{
				array[ipHdr + 4] = (byte)(seqOverride >> 24);
				array[ipHdr + 5] = (byte)(seqOverride >> 16);
				array[ipHdr + 6] = (byte)(seqOverride >> 8);
				array[ipHdr + 7] = (byte)seqOverride;
			}
			array[2] = (byte)(num2 >> 8);
			array[3] = (byte)(num2 & 0xFF);
			array[4] = 0;
			array[5] = 0;
			array[10] = 0;
			array[11] = 0;
			bool flag = FakeTsUp ? SetTcpTimestampMax(array, ipHdr, tcpHdr) : BreakTcpTimestamp(array, ipHdr, tcpHdr);
			if (FakeAckDrop != 0)
			{
				ApplyFakeAckDrop(array, ipHdr, FakeAckDrop);
			}
			if (!flag && ttl == 0)
			{
				return;
			}
			if (ttl > 0)
			{
				array[8] = (byte)ttl;
			}
			array[ipHdr + 16] = 0;
			array[ipHdr + 17] = 0;
			if (Md5SigFoolingSetting)
			{
				byte[] dst;
				int newTcpHdr;
				if (AddMd5SigOption(array, ipHdr, tcpHdr, out dst, out newTcpHdr) && dst.Length <= 65535)
				{
					array = dst;
					num2 = array.Length;
					array[2] = (byte)(num2 >> 8);
					array[3] = (byte)(num2 & 0xFF);
				}
				else
				{
					LogFirst("fake:md5", " подделка без MD5: заголовок не подошёл или длина > 65535");
				}
			}
			byte[] array2 = new byte[80];
			Buffer.BlockCopy(addr, 0, array2, 0, 80);
			if (_fwdCtx)
			{
				ApplyFwdAddr(array2);
			}
			else
			{
				array2[10] = (byte)(array2[10] | 0x20 | 0x40);
			}
			uint writeLen;
			if (!WinDivertHelperCalcChecksums(array, (uint)num2, array2, 0uL))
			{
				LogFirst("fake:sums", " подделка не ушла: не удалось посчитать контрольные суммы");
			}
			else if ((!BadsumFoolingSetting || CorruptTcpChecksum(array, ipHdr, tcpHdr)) && WinDivertSend(_handle, array, (uint)num2, out writeLen, array2) && writeLen == (uint)num2)
			{
				Interlocked.Increment(ref Fakes);
				if (BadsumFoolingSetting)
				{
					Interlocked.Increment(ref _badsumFakes);
				}
				sent = true;
			}
		}

		/// <summary>Вычесть сдвиг из поля ack подделки (аналог tcp_ack=…).</summary>
		internal static bool ApplyFakeAckDrop(byte[] pkt, int ipHdr, int ackDrop)
		{
			if (pkt == null || ipHdr < 20 || ackDrop == 0)
			{
				return false;
			}
			int num = ipHdr + 8;
			if (num + 3 >= pkt.Length)
			{
				return false;
			}
			uint num2 = (uint)((pkt[num] << 24) | (pkt[num + 1] << 16) | (pkt[num + 2] << 8) | pkt[num + 3]);
			num2 = (uint)(num2 - ackDrop);
			pkt[num] = (byte)(num2 >> 24);
			pkt[num + 1] = (byte)(num2 >> 16);
			pkt[num + 2] = (byte)(num2 >> 8);
			pkt[num + 3] = (byte)num2;
			return true;
		}

		/// <summary>Поставить максимальный TSval в опции timestamp (аналог tcp_ts_up).</summary>
		internal static bool SetTcpTimestampMax(byte[] pkt, int ipHdr, int tcpHdr)
		{
			if (pkt == null || ipHdr < 20 || tcpHdr < 20 || pkt.Length < ipHdr + tcpHdr)
			{
				return false;
			}
			int num = ipHdr + 20;
			int num2 = ipHdr + tcpHdr;
			int num3 = num;
			while (num3 < num2)
			{
				byte b = pkt[num3];
				if (b == 0)
				{
					break;
				}
				if (b == 1)
				{
					num3++;
					continue;
				}
				if (num3 + 1 >= num2)
				{
					break;
				}
				int num4 = pkt[num3 + 1];
				if (num4 < 2 || num3 + num4 > num2)
				{
					break;
				}
				if (b == 8 && num4 == 10)
				{
					pkt[num3 + 2] = byte.MaxValue;
					pkt[num3 + 3] = byte.MaxValue;
					pkt[num3 + 4] = byte.MaxValue;
					pkt[num3 + 5] = byte.MaxValue;
					return true;
				}
				num3 += num4;
			}
			return false;
		}

		internal static bool CorruptTcpChecksum(byte[] pkt, int ipHdr, int tcpHdr)
		{
			if (pkt == null || ipHdr < 20 || tcpHdr < 20)
			{
				return false;
			}
			int num = ipHdr + 16;
			if (num + 1 >= pkt.Length)
			{
				return false;
			}
			pkt[num] ^= byte.MaxValue;
			return true;
		}

		internal static bool Md5InsertAt(byte[] pkt, int ipHdr, int tcpHdr, out int insertAt)
		{
			insertAt = 0;
			if (pkt == null || ipHdr < 20 || tcpHdr < 20 || tcpHdr % 4 != 0)
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			if (num > pkt.Length)
			{
				return false;
			}
			if ((pkt[ipHdr + 12] >> 4) * 4 != tcpHdr)
			{
				return false;
			}
			if (tcpHdr + 20 > 60)
			{
				return false;
			}
			int num2 = ipHdr + tcpHdr;
			int num3 = num2;
			int num4 = ipHdr + 20;
			while (num4 < num2)
			{
				switch ((int)pkt[num4])
				{
				case 0:
					break;
				case 1:
					num4++;
					continue;
				default:
				{
					if (num4 + 1 >= num2)
					{
						return false;
					}
					int num5 = pkt[num4 + 1];
					if (num5 < 2 || num4 + num5 > num2)
					{
						return false;
					}
					num4 += num5;
					continue;
				}
				}
				num3 = num4;
				break;
			}
			insertAt = num3;
			return true;
		}

		internal static bool AddMd5SigOption(byte[] pkt, int ipHdr, int tcpHdr, out byte[] dst, out int newTcpHdr)
		{
			dst = null;
			newTcpHdr = 0;
			int insertAt;
			if (!Md5InsertAt(pkt, ipHdr, tcpHdr, out insertAt))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = insertAt - (ipHdr + 20);
			newTcpHdr = tcpHdr + 20;
			dst = new byte[pkt.Length + 20];
			Buffer.BlockCopy(pkt, 0, dst, 0, ipHdr + 20);
			Buffer.BlockCopy(pkt, ipHdr + 20, dst, ipHdr + 20, num2);
			int num3 = ipHdr + 20 + num2;
			dst[num3] = 19;
			dst[num3 + 1] = 18;
			Buffer.BlockCopy(Md5SigMagic, 0, dst, num3 + 2, Md5SigMagic.Length);
			dst[num3 + 18] = 1;
			dst[num3 + 19] = 1;
			int num4 = tcpHdr - 20;
			int num5 = num4 - num2;
			int num6 = num;
			if (num5 > 0)
			{
				Buffer.BlockCopy(pkt, ipHdr + 20 + num2, dst, num3 + 20, num5);
			}
			Buffer.BlockCopy(pkt, num6, dst, num6 + 20, pkt.Length - num6);
			dst[ipHdr + 12] = (byte)((newTcpHdr / 4 << 4) | (dst[ipHdr + 12] & 0xF));
			return true;
		}

		internal static bool HasMd5SigOption(byte[] pkt, int ipHdr, int tcpHdr, out int at)
		{
			at = -1;
			if (pkt == null || ipHdr < 20 || tcpHdr < 24)
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			if (num > pkt.Length)
			{
				return false;
			}
			int num2 = ipHdr + 20;
			while (num2 < num)
			{
				int num3 = pkt[num2];
				switch (num3)
				{
				case 0:
					return false;
				case 1:
					num2++;
					continue;
				}
				if (num2 + 1 >= num)
				{
					return false;
				}
				int num4 = pkt[num2 + 1];
				if (num4 < 2 || num2 + num4 > num)
				{
					return false;
				}
				if (num3 == 19 && num4 == 18 && num2 + 2 + Md5SigMagic.Length <= num && SameSpan(pkt, num2 + 2, Md5SigMagic, 0, Md5SigMagic.Length))
				{
					at = num2;
					return true;
				}
				num2 += num4;
			}
			return false;
		}

		internal static ushort Checksum16(byte[] data, int offset, int length)
		{
			uint num = 0u;
			int i = offset;
			int num2;
			for (num2 = offset + length; i + 1 < num2; i += 2)
			{
				num += (uint)((data[i] << 8) | data[i + 1]);
			}
			if (i < num2)
			{
				num += (uint)(data[i] << 8);
			}
			while (num >> 16 != 0)
			{
				num = (num & 0xFFFF) + (num >> 16);
			}
			return (ushort)(~num);
		}

		internal static bool HeaderChecksumOk(byte[] data, int offset, int length)
		{
			return Checksum16(data, offset, length) == 0;
		}

		private static bool BreakTcpTimestamp(byte[] packet, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + 20;
			int num2 = ipHdr + tcpHdr;
			int num3 = num;
			while (num3 < num2)
			{
				byte b = packet[num3];
				switch (b)
				{
				case 1:
					num3++;
					continue;
				default:
				{
					if (num3 + 1 >= num2)
					{
						break;
					}
					int num4 = packet[num3 + 1];
					if (num4 >= 2 && num3 + num4 <= num2)
					{
						if (b == 8 && num4 == 10)
						{
							uint num5 = (uint)((packet[num3 + 2] << 24) | (packet[num3 + 3] << 16) | (packet[num3 + 4] << 8) | packet[num3 + 5]);
							num5 = (uint)(num5 + -600000);
							packet[num3 + 2] = (byte)(num5 >> 24);
							packet[num3 + 3] = (byte)(num5 >> 16);
							packet[num3 + 4] = (byte)(num5 >> 8);
							packet[num3 + 5] = (byte)num5;
							return true;
						}
						num3 += num4;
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

		private static bool Md5Fits(byte[] packet, int ipHdr, int tcpHdr)
		{
			if (!Md5SigFoolingSetting)
			{
				return true;
			}
			int insertAt;
			return Md5InsertAt(packet, ipHdr, tcpHdr, out insertAt);
		}

		/// <summary>Структурная проверка вставки MD5 без оглядки на глобальную настройку:
		/// своим стратегиям с Fool&amp;16 опция нужна всегда.</summary>
		private static bool Md5Insertable(byte[] packet, int ipHdr, int tcpHdr)
		{
			int insertAt;
			return Md5InsertAt(packet, ipHdr, tcpHdr, out insertAt);
		}

		private static int MidSniPos(byte[] packet, int hdrLen, int payloadLen)
		{
			int off;
			int nlen;
			if (!FindSniPos(packet, hdrLen, payloadLen, out off, out nlen))
			{
				return payloadLen / 2;
			}
			if (nlen < 4)
			{
				return payloadLen / 2;
			}
			return off + nlen / 2;
		}

		private static byte[] TemplateSlice(byte[] pat, int count)
		{
			if (count > 1400 || count < 1)
			{
				return null;
			}
			byte[] array = new byte[count];
			for (int i = 0; i < count; i++)
			{
				array[i] = (byte)((i < pat.Length) ? pat[i] : 0);
			}
			return array;
		}

		private static uint SeqOf(byte[] packet, int ipHdr)
		{
			return (uint)((packet[ipHdr + 4] << 24) | (packet[ipHdr + 5] << 16) | (packet[ipHdr + 6] << 8) | packet[ipHdr + 7]);
		}

		private static bool EmitSegment(byte[] packet, int ipHdr, int hdrLen, int payloadOffset, int payloadCount, uint seq, byte[] addr)
		{
			if (payloadCount <= 0)
			{
				return false;
			}
			byte[] array = new byte[payloadCount];
			Buffer.BlockCopy(packet, hdrLen + payloadOffset, array, 0, payloadCount);
			return EmitRaw(packet, ipHdr, hdrLen, array, seq, addr, false);
		}

		private static bool EmitRaw(byte[] packet, int ipHdr, int hdrLen, byte[] payload, uint seq, byte[] addr, bool breakTs)
		{
			return EmitRaw(packet, ipHdr, hdrLen, payload, seq, addr, breakTs, 0);
		}

		private static bool EmitRaw(byte[] packet, int ipHdr, int hdrLen, byte[] payload, uint seq, byte[] addr, bool breakTs, int badSeqDelta)
		{
			EmitOpts opts = new EmitOpts();
			opts.BreakTs = breakTs;
			opts.BadSeqDelta = badSeqDelta;
			return EmitRaw(packet, ipHdr, hdrLen, payload, seq, addr, opts);
		}

		/// <summary>Параметры одной отправляемой «своей» подделки/части (стратегия #100+).</summary>
		internal sealed class EmitOpts
		{
			public bool BreakTs;

			public bool TsUp;

			public int BadSeqDelta;

			public int Ttl;

			public bool Md5;

			public bool BadSum;

			public int AckDrop;

			public bool Manual;

			/// <summary>Сегмент — подделка (не настоящие данные): даже без смены TS не считается частью payload.</summary>
			public bool Fake;
		}

		private static bool EmitRaw(byte[] packet, int ipHdr, int hdrLen, byte[] payload, uint seq, byte[] addr, EmitOpts opts)
		{
			if (opts == null)
			{
				return false;
			}
			seq += (uint)opts.BadSeqDelta;
			int num = hdrLen + payload.Length;
			if (num > 65535)
			{
				return false;
			}
			byte[] array = new byte[num];
			Buffer.BlockCopy(packet, 0, array, 0, hdrLen);
			Buffer.BlockCopy(payload, 0, array, hdrLen, payload.Length);
			if (_fwdCtx)
			{
				PatchFwdNat(array, ipHdr);
			}
			array[2] = (byte)(num >> 8);
			array[3] = (byte)(num & 0xFF);
			array[4] = 0;
			array[5] = 0;
			array[10] = 0;
			array[11] = 0;
			bool flag = false;
			if (opts.BreakTs)
			{
				if (!BreakTcpTimestamp(array, ipHdr, hdrLen - ipHdr))
				{
					return false;
				}
				flag = true;
			}
			if (opts.TsUp)
			{
				if (SetTcpTimestampMax(array, ipHdr, hdrLen - ipHdr))
				{
					flag = true;
				}
				else if (opts.Ttl == 0)
				{
					return false;
				}
			}
			bool isFake = flag || opts.Fake;
			if (opts.Ttl > 0)
			{
				array[8] = (byte)opts.Ttl;
			}
			if (opts.AckDrop != 0)
			{
				ApplyFakeAckDrop(array, ipHdr, opts.AckDrop);
			}
			if (opts.Md5 || (!opts.Manual && flag && Md5SigFoolingSetting))
			{
				byte[] dst;
				int newTcpHdr;
				if (AddMd5SigOption(array, ipHdr, hdrLen - ipHdr, out dst, out newTcpHdr) && dst.Length <= 65535)
				{
					array = dst;
					hdrLen = ipHdr + newTcpHdr;
					num = array.Length;
					array[2] = (byte)(num >> 8);
					array[3] = (byte)(num & 0xFF);
				}
				else
				{
					LogFirst("fake:md5", (dst != null && dst.Length > 65535) ? " подделка без MD5: суммарная длина больше 65535" : " подделка без MD5: заголовок не подошёл под MD5-опцию");
					if (opts.Md5)
					{
						return false; // запрошенный MD5 не подменяем успехом без опции
					}
				}
			}
			array[ipHdr + 4] = (byte)(seq >> 24);
			array[ipHdr + 5] = (byte)(seq >> 16);
			array[ipHdr + 6] = (byte)(seq >> 8);
			array[ipHdr + 7] = (byte)seq;
			array[ipHdr + 16] = 0;
			array[ipHdr + 17] = 0;
			byte[] array2 = new byte[80];
			Buffer.BlockCopy(addr, 0, array2, 0, 80);
			if (_fwdCtx)
			{
				ApplyFwdAddr(array2);
			}
			else
			{
				array2[10] = (byte)(array2[10] | 0x20 | 0x40);
			}
			bool flag2 = false;
			try
			{
				flag2 = WinDivertHelperCalcChecksums(array, (uint)num, array2, 0uL);
			}
			catch (Exception ex)
			{
				if (_testSink == null)
				{
					throw;
				}
				SetSendError("WinDivertHelperCalcChecksums: " + ex.GetType().Name);
			}
			if (!flag2 && _testSink != null)
			{
				flag2 = FillIpChecksum(array, ipHdr);
				if (flag2)
				{
					FillTcpChecksum(array, ipHdr, num - ipHdr);
				}
			}
			if (!flag2)
			{
				SetSendError("WinDivertHelperCalcChecksums: суммы не посчитаны");
				return false;
			}
			if (opts.BadSum)
			{
				CorruptTcpChecksum(array, ipHdr, hdrLen - ipHdr);
			}
			if (_testSink != null)
			{
				TestSeg testSeg = new TestSeg();
				testSeg.Seq = seq;
				testSeg.Ttl = array[8];
				testSeg.TsBroken = flag;
				testSeg.IpSumOk = Checksum16(array, 0, ipHdr) == 0;
				testSeg.BadSum = opts.BadSum;
				testSeg.TcpSumOk = TcpChecksumOk(array, ipHdr, num - ipHdr);
				uint val;
				testSeg.TsVal = (TryGetTsVal(array, ipHdr, hdrLen - ipHdr, out val) ? val : 0u);
				testSeg.BuiltLen = num;
				int at;
				testSeg.Md5 = HasMd5SigOption(array, ipHdr, hdrLen - ipHdr, out at);
				testSeg.TcpHeaderLen = (array[ipHdr + 12] >> 4) * 4;
				testSeg.IpTotalLen = (array[2] << 8) | array[3];
				testSeg.Raw = (byte[])array.Clone();
				testSeg.Payload = new byte[payload.Length];
				Buffer.BlockCopy(array, hdrLen, testSeg.Payload, 0, payload.Length);
				_testSink.Add(testSeg);
				Interlocked.Increment(ref _emitCount);
				if (!isFake)
				{
					Interlocked.Increment(ref _payloadEmits);
				}
				if (testSeg.IpSumOk)
				{
					if (flag)
					{
						return testSeg.TsVal != 0;
					}
					return true;
				}
				return false;
			}
			uint writeLen = 0u;
			bool flag3 = false;
			for (int i = 0; i < 2; i++)
			{
				if (flag3)
				{
					break;
				}
				flag3 = WinDivertSend(_handle, array, (uint)num, out writeLen, array2) && writeLen == (uint)num;
			}
			if (!flag3)
			{
				SetSendError("WinDivertSend (сегмент): код " + Marshal.GetLastWin32Error());
			}
			if (flag3 && isFake)
			{
				Interlocked.Increment(ref Fakes);
			}
			if (flag3 && opts.BadSum)
			{
				Interlocked.Increment(ref _badsumFakes);
			}
			if (flag3)
			{
				Interlocked.Increment(ref _emitCount);
				if (!isFake)
				{
					Interlocked.Increment(ref _payloadEmits);
				}
			}
			return flag3;
		}

		private static ushort TcpChecksumCalc(byte[] seg, int ipHdr, int tcpLen)
		{
			uint sum = 0u;
			// ipHdr здесь — смещение TCP-заголовка (IP-заголовок всегда с нуля),
			// поэтому адреса псевдозаголовка берём из IP-заголовка seg[12..19].
			for (int i = 12; i < 20; i += 2)
			{
				sum += (uint)((seg[i] << 8) | seg[i + 1]);
			}
			sum += 6u;
			sum += (uint)tcpLen;
			int end = ipHdr + tcpLen;
			int j = ipHdr;
			for (; j + 1 < end; j += 2)
			{
				sum += (uint)((seg[j] << 8) | seg[j + 1]);
			}
			if (j < end)
			{
				sum += (uint)(seg[j] << 8);
			}
			while ((sum >> 16) != 0)
			{
				sum = (sum & 0xFFFF) + (sum >> 16);
			}
			return (ushort)(~sum);
		}

		private static bool FillTcpChecksum(byte[] seg, int ipHdr, int tcpLen)
		{
			if (seg == null || ipHdr < 20 || tcpLen < 20 || ipHdr + tcpLen > seg.Length)
			{
				return false;
			}
			seg[ipHdr + 16] = 0;
			seg[ipHdr + 17] = 0;
			ushort s = TcpChecksumCalc(seg, ipHdr, tcpLen);
			seg[ipHdr + 16] = (byte)(s >> 8);
			seg[ipHdr + 17] = (byte)s;
			return true;
		}

		private static bool TcpChecksumOk(byte[] seg, int ipHdr, int tcpLen)
		{
			if (seg == null || ipHdr < 20 || tcpLen < 20 || ipHdr + tcpLen > seg.Length)
			{
				return false;
			}
			return TcpChecksumCalc(seg, ipHdr, tcpLen) == 0;
		}

		private static bool FillIpChecksum(byte[] seg, int ipHdr)
		{
			if (ipHdr < 20 || ipHdr > seg.Length)
			{
				return false;
			}
			seg[10] = 0;
			seg[11] = 0;
			ushort num = Checksum16(seg, 0, ipHdr);
			seg[10] = (byte)(num >> 8);
			seg[11] = (byte)num;
			return true;
		}

		private static bool TryGetTsVal(byte[] packet, int ipHdr, int tcpHdr, out uint val)
		{
			val = 0u;
			int num = ipHdr + 20;
			int num2 = ipHdr + tcpHdr;
			while (num < num2)
			{
				byte b = packet[num];
				switch (b)
				{
				case 0:
					return false;
				case 1:
					num++;
					continue;
				}
				if (num + 1 >= num2)
				{
					return false;
				}
				int num3 = packet[num + 1];
				if (num3 < 2 || num + num3 > num2)
				{
					return false;
				}
				if (b == 8 && num3 == 10)
				{
					val = (uint)((packet[num + 2] << 24) | (packet[num + 3] << 16) | (packet[num + 4] << 8) | packet[num + 5]);
					return true;
				}
				num += num3;
			}
			return false;
		}
    }
}
